namespace Smoc.Streaming;

/// <summary>
/// Represents a music album.
/// </summary>
/// <param name="Id">The unique identifier of the album.</param>
/// <param name="Artist">The artist who created the album.</param>
/// <param name="Name">The name of the album.</param>
/// <param name="Covers">The album covers.</param>
/// <param name="ReleaseYear">The year the album was released.</param>
/// <param name="Type">The type of release (Album, Ep, Single).</param>
public sealed record Album(string Id, Artist Artist, string Name, IEnumerable<AlbumCover> Covers, int? ReleaseYear = null, AlbumType Type = AlbumType.Album) : Entity(Id) {
  /// <inheritdoc/>
  public bool Equals(Album? other) {
    if (ReferenceEquals(this, other)) {
      return true;
    }

    return other is not null &&
      base.Equals(other) &&
      EqualityComparer<Artist>.Default.Equals(Artist, other.Artist) &&
      EqualityComparer<string>.Default.Equals(Name, other.Name) &&
      SequenceEquality.Equals(Covers, other.Covers) &&
      ReleaseYear == other.ReleaseYear &&
      Type == other.Type;
  }

  /// <inheritdoc/>
  public override int GetHashCode() {
    var hash = new HashCode();
    hash.Add(base.GetHashCode());
    hash.Add(Artist);
    hash.Add(Name);
    SequenceEquality.AddToHashCode(ref hash, Covers);
    hash.Add(ReleaseYear);
    hash.Add(Type);
    return hash.ToHashCode();
  }
}
