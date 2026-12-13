using smoc.Tests.Fakes;
using smoc.Tests.TestInfra;
using Smoc.Services.Audio.SoundFlow;
using SoundFlow.Enums;
using SoundFlow.Structs;

namespace Smoc.Tests.Services.Audio;

/// <summary>
/// Unit tests for position throttling, sample position conversion, and
/// <see cref="BufferedDecoderDataProvider"/> in <see cref="SoundFlowPlaybackService"/>.
/// </summary>
public class SoundFlowPlaybackServiceTest {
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
  /// Verifies that <see cref="BufferedDecoderDataProvider"/> ignores overflowing or inflated
  /// decoder lengths on EBML/WebM streams, falls back to the expected duration,
  /// and restores the stream's position after inspecting the header.
  /// </summary>
  [Fact]
  public void BufferedDecoderDataProvider_EbmlWebmOverflowOrInflatedLength_UsesExpectedDurationAndRestoresPosition() {
    var format = CreateStereo48KFormat();

    // 3-minute WebM/Opus stream where FFmpegDecoder overflows Int32 negative (-1,089,767,926).
    using var ebmlNegative = new MemoryStream([0x1A, 0x45, 0xDF, 0xA3, 0x01, 0x02]);
    ebmlNegative.Position = 3;
    var decoderNegative = new FakeSoundDecoder([], reportedLength: -1089767926);
    using var providerNegative = new BufferedDecoderDataProvider(
      decoderNegative, ebmlNegative, format, expectedDuration: TimeSpan.FromSeconds(180));
    Assert.Equal(3, ebmlNegative.Position);
    Assert.Equal(17_280_000, providerNegative.Length);
    Assert.Equal(TimeSpan.FromSeconds(180), providerNegative.FormatInfo?.Duration);

    // 10-second WebM/Opus stream where FFmpegDecoder returns ~434x inflated positive value.
    using var ebmlInflated = new MemoryStream([0x1A, 0x45, 0xDF, 0xA3, 0x01, 0x02]);
    var decoderInflated = new FakeSoundDecoder([], reportedLength: 416_833_334);
    using var providerInflated = new BufferedDecoderDataProvider(
      decoderInflated, ebmlInflated, format, expectedDuration: TimeSpan.FromSeconds(10));
    Assert.Equal(960_000, providerInflated.Length);
    Assert.Equal(TimeSpan.FromSeconds(10), providerInflated.FormatInfo?.Duration);
  }

  /// <summary>
  /// Verifies that <see cref="BufferedDecoderDataProvider"/> prefers accurate decoder lengths
  /// for non-EBML (and short/non-seekable) streams, and falls back to expected duration when wildly off.
  /// </summary>
  [Fact]
  public void BufferedDecoderDataProvider_NonEbml_PrefersAccurateDecoderOrFallsBackToMetadata() {
    var format = CreateStereo48KFormat();

    // Exact or near-match decoder length is preserved.
    using var nonEbml = new MemoryStream([0x00, 0x00, 0x00, 0x20, 0x66, 0x74]);
    nonEbml.Position = 2;
    using var providerAccurate = new BufferedDecoderDataProvider(
      new FakeSoundDecoder([], reportedLength: 17_282_048), nonEbml, format, expectedDuration: TimeSpan.FromSeconds(180));
    Assert.Equal(2, nonEbml.Position);
    Assert.Equal(17_282_048, providerAccurate.Length);

    // Decoder length used directly when expected duration is unavailable.
    using var tooShort = new MemoryStream([0x1A, 0x45, 0xDF]);
    using var providerNoMetadata = new BufferedDecoderDataProvider(
      new FakeSoundDecoder([], reportedLength: 480_000), tooShort, format);
    Assert.Equal(480_000, providerNoMetadata.Length);

    // Mismatched decoder length far outside tolerance falls back to expected duration.
    using var nonSeekable = new NonSeekableStream([0x1A, 0x45, 0xDF, 0xA3]);
    using var providerMismatched = new BufferedDecoderDataProvider(
      new FakeSoundDecoder([], reportedLength: 100), nonSeekable, format, expectedDuration: TimeSpan.FromSeconds(180));
    Assert.False(providerMismatched.CanSeek);
    Assert.Equal(17_280_000, providerMismatched.Length);

    // Unknown both yields 0.
    using var emptyStream = new MemoryStream([0x00]);
    using var providerUnknown = new BufferedDecoderDataProvider(
      new FakeSoundDecoder([], reportedLength: 0), emptyStream, format);
    Assert.Equal(0, providerUnknown.Length);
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
      decoder, stream, CreateStereo48KFormat(), chunkSizeSamples: 4);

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
      decoder, stream, CreateStereo48KFormat(), chunkSizeSamples: 4);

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
      decoder, stream, CreateStereo48KFormat(), chunkSizeSamples: 4);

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
