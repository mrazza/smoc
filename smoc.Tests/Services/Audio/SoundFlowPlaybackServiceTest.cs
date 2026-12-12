using Smoc.Services.Audio.SoundFlow;

namespace Smoc.Tests.Services.Audio;

/// <summary>
/// Unit tests for position throttling and sample position conversion in
/// <see cref="SoundFlowPlaybackService"/>.
/// </summary>
public class SoundFlowPlaybackServiceTest {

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
}
