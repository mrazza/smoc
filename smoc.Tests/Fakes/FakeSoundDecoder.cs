using SoundFlow.Enums;
using SoundFlow.Interfaces;

namespace smoc.Tests.Fakes;

/// <summary>
/// A fake <see cref="ISoundDecoder"/> backed by an in-memory sample buffer for testing.
/// </summary>
public sealed class FakeSoundDecoder : ISoundDecoder {
  private readonly float[] _samples;
  private readonly int? _reportedLength;
  private int _position;

  /// <inheritdoc/>
  public bool IsDisposed { get; private set; }

  /// <inheritdoc/>
  public int Length => _reportedLength ?? _samples.Length;

  /// <inheritdoc/>
  public SampleFormat SampleFormat => SampleFormat.F32;

  /// <inheritdoc/>
  public int Channels { get; }

  /// <inheritdoc/>
  public int SampleRate { get; }

  /// <summary>
  /// Gets the number of times <see cref="Seek"/> has been called.
  /// </summary>
  public int SeekCallCount { get; private set; }

  /// <summary>
  /// Gets the sample offset passed to the most recent <see cref="Seek"/> call.
  /// </summary>
  public int LastSeekOffset { get; private set; }

  /// <summary>
  /// Gets or sets the value returned by <see cref="Seek"/>.
  /// </summary>
  public bool SeekReturnValue { get; set; } = true;

  /// <inheritdoc/>
  public event EventHandler<EventArgs>? EndOfStreamReached;

  /// <summary>
  /// Initializes a new instance of the <see cref="FakeSoundDecoder"/> class.
  /// </summary>
  /// <param name="samples">The interleaved PCM samples returned by <see cref="Decode"/>.</param>
  /// <param name="channels">The number of audio channels.</param>
  /// <param name="sampleRate">The sample rate in Hz.</param>
  /// <param name="reportedLength">Optional override for <see cref="Length"/> to simulate container metadata edge cases.</param>
  public FakeSoundDecoder(float[] samples, int channels = 2, int sampleRate = 48000, int? reportedLength = null) {
    _samples = samples;
    Channels = channels;
    SampleRate = sampleRate;
    _reportedLength = reportedLength;
  }

  /// <inheritdoc/>
  public int Decode(Span<float> buffer) {
    if (IsDisposed || _position >= _samples.Length) {
      return 0;
    }

    int toCopy = Math.Min(buffer.Length, _samples.Length - _position);
    _samples.AsSpan(_position, toCopy).CopyTo(buffer);
    _position += toCopy;
    if (_position >= _samples.Length) {
      EndOfStreamReached?.Invoke(this, EventArgs.Empty);
    }
    return toCopy;
  }

  /// <inheritdoc/>
  public bool Seek(int sampleOffset) {
    SeekCallCount++;
    LastSeekOffset = sampleOffset;
    _position = Math.Clamp(sampleOffset, 0, _samples.Length);
    return SeekReturnValue;
  }

  /// <inheritdoc/>
  public void Dispose() {
    IsDisposed = true;
  }
}
