namespace Smoc.Streaming;

/// <summary>
/// Provides helper methods for deep sequence equality and hash code computation in record types.
/// </summary>
internal static class SequenceEquality {
  /// <summary>
  /// Determines whether two sequences contain equal elements in the same order.
  /// </summary>
  /// <typeparam name="T">The element type.</typeparam>
  /// <param name="left">The first sequence to compare.</param>
  /// <param name="right">The second sequence to compare.</param>
  /// <returns><c>true</c> if both sequences are equal or both are <c>null</c>; otherwise <c>false</c>.</returns>
  public static bool Equals<T>(IEnumerable<T>? left, IEnumerable<T>? right) {
    if (ReferenceEquals(left, right)) {
      return true;
    }

    if (left is null || right is null) {
      return false;
    }

    return left.SequenceEqual(right);
  }

  /// <summary>
  /// Adds all elements of a sequence (or a null sentinel) to a <see cref="HashCode"/>.
  /// </summary>
  /// <typeparam name="T">The element type.</typeparam>
  /// <param name="hash">The hash code builder to update.</param>
  /// <param name="items">The sequence to hash.</param>
  public static void AddToHashCode<T>(ref HashCode hash, IEnumerable<T>? items) {
    if (items is null) {
      hash.Add(-1);
      return;
    }

    int count = 0;
    foreach (T item in items) {
      hash.Add(item);
      count++;
    }
    hash.Add(count);
  }
}
