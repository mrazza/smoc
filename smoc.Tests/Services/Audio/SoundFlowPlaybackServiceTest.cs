using Smoc.Services.Audio.SoundFlow;

namespace Smoc.Tests.Services.Audio;

/// <summary>
/// Unit tests for <see cref="PositionChangedThrottle"/> and sample position conversion in
/// <see cref="SoundFlowPlaybackService"/>.
/// </summary>
public class SoundFlowPlaybackServiceTest {

  /// <summary>
  /// Deterministic <see cref="TimeProvider"/> for testing time-based throttling without sleeps.
  /// </summary>
  private sealed class FakeTimeProvider : TimeProvider {
    private long _timestampTicks;

    /// <summary>
    /// Gets the frequency of timestamps in ticks per second.
    /// </summary>
    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    /// <summary>
    /// Returns the current simulated timestamp.
    /// </summary>
    public override long GetTimestamp() => _timestampTicks;

    /// <summary>
    /// Advances the simulated clock by <paramref name="delta"/>.
    /// </summary>
    /// <param name="delta">The duration to advance.</param>
    public void Advance(TimeSpan delta) {
      _timestampTicks += delta.Ticks;
    }
  }

  /// <summary>
  /// Verifies that the first position update always emits immediately.
  /// </summary>
  [Fact]
  public void PositionThrottle_FirstUpdate_EmitsImmediately() {
    var timeProvider = new FakeTimeProvider();
    var throttle = new PositionChangedThrottle(timeProvider);

    Assert.False(throttle.HasEmitted);
    Assert.True(throttle.ShouldEmit(TimeSpan.Zero));
    Assert.True(throttle.HasEmitted);
  }

  /// <summary>
  /// Verifies that rapid updates within the same whole second and under 250 ms are suppressed.
  /// </summary>
  [Fact]
  public void PositionThrottle_RapidSameSecondSub250MsUpdates_AreSuppressed() {
    var timeProvider = new FakeTimeProvider();
    var throttle = new PositionChangedThrottle(timeProvider);

    Assert.True(throttle.ShouldEmit(TimeSpan.FromMilliseconds(50)));

    timeProvider.Advance(TimeSpan.FromMilliseconds(50));
    Assert.False(throttle.ShouldEmit(TimeSpan.FromMilliseconds(100)));

    timeProvider.Advance(TimeSpan.FromMilliseconds(100));
    Assert.False(throttle.ShouldEmit(TimeSpan.FromMilliseconds(200)));

    timeProvider.Advance(TimeSpan.FromMilliseconds(99));
    Assert.False(throttle.ShouldEmit(TimeSpan.FromMilliseconds(999)));
  }

  /// <summary>
  /// Verifies that an update within the same whole second emits once 250 ms has elapsed since the last emission.
  /// </summary>
  [Fact]
  public void PositionThrottle_SameSecondAfter250Ms_EmitsAndRestartsInterval() {
    var timeProvider = new FakeTimeProvider();
    var throttle = new PositionChangedThrottle(timeProvider);

    Assert.True(throttle.ShouldEmit(TimeSpan.FromMilliseconds(100)));

    timeProvider.Advance(TimeSpan.FromMilliseconds(249));
    Assert.False(throttle.ShouldEmit(TimeSpan.FromMilliseconds(349)));

    timeProvider.Advance(TimeSpan.FromMilliseconds(1));
    Assert.True(throttle.ShouldEmit(TimeSpan.FromMilliseconds(350)));

    timeProvider.Advance(TimeSpan.FromMilliseconds(100));
    Assert.False(throttle.ShouldEmit(TimeSpan.FromMilliseconds(450)));

    timeProvider.Advance(TimeSpan.FromMilliseconds(150));
    Assert.True(throttle.ShouldEmit(TimeSpan.FromMilliseconds(600)));
  }

  /// <summary>
  /// Verifies that changing the truncated whole second emits immediately even under 250 ms.
  /// </summary>
  [Fact]
  public void PositionThrottle_WholeSecondChangesUnder250Ms_EmitsImmediately() {
    var timeProvider = new FakeTimeProvider();
    var throttle = new PositionChangedThrottle(timeProvider);

    Assert.True(throttle.ShouldEmit(TimeSpan.FromMilliseconds(950)));

    timeProvider.Advance(TimeSpan.FromMilliseconds(20));
    Assert.True(throttle.ShouldEmit(TimeSpan.FromMilliseconds(1000)));

    timeProvider.Advance(TimeSpan.FromMilliseconds(20));
    Assert.False(throttle.ShouldEmit(TimeSpan.FromMilliseconds(1999)));

    timeProvider.Advance(TimeSpan.FromMilliseconds(10));
    Assert.True(throttle.ShouldEmit(TimeSpan.FromMilliseconds(2000)));
  }

  /// <summary>
  /// Verifies that moving backward to a different whole second emits immediately.
  /// </summary>
  [Fact]
  public void PositionThrottle_BackwardSecondChangeUnder250Ms_EmitsImmediately() {
    var timeProvider = new FakeTimeProvider();
    var throttle = new PositionChangedThrottle(timeProvider);

    Assert.True(throttle.ShouldEmit(TimeSpan.FromSeconds(5)));

    timeProvider.Advance(TimeSpan.FromMilliseconds(10));
    Assert.True(throttle.ShouldEmit(TimeSpan.FromMilliseconds(4950)));
  }

  /// <summary>
  /// Verifies that calling <see cref="PositionChangedThrottle.Reset"/> allows the next update
  /// (e.g. from <see cref="SoundFlowPlaybackService.Seek"/>) to emit immediately even in the same second under 250 ms.
  /// </summary>
  [Fact]
  public void PositionThrottle_AfterReset_EmitsImmediatelyInSameSecondUnder250Ms() {
    var timeProvider = new FakeTimeProvider();
    var throttle = new PositionChangedThrottle(timeProvider);

    Assert.True(throttle.ShouldEmit(TimeSpan.FromMilliseconds(10100)));

    timeProvider.Advance(TimeSpan.FromMilliseconds(10));
    Assert.False(throttle.ShouldEmit(TimeSpan.FromMilliseconds(10200)));

    throttle.Reset();
    Assert.False(throttle.HasEmitted);

    Assert.True(throttle.ShouldEmit(TimeSpan.FromMilliseconds(10250)));
    Assert.True(throttle.HasEmitted);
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
