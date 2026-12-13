using Smoc.Services.Audio.SoundFlow;
using SoundFlow.Enums;
using SoundFlow.Interfaces;
using SoundFlow.Structs;

namespace Smoc.Tests.Services.Audio;

/// <summary>
/// Unit tests for position throttling, sample position conversion, and
/// <see cref="BufferedDecoderDataProvider"/> in <see cref="SoundFlowPlaybackService"/>.
/// </summary>
public class SoundFlowPlaybackServiceTest {
  private sealed class FakeSoundDecoder : ISoundDecoder {
    private readonly float[] _samples;
    private int _position;

    public bool IsDisposed { get; private set; }
    public int Length => _samples.Length;
    public SampleFormat SampleFormat => SampleFormat.F32;
    public int Channels { get; }
    public int SampleRate { get; }
    public int SeekCallCount { get; private set; }
    public int LastSeekOffset { get; private set; }
    public bool SeekReturnValue { get; set; } = true;

    public event EventHandler<EventArgs>? EndOfStreamReached;

    public FakeSoundDecoder(float[] samples, int channels = 2, int sampleRate = 48000) {
      _samples = samples;
      Channels = channels;
      SampleRate = sampleRate;
    }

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

    public bool Seek(int sampleOffset) {
      SeekCallCount++;
      LastSeekOffset = sampleOffset;
      _position = Math.Clamp(sampleOffset, 0, _samples.Length);
      return SeekReturnValue;
    }

    public void Dispose() {
      IsDisposed = true;
    }
  }

  private sealed class NonSeekableMemoryStream : MemoryStream {
    public NonSeekableMemoryStream(byte[] buffer) : base(buffer) { }
    public override bool CanSeek => false;
  }

  private static AudioFormat CreateStereo48KFormat() => new() {
    Format = SampleFormat.F32,
    Channels = 2,
    SampleRate = 48000,
    Layout = AudioFormat.GetLayoutFromChannels(2)
  };

  /// <summary>
  /// Verifies that the initial or post-seek position update always emits immediately.
  /// </summary>
  [Fact]
  public void ShouldEmitPosition_WhenUnset_ReturnsTrue() {
    Assert.True(SoundFlowPlaybackService.ShouldEmitPosition(TimeSpan.Zero, long.MinValue));
    Assert.True(SoundFlowPlaybackService.ShouldEmitPosition(TimeSpan.FromSeconds(12), long.MinValue));
  }

  /// <summary>
  /// Verifies that position deltas smaller than 250 ms forward or backward are suppressed.
  /// </summary>
  [Fact]
  public void ShouldEmitPosition_WhenDeltaUnder250Ms_ReturnsFalse() {
    long lastTicks = TimeSpan.FromSeconds(10).Ticks;

    Assert.False(SoundFlowPlaybackService.ShouldEmitPosition(TimeSpan.FromMilliseconds(10000), lastTicks));
    Assert.False(SoundFlowPlaybackService.ShouldEmitPosition(TimeSpan.FromMilliseconds(10249), lastTicks));
    Assert.False(SoundFlowPlaybackService.ShouldEmitPosition(TimeSpan.FromMilliseconds(9751), lastTicks));
  }

  /// <summary>
  /// Verifies that position deltas of at least 250 ms forward or backward emit.
  /// </summary>
  [Fact]
  public void ShouldEmitPosition_WhenDeltaAtOrOver250Ms_ReturnsTrue() {
    long lastTicks = TimeSpan.FromSeconds(10).Ticks;

    Assert.True(SoundFlowPlaybackService.ShouldEmitPosition(TimeSpan.FromMilliseconds(10250), lastTicks));
    Assert.True(SoundFlowPlaybackService.ShouldEmitPosition(TimeSpan.FromMilliseconds(10500), lastTicks));
    Assert.True(SoundFlowPlaybackService.ShouldEmitPosition(TimeSpan.FromMilliseconds(9750), lastTicks));
  }

  /// <summary>
  /// Verifies that <see cref="SoundFlowPlaybackService.SamplePositionToTimeSpan"/> converts
  /// interleaved sample positions accurately and guards against invalid inputs.
  /// </summary>
  [Fact]
  public void SamplePositionToTimeSpan_ValidAndEdgeCases_ReturnsExpectedTimeSpan() {
    Assert.Equal(TimeSpan.Zero, SoundFlowPlaybackService.SamplePositionToTimeSpan(0, 2, 48000));
    Assert.Equal(TimeSpan.Zero, SoundFlowPlaybackService.SamplePositionToTimeSpan(-100, 2, 48000));
    Assert.Equal(TimeSpan.Zero, SoundFlowPlaybackService.SamplePositionToTimeSpan(96000, 0, 48000));
    Assert.Equal(TimeSpan.Zero, SoundFlowPlaybackService.SamplePositionToTimeSpan(96000, 2, 0));
    Assert.Equal(TimeSpan.FromSeconds(1), SoundFlowPlaybackService.SamplePositionToTimeSpan(96000, 2, 48000));
    Assert.Equal(TimeSpan.FromSeconds(6000), SoundFlowPlaybackService.SamplePositionToTimeSpan(576000000, 2, 48000));
  }

  /// <summary>
  /// Verifies that <see cref="BufferedDecoderDataProvider.IsEbmlStream"/> detects EBML/WebM headers
  /// and preserves the stream's position.
  /// </summary>
  [Fact]
  public void IsEbmlStream_DetectsMagicHeaderAndRestoresPosition() {
    using var ebml = new MemoryStream([0x1A, 0x45, 0xDF, 0xA3, 0x01, 0x02]);
    ebml.Position = 3;
    Assert.True(BufferedDecoderDataProvider.IsEbmlStream(ebml));
    Assert.Equal(3, ebml.Position);

    using var nonEbml = new MemoryStream([0x00, 0x00, 0x00, 0x20, 0x66, 0x74]);
    Assert.False(BufferedDecoderDataProvider.IsEbmlStream(nonEbml));
    Assert.Equal(0, nonEbml.Position);

    using var tooShort = new MemoryStream([0x1A, 0x45, 0xDF]);
    Assert.False(BufferedDecoderDataProvider.IsEbmlStream(tooShort));

    using var nonSeekable = new NonSeekableMemoryStream([0x1A, 0x45, 0xDF, 0xA3]);
    Assert.False(BufferedDecoderDataProvider.IsEbmlStream(nonSeekable));
  }

  /// <summary>
  /// Verifies that <see cref="BufferedDecoderDataProvider.ResolveSampleLength"/> ignores overflowing
  /// or inflated FFmpeg decoder lengths on EBML/WebM streams and uses song metadata duration instead.
  /// </summary>
  [Fact]
  public void ResolveSampleLength_EbmlWebmOverflowOrInflatedLength_UsesExpectedDuration() {
    var format = CreateStereo48KFormat();

    // 3-minute WebM/Opus stream where FFmpegDecoder overflows Int32 negative (-1,089,767,926).
    int resolvedNegative = BufferedDecoderDataProvider.ResolveSampleLength(
      -1089767926, format, TimeSpan.FromSeconds(180), isEbmlContainer: true);
    Assert.Equal(17_280_000, resolvedNegative);

    // 10-second WebM/Opus stream where FFmpegDecoder returns ~434x inflated positive value.
    int resolvedInflated = BufferedDecoderDataProvider.ResolveSampleLength(
      416_833_334, format, TimeSpan.FromSeconds(10), isEbmlContainer: true);
    Assert.Equal(960_000, resolvedInflated);
  }

  /// <summary>
  /// Verifies that <see cref="BufferedDecoderDataProvider.ResolveSampleLength"/> prefers an accurate
  /// decoder length for non-EBML formats, and falls back to expected duration when wildly off.
  /// </summary>
  [Fact]
  public void ResolveSampleLength_NonEbml_PrefersAccurateDecoderOrFallsBackToMetadata() {
    var format = CreateStereo48KFormat();

    // Exact or near-match decoder length is preserved.
    int resolvedAccurate = BufferedDecoderDataProvider.ResolveSampleLength(
      17_282_048, format, TimeSpan.FromSeconds(180), isEbmlContainer: false);
    Assert.Equal(17_282_048, resolvedAccurate);

    // Decoder length valid when expected duration is unavailable.
    int resolvedNoMetadata = BufferedDecoderDataProvider.ResolveSampleLength(
      480_000, format, TimeSpan.Zero, isEbmlContainer: false);
    Assert.Equal(480_000, resolvedNoMetadata);

    // Mismatched decoder length far outside tolerance falls back to expected duration.
    int resolvedMismatched = BufferedDecoderDataProvider.ResolveSampleLength(
      100, format, TimeSpan.FromSeconds(180), isEbmlContainer: false);
    Assert.Equal(17_280_000, resolvedMismatched);

    // Unknown both yields 0.
    int resolvedUnknown = BufferedDecoderDataProvider.ResolveSampleLength(
      0, format, TimeSpan.Zero, isEbmlContainer: false);
    Assert.Equal(0, resolvedUnknown);
  }

  /// <summary>
  /// Verifies chunked decoding across chunk boundaries, <see cref="BufferedDecoderDataProvider.PositionChanged"/> events,
  /// and <see cref="BufferedDecoderDataProvider.EndOfStreamReached"/> notifications in <see cref="BufferedDecoderDataProvider"/>.
  /// </summary>
  [Fact]
  public void BufferedDecoderDataProvider_ReadsAcrossChunksAndSignalsEndOfStream() {
    float[] samples = Enumerable.Range(0, 10).Select(i => (float)i).ToArray();
    var decoder = new FakeSoundDecoder(samples);
    using var stream = new MemoryStream([1, 2, 3]);
    using var provider = new BufferedDecoderDataProvider(
      decoder, stream, CreateStereo48KFormat(), length: samples.Length, chunkSizeSamples: 4);

    Assert.Equal(samples.Length, provider.Length);
    Assert.True(provider.CanSeek);
    Assert.Equal(48000, provider.SampleRate);

    var positions = new List<int>();
    int eosCount = 0;
    provider.PositionChanged += (_, e) => positions.Add(e.NewPosition);
    provider.EndOfStreamReached += (_, _) => eosCount++;

    float[] out1 = new float[6];
    int read1 = provider.ReadBytes(out1);
    Assert.Equal(6, read1);
    Assert.Equal(new float[] { 0, 1, 2, 3, 4, 5 }, out1);
    Assert.Equal(6, provider.Position);
    Assert.Equal([6], positions);
    Assert.Equal(0, eosCount);

    float[] out2 = new float[6];
    int read2 = provider.ReadBytes(out2);
    Assert.Equal(4, read2);
    Assert.Equal(new float[] { 6, 7, 8, 9 }, out2[..4]);
    Assert.Equal(10, provider.Position);
    Assert.Equal([6, 10], positions);
    Assert.Equal(1, eosCount);

    int read3 = provider.ReadBytes(out2);
    Assert.Equal(0, read3);
    Assert.Equal(2, eosCount);
  }

  /// <summary>
  /// Verifies that <see cref="BufferedDecoderDataProvider.Seek"/> clamps offsets, repositions the decoder,
  /// and emits <see cref="BufferedDecoderDataProvider.PositionChanged"/>.
  /// </summary>
  [Fact]
  public void BufferedDecoderDataProvider_Seek_RepositionsAndEmitsPosition() {
    float[] samples = Enumerable.Range(0, 12).Select(i => (float)i).ToArray();
    var decoder = new FakeSoundDecoder(samples);
    using var stream = new MemoryStream([1, 2, 3]);
    using var provider = new BufferedDecoderDataProvider(
      decoder, stream, CreateStereo48KFormat(), length: samples.Length, chunkSizeSamples: 4);

    int? notifiedPosition = null;
    provider.PositionChanged += (_, e) => notifiedPosition = e.NewPosition;

    provider.Seek(8);
    Assert.Equal(1, decoder.SeekCallCount);
    Assert.Equal(8, decoder.LastSeekOffset);
    Assert.Equal(8, provider.Position);
    Assert.Equal(8, notifiedPosition);

    float[] readBuf = new float[4];
    int read = provider.ReadBytes(readBuf);
    Assert.Equal(4, read);
    Assert.Equal(new float[] { 8, 9, 10, 11 }, readBuf);
  }

  /// <summary>
  /// Verifies that <see cref="BufferedDecoderDataProvider.Dispose"/> disposes owned resources,
  /// detaches event handlers, and prevents subsequent reads or seeks.
  /// </summary>
  [Fact]
  public void BufferedDecoderDataProvider_Dispose_ReleasesResourcesAndRejectsSeek() {
    float[] samples = [1f, 2f, 3f, 4f];
    var decoder = new FakeSoundDecoder(samples);
    var stream = new MemoryStream([1, 2, 3]);
    var provider = new BufferedDecoderDataProvider(
      decoder, stream, CreateStereo48KFormat(), length: samples.Length, chunkSizeSamples: 4);

    int eventCalls = 0;
    provider.PositionChanged += (_, _) => eventCalls++;

    provider.Dispose();
    provider.Dispose(); // Idempotent

    Assert.True(provider.IsDisposed);
    Assert.True(decoder.IsDisposed);
    Assert.False(stream.CanRead);
    Assert.Equal(0, provider.ReadBytes(new float[4]));
    Assert.Equal(0, eventCalls);
    Assert.Throws<ObjectDisposedException>(() => provider.Seek(0));
  }
}
