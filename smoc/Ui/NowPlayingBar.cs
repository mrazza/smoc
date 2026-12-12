using Smoc.Services;
using Smoc.Streaming;
using Smoc.Ui.Components;
using Terminal.Gui.App;
using Terminal.Gui.Drawing;
using Terminal.Gui.Input;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

namespace Smoc.Ui;

/// <summary>
/// A view that displays the currently playing track information, including album art, progress, and volume.
/// </summary>
public sealed class NowPlayingBar : View {
  private static class Messages {
    public const string NO_SONG = "no track";
    public const string NO_ARTIST = "no artist";
    public const string VOLUME = "volume: {0}%";
  }

  /// <summary>
  /// The key used to jump to the previous track.
  /// </summary>
  public static readonly Key PreviousKey = new(',');

  /// <summary>
  /// The key used to jump to the next track.
  /// </summary>
  public static readonly Key NextKey = new('.');

  /// <summary>
  /// The key used to seek backward in the current track.
  /// </summary>
  public static readonly Key SeekBackwardKey = new('[');

  /// <summary>
  /// The key used to seek forward in the current track.
  /// </summary>
  public static readonly Key SeekForwardKey = new(']');

  /// <summary>
  /// The collection of playback hotkeys handled by <see cref="NowPlayingBar"/>.
  /// </summary>
  // TODO: Consider extracting various hotkey definitions into a shared location or,
  // perhaps, supporting configuration.
  public static readonly IReadOnlyCollection<Key> PlaybackHotKeys = [
    Key.Space,
    Key.Space.WithCtrl,
    PreviousKey,
    NextKey,
    SeekBackwardKey,
    SeekForwardKey,
  ];

  private readonly IMainWindow _mainWindow;
  private readonly IPlaybackQueueService _playbackQueueService;
  private readonly CommandService _commandService;
  private string? _currentAlbumId;
  private readonly SixelImageView _albumArtView;
  private readonly Label _songLabel;
  private readonly Label _artistLabel;
  private readonly Label _positionLabel;
  private readonly ProgressBar _progressBar;
  private readonly Label _durationLabel;
  private readonly Label _volumeLabel;
  private readonly IStreamingClient _streamingClient;
  private CancellationTokenSource? _albumArtCancellationTokenSource;

  /// <summary>
  /// Initializes a new instance of the <see cref="NowPlayingBar"/> class.
  /// </summary>
  /// <param name="mainWindow">The main window reference.</param>
  /// <param name="playbackQueueService">The playback queue service for playback information.</param>
  /// <param name="commandService">The command service for registering volume commands.</param>
  /// <param name="streamingClient">The streaming client for downloading album art.</param>
  public NowPlayingBar(IMainWindow mainWindow, IPlaybackQueueService playbackQueueService, CommandService commandService, IStreamingClient streamingClient) {
    _mainWindow = mainWindow;
    _playbackQueueService = playbackQueueService;
    _commandService = commandService;
    _streamingClient = streamingClient;
    _currentAlbumId = null;
    Width = Dim.Fill();
    Height = Dim.Absolute(3);
    Padding!.Thickness = new Thickness(0, 0, 1, 0);
    CanFocus = false;

    _albumArtView = new SixelImageView() {
      X = Pos.Absolute(1),
      Y = Pos.Absolute(0),
      Height = Dim.Fill(),
      Width = Dim.Func((view) => {
        int height = view!.Frame.Height;
        var resolution = App?.Driver?.SixelSupport?.Resolution ?? new System.Drawing.Size(1, 2);
        return (int)Math.Round(height * ((double)resolution.Height / resolution.Width));
      }, this) + 1,
      SixelEncoder = new SixelEncoder(),
      BorderStyle = LineStyle.Dashed,
      TextAlignment = Alignment.Center,
      VerticalTextAlignment = Alignment.Center,
      Text = "??"
    };
    _albumArtView.Margin!.Thickness = new Thickness(0, 0, 1, 0);

    _songLabel = new Label() {
      X = Pos.Right(_albumArtView),
      Y = Pos.Absolute(0)
    };

    _artistLabel = new Label() {
      X = Pos.Right(_albumArtView),
      Y = Pos.Absolute(1)
    };

    _positionLabel = new Label() {
      X = Pos.Right(_albumArtView),
      Y = Pos.Absolute(2)
    };

    _durationLabel = new Label() {
      X = Pos.AnchorEnd(),
      Y = Pos.Absolute(2)
    };

    _progressBar = new ProgressBar() {
      X = Pos.Right(_positionLabel),
      Y = Pos.Absolute(2),
      Width = Dim.Fill() - Dim.Func((view) => view!.Frame.Width, _durationLabel),
      ProgressBarStyle = ProgressBarStyle.Continuous,
      SchemeName = "ProgressBar",
      Fraction = 0.5f
    };
    _progressBar.Margin!.Thickness = new Thickness(1, 0, 1, 0);

    _volumeLabel = new Label() {
      X = Pos.AnchorEnd(),
      Y = Pos.Absolute(1)
    };

    Reset();

    Add(
        _albumArtView,
        _volumeLabel,
        _songLabel,
        _artistLabel,
        _positionLabel,
        _progressBar,
        _durationLabel
    );

    _playbackQueueService.SongChanged += OnSongChanged;
    _playbackQueueService.PositionChanged += OnPositionChanged;
    _playbackQueueService.VolumeChanged += OnVolumeChanged;

    _commandService.RegisterCommand("v", OnSetVolumeCommand);
    AddCommand(Command.HotKey, OnHotKey);
    foreach (var key in PlaybackHotKeys) {
      HotKeyBindings.Add(key, Command.HotKey);
    }
  }

  /// <inheritdoc />
  protected override void Dispose(bool disposing) {
    CancelAlbumArtLoad();
    _playbackQueueService.SongChanged -= OnSongChanged;
    _playbackQueueService.PositionChanged -= OnPositionChanged;
    _playbackQueueService.VolumeChanged -= OnVolumeChanged;
    _commandService.UnregisterCommand("v");
    base.Dispose(disposing);
  }

  private bool? OnHotKey(ICommandContext? ctx) {
    if (ctx?.Binding is KeyBinding keyBinding && keyBinding.Key is Key pressedKey) {
      if (pressedKey == Key.Space) {
        _ = _playbackQueueService.PlayPause();
      } else if (pressedKey == Key.Space.WithCtrl) {
        _playbackQueueService.Stop();
      } else if (pressedKey == PreviousKey) {
        _ = _playbackQueueService.PreviousTrack();
      } else if (pressedKey == NextKey) {
        _ = _playbackQueueService.NextTrack();
      } else if (pressedKey == SeekBackwardKey) {
        _playbackQueueService.SeekBackward(TimeSpan.FromSeconds(10));
      } else if (pressedKey == SeekForwardKey) {
        _playbackQueueService.SeekForward(TimeSpan.FromSeconds(10));
      }
    }
    return true;
  }

  private void OnSetVolumeCommand(string command, string args) {
    var splitArgs = CommandService.GetArgs(args);
    if (splitArgs.Length == 0) {
      return;
    }

    if (!int.TryParse(splitArgs[0], out int volume) || volume < 0 || volume > 200) {
      Logging.Warning($"Invalid volume: {splitArgs[0]}");
      _mainWindow.DisplayError($"invalid volume: {splitArgs[0]} ([0-200] expected)");
      return;
    }

    _playbackQueueService.Volume = volume / 100f;
  }

  private void OnVolumeChanged(object? sender, float e) {
    SetLabelText(_volumeLabel, string.Format(Messages.VOLUME, (int)Math.Round(e * 100)));
  }

  private void OnPositionChanged(object? sender, TimeSpan e) {
    TimeSpan duration = _playbackQueueService.Duration;
    SetLabelText(_positionLabel, e.ToString("mm\\:ss"));
    SetLabelText(_durationLabel, duration.ToString("mm\\:ss"));

    float progress = duration > TimeSpan.Zero
        ? (float)Math.Round(e / duration, 2)
        : 0f;
    if (_progressBar.Fraction != progress) {
      _progressBar.Fraction = progress;
    }
  }

  private void OnSongChanged(object? sender, Song? song) {
    Logging.Information($"Song changed: {song?.Title ?? "(null)"}");
    if (song is null) {
      Reset();
      return;
    }

    SetLabelText(_songLabel, song.Title);
    SetLabelText(_artistLabel, song.Artist.Name);

    // Only bother downloading the album art if it has changed.
    if (!song.Album.Covers.Any()) {
      CancelAlbumArtLoad();
      _currentAlbumId = null;
      _albumArtView.ClearImage();
      _albumArtView.BorderStyle = LineStyle.Dashed;
    } else if (!string.Equals(_currentAlbumId, song.Album.Id, StringComparison.Ordinal)) {
      _ = LoadAlbumArtAsync(song);
    }
  }

  private async Task LoadAlbumArtAsync(Song song) {
    _currentAlbumId = song.Album.Id;
    var cts = new CancellationTokenSource();
    var oldCts = Interlocked.Exchange(ref _albumArtCancellationTokenSource, cts);
    oldCts?.Cancel();
    oldCts?.Dispose();
    CancellationToken token = cts.Token;

    try {
      var image = await _streamingClient.GetAlbumArtAsync(
          song.Album, (covers) => covers.OrderBy(c => c.Width).First(), token);
      if (token.IsCancellationRequested) {
        image.Dispose();
        return;
      }

      Logging.Debug($"Album art loaded: {song.Title}");
      _albumArtView.BorderStyle = LineStyle.None;
      _albumArtView.SetImage(image);
    } catch (OperationCanceledException) {
      Logging.Debug($"Album art load cancelled: {song.Title}");
    } catch (Exception ex) {
      if (ReferenceEquals(_albumArtCancellationTokenSource, cts)) {
        _currentAlbumId = null;
      }
      Logging.Error($"Failed to load album art for {song.Title}: {ex.Message}");
    } finally {
      if (ReferenceEquals(_albumArtCancellationTokenSource, cts)) {
        _albumArtCancellationTokenSource = null;
        cts.Dispose();
      }
    }
  }

  private void CancelAlbumArtLoad() {
    var oldCts = Interlocked.Exchange(ref _albumArtCancellationTokenSource, null);
    if (oldCts is not null) {
      oldCts.Cancel();
      oldCts.Dispose();
      _currentAlbumId = null;
    }
  }

  private static void SetLabelText(Label label, string text) {
    if (!string.Equals(label.Text, text, StringComparison.Ordinal)) {
      label.Text = text;
    }
  }

  private void Reset() {
    CancelAlbumArtLoad();
    _currentAlbumId = null;
    SetLabelText(_songLabel, Messages.NO_SONG);
    SetLabelText(_artistLabel, Messages.NO_ARTIST);
    SetLabelText(_positionLabel, "--:--");
    SetLabelText(_durationLabel, "--:--");
    _albumArtView.ClearImage();
    _albumArtView.BorderStyle = LineStyle.Dashed;
    SetLabelText(_volumeLabel, string.Format(Messages.VOLUME, (int)Math.Round(_playbackQueueService.Volume * 100)));
    if (_progressBar.Fraction != 0.0f) {
      _progressBar.Fraction = 0.0f;
    }
  }
}
