using SoundFlow.Enums;
using SoundFlow.Interfaces;
using SoundFlow.Metadata.Models;
using SoundFlow.Structs;

namespace Smoc.Services.Audio.SoundFlow;

/// <summary>
/// Streams decoded PCM samples in bounded chunks from an <see cref="ISoundDecoder"/> while
/// avoiding Large Object Heap allocations and broken native length estimates (such as WebM/Opus).
/// </summary>
internal sealed class BufferedDecoderDataProvider : ISoundDataProvider, IDisposable {
  /// <summary>
  /// Default decode buffer size in interleaved samples (64 KB as <see cref="float"/>[], below the LOH threshold).
  /// </summary>
  internal const int DefaultChunkSizeSamples = 16384;

  private static ReadOnlySpan<byte> EbmlMagicBytes => [0x1A, 0x45, 0xDF, 0xA3];

  private readonly ISoundDecoder _decoder;
  private readonly Stream _stream;
  private readonly float[] _buffer;
  private readonly object _lock = new();
  private int _bufferOffset;
  private int _bufferCount;
  private int _samplePosition;
  private bool _isEndOfStream;
  private bool _isDisposed;

  /// <inheritdoc/>
  public int Position {
    get {
      lock (_lock) {
        return _samplePosition;
      }
    }
  }

  /// <inheritdoc/>
  public int Length { get; }

  /// <inheritdoc/>
  public bool CanSeek { get; }

  /// <inheritdoc/>
  public SampleFormat SampleFormat { get; }

  /// <inheritdoc/>
  public int SampleRate { get; }

  /// <inheritdoc/>
  public bool IsDisposed {
    get {
      lock (_lock) {
        return _isDisposed;
      }
    }
  }

  /// <inheritdoc/>
  public SoundFormatInfo? FormatInfo { get; }

  /// <inheritdoc/>
  public event EventHandler<EventArgs>? EndOfStreamReached;

  /// <inheritdoc/>
  public event EventHandler<PositionChangedEventArgs>? PositionChanged;

  /// <summary>
  /// Creates a new <see cref="BufferedDecoderDataProvider"/> owning <paramref name="decoder"/> and <paramref name="stream"/>.
  /// </summary>
  /// <param name="decoder">The initialized audio decoder.</param>
  /// <param name="stream">The backing audio stream.</param>
  /// <param name="format">The decoded audio format.</param>
  /// <param name="length">The resolved total sample count across all channels.</param>
  /// <param name="chunkSizeSamples">The decode buffer size in interleaved samples.</param>
  public BufferedDecoderDataProvider(
    ISoundDecoder decoder,
    Stream stream,
    AudioFormat format,
    int length,
    int chunkSizeSamples = DefaultChunkSizeSamples) {
    ArgumentNullException.ThrowIfNull(decoder);
    ArgumentNullException.ThrowIfNull(stream);
    ArgumentOutOfRangeException.ThrowIfNegativeOrZero(chunkSizeSamples);

    _decoder = decoder;
    _stream = stream;

    int channels = Math.Max(1, format.Channels);
    int alignedChunkSize = Math.Max(channels, (chunkSizeSamples / channels) * channels);
    _buffer = new float[alignedChunkSize];

    Length = Math.Max(0, length);
    CanSeek = stream.CanSeek;
    SampleFormat = format.Format;
    SampleRate = format.SampleRate;

    long samplesPerSecond = (long)format.SampleRate * channels;
    TimeSpan duration = samplesPerSecond > 0 && Length > 0
      ? TimeSpan.FromSeconds((double)Length / samplesPerSecond)
      : TimeSpan.Zero;
    FormatInfo = new SoundFormatInfo {
      ChannelCount = format.Channels,
      SampleRate = format.SampleRate,
      Duration = duration,
    };

    // Pre-fill the first chunk at construction so playback starts without decoding delay.
    FillBufferLocked();
  }

  /// <summary>
  /// Checks whether a seekable stream starts with an EBML/Matroska/WebM header and restores its position.
  /// </summary>
  /// <param name="stream">The audio stream to inspect.</param>
  /// <returns><c>true</c> if the stream starts with the 4-byte EBML signature; otherwise <c>false</c>.</returns>
  internal static bool IsEbmlStream(Stream stream) {
    ArgumentNullException.ThrowIfNull(stream);
    if (!stream.CanSeek) {
      return false;
    }

    long originalPosition = stream.Position;
    try {
      stream.Seek(0, SeekOrigin.Begin);
      Span<byte> header = stackalloc byte[4];
      int bytesRead = 0;
      while (bytesRead < header.Length) {
        int read = stream.Read(header.Slice(bytesRead));
        if (read == 0) {
          break;
        }
        bytesRead += read;
      }
      return bytesRead == header.Length && header.SequenceEqual(EbmlMagicBytes);
    } finally {
      stream.Seek(originalPosition, SeekOrigin.Begin);
    }
  }

  /// <summary>
  /// Resolves a reliable total interleaved sample count from the native decoder length and track metadata.
  /// </summary>
  /// <param name="decoderLength">The length reported by <see cref="ISoundDecoder.Length"/>.</param>
  /// <param name="format">The audio format (sample rate and channel count).</param>
  /// <param name="expectedDuration">The track duration reported by the streaming service metadata.</param>
  /// <param name="isEbmlContainer">Whether the stream is an EBML/Matroska/WebM container, whose FFmpeg length estimate overflows.</param>
  /// <returns>The resolved sample count, or <c>0</c> if unknown.</returns>
  internal static int ResolveSampleLength(
    int decoderLength,
    AudioFormat format,
    TimeSpan expectedDuration,
    bool isEbmlContainer) {
    long samplesPerSecond = (long)format.SampleRate * format.Channels;
    if (samplesPerSecond <= 0) {
      return Math.Max(0, decoderLength);
    }

    int expectedSamples = expectedDuration > TimeSpan.Zero
      ? (int)Math.Clamp(Math.Round(expectedDuration.TotalSeconds * samplesPerSecond), 0, int.MaxValue)
      : 0;

    // SoundFlow.Codecs.FFMpeg miscalculates PCM frame length on WebM/Matroska containers, overflowing Int32.
    if (decoderLength > 0 && !isEbmlContainer) {
      if (expectedDuration <= TimeSpan.Zero) {
        return decoderLength;
      }

      double decoderSeconds = (double)decoderLength / samplesPerSecond;
      double toleranceSeconds = Math.Max(10.0, expectedDuration.TotalSeconds * 0.10);
      if (Math.Abs(decoderSeconds - expectedDuration.TotalSeconds) <= toleranceSeconds) {
        return decoderLength;
      }
    }

    if (expectedSamples > 0) {
      return expectedSamples;
    }

    return decoderLength > 0 && !isEbmlContainer ? decoderLength : 0;
  }

  /// <inheritdoc/>
  public int ReadBytes(Span<float> buffer) {
    int totalRead = 0;
    int updatedPosition;
    bool fireEos = false;
    EventHandler<PositionChangedEventArgs>? positionChanged;
    EventHandler<EventArgs>? endOfStreamReached;

    lock (_lock) {
      if (_isDisposed) {
        return 0;
      }

      while (totalRead < buffer.Length) {
        if (_bufferOffset >= _bufferCount) {
          if (_isEndOfStream) {
            fireEos = true;
            break;
          }

          FillBufferLocked();
          if (_bufferOffset >= _bufferCount) {
            _isEndOfStream = true;
            fireEos = true;
            break;
          }
        }

        int available = _bufferCount - _bufferOffset;
        int toCopy = Math.Min(buffer.Length - totalRead, available);
        _buffer.AsSpan(_bufferOffset, toCopy).CopyTo(buffer.Slice(totalRead));
        _bufferOffset += toCopy;
        totalRead += toCopy;
      }

      _samplePosition += totalRead;
      updatedPosition = _samplePosition;
      positionChanged = PositionChanged;
      endOfStreamReached = EndOfStreamReached;
    }

    if (totalRead > 0) {
      positionChanged?.Invoke(this, new PositionChangedEventArgs(updatedPosition));
    }

    if (fireEos) {
      endOfStreamReached?.Invoke(this, EventArgs.Empty);
    }

    return totalRead;
  }

  /// <inheritdoc/>
  public void Seek(int sampleOffset) {
    int updatedPosition;
    EventHandler<PositionChangedEventArgs>? positionChanged;

    lock (_lock) {
      ObjectDisposedException.ThrowIf(_isDisposed, this);
      if (!CanSeek) {
        throw new NotSupportedException("Seeking is not supported on the underlying stream or decoder.");
      }

      sampleOffset = Length > 0
        ? Math.Clamp(sampleOffset, 0, Length)
        : Math.Max(0, sampleOffset);

      _decoder.Seek(sampleOffset);
      _bufferOffset = 0;
      _bufferCount = 0;
      _isEndOfStream = false;
      _samplePosition = sampleOffset;
      updatedPosition = sampleOffset;
      FillBufferLocked();
      positionChanged = PositionChanged;
    }

    positionChanged?.Invoke(this, new PositionChangedEventArgs(updatedPosition));
  }

  /// <inheritdoc/>
  public void Dispose() {
    lock (_lock) {
      if (_isDisposed) {
        return;
      }

      _isDisposed = true;
      PositionChanged = null;
      EndOfStreamReached = null;
      _bufferOffset = 0;
      _bufferCount = 0;
      _decoder.Dispose();
      _stream.Dispose();
    }
  }

  private void FillBufferLocked() {
    if (_isDisposed || _isEndOfStream) {
      return;
    }

    _bufferOffset = 0;
    _bufferCount = _decoder.Decode(_buffer);
    if (_bufferCount <= 0) {
      _bufferCount = 0;
      _isEndOfStream = true;
    }
  }
}
