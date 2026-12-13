using Smoc.Services;

namespace smoc.Tests.Fakes;

/// <summary>
/// A configurable <see cref="ICacheService"/> fake that delegates cache lookups to a test callback.
/// </summary>
public sealed class FakeCacheService : ICacheService {
  private readonly Func<string, Func<CancellationToken, Task<Stream>>, CancellationToken, Task<Stream>> _onGetOrAdd;

  /// <summary>
  /// Initializes a new instance of the <see cref="FakeCacheService"/> class.
  /// </summary>
  /// <param name="onGetOrAdd">The callback invoked by <see cref="GetOrAddAsync"/>.</param>
  public FakeCacheService(
      Func<string, Func<CancellationToken, Task<Stream>>, CancellationToken, Task<Stream>> onGetOrAdd) {
    _onGetOrAdd = onGetOrAdd;
  }

  /// <inheritdoc/>
  public Task Evict(CancellationToken cancellationToken = default) => Task.CompletedTask;

  /// <inheritdoc/>
  public Task<Stream> GetOrAddAsync(
      string key,
      Func<CancellationToken, Task<Stream>> factory,
      CancellationToken cancellationToken = default) {
    return _onGetOrAdd(key, factory, cancellationToken);
  }
}
