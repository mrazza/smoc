using Terminal.Gui.Views;

namespace smoc.Tests.TestInfra;

/// <summary>
/// Unit tests for <see cref="AppTestHelper"/> threading, timeout reporting, and parallel execution.
/// </summary>
public class AppTestHelperTest {
  /// <summary>
  /// Verifies that the Terminal.Gui main loop runs on a dedicated thread rather than a ThreadPool worker.
  /// </summary>
  [Fact]
  public void AppLoop_RunsOnDedicatedThread_NotThreadPoolThread() {
    bool? isThreadPoolThread = null;
    using var context = With.A<Runnable>(80, 20, TestDriver.ANSI.ToString());

    context.Then(_ => {
      isThreadPoolThread = Thread.CurrentThread.IsThreadPoolThread;
    });

    Assert.Equal(false, isThreadPoolThread);
  }

  /// <summary>
  /// Verifies that a stalled UI iteration throws <see cref="TimeoutException"/> rather than silently
  /// skipping subsequent calls, and that teardown completes without hanging or throwing.
  /// </summary>
  [Fact]
  public void WaitIteration_WhenTimedOut_ThrowsTimeoutExceptionAndDisposesCleanly() {
    using var blocker = new ManualResetEventSlim(false);
    using var enteredUiAction = new ManualResetEventSlim(false);

    var context = With.A<Runnable>(80, 20, TestDriver.ANSI.ToString(), timeout: TimeSpan.FromMilliseconds(500));
    try {
      Assert.Throws<TimeoutException>(() => context.WaitIteration(_ => {
        enteredUiAction.Set();
        blocker.Wait(TimeSpan.FromSeconds(5));
      }));
      Assert.True(enteredUiAction.IsSet);
      Assert.Throws<TimeoutException>(() => context.WaitIteration());
    } finally {
      blocker.Set();
      context.Dispose();
    }
  }

  /// <summary>
  /// Verifies that two <see cref="AppTestHelper"/> instances can run simultaneously in parallel
  /// without interfering or deadlocking.
  /// </summary>
  [Fact]
  public async Task ConcurrentContexts_RunInParallelWithoutDeadlock() {
    using var barrier = new Barrier(2);

    Task RunOneContextAsync() => Task.Run(() => {
      using var context = With.A<Runnable>(80, 20, TestDriver.ANSI.ToString());
      bool ran = false;
      context.Then(_ => {
        Assert.True(barrier.SignalAndWait(TimeSpan.FromSeconds(10)));
        ran = true;
      });
      Assert.True(ran);
    });

    await Task.WhenAll(RunOneContextAsync(), RunOneContextAsync())
        .WaitAsync(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken);
  }

  /// <summary>
  /// Verifies that a startup timeout before Terminal.Gui finishes initializing throws
  /// <see cref="TimeoutException"/> rather than failing teardown with an uninitialized invocation error.
  /// </summary>
  [Fact]
  public void Constructor_WhenStartupTimesOut_ThrowsTimeoutExceptionAndDisposesCleanly() {
    Assert.Throws<TimeoutException>(() => new AppTestHelper(
        () => new Runnable(),
        80,
        20,
        TestDriver.ANSI.ToString(),
        timeout: TimeSpan.FromSeconds(5),
        startupTimeout: TimeSpan.Zero));
  }
}
