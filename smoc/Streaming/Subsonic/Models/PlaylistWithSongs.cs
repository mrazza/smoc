using System.Text.Json.Serialization;

namespace Smoc.Streaming.Subsonic.Models;

/// <summary>
/// Represents a playlist with its associated songs in Subsonic.
/// </summary>
/// <param name="Id">The unique identifier for the playlist.</param>
/// <param name="Name">The name of the playlist.</param>
/// <param name="Songs">The list of songs in the playlist.</param>
public record PlaylistWithSongs(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("entry")] List<Song>? Songs
) {
  /// <inheritdoc/>
  public virtual bool Equals(PlaylistWithSongs? other) {
    if (ReferenceEquals(this, other)) {
      return true;
    }

    return other is not null &&
      EqualityContract == other.EqualityContract &&
      EqualityComparer<string>.Default.Equals(Id, other.Id) &&
      EqualityComparer<string>.Default.Equals(Name, other.Name) &&
      SequenceEquality.Equals(Songs, other.Songs);
  }

  /// <inheritdoc/>
  public override int GetHashCode() {
    var hash = new HashCode();
    hash.Add(EqualityContract);
    hash.Add(Id);
    hash.Add(Name);
    SequenceEquality.AddToHashCode(ref hash, Songs);
    return hash.ToHashCode();
  }
}