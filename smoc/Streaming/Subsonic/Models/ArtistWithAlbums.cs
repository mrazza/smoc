using System.Text.Json.Serialization;

namespace Smoc.Streaming.Subsonic.Models;

/// <summary>
/// Represents an artist with their associated albums in Subsonic.
/// </summary>
/// <param name="Id">The unique identifier for the artist.</param>
/// <param name="Name">The name of the artist.</param>
/// <param name="Albums">The list of albums by this artist.</param>
public record ArtistWithAlbums(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("album")] List<Album>? Albums
) {
  /// <inheritdoc/>
  public virtual bool Equals(ArtistWithAlbums? other) {
    if (ReferenceEquals(this, other)) {
      return true;
    }

    return other is not null &&
      EqualityContract == other.EqualityContract &&
      EqualityComparer<string>.Default.Equals(Id, other.Id) &&
      EqualityComparer<string>.Default.Equals(Name, other.Name) &&
      SequenceEquality.Equals(Albums, other.Albums);
  }

  /// <inheritdoc/>
  public override int GetHashCode() {
    var hash = new HashCode();
    hash.Add(EqualityContract);
    hash.Add(Id);
    hash.Add(Name);
    SequenceEquality.AddToHashCode(ref hash, Albums);
    return hash.ToHashCode();
  }
}