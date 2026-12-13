using System.Text.Json.Serialization;

namespace Smoc.Streaming.SoundCloud.Models;

/// <summary>
/// Represents a SoundCloud playlist.
/// </summary>
/// <param name="Id">The playlist ID.</param>
/// <param name="Title">The playlist title.</param>
/// <param name="Tracks">The tracks in the playlist.</param>
public record SoundCloudPlaylist(
    [property: JsonPropertyName("id")] long Id,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("tracks")] List<SoundCloudTrack> Tracks
) {
  /// <inheritdoc/>
  public virtual bool Equals(SoundCloudPlaylist? other) {
    if (ReferenceEquals(this, other)) {
      return true;
    }

    return other is not null &&
      EqualityContract == other.EqualityContract &&
      Id == other.Id &&
      EqualityComparer<string>.Default.Equals(Title, other.Title) &&
      SequenceEquality.Equals(Tracks, other.Tracks);
  }

  /// <inheritdoc/>
  public override int GetHashCode() {
    var hash = new HashCode();
    hash.Add(EqualityContract);
    hash.Add(Id);
    hash.Add(Title);
    SequenceEquality.AddToHashCode(ref hash, Tracks);
    return hash.ToHashCode();
  }
}