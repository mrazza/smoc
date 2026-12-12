using System.Net;
using System.Reflection;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using Smoc.Services;
using Smoc.Streaming;
using Smoc.Streaming.YouTubeMusic;
using Xunit;

namespace smoc.Tests.Streaming.YouTubeMusic;

public class YtmStreamingClientTests {
  private sealed class MockHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler) : HttpMessageHandler {
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => handler(request, cancellationToken);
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
  [Fact]
  public void ParseCookies_ValidCookieString_ParsesExpectedCookies() {
    string cookieHeader = "SID=abc123; HSID=def456; SSID=ghi789;";

    List<Cookie> cookies = YtmStreamingClient.ParseCookies(cookieHeader);

    Assert.Equal(3, cookies.Count);
    Assert.Equal("SID", cookies[0].Name);
    Assert.Equal("abc123", cookies[0].Value);
    Assert.Equal(".youtube.com", cookies[0].Domain);
    Assert.Equal("/", cookies[0].Path);

    Assert.Equal("HSID", cookies[1].Name);
    Assert.Equal("def456", cookies[1].Value);

    Assert.Equal("SSID", cookies[2].Name);
    Assert.Equal("ghi789", cookies[2].Value);
  }

  [Fact]
  public void ParseCookies_WhitespaceAndMalformedEntries_HandlesGracefully() {
    string cookieHeader = "  SID = abc123 ; ; malformed_no_equals ; HSID=xyz = extra ;   ";

    List<Cookie> cookies = YtmStreamingClient.ParseCookies(cookieHeader);

    Assert.Equal(2, cookies.Count);
    Assert.Equal("SID", cookies[0].Name);
    Assert.Equal("abc123", cookies[0].Value);

    Assert.Equal("HSID", cookies[1].Name);
    Assert.Equal("xyz = extra", cookies[1].Value);
  }

  [Fact]
  public void ParseCookies_EmptyString_ReturnsEmptyList() {
    List<Cookie> cookies = YtmStreamingClient.ParseCookies(string.Empty);

    Assert.Empty(cookies);
  }

  /// <summary>
  /// Verifies that GetAlbumArtAsync loads the image and disposes the content stream.
  /// </summary>
  [Fact]
  public async Task GetAlbumArtAsync_ReturnsImageAndDisposesContentStream() {
    using var image = new Image<Rgba32>(16, 16);
    using var pngStream = new MemoryStream();
    await image.SaveAsPngAsync(pngStream, TestContext.Current.CancellationToken);
    var trackingStream = new TrackingMemoryStream(pngStream.ToArray());

    var handler = new MockHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) {
      Content = new StreamContent(trackingStream)
    }));
    var httpClient = new HttpClient(handler);
    var client = YtmStreamingClient.Create();
    var httpClientField = typeof(YtmStreamingClient).GetField("_httpClient", BindingFlags.NonPublic | BindingFlags.Instance);
    httpClientField?.SetValue(client, httpClient);

    var album = new Album("ytm-1", new Artist("a1", "Artist 1"), "Album 1", [
      new AlbumCover("https://lh3.googleusercontent.com/cover.jpg", 16, 16)
    ]);

    using var resultImage = await client.GetAlbumArtAsync(album, null, TestContext.Current.CancellationToken);

    Assert.Equal(16, resultImage.Width);
    Assert.Equal(16, resultImage.Height);
    Assert.True(trackingStream.IsDisposed);
  }

  /// <summary>
  /// Verifies that GetAlbumArtAsync passes the cache factory cancellation token to the HTTP request.
  /// </summary>
  [Fact]
  public async Task GetAlbumArtAsync_PassesCacheFactoryCancellationToken() {
    var handler = new MockHandler((_, ct) => {
      ct.ThrowIfCancellationRequested();
      throw new InvalidOperationException("Expected cache factory cancellation token to be cancelled.");
    });
    using var innerCts = new CancellationTokenSource();
    innerCts.Cancel();
    var cacheService = new DelegatingCacheService((_, factory, _) => factory(innerCts.Token));

    var httpClient = new HttpClient(handler);
    var client = YtmStreamingClient.Create(albumArtCacheService: cacheService);
    var httpClientField = typeof(YtmStreamingClient).GetField("_httpClient", BindingFlags.NonPublic | BindingFlags.Instance);
    httpClientField?.SetValue(client, httpClient);

    var album = new Album("ytm-1", new Artist("a1", "Artist 1"), "Album 1", [
      new AlbumCover("https://lh3.googleusercontent.com/cover.jpg", 16, 16)
    ]);

    await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.GetAlbumArtAsync(album, null, TestContext.Current.CancellationToken));
  }
}
