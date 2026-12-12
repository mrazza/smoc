using System.Net;
using System.Net.Http;
using Moq;
using smoc.Tests.Fakes;
using smoc.Tests.TestInfra;
using Smoc.Services;
using Smoc.Services.Audio;
using Smoc.Streaming;
using Smoc.Ui;

namespace smoc.Tests.Services;

public class StandardPlaybackQueueServiceTest {
  private readonly FakeMainWindow _fakeMainWindow;
  private readonly Mock<IAudioService> _mockAudioService;
  private readonly Mock<IStreamingClient> _mockStreamingClient;

  public StandardPlaybackQueueServiceTest() {
    _fakeMainWindow = new FakeMainWindow();
    _mockAudioService = new Mock<IAudioService>();
    _mockStreamingClient = new Mock<IStreamingClient>();
  }

  private StandardPlaybackQueueService NewStandardPlaybackQueue() =>
    new(_fakeMainWindow, _mockStreamingClient.Object, _mockAudioService.Object);

  [Fact]
  public void New_EmptyDefaults() {
    using var sut = NewStandardPlaybackQueue();
    Assert.Empty(sut.GetCurrentPlaybackQueue());
    Assert.Equal(0, sut.CurrentPlaybackIndex);
    Assert.Null(sut.CurrentSong);
    Assert.Equal(PlaybackState.Stopped, sut.PlaybackState);
    Assert.Equal(TimeSpan.Zero, sut.CurrentTime);
    Assert.Equal(TimeSpan.Zero, sut.Duration);
    Assert.Equal(0, sut.Progress);
  }

  [Fact]
  public void Volume_ReturnsAudioServiceVolume() {
    _mockAudioService.SetupGet((s) => s.Volume).Returns(0.5f).Verifiable(Times.AtLeastOnce());
    using var sut = NewStandardPlaybackQueue();
    Assert.Equal(0.5f, sut.Volume);
    _mockAudioService.Verify();
  }

  [Fact]
  public void Volume_SetsAudioServiceVolume() {
    _mockAudioService.SetupSet((s) => s.Volume = It.IsAny<float>()).Verifiable(Times.Once());
    using var sut = NewStandardPlaybackQueue();
    sut.Volume = 0.5f;
    _mockAudioService.Verify();
  }

  [Fact]
  public void Volume_GetSet_ReturnsNewValue() {
    _mockAudioService.SetupProperty((s) => s.Volume);
    _mockAudioService.Object.Volume = 0.1f;
    using var sut = NewStandardPlaybackQueue();
    Assert.Equal(0.1f, sut.Volume);
    sut.Volume = 0.5f;
    Assert.Equal(0.5f, sut.Volume);
  }

  [Fact]
  public void Volume_Set_InvokesEvent() {
    _mockAudioService.SetupSet((s) => s.Volume = It.IsAny<float>());
    using var sut = NewStandardPlaybackQueue();
    float? receivedVolume = null;
    sut.VolumeChanged += (sender, volume) => receivedVolume = volume;
    sut.Volume = 0.5f;
    Assert.Equal(0.5f, receivedVolume);
  }

  [Fact]
  public void QueueNext_EmptyQueue_AddsSong() {
    using var sut = NewStandardPlaybackQueue();
    Song song = EntityTestFactory.GenerateSong();
    sut.QueueNext(song);
    Assert.Equal([song], sut.GetCurrentPlaybackQueue());
  }

  [Fact]
  public void QueueNext_EmptyQueue_AddsSongs() {
    using var sut = NewStandardPlaybackQueue();
    Song[] songs = [EntityTestFactory.GenerateSong(postfix: "_0"), EntityTestFactory.GenerateSong(postfix: "_1")];
    sut.QueueNext(songs);
    Assert.Equal(songs, sut.GetCurrentPlaybackQueue());
  }

  [Fact]
  public void QueueNext_NonEmptyQueue_AddsSong() {
    using var sut = NewStandardPlaybackQueue();
    Song[] songs = [EntityTestFactory.GenerateSong(postfix: "_0"), EntityTestFactory.GenerateSong(postfix: "_1")];
    sut.QueueNext(songs);
    Song song = EntityTestFactory.GenerateSong(postfix: "_2");
    sut.QueueNext(song);
    Assert.Equal([songs[0], song, songs[1]], sut.GetCurrentPlaybackQueue());
  }

  [Fact]
  public void QueueNext_NonEmptyQueue_InsertsSongs() {
    using var sut = NewStandardPlaybackQueue();
    Song[] songs = [EntityTestFactory.GenerateSong(postfix: "_0"), EntityTestFactory.GenerateSong(postfix: "_1")];
    sut.QueueNext(songs);
    Song[] songs2 = [EntityTestFactory.GenerateSong(postfix: "_2"), EntityTestFactory.GenerateSong(postfix: "_3")];
    sut.QueueNext(songs2);
    Assert.Equal([songs[0], .. songs2, songs[1]], sut.GetCurrentPlaybackQueue());
  }

  [Fact]
  public async Task QueueNext_NonEmptyQueueAtEnd_InsertsSongs() {
    using var sut = NewStandardPlaybackQueue();
    Song[] songs = [EntityTestFactory.GenerateSong(postfix: "_0"), EntityTestFactory.GenerateSong(postfix: "_1")];
    sut.QueueNext(songs);
    await sut.ChangeTrack(1);
    Song[] songs2 = [EntityTestFactory.GenerateSong(postfix: "_2"), EntityTestFactory.GenerateSong(postfix: "_3")];
    sut.QueueNext(songs2);
    Assert.Equal([.. songs, .. songs2], sut.GetCurrentPlaybackQueue());
  }

  [Fact]
  public void QueueNext_InvokesEvent() {
    bool eventReceived = false;
    using var sut = NewStandardPlaybackQueue();
    sut.QueueChanged += (_, __) => eventReceived = true;
    sut.QueueNext([EntityTestFactory.GenerateSong(), EntityTestFactory.GenerateSong()]);
    Assert.True(eventReceived);
  }

  [Fact]
  public void QueueNext_WithEmptySongs_DoesNothing() {
    bool eventReceived = false;
    using var sut = NewStandardPlaybackQueue();
    sut.QueueChanged += (_, __) => eventReceived = true;
    sut.QueueNext([]);
    Assert.Empty(sut.GetCurrentPlaybackQueue());
    Assert.False(eventReceived);
  }

  [Fact]
  public void QueueNext_EmptyQueue_InvokesSongChangedEvent() {
    Song? songReceived = null;
    var song = EntityTestFactory.GenerateSong();
    using var sut = NewStandardPlaybackQueue();
    sut.SongChanged += (_, song) => songReceived = song;
    sut.QueueNext([song]);
    Assert.Equal(song, songReceived);
  }

  [Fact]
  public void QueueLast_EmptyQueue_AddsSong() {
    using var sut = NewStandardPlaybackQueue();
    Song song = EntityTestFactory.GenerateSong();
    sut.QueueLast(song);
    Assert.Equal([song], sut.GetCurrentPlaybackQueue());
  }

  [Fact]
  public void QueueLast_EmptyQueue_AddsSongs() {
    using var sut = NewStandardPlaybackQueue();
    Song[] songs = [EntityTestFactory.GenerateSong(postfix: "_0"), EntityTestFactory.GenerateSong(postfix: "_1")];
    sut.QueueLast(songs);
    Assert.Equal(songs, sut.GetCurrentPlaybackQueue());
  }

  [Fact]
  public void QueueLast_NonEmptyQueue_AddsSong() {
    using var sut = NewStandardPlaybackQueue();
    Song song0 = EntityTestFactory.GenerateSong(postfix: "_0");
    Song song1 = EntityTestFactory.GenerateSong(postfix: "_1");
    sut.QueueLast(song0);
    sut.QueueLast(song1);
    Assert.Equal([song0, song1], sut.GetCurrentPlaybackQueue());
  }

  [Fact]
  public void QueueLast_NonEmptyQueue_AppendsSongs() {
    using var sut = NewStandardPlaybackQueue();
    Song[] songs = [EntityTestFactory.GenerateSong(postfix: "_0"), EntityTestFactory.GenerateSong(postfix: "_1")];
    sut.QueueNext(songs);
    Song[] songs2 = [EntityTestFactory.GenerateSong(postfix: "_2"), EntityTestFactory.GenerateSong(postfix: "_3")];
    sut.QueueLast(songs2);
    Assert.Equal([.. songs, .. songs2], sut.GetCurrentPlaybackQueue());
  }

  [Fact]
  public void QueueLast_InvokesEvent() {
    bool eventReceived = false;
    using var sut = NewStandardPlaybackQueue();
    sut.QueueChanged += (_, __) => eventReceived = true;
    sut.QueueLast([EntityTestFactory.GenerateSong(), EntityTestFactory.GenerateSong()]);
    Assert.True(eventReceived);
  }

  [Fact]
  public void QueueLast_WithEmptySongs_DoesNothing() {
    bool eventReceived = false;
    using var sut = NewStandardPlaybackQueue();
    sut.QueueChanged += (_, __) => eventReceived = true;
    sut.QueueLast([]);
    Assert.Empty(sut.GetCurrentPlaybackQueue());
    Assert.False(eventReceived);
  }

  [Fact]
  public void QueueLast_EmptyQueue_InvokesSongChangedEvent() {
    Song? songReceived = null;
    var song = EntityTestFactory.GenerateSong();
    using var sut = NewStandardPlaybackQueue();
    sut.SongChanged += (_, song) => songReceived = song;
    sut.QueueLast([song]);
    Assert.Equal(song, songReceived);
  }

  [Fact]
  public void ClearPlaybackQueue_ClearsQueue() {
    using var sut = NewStandardPlaybackQueue();
    Song[] songs = [EntityTestFactory.GenerateSong(), EntityTestFactory.GenerateSong()];
    sut.QueueNext(songs);
    sut.ClearPlaybackQueue();
    Assert.Empty(sut.GetCurrentPlaybackQueue());
  }

  [Fact]
  public void ClearPlaybackQueue_InvokesEvent() {
    var eventReceived = false;
    using var sut = NewStandardPlaybackQueue();
    sut.QueueNext([EntityTestFactory.GenerateSong(), EntityTestFactory.GenerateSong()]);
    sut.QueueChanged += (_, __) => eventReceived = true;
    sut.ClearPlaybackQueue();
    Assert.True(eventReceived);
  }

  [Fact]
  public void ClearPlaybackQueue_InvokesSongChangedEvent() {
    var eventReceived = false;
    using var sut = NewStandardPlaybackQueue();
    sut.QueueNext([EntityTestFactory.GenerateSong(), EntityTestFactory.GenerateSong()]);
    sut.SongChanged += (_, __) => eventReceived = true;
    sut.ClearPlaybackQueue();
    Assert.True(eventReceived);
  }

  [Fact]
  public async Task ClearPlaybackQueue_WhilePlaying_StopsPlaybackAndDisposesPlaybackService() {
    var song = EntityTestFactory.GenerateSong(id: "1", postfix: "_1");
    var fakePlayback = new FakePlaybackService(song);
    _mockAudioService.Setup(a => a.MakePlaybackService(song, It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .Returns(fakePlayback);
    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song.Id, It.IsAny<CancellationToken>()))
      .ReturnsAsync(new SongStream(song.Id, "m4a", new MemoryStream()));

    using var sut = NewStandardPlaybackQueue();
    sut.QueueNext([song]);
    await sut.Play();

    Assert.Equal(PlaybackState.Playing, sut.PlaybackState);
    Assert.False(fakePlayback.IsDisposed);

    sut.ClearPlaybackQueue();

    Assert.Equal(PlaybackState.Stopped, sut.PlaybackState);
    Assert.Equal(PlaybackState.Stopped, fakePlayback.PlaybackState);
    Assert.True(fakePlayback.IsDisposed);
    Assert.Null(sut.CurrentSong);
    Assert.Empty(sut.GetCurrentPlaybackQueue());
  }

  [Fact]
  public async Task ClearPlaybackQueue_WhilePaused_StopsPlaybackAndDisposesPlaybackService() {
    var song = EntityTestFactory.GenerateSong(id: "1", postfix: "_1");
    var fakePlayback = new FakePlaybackService(song);
    _mockAudioService.Setup(a => a.MakePlaybackService(song, It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .Returns(fakePlayback);
    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song.Id, It.IsAny<CancellationToken>()))
      .ReturnsAsync(new SongStream(song.Id, "m4a", new MemoryStream()));

    using var sut = NewStandardPlaybackQueue();
    sut.QueueNext([song]);
    await sut.Play();
    sut.Pause();

    Assert.Equal(PlaybackState.Paused, sut.PlaybackState);
    Assert.False(fakePlayback.IsDisposed);

    sut.ClearPlaybackQueue();

    Assert.Equal(PlaybackState.Stopped, sut.PlaybackState);
    Assert.Equal(PlaybackState.Stopped, fakePlayback.PlaybackState);
    Assert.True(fakePlayback.IsDisposed);
    Assert.Null(sut.CurrentSong);
    Assert.Empty(sut.GetCurrentPlaybackQueue());
  }

  [Fact]
  public async Task ClearPlaybackQueue_WhilePlaying_QueueLastChangeTrackZeroAndPlay_PlaysNewTrack() {
    var song1 = EntityTestFactory.GenerateSong(id: "1", postfix: "_1");
    var song2 = EntityTestFactory.GenerateSong(id: "2", postfix: "_2");
    var fakePlayback1 = new FakePlaybackService(song1);
    var fakePlayback2 = new FakePlaybackService(song2);

    _mockAudioService.Setup(a => a.MakePlaybackService(song1, It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .Returns(fakePlayback1);
    _mockAudioService.Setup(a => a.MakePlaybackService(song2, It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .Returns(fakePlayback2);
    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song1.Id, It.IsAny<CancellationToken>()))
      .ReturnsAsync(new SongStream(song1.Id, "m4a", new MemoryStream()));
    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song2.Id, It.IsAny<CancellationToken>()))
      .ReturnsAsync(new SongStream(song2.Id, "m4a", new MemoryStream()));

    using var sut = NewStandardPlaybackQueue();
    sut.QueueNext([song1]);
    await sut.Play();

    Assert.Equal(PlaybackState.Playing, sut.PlaybackState);
    Assert.Equal(song1, sut.CurrentSong);

    // Simulate SongContextMenu "play selection only" or "play all from here" on row 0:
    sut.ClearPlaybackQueue();
    sut.QueueLast([song2]);
    await sut.ChangeTrack(0);
    await sut.Play();

    Assert.Equal(PlaybackState.Stopped, fakePlayback1.PlaybackState);
    Assert.True(fakePlayback1.IsDisposed);
    Assert.Equal(PlaybackState.Playing, fakePlayback2.PlaybackState);
    Assert.Equal(PlaybackState.Playing, sut.PlaybackState);
    Assert.Equal(song2, sut.CurrentSong);
    Assert.Equal(0, sut.CurrentPlaybackIndex);
  }

  [Fact]
  public async Task ClearPlaybackQueue_WhilePlayPending_CancelsPlayback() {
    var song = EntityTestFactory.GenerateSong(id: "1", postfix: "_1");
    var streamTcs = new TaskCompletionSource<SongStream>();

    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song.Id, It.IsAny<CancellationToken>()))
      .Returns(async (string _, CancellationToken ct) => {
        using var reg = ct.Register(() => streamTcs.TrySetCanceled(ct));
        return await streamTcs.Task;
      });

    using var sut = NewStandardPlaybackQueue();
    sut.QueueNext([song]);
    var playTask = sut.Play();

    sut.ClearPlaybackQueue();
    await playTask;

    Assert.Equal(PlaybackState.Stopped, sut.PlaybackState);
    Assert.Null(sut.CurrentSong);
    Assert.Empty(sut.GetCurrentPlaybackQueue());
  }

  [Fact]
  public async Task Play_WhenPlaybackServiceHasDifferentSong_StopsOldAndPlaysCurrentSong() {
    var song1 = EntityTestFactory.GenerateSong(id: "1", postfix: "_1");
    var song2 = EntityTestFactory.GenerateSong(id: "2", postfix: "_2");
    var fakePlayback1 = new FakePlaybackService(song1);
    var fakePlayback2 = new FakePlaybackService(song2);

    _mockAudioService.Setup(a => a.MakePlaybackService(song1, It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .Returns(fakePlayback1);
    _mockAudioService.Setup(a => a.MakePlaybackService(song2, It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .Returns(fakePlayback2);
    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song1.Id, It.IsAny<CancellationToken>()))
      .ReturnsAsync(new SongStream(song1.Id, "m4a", new MemoryStream()));
    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song2.Id, It.IsAny<CancellationToken>()))
      .ReturnsAsync(new SongStream(song2.Id, "m4a", new MemoryStream()));

    using var sut = NewStandardPlaybackQueue();
    sut.QueueNext([song1]);
    await sut.Play();

    Assert.Equal(PlaybackState.Playing, fakePlayback1.PlaybackState);

    sut.ClearPlaybackQueue();
    sut.QueueNext([song2]);
    await sut.Play();

    Assert.Equal(PlaybackState.Stopped, fakePlayback1.PlaybackState);
    Assert.True(fakePlayback1.IsDisposed);
    Assert.Equal(PlaybackState.Playing, fakePlayback2.PlaybackState);
    Assert.Equal(song2, sut.CurrentSong);
  }

  [Fact]
  public async Task ChangeTrack_SameIndexWithDifferentPlaybackSong_StopsAndPlaysNewSong() {
    var song1 = EntityTestFactory.GenerateSong(id: "1", postfix: "_1");
    var song2 = EntityTestFactory.GenerateSong(id: "2", postfix: "_2");
    var fakePlayback1 = new FakePlaybackService(song1);
    var fakePlayback2 = new FakePlaybackService(song2);

    _mockAudioService.Setup(a => a.MakePlaybackService(song1, It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .Returns(fakePlayback1);
    _mockAudioService.Setup(a => a.MakePlaybackService(song2, It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .Returns(fakePlayback2);
    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song1.Id, It.IsAny<CancellationToken>()))
      .ReturnsAsync(new SongStream(song1.Id, "m4a", new MemoryStream()));
    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song2.Id, It.IsAny<CancellationToken>()))
      .ReturnsAsync(new SongStream(song2.Id, "m4a", new MemoryStream()));

    using var sut = NewStandardPlaybackQueue();
    sut.QueueNext([song1]);
    await sut.Play();

    sut.ClearPlaybackQueue();
    sut.QueueLast([song2]);
    await sut.ChangeTrack(0);
    await sut.Play();

    Assert.Equal(PlaybackState.Playing, fakePlayback2.PlaybackState);
    Assert.Equal(song2, sut.CurrentSong);
  }

  [Fact]
  public async Task ChangeTrack_InvalidTrackIndex_TooLarge_ThrowsArgumentOutOfRangeException() {
    using var sut = NewStandardPlaybackQueue();
    sut.QueueNext([EntityTestFactory.GenerateSong(), EntityTestFactory.GenerateSong()]);
    await Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () => await sut.ChangeTrack(2));
  }

  [Fact]
  public async Task ChangeTrack_InvalidTrackIndex_TooSmall_ThrowsArgumentOutOfRangeException() {
    using var sut = NewStandardPlaybackQueue();
    sut.QueueNext([EntityTestFactory.GenerateSong(), EntityTestFactory.GenerateSong()]);
    await Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () => await sut.ChangeTrack(-1));
  }

  [Fact]
  public async Task ChangeTrack_ChangesTrackIndex() {
    using var sut = NewStandardPlaybackQueue();
    sut.QueueNext([EntityTestFactory.GenerateSong(), EntityTestFactory.GenerateSong()]);
    Assert.Equal(0, sut.CurrentPlaybackIndex);
    await sut.ChangeTrack(1);
    Assert.Equal(1, sut.CurrentPlaybackIndex);
  }

  [Fact]
  public async Task ChangeTrack_InvokesEvent() {
    bool eventReceived = false;
    using var sut = NewStandardPlaybackQueue();
    sut.QueueNext([EntityTestFactory.GenerateSong(), EntityTestFactory.GenerateSong()]);
    sut.SongChanged += (_, __) => eventReceived = true;
    await sut.ChangeTrack(1);
    Assert.True(eventReceived);
  }

  [Fact]
  public async Task ChangeTrack_ToCurrentTrack_DoesNothing() {
    bool eventReceived = false;
    using var sut = NewStandardPlaybackQueue();
    sut.QueueNext([EntityTestFactory.GenerateSong(), EntityTestFactory.GenerateSong()]);
    var originalIndex = sut.CurrentPlaybackIndex;
    sut.SongChanged += (_, __) => eventReceived = true;
    await sut.ChangeTrack(originalIndex);
    Assert.Equal(originalIndex, sut.CurrentPlaybackIndex);
    Assert.False(eventReceived);
  }

  [Fact]
  public async Task ChangeTrack_StopsAndResumesPlayback() {
    var song1 = EntityTestFactory.GenerateSong(id: "456", postfix: "_1");
    var song2 = EntityTestFactory.GenerateSong(id: "789", postfix: "_2");
    var fakePlayerService1 = new FakePlaybackService(song1);
    var fakePlayerService2 = new FakePlaybackService(song2);
    _mockAudioService.Setup(a => a.MakePlaybackService(song1, It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .Returns(fakePlayerService1).Verifiable(Times.Once());
    _mockAudioService.Setup(a => a.MakePlaybackService(song2, It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .Returns(fakePlayerService2).Verifiable(Times.Once());
    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song1.Id, It.IsAny<CancellationToken>()))
      .ReturnsAsync(new SongStream(song1.Id, "m4a", new MemoryStream())).Verifiable(Times.Once());
    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song2.Id, It.IsAny<CancellationToken>()))
      .ReturnsAsync(new SongStream(song2.Id, "m4a", new MemoryStream())).Verifiable(Times.Once());
    using var sut = NewStandardPlaybackQueue();
    sut.QueueNext([song1, song2]);
    await sut.Play();
    Assert.Equal(PlaybackState.Playing, fakePlayerService1.PlaybackState);
    Assert.Equal(PlaybackState.Stopped, fakePlayerService2.PlaybackState);
    await sut.ChangeTrack(1);
    Assert.Equal(PlaybackState.Stopped, fakePlayerService1.PlaybackState);
    Assert.Equal(PlaybackState.Playing, fakePlayerService2.PlaybackState);
    _mockAudioService.Verify();
    _mockStreamingClient.Verify();
  }

  [Fact]
  public async Task ChangeTrack_PlaybackStopped_RetainsStopped() {
    var song1 = EntityTestFactory.GenerateSong(id: "456", postfix: "_1");
    var song2 = EntityTestFactory.GenerateSong(id: "789", postfix: "_2");
    var fakePlayerService1 = new FakePlaybackService(song1);
    var fakePlayerService2 = new FakePlaybackService(song2);
    using var sut = NewStandardPlaybackQueue();
    sut.QueueNext([song1, song2]);
    Assert.Equal(PlaybackState.Stopped, fakePlayerService1.PlaybackState);
    Assert.Equal(PlaybackState.Stopped, fakePlayerService2.PlaybackState);
    await sut.ChangeTrack(1);
    Assert.Equal(PlaybackState.Stopped, fakePlayerService1.PlaybackState);
    Assert.Equal(PlaybackState.Stopped, fakePlayerService2.PlaybackState);
  }

  [Fact]
  public void PlaybackState_NoSong_ReturnsStopped() {
    using var sut = NewStandardPlaybackQueue();
    Assert.Equal(PlaybackState.Stopped, sut.PlaybackState);
  }

  [Fact]
  public async Task PlaybackState_PlayerStopped_ReturnsStopped() {
    var song = EntityTestFactory.GenerateSong();
    var fakePlayerService = new FakePlaybackService(song);
    _mockAudioService.Setup(a => a.MakePlaybackService(song, It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .Returns(fakePlayerService);
    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song.Id, It.IsAny<CancellationToken>()))
      .ReturnsAsync(new SongStream(song.Id, "m4a", new MemoryStream()));
    using var sut = NewStandardPlaybackQueue();
    sut.QueueNext([song]);
    await sut.Play();
    sut.Stop();
    Assert.Equal(PlaybackState.Stopped, sut.PlaybackState);
  }

  [Fact]
  public async Task PlaybackState_PlayerPlaying_ReturnsPlaying() {
    var song = EntityTestFactory.GenerateSong();
    var fakePlayerService = new FakePlaybackService(song);
    _mockAudioService.Setup(a => a.MakePlaybackService(song, It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .Returns(fakePlayerService);
    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song.Id, It.IsAny<CancellationToken>()))
      .ReturnsAsync(new SongStream(song.Id, "m4a", new MemoryStream()));
    using var sut = NewStandardPlaybackQueue();
    sut.QueueNext([song]);
    await sut.Play();
    Assert.Equal(PlaybackState.Playing, sut.PlaybackState);
  }

  [Fact]
  public async Task PlaybackState_PlayerPaused_ReturnsPaused() {
    var song = EntityTestFactory.GenerateSong();
    var fakePlayerService = new FakePlaybackService(song);
    _mockAudioService.Setup(a => a.MakePlaybackService(song, It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .Returns(fakePlayerService);
    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song.Id, It.IsAny<CancellationToken>()))
      .ReturnsAsync(new SongStream(song.Id, "m4a", new MemoryStream()));
    using var sut = NewStandardPlaybackQueue();
    sut.QueueNext([song]);
    await sut.Play();
    sut.Pause();
    Assert.Equal(PlaybackState.Paused, sut.PlaybackState);
  }

  [Fact]
  public async Task PlaybackState_StateChanges_InvokesEvent() {
    var song = EntityTestFactory.GenerateSong();
    var fakePlayerService = new FakePlaybackService(song);
    _mockAudioService.Setup(a => a.MakePlaybackService(song, It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .Returns(fakePlayerService);
    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song.Id, It.IsAny<CancellationToken>()))
      .ReturnsAsync(new SongStream(song.Id, "m4a", new MemoryStream()));
    using var sut = NewStandardPlaybackQueue();
    sut.QueueNext([song]);
    PlaybackState? stateRecevied = null;
    sut.PlaybackStateChanged += (_, state) => stateRecevied = state;
    await sut.Play();
    Assert.Equal(PlaybackState.Playing, stateRecevied);
  }

  [Fact]
  public void CurrentSong_NoSongs_ReturnsNull() {
    using var sut = NewStandardPlaybackQueue();
    Assert.Null(sut.CurrentSong);
  }

  [Fact]
  public void CurrentSong_OneSong_ReturnsSong() {
    var song = EntityTestFactory.GenerateSong();
    using var sut = NewStandardPlaybackQueue();
    sut.QueueNext([song]);
    Assert.Equal(song, sut.CurrentSong);
  }

  [Fact]
  public async Task CurrentSong_MultipleSongs_ReturnsCurrentSong() {
    var song1 = EntityTestFactory.GenerateSong(postfix: "_1");
    var song2 = EntityTestFactory.GenerateSong(postfix: "_2");
    using var sut = NewStandardPlaybackQueue();
    sut.QueueNext([song1, song2]);
    Assert.Equal(song1, sut.CurrentSong);
    await sut.ChangeTrack(1);
    Assert.Equal(song2, sut.CurrentSong);
  }

  [Fact]
  public void Duration_NoSong_ReturnsZero() {
    using var sut = NewStandardPlaybackQueue();
    Assert.Equal(TimeSpan.Zero, sut.Duration);
  }

  [Fact]
  public async Task Duration_SongPlaying_ReturnsCurrentSongDuration() {
    var song = EntityTestFactory.GenerateSong();
    using var sut = NewStandardPlaybackQueue();
    var fakePlayerService = new FakePlaybackService(song);
    _mockAudioService.Setup(a => a.MakePlaybackService(song, It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .Returns(fakePlayerService);
    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song.Id, It.IsAny<CancellationToken>()))
      .ReturnsAsync(new SongStream(song.Id, "m4a", new MemoryStream()));
    sut.QueueNext([song]);
    await sut.Play();
    Assert.Equal(song.Duration, sut.Duration);
  }

  [Fact]
  public void CurrentTime_NoSong_ReturnsZero() {
    using var sut = NewStandardPlaybackQueue();
    Assert.Equal(TimeSpan.Zero, sut.CurrentTime);
  }

  [Fact]
  public async Task CurrentTime_SongPlaying_ReturnsCurrentSongTime() {
    var song = EntityTestFactory.GenerateSong();
    using var sut = NewStandardPlaybackQueue();
    var fakePlayerService = new FakePlaybackService(song);
    _mockAudioService.Setup(a => a.MakePlaybackService(song, It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .Returns(fakePlayerService);
    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song.Id, It.IsAny<CancellationToken>()))
      .ReturnsAsync(new SongStream(song.Id, "m4a", new MemoryStream()));
    sut.QueueNext([song]);
    await sut.Play();
    fakePlayerService.SetCurrentTime(TimeSpan.FromSeconds(10));
    Assert.Equal(TimeSpan.FromSeconds(10), sut.CurrentTime);
  }

  [Fact]
  public void Progress_NoSong_ReturnsZero() {
    using var sut = NewStandardPlaybackQueue();
    Assert.Equal(0, sut.Progress);
  }

  [Fact]
  public async Task Progress_SongPlaying_ReturnsCurrentSongProgress() {
    var song = EntityTestFactory.GenerateSong();
    using var sut = NewStandardPlaybackQueue();
    var fakePlayerService = new FakePlaybackService(song);
    _mockAudioService.Setup(a => a.MakePlaybackService(song, It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .Returns(fakePlayerService);
    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song.Id, It.IsAny<CancellationToken>()))
      .ReturnsAsync(new SongStream(song.Id, "m4a", new MemoryStream()));
    sut.QueueNext([song]);
    await sut.Play();
    fakePlayerService.SetCurrentTime(TimeSpan.FromSeconds(30));
    Assert.Equal(0.1f, sut.Progress);
  }

  [Fact]
  public async Task Progress_SongPlaying_InvokesEvent() {
    var song = EntityTestFactory.GenerateSong();
    using var sut = NewStandardPlaybackQueue();
    var fakePlayerService = new FakePlaybackService(song);
    _mockAudioService.Setup(a => a.MakePlaybackService(song, It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .Returns(fakePlayerService);
    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song.Id, It.IsAny<CancellationToken>()))
      .ReturnsAsync(new SongStream(song.Id, "m4a", new MemoryStream()));
    sut.QueueNext([song]);
    await sut.Play();
    TimeSpan? positionReceived = null;
    sut.PositionChanged += (_, position) => positionReceived = position;
    fakePlayerService.SetCurrentTime(TimeSpan.FromSeconds(30));
    Assert.Equal(TimeSpan.FromSeconds(30), positionReceived);
  }

  [Fact]
  public async Task Play_NoSong_ThrowsInvalidOperationException() {
    using var sut = NewStandardPlaybackQueue();
    await Assert.ThrowsAsync<InvalidOperationException>(async () => await sut.Play());
  }

  [Fact]
  public async Task Play_ValidSongStopped_PlaysSong() {
    var song = EntityTestFactory.GenerateSong();
    using var sut = NewStandardPlaybackQueue();
    var fakePlayerService = new FakePlaybackService(song);
    _mockAudioService.Setup(a => a.MakePlaybackService(song, It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .Returns(fakePlayerService);
    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song.Id, It.IsAny<CancellationToken>()))
      .ReturnsAsync(new SongStream(song.Id, "m4a", new MemoryStream()));
    sut.QueueNext([song]);
    await sut.Play();
    Assert.Equal(PlaybackState.Playing, sut.PlaybackState);
  }

  [Fact]
  public async Task Play_ValidSongPaused_PlaysSong() {
    var song = EntityTestFactory.GenerateSong();
    using var sut = NewStandardPlaybackQueue();
    var fakePlayerService = new FakePlaybackService(song);
    _mockAudioService.Setup(a => a.MakePlaybackService(song, It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .Returns(fakePlayerService);
    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song.Id, It.IsAny<CancellationToken>()))
      .ReturnsAsync(new SongStream(song.Id, "m4a", new MemoryStream()));
    sut.QueueNext([song]);
    await sut.Play();
    sut.Pause();
    Assert.Equal(PlaybackState.Paused, sut.PlaybackState);
    await sut.Play();
    Assert.Equal(PlaybackState.Playing, sut.PlaybackState);
  }

  [Fact]
  public async Task Play_ValidSongPlaying_DoesNothing() {
    var song = EntityTestFactory.GenerateSong();
    using var sut = NewStandardPlaybackQueue();
    var fakePlayerService = new FakePlaybackService(song);
    _mockAudioService.Setup(a => a.MakePlaybackService(song, It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .Returns(fakePlayerService);
    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song.Id, It.IsAny<CancellationToken>()))
      .ReturnsAsync(new SongStream(song.Id, "m4a", new MemoryStream()));
    sut.QueueNext([song]);
    await sut.Play();
    Assert.Equal(PlaybackState.Playing, sut.PlaybackState);
    await sut.Play();
    Assert.Equal(PlaybackState.Playing, sut.PlaybackState);
  }

  [Fact]
  public async Task Play_ValidSong_MapsMp4aToM4a() {
    var song = EntityTestFactory.GenerateSong();
    using var sut = NewStandardPlaybackQueue();
    var fakePlayerService = new FakePlaybackService(song);
    _mockAudioService.Setup(a => a.MakePlaybackService(song, It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .Returns(fakePlayerService);
    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song.Id, It.IsAny<CancellationToken>()))
      .ReturnsAsync(new SongStream(song.Id, "mp4a", new MemoryStream()));
    sut.QueueNext([song]);
    await sut.Play();
    Assert.Equal(PlaybackState.Playing, sut.PlaybackState);
    _mockAudioService.Verify(a => a.MakePlaybackService(song, It.IsAny<Stream>(), "m4a", It.IsAny<CancellationToken>()), Times.Once);
  }

  [Fact]
  public async Task Pause_ValidSongPlaying_PausesSong() {
    var song = EntityTestFactory.GenerateSong();
    using var sut = NewStandardPlaybackQueue();
    var fakePlayerService = new FakePlaybackService(song);
    _mockAudioService.Setup(a => a.MakePlaybackService(song, It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .Returns(fakePlayerService);
    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song.Id, It.IsAny<CancellationToken>()))
      .ReturnsAsync(new SongStream(song.Id, "m4a", new MemoryStream()));
    sut.QueueNext([song]);
    await sut.Play();
    Assert.Equal(PlaybackState.Playing, sut.PlaybackState);
    sut.Pause();
    Assert.Equal(PlaybackState.Paused, sut.PlaybackState);
  }

  [Fact]
  public void Pause_NoSong_DoesNothing() {
    using var sut = NewStandardPlaybackQueue();
    sut.Pause();
    Assert.Equal(PlaybackState.Stopped, sut.PlaybackState);
  }

  [Fact]
  public async Task Pause_ValidSongPaused_DoesNothing() {
    var song = EntityTestFactory.GenerateSong();
    using var sut = NewStandardPlaybackQueue();
    var fakePlayerService = new FakePlaybackService(song);
    _mockAudioService.Setup(a => a.MakePlaybackService(song, It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .Returns(fakePlayerService);
    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song.Id, It.IsAny<CancellationToken>()))
      .ReturnsAsync(new SongStream(song.Id, "m4a", new MemoryStream()));
    sut.QueueNext([song]);
    await sut.Play();
    sut.Pause();
    Assert.Equal(PlaybackState.Paused, sut.PlaybackState);
    sut.Pause();
    Assert.Equal(PlaybackState.Paused, sut.PlaybackState);
  }

  [Fact]
  public async Task Stop_ValidSongPlaying_StopsSong() {
    var song = EntityTestFactory.GenerateSong();
    using var sut = NewStandardPlaybackQueue();
    var fakePlayerService = new FakePlaybackService(song);
    _mockAudioService.Setup(a => a.MakePlaybackService(song, It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .Returns(fakePlayerService);
    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song.Id, It.IsAny<CancellationToken>()))
      .ReturnsAsync(new SongStream(song.Id, "m4a", new MemoryStream()));
    sut.QueueNext([song]);
    await sut.Play();
    Assert.Equal(PlaybackState.Playing, sut.PlaybackState);
    sut.Stop();
    Assert.Equal(PlaybackState.Stopped, sut.PlaybackState);
  }

  [Fact]
  public async Task Stop_ValidSongPaused_StopsSong() {
    var song = EntityTestFactory.GenerateSong();
    using var sut = NewStandardPlaybackQueue();
    var fakePlayerService = new FakePlaybackService(song);
    _mockAudioService.Setup(a => a.MakePlaybackService(song, It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .Returns(fakePlayerService);
    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song.Id, It.IsAny<CancellationToken>()))
      .ReturnsAsync(new SongStream(song.Id, "m4a", new MemoryStream()));
    sut.QueueNext([song]);
    await sut.Play();
    sut.Pause();
    Assert.Equal(PlaybackState.Paused, sut.PlaybackState);
    sut.Stop();
    Assert.Equal(PlaybackState.Stopped, sut.PlaybackState);
  }

  [Fact]
  public void Stop_NoSong_DoesNothing() {
    using var sut = NewStandardPlaybackQueue();
    sut.Stop();
    Assert.Equal(PlaybackState.Stopped, sut.PlaybackState);
  }

  [Fact]
  public async Task PlayPause_FromPlaying_Pauses() {
    var song = EntityTestFactory.GenerateSong();
    using var sut = NewStandardPlaybackQueue();
    var fakePlayerService = new FakePlaybackService(song);
    _mockAudioService.Setup(a => a.MakePlaybackService(song, It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .Returns(fakePlayerService);
    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song.Id, It.IsAny<CancellationToken>()))
      .ReturnsAsync(new SongStream(song.Id, "m4a", new MemoryStream()));
    sut.QueueNext([song]);
    await sut.Play();
    Assert.Equal(PlaybackState.Playing, sut.PlaybackState);
    await sut.PlayPause();
    Assert.Equal(PlaybackState.Paused, sut.PlaybackState);
  }

  [Fact]
  public async Task PlayPause_FromPaused_Plays() {
    var song = EntityTestFactory.GenerateSong();
    using var sut = NewStandardPlaybackQueue();
    var fakePlayerService = new FakePlaybackService(song);
    _mockAudioService.Setup(a => a.MakePlaybackService(song, It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .Returns(fakePlayerService);
    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song.Id, It.IsAny<CancellationToken>()))
      .ReturnsAsync(new SongStream(song.Id, "m4a", new MemoryStream()));
    sut.QueueNext([song]);
    await sut.Play();
    sut.Pause();
    Assert.Equal(PlaybackState.Paused, sut.PlaybackState);
    await sut.PlayPause();
    Assert.Equal(PlaybackState.Playing, sut.PlaybackState);
  }

  [Fact]
  public async Task PlayPause_FromStopped_Plays() {
    var song = EntityTestFactory.GenerateSong();
    using var sut = NewStandardPlaybackQueue();
    var fakePlayerService = new FakePlaybackService(song);
    _mockAudioService.Setup(a => a.MakePlaybackService(song, It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .Returns(fakePlayerService);
    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song.Id, It.IsAny<CancellationToken>()))
      .ReturnsAsync(new SongStream(song.Id, "m4a", new MemoryStream()));
    sut.QueueNext([song]);
    Assert.Equal(PlaybackState.Stopped, sut.PlaybackState);
    await sut.PlayPause();
    Assert.Equal(PlaybackState.Playing, sut.PlaybackState);
  }

  [Fact]
  public async Task PlayPause_NoSong_ThrowsInvalidOperationException() {
    using var sut = NewStandardPlaybackQueue();
    await Assert.ThrowsAsync<InvalidOperationException>(async () => await sut.PlayPause());
  }

  [Fact]
  public async Task OnSongEnded_EndOfQueue_Stops() {
    var song = EntityTestFactory.GenerateSong();
    using var sut = NewStandardPlaybackQueue();
    var fakePlayerService = new FakePlaybackService(song);
    _mockAudioService.Setup(a => a.MakePlaybackService(song, It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .Returns(fakePlayerService);
    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song.Id, It.IsAny<CancellationToken>()))
      .ReturnsAsync(new SongStream(song.Id, "m4a", new MemoryStream()));
    sut.QueueNext([song]);
    await sut.Play();
    Assert.Equal(PlaybackState.Playing, sut.PlaybackState);
    fakePlayerService.EndSong();
    Assert.Equal(PlaybackState.Stopped, sut.PlaybackState);
    Assert.Equal(song, sut.CurrentSong);
  }

  [Fact]
  public async Task OnSongEnded_AdditionalSongsInQueue_PlaysNextSong() {
    var song1 = EntityTestFactory.GenerateSong(id: "1", postfix: "1");
    var song2 = EntityTestFactory.GenerateSong(id: "2", postfix: "2");
    using var sut = NewStandardPlaybackQueue();
    var fakePlayerService1 = new FakePlaybackService(song1);
    var fakePlayerService2 = new FakePlaybackService(song2);
    _mockAudioService.Setup(a => a.MakePlaybackService(song1, It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .Returns(fakePlayerService1);
    _mockAudioService.Setup(a => a.MakePlaybackService(song2, It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .Returns(fakePlayerService2);
    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song1.Id, It.IsAny<CancellationToken>()))
      .ReturnsAsync(new SongStream(song1.Id, "m4a", new MemoryStream()));
    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song2.Id, It.IsAny<CancellationToken>()))
      .ReturnsAsync(new SongStream(song2.Id, "m4a", new MemoryStream()));
    sut.QueueNext([song1, song2]);
    await sut.Play();
    Assert.NotNull(sut.PreloadingTask);
    await sut.PreloadingTask;
    Assert.Equal(PlaybackState.Playing, sut.PlaybackState);
    Assert.Equal(song1, sut.CurrentSong);
    fakePlayerService1.EndSong();
    Assert.Equal(PlaybackState.Playing, sut.PlaybackState);
    Assert.Equal(song2, sut.CurrentSong);
  }

  [Fact]
  public async Task NextTrack_NotEndOfQueue_MovesToNextTrack() {
    using var sut = NewStandardPlaybackQueue();
    var song1 = EntityTestFactory.GenerateSong(id: "1", postfix: "1");
    var song2 = EntityTestFactory.GenerateSong(id: "2", postfix: "2");
    var fakePlayerService1 = new FakePlaybackService(song1);
    _mockAudioService.Setup(a => a.MakePlaybackService(song1, It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .Returns(fakePlayerService1);
    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song1.Id, It.IsAny<CancellationToken>()))
      .ReturnsAsync(new SongStream(song1.Id, "m4a", new MemoryStream()));
    var fakePlayerService2 = new FakePlaybackService(song2);
    _mockAudioService.Setup(a => a.MakePlaybackService(song2, It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .Returns(fakePlayerService2);
    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song2.Id, It.IsAny<CancellationToken>()))
      .ReturnsAsync(new SongStream(song2.Id, "m4a", new MemoryStream()));
    sut.QueueNext([song1, song2]);
    await sut.Play();
    Assert.Equal(song1, sut.CurrentSong);
    Assert.Equal(PlaybackState.Playing, sut.PlaybackState);
    await sut.NextTrack();
    Assert.Equal(song2, sut.CurrentSong);
    Assert.Equal(PlaybackState.Playing, sut.PlaybackState);
  }

  [Fact]
  public async Task NextTrack_EndOfQueue_StopsPlayback() {
    using var sut = NewStandardPlaybackQueue();
    var song1 = EntityTestFactory.GenerateSong(id: "1", postfix: "1");
    var fakePlayerService1 = new FakePlaybackService(song1);
    _mockAudioService.Setup(a => a.MakePlaybackService(song1, It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .Returns(fakePlayerService1);
    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song1.Id, It.IsAny<CancellationToken>()))
      .ReturnsAsync(new SongStream(song1.Id, "m4a", new MemoryStream()));
    sut.QueueNext([song1]);
    await sut.Play();
    Assert.Equal(song1, sut.CurrentSong);
    Assert.Equal(PlaybackState.Playing, sut.PlaybackState);
    await sut.NextTrack();
    Assert.Equal(song1, sut.CurrentSong);
    Assert.Equal(PlaybackState.Stopped, sut.PlaybackState);
    Assert.Equal(PlaybackState.Stopped, fakePlayerService1.PlaybackState);
    Assert.True(fakePlayerService1.IsDisposed);
  }

  /// <summary>
  /// Verifies that after reaching the end of the queue and disposing the idle playback service,
  /// calling Play restarts playback cleanly with a new playback service.
  /// </summary>
  [Fact]
  public async Task NextTrack_EndOfQueue_SubsequentPlayRestartsCleanly() {
    using var sut = NewStandardPlaybackQueue();
    var song1 = EntityTestFactory.GenerateSong(id: "1", postfix: "1");
    var fakePlayerService1 = new FakePlaybackService(song1);
    var fakePlayerService2 = new FakePlaybackService(song1);

    _mockAudioService.SetupSequence(a => a.MakePlaybackService(song1, It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .Returns(fakePlayerService1)
      .Returns(fakePlayerService2);
    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song1.Id, It.IsAny<CancellationToken>()))
      .ReturnsAsync(() => new SongStream(song1.Id, "m4a", new MemoryStream()));

    sut.QueueNext([song1]);
    await sut.Play();
    Assert.Equal(PlaybackState.Playing, sut.PlaybackState);
    Assert.False(fakePlayerService1.IsDisposed);

    await sut.NextTrack();
    Assert.True(fakePlayerService1.IsDisposed);
    Assert.Equal(song1, sut.CurrentSong);
    Assert.Equal(PlaybackState.Stopped, sut.PlaybackState);

    await sut.Play();
    Assert.Equal(song1, sut.CurrentSong);
    Assert.Equal(PlaybackState.Playing, sut.PlaybackState);
    Assert.Equal(PlaybackState.Playing, fakePlayerService2.PlaybackState);
    Assert.False(fakePlayerService2.IsDisposed);
    _mockAudioService.Verify(a => a.MakePlaybackService(song1, It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
  }

  /// <summary>
  /// Verifies that when the last song ends naturally, the idle playback service is disposed,
  /// CurrentSong and Stopped state are preserved, and Play restarts cleanly.
  /// </summary>
  [Fact]
  public async Task OnSongEnded_EndOfQueue_DisposesPlaybackServiceAndAllowsRestart() {
    using var sut = NewStandardPlaybackQueue();
    var song1 = EntityTestFactory.GenerateSong(id: "1", postfix: "1");
    var fakePlayerService1 = new FakePlaybackService(song1);
    var fakePlayerService2 = new FakePlaybackService(song1);

    _mockAudioService.SetupSequence(a => a.MakePlaybackService(song1, It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .Returns(fakePlayerService1)
      .Returns(fakePlayerService2);
    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song1.Id, It.IsAny<CancellationToken>()))
      .ReturnsAsync(() => new SongStream(song1.Id, "m4a", new MemoryStream()));

    sut.QueueNext([song1]);
    await sut.Play();

    fakePlayerService1.EndSong();
    Assert.True(fakePlayerService1.IsDisposed);
    Assert.Equal(song1, sut.CurrentSong);
    Assert.Equal(PlaybackState.Stopped, sut.PlaybackState);

    await sut.Play();
    Assert.Equal(PlaybackState.Playing, sut.PlaybackState);
    Assert.Equal(PlaybackState.Playing, fakePlayerService2.PlaybackState);
  }

  [Fact]
  public async Task NextTrack_NoQueue_DoesNothing() {
    using var sut = NewStandardPlaybackQueue();
    await sut.NextTrack();
    Assert.Equal(PlaybackState.Stopped, sut.PlaybackState);
  }

  [Fact]
  public async Task PreviousTrack_BeyondThreshold_RestartsSong() {
    using var sut = NewStandardPlaybackQueue();
    var song1 = EntityTestFactory.GenerateSong(id: "1", postfix: "1");
    var fakePlayerService1 = new FakePlaybackService(song1);
    _mockAudioService.Setup(a => a.MakePlaybackService(song1, It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .Returns(fakePlayerService1);
    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song1.Id, It.IsAny<CancellationToken>()))
      .ReturnsAsync(new SongStream(song1.Id, "m4a", new MemoryStream()));
    sut.QueueNext([song1]);
    await sut.Play();
    fakePlayerService1.SetCurrentTime(TimeSpan.FromSeconds(30));
    Assert.Equal(song1, sut.CurrentSong);
    Assert.Equal(PlaybackState.Playing, sut.PlaybackState);
    Assert.Equal(TimeSpan.FromSeconds(30), fakePlayerService1.CurrentTime);
    await sut.PreviousTrack();
    Assert.Equal(song1, sut.CurrentSong);
    Assert.Equal(PlaybackState.Playing, sut.PlaybackState);
    Assert.Equal(TimeSpan.Zero, fakePlayerService1.CurrentTime);
  }

  [Fact]
  public async Task PreviousTrack_WithinThreshold_NoPreviousSong_StopsPlayback() {
    using var sut = NewStandardPlaybackQueue();
    var song1 = EntityTestFactory.GenerateSong(id: "1", postfix: "1");
    var fakePlayerService1 = new FakePlaybackService(song1);
    _mockAudioService.Setup(a => a.MakePlaybackService(song1, It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .Returns(fakePlayerService1);
    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song1.Id, It.IsAny<CancellationToken>()))
      .ReturnsAsync(new SongStream(song1.Id, "m4a", new MemoryStream()));
    sut.QueueNext([song1]);
    await sut.Play();
    fakePlayerService1.SetCurrentTime(TimeSpan.FromSeconds(5));
    Assert.Equal(song1, sut.CurrentSong);
    Assert.Equal(PlaybackState.Playing, sut.PlaybackState);
    Assert.Equal(TimeSpan.FromSeconds(5), fakePlayerService1.CurrentTime);
    await sut.PreviousTrack();
    Assert.Equal(song1, sut.CurrentSong);
    Assert.Equal(PlaybackState.Stopped, sut.PlaybackState);
  }

  [Fact]
  public async Task PreviousTrack_WithinThreshold_PreviousSong_ChangesToPreviousSong() {
    using var sut = NewStandardPlaybackQueue();
    var song1 = EntityTestFactory.GenerateSong(id: "1", postfix: "1");
    var song2 = EntityTestFactory.GenerateSong(id: "2", postfix: "2");
    var fakePlayerService1 = new FakePlaybackService(song1);
    _mockAudioService.Setup(a => a.MakePlaybackService(song1, It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .Returns(fakePlayerService1);
    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song1.Id, It.IsAny<CancellationToken>()))
      .ReturnsAsync(new SongStream(song1.Id, "m4a", new MemoryStream()));
    var fakePlayerService2 = new FakePlaybackService(song2);
    _mockAudioService.Setup(a => a.MakePlaybackService(song2, It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .Returns(fakePlayerService2);
    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song2.Id, It.IsAny<CancellationToken>()))
      .ReturnsAsync(new SongStream(song2.Id, "m4a", new MemoryStream()));
    sut.QueueNext([song1, song2]);
    await sut.Play();
    await sut.NextTrack();
    fakePlayerService1.SetCurrentTime(TimeSpan.FromSeconds(5));
    Assert.Equal(song2, sut.CurrentSong);
    Assert.Equal(PlaybackState.Playing, sut.PlaybackState);
    Assert.Equal(TimeSpan.FromSeconds(5), fakePlayerService1.CurrentTime);
    await sut.PreviousTrack();
    Assert.Equal(song1, sut.CurrentSong);
    Assert.Equal(PlaybackState.Playing, sut.PlaybackState);
  }

  [Fact]
  public async Task PreviousTrack_NoQueue_DoesNothing() {
    using var sut = NewStandardPlaybackQueue();
    await sut.PreviousTrack();
    Assert.Equal(PlaybackState.Stopped, sut.PlaybackState);
  }

  [Fact]
  public void SeekTo_NoSong_DoesNothing() {
    using var sut = NewStandardPlaybackQueue();
    sut.SeekTo(TimeSpan.FromSeconds(30));
    Assert.Equal(TimeSpan.Zero, sut.CurrentTime);
  }

  [Fact]
  public async Task SeekTo_BeyondDuration_Throws() {
    using var sut = NewStandardPlaybackQueue();
    var song1 = EntityTestFactory.GenerateSong(id: "1", postfix: "1");
    var fakePlayerService1 = new FakePlaybackService(song1);
    _mockAudioService.Setup(a => a.MakePlaybackService(song1, It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .Returns(fakePlayerService1);
    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song1.Id, It.IsAny<CancellationToken>()))
      .ReturnsAsync(new SongStream(song1.Id, "m4a", new MemoryStream()));
    sut.QueueNext([song1]);
    await sut.Play();
    var beforeTime = sut.CurrentTime;
    Assert.Throws<ArgumentOutOfRangeException>(() => sut.SeekTo(sut.Duration + TimeSpan.FromSeconds(10)));
    Assert.Equal(beforeTime, sut.CurrentTime);
  }

  [Fact]
  public async Task SeekTo_NewTime_Seeks() {
    using var sut = NewStandardPlaybackQueue();
    var song1 = EntityTestFactory.GenerateSong(id: "1", postfix: "1");
    var fakePlayerService1 = new FakePlaybackService(song1);
    _mockAudioService.Setup(a => a.MakePlaybackService(song1, It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .Returns(fakePlayerService1);
    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song1.Id, It.IsAny<CancellationToken>()))
      .ReturnsAsync(new SongStream(song1.Id, "m4a", new MemoryStream()));
    sut.QueueNext([song1]);
    await sut.Play();
    fakePlayerService1.SetCurrentTime(TimeSpan.Zero);
    sut.SeekTo(TimeSpan.FromSeconds(30));
    Assert.Equal(TimeSpan.FromSeconds(30), sut.CurrentTime);
  }

  [Fact]
  public async Task SeekForward_Seeks() {
    using var sut = NewStandardPlaybackQueue();
    var song1 = EntityTestFactory.GenerateSong(id: "1", postfix: "1");
    var fakePlayerService1 = new FakePlaybackService(song1);
    _mockAudioService.Setup(a => a.MakePlaybackService(song1, It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .Returns(fakePlayerService1);
    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song1.Id, It.IsAny<CancellationToken>()))
      .ReturnsAsync(new SongStream(song1.Id, "m4a", new MemoryStream()));
    sut.QueueNext([song1]);
    await sut.Play();
    fakePlayerService1.SetCurrentTime(TimeSpan.Zero);
    sut.SeekForward(TimeSpan.FromSeconds(30));
    Assert.Equal(TimeSpan.FromSeconds(30), sut.CurrentTime);
  }

  [Fact]
  public async Task SeekForward_BeyondDuration_HitsCeiling() {
    using var sut = NewStandardPlaybackQueue();
    var song1 = EntityTestFactory.GenerateSong(id: "1", postfix: "1");
    var fakePlayerService1 = new FakePlaybackService(song1);
    _mockAudioService.Setup(a => a.MakePlaybackService(song1, It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .Returns(fakePlayerService1);
    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song1.Id, It.IsAny<CancellationToken>()))
      .ReturnsAsync(new SongStream(song1.Id, "m4a", new MemoryStream()));
    sut.QueueNext([song1]);
    await sut.Play();
    fakePlayerService1.SetCurrentTime(fakePlayerService1.Duration - TimeSpan.FromSeconds(15));
    sut.SeekForward(TimeSpan.FromSeconds(30));
    Assert.Equal(fakePlayerService1.Duration, sut.CurrentTime);
  }

  [Fact]
  public async Task SeekBackward_Seeks() {
    using var sut = NewStandardPlaybackQueue();
    var song1 = EntityTestFactory.GenerateSong(id: "1", postfix: "1");
    var fakePlayerService1 = new FakePlaybackService(song1);
    _mockAudioService.Setup(a => a.MakePlaybackService(song1, It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .Returns(fakePlayerService1);
    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song1.Id, It.IsAny<CancellationToken>()))
      .ReturnsAsync(new SongStream(song1.Id, "m4a", new MemoryStream()));
    sut.QueueNext([song1]);
    await sut.Play();
    fakePlayerService1.SetCurrentTime(TimeSpan.FromMinutes(1));
    sut.SeekBackward(TimeSpan.FromSeconds(30));
    Assert.Equal(TimeSpan.FromSeconds(30), sut.CurrentTime);
  }

  [Fact]
  public async Task SeekBackward_BeyondStart_HitsFloor() {
    using var sut = NewStandardPlaybackQueue();
    var song1 = EntityTestFactory.GenerateSong(id: "1", postfix: "1");
    var fakePlayerService1 = new FakePlaybackService(song1);
    _mockAudioService.Setup(a => a.MakePlaybackService(song1, It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .Returns(fakePlayerService1);
    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song1.Id, It.IsAny<CancellationToken>()))
      .ReturnsAsync(new SongStream(song1.Id, "m4a", new MemoryStream()));
    sut.QueueNext([song1]);
    await sut.Play();
    fakePlayerService1.SetCurrentTime(TimeSpan.FromSeconds(30));
    sut.SeekBackward(TimeSpan.FromSeconds(60));
    Assert.Equal(TimeSpan.Zero, sut.CurrentTime);
  }

  [Fact]
  public async Task Dispose_DisposesPlayerService() {
    var song = EntityTestFactory.GenerateSong();
    var sut = NewStandardPlaybackQueue();
    var fakePlayerService = new FakePlaybackService(song);
    _mockAudioService.Setup(a => a.MakePlaybackService(song, It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .Returns(fakePlayerService);
    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song.Id, It.IsAny<CancellationToken>()))
      .ReturnsAsync(new SongStream(song.Id, "m4a", new MemoryStream()));
    sut.QueueNext([song]);
    await sut.Play();
    sut.Dispose();
    Assert.True(fakePlayerService.IsDisposed);
  }

  [Fact]
  public void Dispose_DisposesAudioService() {
    var song = EntityTestFactory.GenerateSong();
    var sut = NewStandardPlaybackQueue();
    var fakePlayerService = new FakePlaybackService(song);
    sut.Dispose();
    _mockAudioService.Verify(a => a.Dispose(), Times.Once);
  }

  /// <summary>
  /// Verifies that queuing next tracks starts preloading the upcoming track.
  /// </summary>
  [Fact]
  public async Task Preload_QueueNext_StartsPreloadingNextTrack() {
    var song1 = EntityTestFactory.GenerateSong(id: "1", postfix: "1");
    var song2 = EntityTestFactory.GenerateSong(id: "2", postfix: "2");
    using var sut = NewStandardPlaybackQueue();
    var fakePlayerService1 = new FakePlaybackService(song1);
    var fakePlayerService2 = new FakePlaybackService(song2);
    _mockAudioService.Setup(a => a.MakePlaybackService(song1, It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .Returns(fakePlayerService1);
    _mockAudioService.Setup(a => a.MakePlaybackService(song2, It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .Returns(fakePlayerService2);
    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song1.Id, It.IsAny<CancellationToken>()))
      .ReturnsAsync(new SongStream(song1.Id, "m4a", new MemoryStream()));
    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song2.Id, It.IsAny<CancellationToken>()))
      .ReturnsAsync(new SongStream(song2.Id, "m4a", new MemoryStream()));

    sut.QueueNext([song1, song2]);
    Assert.NotNull(sut.PreloadingTask);
    await sut.PreloadingTask;

    _mockStreamingClient.Verify(c => c.GetSongStreamAsync(song2.Id, It.IsAny<CancellationToken>()), Times.Once);
    _mockAudioService.Verify(a => a.MakePlaybackService(song2, It.IsAny<Stream>(), "m4a", It.IsAny<CancellationToken>()), Times.Once);
  }

  [Fact]
  public async Task Play_PreloadedSong_UsesPreloadedService() {
    var song1 = EntityTestFactory.GenerateSong(id: "1", postfix: "1");
    var song2 = EntityTestFactory.GenerateSong(id: "2", postfix: "2");
    using var sut = NewStandardPlaybackQueue();
    var fakePlayerService1 = new FakePlaybackService(song1);
    var fakePlayerService2 = new FakePlaybackService(song2);
    _mockAudioService.Setup(a => a.MakePlaybackService(song1, It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .Returns(fakePlayerService1);
    _mockAudioService.Setup(a => a.MakePlaybackService(song2, It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .Returns(fakePlayerService2);
    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song1.Id, It.IsAny<CancellationToken>()))
      .ReturnsAsync(new SongStream(song1.Id, "m4a", new MemoryStream()));
    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song2.Id, It.IsAny<CancellationToken>()))
      .ReturnsAsync(new SongStream(song2.Id, "m4a", new MemoryStream()));

    sut.QueueNext([song1, song2]);

    await sut.ChangeTrack(1);
    await sut.Play();

    Assert.Equal(PlaybackState.Playing, fakePlayerService2.PlaybackState);
    _mockStreamingClient.Verify(c => c.GetSongStreamAsync(song2.Id, It.IsAny<CancellationToken>()), Times.Once);
  }

  /// <summary>
  /// Verifies that when a song ends, a preloaded track transitions to playing immediately.
  /// </summary>
  [Fact]
  public async Task OnSongEnded_PreloadedTrackPlaysImmediately() {
    var song1 = EntityTestFactory.GenerateSong(id: "1", postfix: "1");
    var song2 = EntityTestFactory.GenerateSong(id: "2", postfix: "2");
    using var sut = NewStandardPlaybackQueue();
    var fakePlayerService1 = new FakePlaybackService(song1);
    var fakePlayerService2 = new FakePlaybackService(song2);
    _mockAudioService.Setup(a => a.MakePlaybackService(song1, It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .Returns(fakePlayerService1);
    _mockAudioService.Setup(a => a.MakePlaybackService(song2, It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .Returns(fakePlayerService2);
    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song1.Id, It.IsAny<CancellationToken>()))
      .ReturnsAsync(new SongStream(song1.Id, "m4a", new MemoryStream()));
    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song2.Id, It.IsAny<CancellationToken>()))
      .ReturnsAsync(new SongStream(song2.Id, "m4a", new MemoryStream()));

    sut.QueueNext([song1, song2]);
    await sut.Play();
    Assert.NotNull(sut.PreloadingTask);
    await sut.PreloadingTask;

    fakePlayerService1.EndSong();

    Assert.Equal(PlaybackState.Playing, fakePlayerService2.PlaybackState);
  }

  /// <summary>
  /// Verifies that the IsSpectrumActive state persists across track transitions.
  /// </summary>
  [Fact]
  public async Task Play_NewSong_PersistsIsSpectrumActiveState() {
    var song1 = EntityTestFactory.GenerateSong(id: "1", postfix: "1");
    var song2 = EntityTestFactory.GenerateSong(id: "2", postfix: "2");
    using var sut = NewStandardPlaybackQueue();
    var fakePlayerService1 = new FakePlaybackService(song1);
    var fakePlayerService2 = new FakePlaybackService(song2);
    _mockAudioService.Setup(a => a.MakePlaybackService(song1, It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .Returns(fakePlayerService1);
    _mockAudioService.Setup(a => a.MakePlaybackService(song2, It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .Returns(fakePlayerService2);
    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song1.Id, It.IsAny<CancellationToken>()))
      .ReturnsAsync(new SongStream(song1.Id, "m4a", new MemoryStream()));
    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song2.Id, It.IsAny<CancellationToken>()))
      .ReturnsAsync(new SongStream(song2.Id, "m4a", new MemoryStream()));

    sut.QueueNext([song1, song2]);

    // Enable visualizer
    sut.IsSpectrumActive = true;

    await sut.Play();
    Assert.True(fakePlayerService1.IsSpectrumActive);

    // Transition to the next track
    await sut.ChangeTrack(1);
    await sut.Play();

    // Verify that the second song inherits the IsSpectrumActive state automatically
    Assert.True(fakePlayerService2.IsSpectrumActive);
  }

  [Fact]
  public async Task Play_SongWithLoudnessDb_PassesLoudnessToAudioService() {
    using var sut = NewStandardPlaybackQueue();
    var song = EntityTestFactory.GenerateSong(id: "123");
    var fakePlayerService = new FakePlaybackService(song);

    _mockAudioService.Setup(a => a.MakePlaybackService(song, It.IsAny<Stream>(), "m4a", 3.5f, It.IsAny<CancellationToken>()))
      .Returns(fakePlayerService);
    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song.Id, It.IsAny<CancellationToken>()))
      .ReturnsAsync(new SongStream(song.Id, "m4a", new MemoryStream(), 3.5f));

    sut.QueueNext(song);
    await sut.Play();

    _mockAudioService.Verify(a => a.MakePlaybackService(song, It.IsAny<Stream>(), "m4a", 3.5f, It.IsAny<CancellationToken>()), Times.Once);
  }

  /// <summary>
  /// Verifies that when preloading a song with loudness dB, the loudness is passed to the audio service.
  /// </summary>
  [Fact]
  public async Task Preload_SongWithLoudnessDb_PassesLoudnessToAudioService() {
    using var sut = NewStandardPlaybackQueue();
    var song1 = EntityTestFactory.GenerateSong(id: "1", postfix: "_1");
    var song2 = EntityTestFactory.GenerateSong(id: "2", postfix: "_2");
    var fakePlayerService2 = new FakePlaybackService(song2);

    _mockAudioService.Setup(a => a.MakePlaybackService(song2, It.IsAny<Stream>(), "m4a", -2.5f, It.IsAny<CancellationToken>()))
      .Returns(fakePlayerService2);
    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song2.Id, It.IsAny<CancellationToken>()))
      .ReturnsAsync(new SongStream(song2.Id, "m4a", new MemoryStream(), -2.5f));

    sut.QueueNext([song1, song2]);
    Assert.NotNull(sut.PreloadingTask);
    await sut.PreloadingTask;

    _mockAudioService.Verify(a => a.MakePlaybackService(song2, It.IsAny<Stream>(), "m4a", -2.5f, It.IsAny<CancellationToken>()), Times.Once);
  }

  /// <summary>
  /// Verifies that RestoreSessionState restores the queue, active index, volume, and pending position,
  /// and seeks to the restored position when Play is called.
  /// </summary>
  [Fact]
  public async Task RestoreSessionState_RestoresQueueIndexVolumeAndSeeksOnPlay() {
    using var sut = NewStandardPlaybackQueue();
    var song1 = EntityTestFactory.GenerateSong(id: "1", postfix: "_1");
    var song2 = EntityTestFactory.GenerateSong(id: "2", postfix: "_2");
    var fakePlayerService2 = new FakePlaybackService(song2);

    _mockAudioService.SetupProperty(a => a.Volume);
    _mockAudioService.Setup(a => a.MakePlaybackService(song2, It.IsAny<Stream>(), "m4a", It.IsAny<CancellationToken>()))
      .Returns(fakePlayerService2);
    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song2.Id, It.IsAny<CancellationToken>()))
      .ReturnsAsync(new SongStream(song2.Id, "m4a", new MemoryStream()));

    var state = new SessionState([song1, song2], CurrentPlaybackIndex: 1, CurrentPositionSeconds: 45.0, Volume: 1.25f);
    sut.RestoreSessionState(state);

    Assert.Equal([song1, song2], sut.GetCurrentPlaybackQueue());
    Assert.Equal(1, sut.CurrentPlaybackIndex);
    Assert.Equal(song2, sut.CurrentSong);
    Assert.Equal(TimeSpan.FromSeconds(45), sut.CurrentTime);
    Assert.Equal(1.25f, sut.Volume);
    Assert.Equal(PlaybackState.Stopped, sut.PlaybackState);

    var captured = sut.GetSessionState();
    Assert.Equal(2, captured.Queue.Count);
    Assert.Equal(1, captured.CurrentPlaybackIndex);
    Assert.Equal(45.0, captured.CurrentPositionSeconds);
    Assert.Equal(1.25f, captured.Volume);

    await sut.Play();
    Assert.Equal(PlaybackState.Playing, sut.PlaybackState);
    Assert.Equal(TimeSpan.FromSeconds(45), fakePlayerService2.CurrentTime);
  }

  /// <summary>
  /// Verifies that when GetSongStreamAsync throws an HttpRequestException with Forbidden status,
  /// a helpful error message suggesting 'smoc auth gentokens' is displayed to the user.
  /// </summary>
  [Fact]
  public async Task Play_StreamingClientThrowsForbiddenHttpException_DisplaysHelpfulError() {
    using var sut = NewStandardPlaybackQueue();
    var song = EntityTestFactory.GenerateSong(trackName: "Forbidden Track");
    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song.Id, It.IsAny<CancellationToken>()))
      .ThrowsAsync(new HttpRequestException("Response status code does not indicate success: 403 (Forbidden).", null, HttpStatusCode.Forbidden));

    sut.QueueNext(song);
    await sut.Play();

    Assert.Single(_fakeMainWindow.DisplayedErrors);
    Assert.Contains("Forbidden Track", _fakeMainWindow.LastDisplayedError);
    Assert.Contains("403 Forbidden", _fakeMainWindow.LastDisplayedError);
    Assert.Contains("smoc auth gentokens", _fakeMainWindow.LastDisplayedError);
    Assert.Equal("Playback failed for 'Forbidden Track' (403 Forbidden). Tokens or cookies may be expired; try running 'smoc auth gentokens'.", _fakeMainWindow.LastDisplayedError);
  }

  /// <summary>
  /// Verifies that when GetSongStreamAsync throws an exception whose inner exception is an HttpRequestException with Forbidden status,
  /// a helpful error message suggesting 'smoc auth gentokens' is displayed to the user.
  /// </summary>
  [Fact]
  public async Task Play_StreamingClientThrowsInnerForbiddenHttpException_DisplaysHelpfulError() {
    using var sut = NewStandardPlaybackQueue();
    var song = EntityTestFactory.GenerateSong(trackName: "Inner Forbidden Track");
    var innerException = new HttpRequestException("Forbidden", null, HttpStatusCode.Forbidden);
    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song.Id, It.IsAny<CancellationToken>()))
      .ThrowsAsync(new InvalidOperationException("Stream fetch failed", innerException));

    sut.QueueNext(song);
    await sut.Play();

    Assert.Single(_fakeMainWindow.DisplayedErrors);
    Assert.Equal("Playback failed for 'Inner Forbidden Track' (403 Forbidden). Tokens or cookies may be expired; try running 'smoc auth gentokens'.", _fakeMainWindow.LastDisplayedError);
  }

  /// <summary>
  /// Verifies that when GetSongStreamAsync throws an exception with a message containing "403" but without StatusCode set,
  /// a helpful error message suggesting 'smoc auth gentokens' is displayed to the user as fallback.
  /// </summary>
  [Fact]
  public async Task Play_StreamingClientThrows403MessageFallback_DisplaysHelpfulError() {
    using var sut = NewStandardPlaybackQueue();
    var song = EntityTestFactory.GenerateSong(trackName: "Fallback 403 Track");
    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song.Id, It.IsAny<CancellationToken>()))
      .ThrowsAsync(new HttpRequestException("HTTP Error 403"));

    sut.QueueNext(song);
    await sut.Play();

    Assert.Single(_fakeMainWindow.DisplayedErrors);
    Assert.Equal("Playback failed for 'Fallback 403 Track' (403 Forbidden). Tokens or cookies may be expired; try running 'smoc auth gentokens'.", _fakeMainWindow.LastDisplayedError);
  }

  /// <summary>
  /// Verifies that when GetSongStreamAsync throws a general exception, the song title and exception message are displayed to the user.
  /// </summary>
  [Fact]
  public async Task Play_StreamingClientThrowsGeneralException_DisplaysErrorMessage() {
    using var sut = NewStandardPlaybackQueue();
    var song = EntityTestFactory.GenerateSong(trackName: "Faulty Track");
    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song.Id, It.IsAny<CancellationToken>()))
      .ThrowsAsync(new InvalidOperationException("Decoder error"));

    sut.QueueNext(song);
    await sut.Play();

    Assert.Single(_fakeMainWindow.DisplayedErrors);
    Assert.Equal("Playback failed for 'Faulty Track': Decoder error", _fakeMainWindow.LastDisplayedError);
  }

  /// <summary>
  /// Verifies that when MakePlaybackService throws a general exception, the song title and exception message are displayed to the user.
  /// </summary>
  [Fact]
  public async Task Play_AudioServiceThrowsGeneralException_DisplaysErrorMessage() {
    using var sut = NewStandardPlaybackQueue();
    var song = EntityTestFactory.GenerateSong(trackName: "Audio Fault Track");
    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song.Id, It.IsAny<CancellationToken>()))
      .ReturnsAsync(new SongStream(song.Id, "m4a", new MemoryStream()));
    _mockAudioService.Setup(a => a.MakePlaybackService(song, It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .Throws(new InvalidOperationException("Audio device initialization error"));

    sut.QueueNext(song);
    await sut.Play();

    Assert.Single(_fakeMainWindow.DisplayedErrors);
    Assert.Equal("Playback failed for 'Audio Fault Track': Audio device initialization error", _fakeMainWindow.LastDisplayedError);
  }

  /// <summary>
  /// Verifies that when playback setup is cancelled via OperationCanceledException, no error is displayed to the user.
  /// </summary>
  [Fact]
  public async Task Play_OperationCanceledException_DoesNotDisplayError() {
    using var sut = NewStandardPlaybackQueue();
    var song = EntityTestFactory.GenerateSong(trackName: "Canceled Track");
    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song.Id, It.IsAny<CancellationToken>()))
      .ThrowsAsync(new OperationCanceledException());

    sut.QueueNext(song);
    await sut.Play();

    Assert.Empty(_fakeMainWindow.DisplayedErrors);
  }

  /// <summary>
  /// Verifies that a non-HTTP exception containing "403" in its message does not trigger the 403 Forbidden message
  /// and instead displays the standard error message.
  /// </summary>
  [Fact]
  public async Task Play_NonHttpExceptionWithMessageContaining403_DisplaysStandardErrorMessage() {
    using var sut = NewStandardPlaybackQueue();
    var song = EntityTestFactory.GenerateSong(trackName: "Non-HTTP 403 Track");
    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song.Id, It.IsAny<CancellationToken>()))
      .ThrowsAsync(new InvalidOperationException("Track 403 failed to decode"));

    sut.QueueNext(song);
    await sut.Play();

    Assert.Single(_fakeMainWindow.DisplayedErrors);
    Assert.Equal("Playback failed for 'Non-HTTP 403 Track': Track 403 failed to decode", _fakeMainWindow.LastDisplayedError);
  }

  /// <summary>
  /// Verifies that a nested AggregateException containing a 403 Forbidden HttpRequestException is detected.
  /// </summary>
  [Fact]
  public async Task Play_NestedAggregateExceptionWithForbiddenError_DisplaysHelpfulError() {
    using var sut = NewStandardPlaybackQueue();
    var song = EntityTestFactory.GenerateSong(trackName: "Nested Aggregate Track");
    var nestedException = new InvalidOperationException(
      "Wrapper",
      new AggregateException(
        new InvalidOperationException("Other"),
        new HttpRequestException("Forbidden", null, HttpStatusCode.Forbidden)));
    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song.Id, It.IsAny<CancellationToken>()))
      .ThrowsAsync(nestedException);

    sut.QueueNext(song);
    await sut.Play();

    Assert.Single(_fakeMainWindow.DisplayedErrors);
    Assert.Equal(
      "Playback failed for 'Nested Aggregate Track' (403 Forbidden). Tokens or cookies may be expired; try running 'smoc auth gentokens'.",
      _fakeMainWindow.LastDisplayedError);
  }

  /// <summary>
  /// Verifies that when a song is played and a different song is currently preloading,
  /// the stale preload is cancelled immediately before fetching the new song's stream.
  /// </summary>
  [Fact]
  public async Task Play_WhenPreloadingDifferentSong_CancelsStalePreloadImmediately() {
    using var sut = NewStandardPlaybackQueue();
    var song1 = EntityTestFactory.GenerateSong(id: "1", postfix: "1");
    var song2 = EntityTestFactory.GenerateSong(id: "2", postfix: "2");
    var song3 = EntityTestFactory.GenerateSong(id: "3", postfix: "3");

    var fakePlayback1 = new FakePlaybackService(song1);
    var fakePlayback3 = new FakePlaybackService(song3);

    _mockAudioService.Setup(a => a.MakePlaybackService(song1, It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .Returns(fakePlayback1);
    _mockAudioService.Setup(a => a.MakePlaybackService(song3, It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .Returns(fakePlayback3);

    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song1.Id, It.IsAny<CancellationToken>()))
      .ReturnsAsync(new SongStream(song1.Id, "m4a", new MemoryStream()));

    CancellationToken preloadToken = default;
    var song2Tcs = new TaskCompletionSource<SongStream>();
    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song2.Id, It.IsAny<CancellationToken>()))
      .Returns<string, CancellationToken>((_, ct) => {
        preloadToken = ct;
        ct.Register(() => song2Tcs.TrySetCanceled(ct));
        return song2Tcs.Task;
      });

    bool preloadCancelledWhenSong3StreamRequested = false;
    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song3.Id, It.IsAny<CancellationToken>()))
      .Returns<string, CancellationToken>((_, __) => {
        preloadCancelledWhenSong3StreamRequested = preloadToken.IsCancellationRequested;
        return Task.FromResult(new SongStream(song3.Id, "m4a", new MemoryStream()));
      });

    sut.QueueNext([song1, song2, song3]);
    await sut.Play();

    await sut.ChangeTrack(2);

    Assert.True(preloadCancelledWhenSong3StreamRequested);
    Assert.True(preloadToken.IsCancellationRequested);
    Assert.Equal(PlaybackState.Playing, fakePlayback3.PlaybackState);
  }

  /// <summary>
  /// Verifies that when playback setup is waiting on an in-progress preload task and is cancelled
  /// (e.g. by changing track), the preload task is cancelled immediately.
  /// </summary>
  [Fact]
  public async Task Play_CancelledWhileWaitingForPreloadTask_CancelsPreloadTask() {
    using var sut = NewStandardPlaybackQueue();
    var song1 = EntityTestFactory.GenerateSong(id: "1", postfix: "1");
    var song2 = EntityTestFactory.GenerateSong(id: "2", postfix: "2");
    var song3 = EntityTestFactory.GenerateSong(id: "3", postfix: "3");

    var fakePlayback1 = new FakePlaybackService(song1);
    var fakePlayback3 = new FakePlaybackService(song3);

    _mockAudioService.Setup(a => a.MakePlaybackService(song1, It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .Returns(fakePlayback1);
    _mockAudioService.Setup(a => a.MakePlaybackService(song3, It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
      .Returns(fakePlayback3);

    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song1.Id, It.IsAny<CancellationToken>()))
      .ReturnsAsync(new SongStream(song1.Id, "m4a", new MemoryStream()));

    CancellationToken preloadToken = default;
    TaskCompletionSource<SongStream>? activeSong2Tcs = null;
    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song2.Id, It.IsAny<CancellationToken>()))
      .Returns<string, CancellationToken>((_, ct) => {
        var tcs = new TaskCompletionSource<SongStream>();
        activeSong2Tcs = tcs;
        preloadToken = ct;
        ct.Register(() => tcs.TrySetCanceled(ct));
        return tcs.Task;
      });

    _mockStreamingClient.Setup(c => c.GetSongStreamAsync(song3.Id, It.IsAny<CancellationToken>()))
      .ReturnsAsync(new SongStream(song3.Id, "m4a", new MemoryStream()));

    sut.QueueNext([song1, song2, song3]);
    await sut.Play();

    var nextTask = sut.NextTrack();

    await sut.ChangeTrack(2);
    await nextTask;

    Assert.NotNull(activeSong2Tcs);
    Assert.True(preloadToken.IsCancellationRequested);
    Assert.Equal(PlaybackState.Playing, fakePlayback3.PlaybackState);
    Assert.Equal(song3, sut.CurrentSong);
  }

  /// <summary>
  /// Verifies that when IMainWindow.App is null, RestoreSessionState invokes
  /// QueueChanged, SongChanged, PositionChanged, and VolumeChanged synchronously.
  /// </summary>
  [Fact]
  public void RestoreSessionState_WhenMainWindowAppIsNull_InvokesEventsSynchronously() {
    var mockMainWindow = new Mock<IMainWindow>();
    mockMainWindow.SetupGet(m => m.App).Returns((Terminal.Gui.App.IApplication?)null);
    using var sut = new StandardPlaybackQueueService(mockMainWindow.Object, _mockStreamingClient.Object, _mockAudioService.Object);

    var song1 = EntityTestFactory.GenerateSong(id: "1", postfix: "_1", duration: TimeSpan.FromMinutes(3));
    var song2 = EntityTestFactory.GenerateSong(id: "2", postfix: "_2", duration: TimeSpan.FromMinutes(3));

    bool queueChangedFired = false;
    Song? changedSong = null;
    TimeSpan changedPosition = TimeSpan.Zero;
    float changedVolume = 0f;

    sut.QueueChanged += (_, _) => queueChangedFired = true;
    sut.SongChanged += (_, s) => changedSong = s;
    sut.PositionChanged += (_, pos) => changedPosition = pos;
    sut.VolumeChanged += (_, vol) => changedVolume = vol;

    var state = new SessionState([song1, song2], CurrentPlaybackIndex: 1, CurrentPositionSeconds: 42.0, Volume: 0.75f);
    sut.RestoreSessionState(state);

    Assert.True(queueChangedFired);
    Assert.Equal(song2, changedSong);
    Assert.Equal(TimeSpan.FromSeconds(42.0), changedPosition);
    Assert.Equal(0.75f, changedVolume);
  }
}
