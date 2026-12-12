using System.Net;
using Moq;
using Moq.Protected;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using smoc.Tests.Fakes;
using smoc.Tests.TestInfra;
using Smoc.Services;
using Smoc.Streaming;
using Smoc.Ui;
using Terminal.Gui.Input;
using Terminal.Gui.Views;

namespace smoc.Tests.Ui;

public class NowPlayingBarTest {
  private readonly FakeMainWindow _fakeMainWindow;
  private readonly Mock<IPlaybackQueueService> _mockPlaybackQueue;
  private readonly Mock<IStreamingClient> _mockStreamingClient;
  private readonly CommandService _commandService;
  private readonly ScreenshotDiffer _screenshotDiffer;

  public NowPlayingBarTest(ITestOutputHelper output) {
    _fakeMainWindow = new FakeMainWindow();
    _mockPlaybackQueue = new Mock<IPlaybackQueueService>();
    _commandService = new CommandService();
    _screenshotDiffer = new ScreenshotDiffer(output);
    _mockStreamingClient = new Mock<IStreamingClient>();
  }

  private static AppTestHelper NewContext() => With.A<Runnable>(100, 20, TestDriver.ANSI.ToString());

  private NowPlayingBar NewNowPlaying() => new(_fakeMainWindow, _mockPlaybackQueue.Object, _commandService, _mockStreamingClient.Object);

  private AppTestHelper NewNowPlayingContext() => NewContext().AddAndLayout(NewNowPlaying());

  [Fact]
  public void PlayPauseHotKey_PlaysMusic() {
    using var context = NewNowPlayingContext();
    _mockPlaybackQueue.Setup((ps) => ps.PlayPause()).Verifiable(Times.Once());
    context.KeyDown(Key.Space);
    _mockPlaybackQueue.Verify();
  }

  [Fact]
  public void StopHotKey_StopsMusic() {
    using var context = NewNowPlayingContext();
    _mockPlaybackQueue.Setup((ps) => ps.Stop()).Verifiable(Times.Once());
    context.KeyDown(Key.Space.WithCtrl);
    _mockPlaybackQueue.Verify();
  }

  [Fact]
  public void NextSongHotKey_MovesNext() {
    using var context = NewNowPlayingContext();
    _mockPlaybackQueue.Setup((ps) => ps.NextTrack()).Verifiable(Times.Once());
    context.KeyDown(new Key('.'));
    _mockPlaybackQueue.Verify();
  }

  [Fact]
  public void PreviousSongHotKey_MovesPrevious() {
    using var context = NewNowPlayingContext();
    _mockPlaybackQueue.Setup((ps) => ps.PreviousTrack(false, null)).Verifiable(Times.Once());
    context.KeyDown(new Key(','));
    _mockPlaybackQueue.Verify();
  }

  [Fact]
  public void SeekForwardHotKey_SeeksForward() {
    using var context = NewNowPlayingContext();
    _mockPlaybackQueue.Setup((ps) => ps.SeekForward(It.IsAny<TimeSpan>())).Verifiable(Times.Once());
    context.KeyDown(new Key(']'));
    _mockPlaybackQueue.Verify();
  }

  [Fact]
  public void SeekBackwardHotKey_SeeksBackward() {
    using var context = NewNowPlayingContext();
    _mockPlaybackQueue.Setup((ps) => ps.SeekBackward(It.IsAny<TimeSpan>())).Verifiable(Times.Once());
    context.KeyDown(new Key('['));
    _mockPlaybackQueue.Verify();
  }

  [Fact]
  public void InitialState_ShowsEmpty() {
    using var context = NewNowPlayingContext();
    _screenshotDiffer.AssertEqualsGolden(context);
  }

  [Fact]
  public void Volume_ShowsVolume() {
    _mockPlaybackQueue.SetupGet((ps) => ps.Volume).Returns(0.5f);
    using var context = NewNowPlayingContext();
    _screenshotDiffer.AssertEqualsGolden(context);
  }

  [Fact]
  public void Volume_VolumeChanged_UpdatesUi() {
    EventHandler<float>? handler = null;
    _mockPlaybackQueue.SetupAdd((ps) => ps.VolumeChanged += It.IsAny<EventHandler<float>>())
        .Callback<EventHandler<float>>(h => handler = h);
    using var context = NewNowPlayingContext()
        .Then((_) => handler?.Invoke(null, 0.2f));
    _screenshotDiffer.AssertEqualsGolden(context);
  }

  [Fact]
  public void Volume_VolumeCommand_SetsVolume() {
    _mockPlaybackQueue.SetupSet((ps) => ps.Volume = 0.2f).Verifiable(Times.Once());
    using var context = NewNowPlayingContext()
        .Then((_) => _commandService.ExecuteCommand("v/20"));
    _mockPlaybackQueue.Verify();
  }

  [Fact]
  public void Volume_VolumeCommand_NoArguments_DoesNothing() {
    _mockPlaybackQueue.SetupSet((ps) => ps.Volume = It.IsAny<float>()).Verifiable(Times.Never());
    using var context = NewNowPlayingContext()
        .Then((_) => _commandService.ExecuteCommand("v"));
    _mockPlaybackQueue.Verify();
  }

  /// <summary>
  /// Tests that setting a volume beyond 200% does nothing.
  /// </summary>
  [Fact]
  public void Volume_VolumeCommand_TooLarge_DoesNothing() {
    _mockPlaybackQueue.SetupSet((ps) => ps.Volume = It.IsAny<float>()).Verifiable(Times.Never());
    using var context = NewNowPlayingContext()
        .Then((_) => _commandService.ExecuteCommand("v/201"));
    _mockPlaybackQueue.Verify();
  }

  /// <summary>
  /// Tests that the volume command sets the volume correctly to 200%.
  /// </summary>
  [Fact]
  public void Volume_VolumeCommand_SetsVolumeToMax() {
    _mockPlaybackQueue.SetupSet((ps) => ps.Volume = 2.0f).Verifiable(Times.Once());
    using var context = NewNowPlayingContext()
        .Then((_) => _commandService.ExecuteCommand("v/200"));
    _mockPlaybackQueue.Verify();
  }

  [Fact]
  public void Volume_VolumeCommand_TooSmall_DoesNothing() {
    _mockPlaybackQueue.SetupSet((ps) => ps.Volume = It.IsAny<float>()).Verifiable(Times.Never());
    using var context = NewNowPlayingContext()
        .Then((_) => _commandService.ExecuteCommand("v/-10"));
    _mockPlaybackQueue.Verify();
  }

  [Fact]
  public void Volume_VolumeCommand_MultipleArgs_UsesFirst() {
    _mockPlaybackQueue.SetupSet((ps) => ps.Volume = 0.1f).Verifiable(Times.Once());
    using var context = NewNowPlayingContext()
        .Then((_) => _commandService.ExecuteCommand("v/10/20/30"));
    _mockPlaybackQueue.Verify();
  }

  [Fact]
  public void Volume_VolumeCommand_InvalidFormat_DoesNothing() {
    _mockPlaybackQueue.SetupSet((ps) => ps.Volume = It.IsAny<float>()).Verifiable(Times.Never());
    using var context = NewNowPlayingContext()
        .Then((_) => _commandService.ExecuteCommand("v/invalid"));
    _mockPlaybackQueue.Verify();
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
        .ReturnsAsync(imageStream);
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
        [new AlbumCover("http://url.com/1.jpg", 128, 128)]);
    var album2 = new Album("album-1", artist, "OK Computer",
        [new AlbumCover("http://url.com/1.jpg", 128, 128)]);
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

    var bar = NewNowPlaying();
    using var context = NewContext().AddAndLayout(bar)
        .Then(_ => handler?.Invoke(null, TimeSpan.FromSeconds(10)));

    var progressBarField = typeof(NowPlayingBar).GetField("_progressBar", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
    var progressBar = (ProgressBar?)progressBarField?.GetValue(bar);
    Assert.NotNull(progressBar);
    Assert.Equal(0f, progressBar.Fraction);
  }
}