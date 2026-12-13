using System.Net;

namespace Smoc.Streaming.YouTubeMusic;

/// <summary>
/// Authenticated session state for YouTube Music.
/// </summary>
/// <param name="Cookies">The parsed session cookies.</param>
/// <param name="Tokens">The generated or stored Proof-of-Origin and Visitor Data tokens.</param>
public record YtmSession(IReadOnlyList<Cookie> Cookies, YtmTokens Tokens) {
  /// <inheritdoc/>
  public virtual bool Equals(YtmSession? other) {
    if (ReferenceEquals(this, other)) {
      return true;
    }

    return other is not null &&
      EqualityContract == other.EqualityContract &&
      SequenceEquality.Equals(Cookies, other.Cookies) &&
      EqualityComparer<YtmTokens>.Default.Equals(Tokens, other.Tokens);
  }

  /// <inheritdoc/>
  public override int GetHashCode() {
    var hash = new HashCode();
    hash.Add(EqualityContract);
    SequenceEquality.AddToHashCode(ref hash, Cookies);
    hash.Add(Tokens);
    return hash.ToHashCode();
  }
}
