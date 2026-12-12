using Moq;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using smoc.Tests.Fakes;
using smoc.Tests.TestInfra;
using Smoc.Services;
using Smoc.Streaming;
using Smoc.Ui;
using Smoc.Ui.Models;
using Terminal.Gui.Views;
using View = Terminal.Gui.ViewBase.View;

namespace smoc.Tests.Ui;

public class NowPlayingViewTest {
  private readonly FakeMainWindow _fakeMainWindow;
  private readonly Mock<IPlaybackQueueService> _mockPlaybackQueue;
  private readonly Mock<IStreamingClient> _mockStreamingClient;
  private readonly CommandService _commandService;
  private readonly ScreenshotDiffer _screenshotDiffer;

  public NowPlayingViewTest(ITestOutputHelper output) {
    _fakeMainWindow = new FakeMainWindow();
    _mockPlaybackQueue = new Mock<IPlaybackQueueService>();
    _commandService = new CommandService();
    _screenshotDiffer = new ScreenshotDiffer(output);
    _mockStreamingClient = new Mock<IStreamingClient>();
  }

  private static AppTestHelper NewContext(int width = 100, int height = 25) => With.A<Runnable>(width, height, TestDriver.ANSI.ToString());

  private NowPlayingView NewNowPlaying() => new NowPlayingView(_fakeMainWindow, _commandService, _mockPlaybackQueue.Object, _mockStreamingClient.Object);

  private AppTestHelper NewNowPlayingContext(int width = 100, int height = 25) => NewContext(width, height).AddAndLayout(NewNowPlaying());

  [Fact]
  public void NowPlayingCommand_ChangesModeToNowPlaying() {
    _fakeMainWindow.CurrentMode = Mode.Queue;
    using var context = NewNowPlayingContext();

    Assert.NotEqual(Mode.NowPlaying, _fakeMainWindow.CurrentMode);
    context.Then((_) => _commandService.ExecuteCommand("np"));
    Assert.Equal(Mode.NowPlaying, _fakeMainWindow.CurrentMode);
  }

  [Fact]
  public void InitialState_ShowsEmptyNowPlayingInfo() {
    using var context = NewNowPlayingContext();
    _screenshotDiffer.AssertEqualsGolden(context);
  }

  [Fact]
  public void InitialState_ShowsEmptyNowPlayingInfo_Wide() {
    using var context = NewNowPlayingContext(width: 120);
    _screenshotDiffer.AssertEqualsGolden(context);
  }

  [Fact]
  public void InitialState_ShowsEmptyNowPlayingInfo_Tall() {
    using var context = NewNowPlayingContext(height: 40);
    _screenshotDiffer.AssertEqualsGolden(context);
  }

  [Fact]
  public void OnSongChanged_UpdatesSongDetails() {
    var song = EntityTestFactory.GenerateSong();
    EventHandler<Song?>? handler = null;
    _mockPlaybackQueue.SetupAdd((ps) => ps.SongChanged += It.IsAny<EventHandler<Song?>>())
        .Callback<EventHandler<Song?>>(h => handler = h);
    using var context = NewNowPlayingContext().Then((_) => handler?.Invoke(null, song));
    _screenshotDiffer.AssertEqualsGolden(context);
  }

  [Fact]
  public void OnSongChanged_SongIsNull_UpdatesSongDetails() {
    var song = EntityTestFactory.GenerateSong();
    EventHandler<Song?>? handler = null;
    _mockPlaybackQueue.SetupAdd((ps) => ps.SongChanged += It.IsAny<EventHandler<Song?>>())
        .Callback<EventHandler<Song?>>(h => handler = h);
    using var context = NewNowPlayingContext()
        .Then((_) => handler?.Invoke(null, song))
        .Then((_) => handler?.Invoke(null, null));
    _screenshotDiffer.AssertEqualsGolden(context);
  }
  [Fact]
  public void OnSongChanged_LoadsAlbumArt() {
    var song = EntityTestFactory.GenerateSong();
    EventHandler<Song?>? handler = null;
    _mockPlaybackQueue.SetupAdd((ps) => ps.SongChanged += It.IsAny<EventHandler<Song?>>())
        .Callback<EventHandler<Song?>>(h => handler = h);
    using var imageStream = GetImage();
    _mockStreamingClient.Setup(client => client.GetAlbumArtAsync(song.Album, It.IsAny<Func<IEnumerable<AlbumCover>, AlbumCover>>(), It.IsAny<CancellationToken>()))
        .ReturnsAsync(imageStream).Verifiable(Times.Once());
    using var context = NewNowPlayingContext().Then((_) => handler?.Invoke(null, song));
    _mockStreamingClient.Verify();
  }

  [Fact]
  public void OnSongChanged_RepeatAlbum_CachesAlbumArt() {
    var song = EntityTestFactory.GenerateSong();
    EventHandler<Song?>? handler = null;
    _mockPlaybackQueue.SetupAdd((ps) => ps.SongChanged += It.IsAny<EventHandler<Song?>>())
        .Callback<EventHandler<Song?>>(h => handler = h);
    using var imageStream = GetImage();
    _mockStreamingClient.Setup(client => client.GetAlbumArtAsync(song.Album, It.IsAny<Func<IEnumerable<AlbumCover>, AlbumCover>>(), It.IsAny<CancellationToken>()))
        .ReturnsAsync(imageStream).Verifiable(Times.Once());
    using var context = NewNowPlayingContext()
        .Then((_) => handler?.Invoke(null, song))
        .Then((_) => handler?.Invoke(null, song));
    _mockStreamingClient.Verify();
  }

  [Fact]
  public void OnSongChanged_NoAlbumArt_ClearsAlbumArt() {
    var song = EntityTestFactory.GenerateSong(noArt: true);
    EventHandler<Song?>? handler = null;
    _mockPlaybackQueue.SetupAdd((ps) => ps.SongChanged += It.IsAny<EventHandler<Song?>>())
        .Callback<EventHandler<Song?>>(h => handler = h);
    _mockStreamingClient.Setup(client => client.GetAlbumArtAsync(song.Album, It.IsAny<Func<IEnumerable<AlbumCover>, AlbumCover>>(), It.IsAny<CancellationToken>()))
        .Verifiable(Times.Never());
    using var context = NewNowPlayingContext().Then((_) => handler?.Invoke(null, song));
    _mockStreamingClient.Verify();
  }

  [Fact]
  public void OnPositionChanged_UpdatesPosition() {
    EventHandler<TimeSpan>? handler = null;
    _mockPlaybackQueue.SetupAdd((ps) => ps.PositionChanged += It.IsAny<EventHandler<TimeSpan>>())
        .Callback<EventHandler<TimeSpan>>(h => handler = h);
    _mockPlaybackQueue.SetupGet((ps) => ps.Duration).Returns(TimeSpan.FromMinutes(5));
    using var context = NewNowPlayingContext().Then((_) => handler?.Invoke(null, TimeSpan.Zero));
    _screenshotDiffer.AssertEqualsGolden(context);
  }

  [Fact]
  public void OnPositionChanged_UpdatesPosition_MultipleTimes() {
    EventHandler<TimeSpan>? handler = null;
    _mockPlaybackQueue.SetupAdd((ps) => ps.PositionChanged += It.IsAny<EventHandler<TimeSpan>>())
        .Callback<EventHandler<TimeSpan>>(h => handler = h);
    _mockPlaybackQueue.SetupGet((ps) => ps.Duration).Returns(TimeSpan.FromMinutes(5));
    using var context = NewNowPlayingContext()
        .Then((_) => handler?.Invoke(null, TimeSpan.Zero))
        .Then((_) => handler?.Invoke(null, TimeSpan.FromMinutes(2)));
    _screenshotDiffer.AssertEqualsGolden(context);
  }

  /// <summary>
  /// Verifies that pressing the 'v' hotkey successfully toggles the visualizer component.
  /// </summary>
  [Fact]
  public void ToggleVisualization_Hotkey_TogglesVisibility() {
    using var context = NewNowPlayingContext();
    var view = (NowPlayingView)context.App!.TopRunnableView!.SubViews.First();
    
    // Find internal fields via reflection to verify visibility
    var albumArtField = typeof(NowPlayingView).GetField("_albumArtView", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
    var histogramField = typeof(NowPlayingView).GetField("_histogramView", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
    
    var albumArt = (View?)albumArtField?.GetValue(view);
    var histogram = (View?)histogramField?.GetValue(view);
    
    Assert.NotNull(albumArt);
    Assert.NotNull(histogram);
    
    // Initial state: album art visible, histogram hidden
    Assert.True(albumArt.Visible);
    Assert.False(histogram.Visible);
    
    // Toggle ON with 'v' hotkey
    context.KeyDown(Terminal.Gui.Input.Key.V);
    Assert.False(albumArt.Visible);
    Assert.True(histogram.Visible);
    _mockPlaybackQueue.VerifySet(q => q.IsSpectrumActive = true, Times.Once());
    
    // Toggle OFF
    context.KeyDown(Terminal.Gui.Input.Key.V);
    Assert.True(albumArt.Visible);
    Assert.False(histogram.Visible);
    _mockPlaybackQueue.VerifySet(q => q.IsSpectrumActive = false, Times.Exactly(2));
  }

  /// <summary>
  /// Verifies that running the 'np-vis' command successfully toggles the visualizer component.
  /// </summary>
  [Fact]
  public void ToggleVisualization_Command_TogglesVisibility() {
    using var context = NewNowPlayingContext();
    var view = (NowPlayingView)context.App!.TopRunnableView!.SubViews.First();
    
    var albumArtField = typeof(NowPlayingView).GetField("_albumArtView", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
    var histogramField = typeof(NowPlayingView).GetField("_histogramView", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
    
    var albumArt = (View?)albumArtField?.GetValue(view);
    var histogram = (View?)histogramField?.GetValue(view);
    
    Assert.NotNull(albumArt);
    Assert.NotNull(histogram);
    
    Assert.True(albumArt.Visible);
    Assert.False(histogram.Visible);
    
    // Toggle ON with command
    context.Then((_) => _commandService.ExecuteCommand("np-vis"));
    Assert.False(albumArt.Visible);
    Assert.True(histogram.Visible);
    _mockPlaybackQueue.VerifySet(q => q.IsSpectrumActive = true, Times.Once());
    
    // Toggle OFF
    context.Then((_) => _commandService.ExecuteCommand("np-vis"));
    Assert.True(albumArt.Visible);
    Assert.False(histogram.Visible);
    _mockPlaybackQueue.VerifySet(q => q.IsSpectrumActive = false, Times.Exactly(2));
  }

  private static Image<Rgba32> GetImage() {
    return new Image<Rgba32>(10, 10);
  }

  /// <summary>
  /// Verifies that distinct Album instances with the same Album.Id and new Covers enumerables only fetch art once.
  /// </summary>
  [Fact]
  public void OnSongChanged_DistinctAlbumInstancesWithSameId_FetchesArtOnce() {
    var artist = new Artist("123", "Radiohead");
    var album1 = new Album("album-1", artist, "OK Computer",
        [new AlbumCover("http://url.com/1.jpg", 512, 512)]);
    var album2 = new Album("album-1", artist, "OK Computer",
        [new AlbumCover("http://url.com/1.jpg", 512, 512)]);
    var song1 = new Song("song-1", album1, "Airbag", TimeSpan.FromMinutes(4), 1);
    var song2 = new Song("song-2", album2, "Paranoid Android", TimeSpan.FromMinutes(6), 2);

    EventHandler<Song?>? handler = null;
    _mockPlaybackQueue.SetupAdd(ps => ps.SongChanged += It.IsAny<EventHandler<Song?>>())
        .Callback<EventHandler<Song?>>(h => handler = h);
    using var image = GetImage();
    _mockStreamingClient.Setup(client => client.GetAlbumArtAsync(
            It.Is<Album>(a => a.Id == "album-1"),
            It.IsAny<Func<IEnumerable<AlbumCover>, AlbumCover>>(),
            It.IsAny<CancellationToken>()))
        .ReturnsAsync(image);

    using var context = NewNowPlayingContext()
        .Then(_ => handler?.Invoke(null, song1))
        .Then(_ => handler?.Invoke(null, song2));

    _mockStreamingClient.Verify(
        client => client.GetAlbumArtAsync(
            It.Is<Album>(a => a.Id == "album-1"),
            It.IsAny<Func<IEnumerable<AlbumCover>, AlbumCover>>(),
            It.IsAny<CancellationToken>()),
        Times.Once());
  }

  /// <summary>
  /// Verifies that transitioning from Album A to a coverless song and back to Album A reloads art.
  /// </summary>
  [Fact]
  public void OnSongChanged_AlbumAToCoverlessToAlbumA_ReloadsArt() {
    var songA1 = EntityTestFactory.GenerateSong(id: "s1", trackName: "Track 1");
    var coverlessSong = EntityTestFactory.GenerateSong(id: "s2", trackName: "Coverless", noArt: true);
    var songA2 = EntityTestFactory.GenerateSong(id: "s3", trackName: "Track 2");

    EventHandler<Song?>? handler = null;
    _mockPlaybackQueue.SetupAdd(ps => ps.SongChanged += It.IsAny<EventHandler<Song?>>())
        .Callback<EventHandler<Song?>>(h => handler = h);
    _mockStreamingClient.Setup(client => client.GetAlbumArtAsync(
            It.IsAny<Album>(),
            It.IsAny<Func<IEnumerable<AlbumCover>, AlbumCover>>(),
            It.IsAny<CancellationToken>()))
        .ReturnsAsync(() => GetImage());

    using var context = NewNowPlayingContext()
        .Then(_ => handler?.Invoke(null, songA1))
        .Then(_ => handler?.Invoke(null, coverlessSong))
        .Then(_ => handler?.Invoke(null, songA2));

    _mockStreamingClient.Verify(
        client => client.GetAlbumArtAsync(
            It.IsAny<Album>(),
            It.IsAny<Func<IEnumerable<AlbumCover>, AlbumCover>>(),
            It.IsAny<CancellationToken>()),
        Times.Exactly(2));
  }

  /// <summary>
  /// Verifies that NowPlayingView defers album art loading while hidden and loads when Visible becomes true.
  /// </summary>
  [Fact]
  public void OnSongChanged_WhenHidden_DefersArtLoadUntilVisible() {
    var song = EntityTestFactory.GenerateSong();
    EventHandler<Song?>? songHandler = null;
    EventHandler<TimeSpan>? positionHandler = null;
    _mockPlaybackQueue.SetupAdd(ps => ps.SongChanged += It.IsAny<EventHandler<Song?>>())
        .Callback<EventHandler<Song?>>(h => songHandler = h);
    _mockPlaybackQueue.SetupAdd(ps => ps.PositionChanged += It.IsAny<EventHandler<TimeSpan>>())
        .Callback<EventHandler<TimeSpan>>(h => positionHandler = h);
    _mockPlaybackQueue.SetupGet(ps => ps.CurrentTime).Returns(TimeSpan.FromMinutes(1));
    _mockPlaybackQueue.SetupGet(ps => ps.Duration).Returns(TimeSpan.FromMinutes(5));
    using var image = GetImage();
    _mockStreamingClient.Setup(client => client.GetAlbumArtAsync(
            song.Album,
            It.IsAny<Func<IEnumerable<AlbumCover>, AlbumCover>>(),
            It.IsAny<CancellationToken>()))
        .ReturnsAsync(image);

    var view = NewNowPlaying();
    view.Visible = false;
    using var context = NewContext().AddAndLayout(view);

    context.Then(_ => {
      songHandler?.Invoke(null, song);
      positionHandler?.Invoke(null, TimeSpan.FromMinutes(1));
    });

    _mockStreamingClient.Verify(
        client => client.GetAlbumArtAsync(
            It.IsAny<Album>(),
            It.IsAny<Func<IEnumerable<AlbumCover>, AlbumCover>>(),
            It.IsAny<CancellationToken>()),
        Times.Never());

    var positionLabelField = typeof(NowPlayingView).GetField("_positionLabel", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
    var positionLabel = (Label?)positionLabelField?.GetValue(view);
    Assert.Equal("--:--", positionLabel?.Text);

    context.Then(_ => view.Visible = true);

    _mockStreamingClient.Verify(
        client => client.GetAlbumArtAsync(
            song.Album,
            It.IsAny<Func<IEnumerable<AlbumCover>, AlbumCover>>(),
            It.IsAny<CancellationToken>()),
        Times.Once());
    Assert.Equal("01:00", positionLabel?.Text);

    // Toggling visibility again for the same already-loaded album should not re-fetch art.
    context.Then(_ => view.Visible = false).Then(_ => view.Visible = true);
    _mockStreamingClient.Verify(
        client => client.GetAlbumArtAsync(
            song.Album,
            It.IsAny<Func<IEnumerable<AlbumCover>, AlbumCover>>(),
            It.IsAny<CancellationToken>()),
        Times.Once());
  }

  /// <summary>
  /// Verifies that an album art image returned after cancellation is disposed.
  /// </summary>
  [Fact]
  public void OnSongChanged_WhenCancelledBeforeReturn_DisposesReturnedImage() {
    var song1 = EntityTestFactory.GenerateSong(id: "s1", trackName: "Track 1");
    var song2 = EntityTestFactory.GenerateSong(id: "s2", trackName: "Track 2", noArt: true);
    EventHandler<Song?>? songHandler = null;
    _mockPlaybackQueue.SetupAdd(ps => ps.SongChanged += It.IsAny<EventHandler<Song?>>())
        .Callback<EventHandler<Song?>>(h => songHandler = h);

    var tcs = new TaskCompletionSource<Image<Rgba32>>();
    _mockStreamingClient.Setup(client => client.GetAlbumArtAsync(
            song1.Album,
            It.IsAny<Func<IEnumerable<AlbumCover>, AlbumCover>>(),
            It.IsAny<CancellationToken>()))
        .Returns(tcs.Task);

    using var context = NewNowPlayingContext()
        .Then(_ => songHandler?.Invoke(null, song1))
        .Then(_ => songHandler?.Invoke(null, song2));

    var staleImage = GetImage();
    tcs.SetResult(staleImage);
    context.WaitIteration();
    context.WaitIteration();

    Assert.Throws<ObjectDisposedException>(() => staleImage.Clone());
  }

  /// <summary>
  /// Verifies that OnPositionChanged handles zero duration without throwing or setting NaN progress.
  /// </summary>
  [Fact]
  public void OnPositionChanged_WhenDurationIsZero_SetsZeroFraction() {
    EventHandler<TimeSpan>? handler = null;
    _mockPlaybackQueue.SetupAdd(ps => ps.PositionChanged += It.IsAny<EventHandler<TimeSpan>>())
        .Callback<EventHandler<TimeSpan>>(h => handler = h);
    _mockPlaybackQueue.SetupGet(ps => ps.Duration).Returns(TimeSpan.Zero);

    var view = NewNowPlaying();
    using var context = NewContext().AddAndLayout(view)
        .Then(_ => handler?.Invoke(null, TimeSpan.FromSeconds(10)));

    var progressBarField = typeof(NowPlayingView).GetField("_progressBar", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
    var progressBar = (ProgressBar?)progressBarField?.GetValue(view);
    Assert.NotNull(progressBar);
    Assert.Equal(0f, progressBar.Fraction);
  }
}