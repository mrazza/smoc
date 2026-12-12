using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using Smoc.Configuration;
using Smoc.Services;
using Smoc.Streaming;
using Smoc.Streaming.SoundCloud;
using Smoc.Streaming.SoundCloud.Models;

namespace smoc.Tests.Streaming.SoundCloud;

/// <summary>
/// Tests for the <see cref="SoundCloudStreamingClient"/> class.
/// </summary>
public class SoundCloudStreamingClientServiceTest {
  private class MockHandler : HttpMessageHandler {
    public Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> Handler { get; set; } = (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => Handler(request, cancellationToken);
  }

  private sealed class TrackingMemoryStream(byte[] buffer) : MemoryStream(buffer) {
    public bool IsDisposed { get; private set; }

    protected override void Dispose(bool disposing) {
      IsDisposed = true;
      base.Dispose(disposing);
    }

    public override ValueTask DisposeAsync() {
      IsDisposed = true;
      return base.DisposeAsync();
    }
  }

  private sealed class DelegatingCacheService(
      Func<string, Func<CancellationToken, Task<Stream>>, CancellationToken, Task<Stream>> onGetOrAdd) : ICacheService {
    public Task Evict(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task<Stream> GetOrAddAsync(string key, Func<CancellationToken, Task<Stream>> factory, CancellationToken cancellationToken = default) {
      return onGetOrAdd(key, factory, cancellationToken);
    }
  }

  /// <summary>
  /// Verifies that songs can be searched.
  /// </summary>
  [Fact]
  public async Task SearchSongsAsync_ReturnsSongs() {
    var response = new SoundCloudSearchResponse<SoundCloudTrack>(
        [
            new SoundCloudTrack(1, "Track 1", 1000, null, new SoundCloudUser(10, "Artist 1", "http://avatar"), new SoundCloudMedia([]))
        ],
        null
    );
    var json = JsonSerializer.Serialize(response);

    var handler = new MockHandler {
      Handler = (req, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) {
        Content = new StringContent(json)
      })
    };

    var httpClient = new HttpClient(handler);
    var client = SoundCloudStreamingClient.CreateForTesting(httpClient);

    var results = await client.SearchSongsAsync("query", TestContext.Current.CancellationToken);

    Assert.Single(results);
    Assert.Equal("Track 1", results[0].Title);
    Assert.Equal("1", results[0].Id);
  }

  /// <summary>
  /// Verifies that a song stream can be retrieved.
  /// </summary>
  [Fact]
  public async Task GetSongStreamAsync_ReturnsStream() {
    var track = new SoundCloudTrack(1, "Track 1", 1000, null, new SoundCloudUser(10, "Artist 1", "http://avatar"), new SoundCloudMedia(
        [
            new SoundCloudTranscoding("http://stream-meta/v1", "mp3", new SoundCloudFormat("progressive", "audio/mpeg"))
        ]
    ));
    var streamInfo = new SoundCloudStreamResponse("http://actual-stream-url");

    var handler = new MockHandler {
      Handler = (req, _) => {
        var url = req.RequestUri!.ToString();
        if (url.Contains("/tracks/1")) {
          return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) {
            Content = new StringContent(JsonSerializer.Serialize(track))
          });
        }
        if (url.Contains("stream-meta")) {
          return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) {
            Content = new StringContent(JsonSerializer.Serialize(streamInfo))
          });
        }
        if (url.Contains("actual-stream-url")) {
          return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) {
            Content = new ByteArrayContent([1, 2, 3, 4])
          });
        }
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
      }
    };

    var httpClient = new HttpClient(handler);
    var client = SoundCloudStreamingClient.CreateForTesting(httpClient);

    var songStream = await client.GetSongStreamAsync("1", TestContext.Current.CancellationToken);

    Assert.Equal("1", songStream.Id);
    Assert.Equal("mp3", songStream.Codec);

    var buffer = new byte[4];
    var read = await songStream.Stream.ReadAsync(buffer, TestContext.Current.CancellationToken);
    Assert.Equal(4, read);
    Assert.Equal([1, 2, 3, 4], buffer);
  }

  /// <summary>
  /// Verifies that when an auth token is provided, the OAuth header is attached only to api-v2.soundcloud.com requests.
  /// </summary>
  [Fact]
  public async Task SearchSongsAsync_WhenAuthTokenProvided_AttachesOAuthHeaderToApiRequests() {
    var response = new SoundCloudSearchResponse<SoundCloudTrack>([], null);
    var json = JsonSerializer.Serialize(response);
    AuthenticationHeaderValue? capturedAuth = null;

    var handler = new MockHandler {
      Handler = (req, _) => {
        capturedAuth = req.Headers.Authorization;
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) {
          Content = new StringContent(json)
        });
      }
    };

    var httpClient = new HttpClient(handler);
    var client = SoundCloudStreamingClient.CreateForTesting(httpClient, authToken: "oauth-token-123");

    await client.SearchSongsAsync("query", TestContext.Current.CancellationToken);

    Assert.NotNull(capturedAuth);
    Assert.Equal("OAuth", capturedAuth.Scheme);
    Assert.Equal("oauth-token-123", capturedAuth.Parameter);
  }

  /// <summary>
  /// Verifies that the OAuth token is NOT sent to external CDN or third-party stream URLs.
  /// </summary>
  [Fact]
  public async Task GetSongStreamAsync_WhenAuthTokenProvided_DoesNotAttachOAuthHeaderToCdnStreamRequest() {
    var track = new SoundCloudTrack(1, "Track 1", 1000, null, new SoundCloudUser(10, "Artist 1", "http://avatar"), new SoundCloudMedia(
        [
            new SoundCloudTranscoding("https://api-v2.soundcloud.com/media/stream-meta", "mp3", new SoundCloudFormat("progressive", "audio/mpeg"))
        ]
    ));
    var streamInfo = new SoundCloudStreamResponse("https://cf-media.sndcdn.com/actual-stream-url");

    AuthenticationHeaderValue? apiAuth = null;
    AuthenticationHeaderValue? cdnAuth = null;

    var handler = new MockHandler {
      Handler = (req, _) => {
        var url = req.RequestUri!.ToString();
        if (url.Contains("/tracks/1") || url.Contains("stream-meta")) {
          apiAuth = req.Headers.Authorization;
          var body = url.Contains("/tracks/1") ? JsonSerializer.Serialize(track) : JsonSerializer.Serialize(streamInfo);
          return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) {
            Content = new StringContent(body)
          });
        }
        if (url.Contains("actual-stream-url")) {
          cdnAuth = req.Headers.Authorization;
          return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) {
            Content = new ByteArrayContent([1, 2, 3, 4])
          });
        }
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
      }
    };

    var httpClient = new HttpClient(handler);
    var client = SoundCloudStreamingClient.CreateForTesting(httpClient, authToken: "secret-oauth-token");

    var songStream = await client.GetSongStreamAsync("1", TestContext.Current.CancellationToken);
    Assert.NotNull(songStream);

    Assert.NotNull(apiAuth);
    Assert.Equal("secret-oauth-token", apiAuth.Parameter);
    Assert.Null(cdnAuth);
  }

  /// <summary>
  /// Verifies that the OAuth token is NOT sent to a look-alike domain that starts with api-v2.soundcloud.com.
  /// </summary>
  [Fact]
  public async Task GetSongStreamAsync_WhenAuthTokenProvided_DoesNotAttachOAuthHeaderToLookAlikeHost() {
    var track = new SoundCloudTrack(1, "Track 1", 1000, null, new SoundCloudUser(10, "Artist 1", "http://avatar"), new SoundCloudMedia(
        [
            new SoundCloudTranscoding("https://api-v2.soundcloud.com.attacker.tld/media/stream-meta", "mp3", new SoundCloudFormat("progressive", "audio/mpeg"))
        ]
    ));
    var streamInfo = new SoundCloudStreamResponse("https://cf-media.sndcdn.com/actual-stream-url");

    AuthenticationHeaderValue? lookAlikeHostAuth = null;

    var handler = new MockHandler {
      Handler = (req, _) => {
        var url = req.RequestUri!.ToString();
        if (url.Contains("/tracks/1")) {
          return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) {
            Content = new StringContent(JsonSerializer.Serialize(track))
          });
        }
        if (url.Contains("attacker.tld")) {
          lookAlikeHostAuth = req.Headers.Authorization;
          return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) {
            Content = new StringContent(JsonSerializer.Serialize(streamInfo))
          });
        }
        if (url.Contains("actual-stream-url")) {
          return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) {
            Content = new ByteArrayContent([1, 2, 3, 4])
          });
        }
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
      }
    };

    var httpClient = new HttpClient(handler);
    var client = SoundCloudStreamingClient.CreateForTesting(httpClient, authToken: "secret-oauth-token");

    var songStream = await client.GetSongStreamAsync("1", TestContext.Current.CancellationToken);
    Assert.NotNull(songStream);
    Assert.Null(lookAlikeHostAuth);
  }

  /// <summary>
  /// Verifies that when no auth token is provided, requests do not contain an Authorization header.
  /// </summary>
  [Fact]
  public async Task SearchSongsAsync_WhenNoAuthToken_DoesNotAttachAuthHeader() {
    var response = new SoundCloudSearchResponse<SoundCloudTrack>([], null);
    var json = JsonSerializer.Serialize(response);
    AuthenticationHeaderValue? capturedAuth = null;

    var handler = new MockHandler {
      Handler = (req, _) => {
        capturedAuth = req.Headers.Authorization;
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) {
          Content = new StringContent(json)
        });
      }
    };

    var httpClient = new HttpClient(handler);
    var client = SoundCloudStreamingClient.CreateForTesting(httpClient, authToken: null);

    await client.SearchSongsAsync("query", TestContext.Current.CancellationToken);

    Assert.Null(capturedAuth);
  }

  /// <summary>
  /// Verifies that GetAlbumArtAsync loads the image, respects the cover selector, and disposes the content stream.
  /// </summary>
  [Fact]
  public async Task GetAlbumArtAsync_ReturnsImageAndDisposesContentStream() {
    using var image = new Image<Rgba32>(12, 8);
    using var pngStream = new MemoryStream();
    await image.SaveAsPngAsync(pngStream, TestContext.Current.CancellationToken);
    var trackingStream = new TrackingMemoryStream(pngStream.ToArray());

    string? requestedUrl = null;
    var handler = new MockHandler {
      Handler = (req, _) => {
        requestedUrl = req.RequestUri!.ToString();
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) {
          Content = new StreamContent(trackingStream)
        });
      }
    };

    string? capturedCacheKey = null;
    var cacheService = new DelegatingCacheService(async (key, factory, ct) => {
      capturedCacheKey = key;
      return await factory(ct);
    });

    var httpClient = new HttpClient(handler);
    var client = SoundCloudStreamingClient.CreateForTesting(httpClient, albumArtCacheService: cacheService);
    var album = new Album("sc-1", new Artist("a1", "Artist 1"), "Album 1", [
      new AlbumCover("https://i1.sndcdn.com/artworks-small.jpg", 100, 100),
      new AlbumCover("https://i1.sndcdn.com/artworks-large.jpg", 500, 500)
    ]);

    using var resultImage = await client.GetAlbumArtAsync(album, covers => covers.ElementAt(1), TestContext.Current.CancellationToken);

    Assert.Equal("https://i1.sndcdn.com/artworks-large.jpg", requestedUrl);
    Assert.Equal("sc-1-500x500", capturedCacheKey);
    Assert.Equal(12, resultImage.Width);
    Assert.Equal(8, resultImage.Height);
    Assert.True(trackingStream.IsDisposed);
  }

  /// <summary>
  /// Verifies that GetAlbumArtAsync throws an ArgumentException when the album has no covers.
  /// </summary>
  [Fact]
  public async Task GetAlbumArtAsync_ThrowsWhenAlbumHasNoCovers() {
    var httpClient = new HttpClient(new MockHandler());
    var client = SoundCloudStreamingClient.CreateForTesting(httpClient);
    var album = new Album("sc-1", new Artist("a1", "Artist 1"), "Album 1", []);

    await Assert.ThrowsAsync<ArgumentException>(() => client.GetAlbumArtAsync(album, null, TestContext.Current.CancellationToken));
  }

  /// <summary>
  /// Verifies that GetAlbumArtAsync passes the cache factory cancellation token to the HTTP request.
  /// </summary>
  [Fact]
  public async Task GetAlbumArtAsync_PassesCacheFactoryCancellationToken() {
    var handler = new MockHandler {
      Handler = (_, ct) => {
        ct.ThrowIfCancellationRequested();
        throw new InvalidOperationException("Expected cache factory cancellation token to be cancelled.");
      }
    };

    using var innerCts = new CancellationTokenSource();
    innerCts.Cancel();
    var cacheService = new DelegatingCacheService((_, factory, _) => factory(innerCts.Token));

    var httpClient = new HttpClient(handler);
    var client = SoundCloudStreamingClient.CreateForTesting(httpClient, albumArtCacheService: cacheService);
    var album = new Album("sc-1", new Artist("a1", "Artist 1"), "Album 1", [
      new AlbumCover("https://i1.sndcdn.com/artworks-large.jpg", 500, 500)
    ]);

    await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.GetAlbumArtAsync(album, null, TestContext.Current.CancellationToken));
  }
}
