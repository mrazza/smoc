using System.Diagnostics;
using Smoc.Streaming;
using SoundFlow.Abstracts.Devices;
using SoundFlow.Backends.MiniAudio;
using SoundFlow.Components;
using SoundFlow.Interfaces;
using SoundFlow.Structs;
using SoundFlow.Visualization;
using Terminal.Gui.App;
using SoundFlowPlaybackState = SoundFlow.Enums.PlaybackState;

namespace Smoc.Services.Audio.SoundFlow;

/// <summary>
/// Implementation of <see cref="IPlaybackService"/> using SoundFlow.
/// </summary>
public sealed class SoundFlowPlaybackService : IPlaybackService {
  internal static readonly TimeSpan PositionUpdateInterval = TimeSpan.FromMilliseconds(250);

  private AudioPlaybackDevice _playbackDevice;
  private readonly AudioFormat _audioFormat;
  private readonly ISoundDataProvider _streamDataProvider;
  private readonly SoundPlayer _soundPlayer;
  private readonly Song _song;
  private readonly SpectrumAnalyzer? _spectrumAnalyzer;
  private float[] _cachedSpectrumData = [];
  private readonly object _spectrumLock = new();
  private readonly object _mixerLock = new();
  private bool _isAddedToMixer;
  private readonly Action<SoundFlowPlaybackService>? _onDispose;
  private long _lastEmittedPositionTicks = long.MinValue;
  private readonly EventHandler<PositionChangedEventArgs> _providerPositionChangedHandler;
  private readonly EventHandler<EventArgs> _playerPlaybackEndedHandler;
  private volatile bool _isDisposed;

  /// <inheritdoc/>
  public event EventHandler? SongEnded;

  /// <inheritdoc/>
  public event EventHandler<TimeSpan>? PositionChanged;

  /// <inheritdoc/>
  public event EventHandler<PlaybackState>? PlaybackStateChanged;

  /// <inheritdoc/>
  public TimeSpan Duration {
    get {
      var duration = _soundPlayer.Duration;
      if (float.IsNaN(duration) || float.IsInfinity(duration) || duration < 0) {
        return TimeSpan.Zero;
      }
      return TimeSpan.FromSeconds(duration);
    }
  }

  /// <inheritdoc/>
  public TimeSpan CurrentTime {
    get {
      if (_streamDataProvider.Length <= 0 && _audioFormat.Channels > 0 && _audioFormat.SampleRate > 0) {
        return SamplePositionToTimeSpan(_streamDataProvider.Position, _audioFormat.Channels, _audioFormat.SampleRate);
      }

      var time = _soundPlayer.Time;
      if (float.IsNaN(time) || float.IsInfinity(time) || time < 0) {
        return TimeSpan.Zero;
      }
      return TimeSpan.FromSeconds(time);
    }
  }

  /// <inheritdoc/>
  public float[] SpectrumData {
    get {
      if (_spectrumAnalyzer == null) {
        return [];
      }
      float[] raw = _spectrumAnalyzer.SpectrumData;
      if (raw == null || raw.Length == 0) {
        return [];
      }

      float gain;
      lock (_mixerLock) {
        gain = !_playbackDevice.IsDisposed ? _playbackDevice.MasterMixer.Volume : 1.0f;
      }
      lock (_spectrumLock) {
        if (_cachedSpectrumData.Length != raw.Length) {
          _cachedSpectrumData = new float[raw.Length];
        }
        for (int i = 0; i < raw.Length; i++) {
          _cachedSpectrumData[i] = raw[i] * gain;
        }
        return _cachedSpectrumData;
      }
    }
  }

  /// <inheritdoc/>
  public bool IsSpectrumActive {
    get => _spectrumAnalyzer?.Enabled ?? false;
    set {
      _spectrumAnalyzer?.Enabled = value;
    }
  }

  /// <inheritdoc/>
  public float Progress {
    get {
      var time = _soundPlayer.Time;
      var duration = _soundPlayer.Duration;
      if (duration <= 0 || float.IsNaN(duration) || float.IsInfinity(duration) ||
          time <= 0 || float.IsNaN(time) || float.IsInfinity(time)) {
        return 0f;
      }
      return Math.Clamp(time / duration, 0f, 1f);
    }
  }

  /// <inheritdoc/>
  public Song Song => _song;

  /// <inheritdoc/>
  public PlaybackState PlaybackState => _soundPlayer.State switch {
    SoundFlowPlaybackState.Playing => PlaybackState.Playing,
    SoundFlowPlaybackState.Paused => PlaybackState.Paused,
    SoundFlowPlaybackState.Stopped => PlaybackState.Stopped,
    _ => throw new UnreachableException("Unknown playback state: " + _soundPlayer.State)
  };

  /// <summary>
  /// Creates a new instance of <see cref="SoundFlowPlaybackService"/>.
  /// </summary>
  /// <param name="audioEngine">The audio engine to use.</param>
  /// <param name="playbackDevice">The playback device to use.</param>
  /// <param name="song">The song to play.</param>
  /// <param name="dataProvider">The audio data provider supplying decoded samples for playback.</param>
  /// <param name="audioFormat">The format of the audio.</param>
  /// <param name="trackGain">The normalized track gain multiplier.</param>
  /// <param name="onDispose">Optional callback invoked upon disposal.</param>
  public SoundFlowPlaybackService(
    MiniAudioEngine audioEngine,
    AudioPlaybackDevice playbackDevice,
    Song song,
    ISoundDataProvider dataProvider,
    AudioFormat audioFormat,
    float trackGain = 1.0f,
    Action<SoundFlowPlaybackService>? onDispose = null) {
    ArgumentNullException.ThrowIfNull(dataProvider);

    _playbackDevice = playbackDevice;
    _song = song;
    _audioFormat = audioFormat;
    _onDispose = onDispose;

    _streamDataProvider = dataProvider;
    _soundPlayer = new SoundPlayer(audioEngine, audioFormat, _streamDataProvider);
    _soundPlayer.Volume = trackGain;

    try {
      _spectrumAnalyzer = new SpectrumAnalyzer(audioFormat, fftSize: 1024) {
        Enabled = false
      };
      _soundPlayer.AddAnalyzer(_spectrumAnalyzer);
    } catch (Exception ex) {
      Logging.Warning($"Failed to initialize spectrum analyzer: {ex.Message}");
    }

    _providerPositionChangedHandler = OnProviderPositionChanged;
    _playerPlaybackEndedHandler = OnPlayerPlaybackEnded;
    _streamDataProvider.PositionChanged += _providerPositionChangedHandler;
    _soundPlayer.PlaybackEnded += _playerPlaybackEndedHandler;
  }

  /// <summary>
  /// Converts an interleaved sample offset to a playback <see cref="TimeSpan"/>.
  /// </summary>
  /// <param name="samplePosition">The sample offset across all channels.</param>
  /// <param name="channels">The number of audio channels.</param>
  /// <param name="sampleRate">The sample rate in Hz.</param>
  /// <returns>The corresponding playback position.</returns>
  internal static TimeSpan SamplePositionToTimeSpan(int samplePosition, int channels, int sampleRate) {
    if (samplePosition <= 0 || channels <= 0 || sampleRate <= 0) {
      return TimeSpan.Zero;
    }
    return TimeSpan.FromSeconds((double)samplePosition / (channels * (double)sampleRate));
  }

  /// <summary>
  /// Determines whether a position update should be emitted given the previous emitted position in ticks.
  /// </summary>
  /// <param name="currentTime">The current playback position.</param>
  /// <param name="lastEmittedPositionTicks">The previously emitted position in ticks, or <see cref="long.MinValue"/> if unset.</param>
  /// <returns><c>true</c> if the event should be emitted; otherwise <c>false</c>.</returns>
  internal static bool ShouldEmitPosition(TimeSpan currentTime, long lastEmittedPositionTicks) {
    return lastEmittedPositionTicks == long.MinValue ||
      Math.Abs(currentTime.Ticks - lastEmittedPositionTicks) >= PositionUpdateInterval.Ticks;
  }

  private void OnProviderPositionChanged(object? sender, PositionChangedEventArgs args) {
    if (_isDisposed) {
      return;
    }
    var currentTime = _audioFormat.Channels > 0 && _audioFormat.SampleRate > 0
      ? SamplePositionToTimeSpan(args.NewPosition, _audioFormat.Channels, _audioFormat.SampleRate)
      : CurrentTime;
    long lastTicks = Interlocked.Read(ref _lastEmittedPositionTicks);
    if (ShouldEmitPosition(currentTime, lastTicks)) {
      Interlocked.Exchange(ref _lastEmittedPositionTicks, currentTime.Ticks);
      PositionChanged?.Invoke(this, currentTime);
    }
  }

  private void OnPlayerPlaybackEnded(object? sender, EventArgs args) {
    if (_isDisposed) {
      return;
    }
    SongEnded?.Invoke(this, EventArgs.Empty);
  }

  /// <summary>
  /// Switches the audio playback device used by this service.
  /// </summary>
  /// <param name="newDevice">The new audio playback device.</param>
  internal void SwitchPlaybackDevice(AudioPlaybackDevice newDevice) {
    lock (_mixerLock) {
      if (_isDisposed) {
        return;
      }
      if (_isAddedToMixer && !_playbackDevice.IsDisposed) {
        _playbackDevice.MasterMixer.RemoveComponent(_soundPlayer);
      }
      _playbackDevice = newDevice;
      if (_isAddedToMixer && !_playbackDevice.IsDisposed) {
        _playbackDevice.MasterMixer.AddComponent(_soundPlayer);
      }
    }
  }

  /// <inheritdoc/>
  public void Play() {
    if (PlaybackState == PlaybackState.Playing) {
      return;
    }

    lock (_mixerLock) {
      if (_isDisposed) {
        return;
      }
      if (!_isAddedToMixer && !_playbackDevice.IsDisposed) {
        _playbackDevice.MasterMixer.AddComponent(_soundPlayer);
        _isAddedToMixer = true;
      }
    }

    Logging.Debug("Playing stream...");
    _soundPlayer.Play();
    PlaybackStateChanged?.Invoke(this, PlaybackState.Playing);
  }

  /// <inheritdoc/>
  public void Pause() {
    if (PlaybackState == PlaybackState.Paused) {
      return;
    }

    Logging.Debug("Pausing stream...");
    _soundPlayer.Pause();
    PlaybackStateChanged?.Invoke(this, PlaybackState.Paused);
  }

  /// <inheritdoc/>
  public void Stop() {
    if (PlaybackState == PlaybackState.Stopped) {
      return;
    }

    Logging.Debug("Stopping stream...");
    _soundPlayer.Stop();
    PlaybackStateChanged?.Invoke(this, PlaybackState.Stopped);
  }

  /// <inheritdoc/>
  public void Seek(TimeSpan position) {
    Interlocked.Exchange(ref _lastEmittedPositionTicks, long.MinValue);
    bool sought = _soundPlayer.Seek(position);
    var targetPosition = sought ? CurrentTime : position;
    if (Interlocked.CompareExchange(ref _lastEmittedPositionTicks, targetPosition.Ticks, long.MinValue) == long.MinValue) {
      PositionChanged?.Invoke(this, targetPosition);
    }
  }

  /// <inheritdoc/>
  public void Dispose() {
    lock (_mixerLock) {
      if (_isDisposed) {
        return;
      }
      _isDisposed = true;
      if (_isAddedToMixer && !_playbackDevice.IsDisposed) {
        _playbackDevice.MasterMixer.RemoveComponent(_soundPlayer);
        _isAddedToMixer = false;
      }
    }
    _onDispose?.Invoke(this);
    _streamDataProvider.PositionChanged -= _providerPositionChangedHandler;
    _soundPlayer.PlaybackEnded -= _playerPlaybackEndedHandler;
    if (_spectrumAnalyzer != null) {
      _soundPlayer.RemoveAnalyzer(_spectrumAnalyzer);
    }
    _soundPlayer.Dispose();
    (_streamDataProvider as IDisposable)?.Dispose();
  }
}
