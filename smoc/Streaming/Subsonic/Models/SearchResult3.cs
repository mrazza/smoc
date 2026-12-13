using System.Text.Json.Serialization;

namespace Smoc.Streaming.Subsonic.Models;

/// <summary>
/// Represents the result of a search operation in Subsonic.
/// </summary>
/// <param name="Artists">The list of matching artists.</param>
/// <param name="Albums">The list of matching albums.</param>
/// <param name="Songs">The list of matching songs.</param>
public record SearchResult3(
    [property: JsonPropertyName("artist")] List<Artist>? Artists,
    [property: JsonPropertyName("album")] List<Album>? Albums,
    [property: JsonPropertyName("song")] List<Song>? Songs
) {
  /// <inheritdoc/>
  public virtual bool Equals(SearchResult3? other) {
    if (ReferenceEquals(this, other)) {
      return true;
    }

    return other is not null &&
      EqualityContract == other.EqualityContract &&
      SequenceEquality.Equals(Artists, other.Artists) &&
      SequenceEquality.Equals(Albums, other.Albums) &&
      SequenceEquality.Equals(Songs, other.Songs);
  }

  /// <inheritdoc/>
  public override int GetHashCode() {
    var hash = new HashCode();
    hash.Add(EqualityContract);
    SequenceEquality.AddToHashCode(ref hash, Artists);
    SequenceEquality.AddToHashCode(ref hash, Albums);
    SequenceEquality.AddToHashCode(ref hash, Songs);
    return hash.ToHashCode();
  }
}