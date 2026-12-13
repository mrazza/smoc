using System.Net;
using Smoc.Streaming;
using Smoc.Streaming.SoundCloud.Models;
using Smoc.Streaming.Subsonic.Models;
using Smoc.Streaming.YouTubeMusic;
using SubsonicAlbum = Smoc.Streaming.Subsonic.Models.Album;
using SubsonicArtist = Smoc.Streaming.Subsonic.Models.Artist;
using SubsonicSong = Smoc.Streaming.Subsonic.Models.Song;

namespace smoc.Tests.Streaming;

/// <summary>
/// Unit tests verifying deep sequence equality and hash codes for all collection-bearing records
/// in <see cref="Smoc.Streaming"/>.
/// </summary>
public class StreamingRecordEqualityTest {

  /// <summary>
  /// Verifies that <see cref="Smoc.Streaming.Album"/> and <see cref="Smoc.Streaming.Song"/> compare covers by sequence value.
  /// </summary>
  [Fact]
  public void AlbumAndSong_WithDistinctEqualCoverSequences_AreEqualWithMatchingHashCodes() {
    var artist = new Smoc.Streaming.Artist("art-1", "Artist");
    var cover1 = new AlbumCover("https://example.com/1.jpg", 100, 100);
    var cover2 = new AlbumCover("https://example.com/2.jpg", 500, 500);

    var albumA = new Smoc.Streaming.Album("alb-1", artist, "Album", [cover1, cover2], 2024, AlbumType.Album);
    var albumB = new Smoc.Streaming.Album("alb-1", artist, "Album", new List<AlbumCover> { cover1, cover2 }, 2024, AlbumType.Album);
    var albumReordered = new Smoc.Streaming.Album("alb-1", artist, "Album", [cover2, cover1], 2024, AlbumType.Album);
    var albumNullCovers = new Smoc.Streaming.Album("alb-1", artist, "Album", null!, 2024, AlbumType.Album);

    Assert.Equal(albumA, albumB);
    Assert.True(albumA == albumB);
    Assert.Equal(albumA.GetHashCode(), albumB.GetHashCode());

    Assert.NotEqual(albumA, albumReordered);
    Assert.NotEqual(albumA, albumNullCovers);

    var songA = new Smoc.Streaming.Song("song-1", albumA, "Track", TimeSpan.FromMinutes(3), 1);
    var songB = new Smoc.Streaming.Song("song-1", albumB, "Track", TimeSpan.FromMinutes(3), 1);
    Assert.Equal(songA, songB);
    Assert.Equal(songA.GetHashCode(), songB.GetHashCode());
  }

  /// <summary>
  /// Verifies that <see cref="YtmSession"/> compares cookie lists by value.
  /// </summary>
  [Fact]
  public void YtmSession_WithDistinctEqualCookieLists_AreEqualWithMatchingHashCodes() {
    var tokens = new YtmTokens("po", "rollout", "visitor");
    var sessionA = new YtmSession([new Cookie("SID", "123", "/", ".youtube.com")], tokens);
    var sessionB = new YtmSession([new Cookie("SID", "123", "/", ".youtube.com")], tokens);
    var sessionDifferent = new YtmSession([new Cookie("SID", "999", "/", ".youtube.com")], tokens);

    Assert.Equal(sessionA, sessionB);
    Assert.Equal(sessionA.GetHashCode(), sessionB.GetHashCode());
    Assert.NotEqual(sessionA, sessionDifferent);
  }

  /// <summary>
  /// Verifies deep list equality and null handling for Subsonic model records.
  /// </summary>
  [Fact]
  public void SubsonicModels_WithDistinctEqualLists_AreEqualWithMatchingHashCodes() {
    var subArtist = new SubsonicArtist("ar1", "Artist", 1);
    var subAlbum = new SubsonicAlbum("al1", "Album", "Artist", "ar1", 2, 180, "c1");
    var subSong = new SubsonicSong("s1", "Track", "Album", "Artist", "ar1", "al1", 180, 1, "c1");

    var albumSongsA = new AlbumWithSongs("al1", "Album", "Artist", "ar1", [subSong]);
    var albumSongsB = new AlbumWithSongs("al1", "Album", "Artist", "ar1", [subSong]);
    var albumSongsNull = new AlbumWithSongs("al1", "Album", "Artist", "ar1", null);
    Assert.Equal(albumSongsA, albumSongsB);
    Assert.Equal(albumSongsA.GetHashCode(), albumSongsB.GetHashCode());
    Assert.NotEqual(albumSongsA, albumSongsNull);

    var artistAlbumsA = new ArtistWithAlbums("ar1", "Artist", [subAlbum]);
    var artistAlbumsB = new ArtistWithAlbums("ar1", "Artist", [subAlbum]);
    var artistAlbumsEmpty = new ArtistWithAlbums("ar1", "Artist", []);
    Assert.Equal(artistAlbumsA, artistAlbumsB);
    Assert.Equal(artistAlbumsA.GetHashCode(), artistAlbumsB.GetHashCode());
    Assert.NotEqual(artistAlbumsA, artistAlbumsEmpty);

    var playlistA = new PlaylistWithSongs("p1", "Mix", [subSong]);
    var playlistB = new PlaylistWithSongs("p1", "Mix", [subSong]);
    var playlistNull = new PlaylistWithSongs("p1", "Mix", null);
    Assert.Equal(playlistA, playlistB);
    Assert.Equal(playlistA.GetHashCode(), playlistB.GetHashCode());
    Assert.NotEqual(playlistA, playlistNull);

    var searchA = new SearchResult3([subArtist], [subAlbum], [subSong]);
    var searchB = new SearchResult3([subArtist], [subAlbum], [subSong]);
    var searchDiff = new SearchResult3([subArtist], [], [subSong]);
    Assert.Equal(searchA, searchB);
    Assert.Equal(searchA.GetHashCode(), searchB.GetHashCode());
    Assert.NotEqual(searchA, searchDiff);
  }

  /// <summary>
  /// Verifies deep list equality across SoundCloud model records.
  /// </summary>
  [Fact]
  public void SoundCloudModels_WithDistinctEqualLists_AreEqualWithMatchingHashCodes() {
    var transcoding = new SoundCloudTranscoding("https://stream", "mp3", new SoundCloudFormat("progressive", "audio/mpeg"));
    var user = new SoundCloudUser(1, "user", "https://avatar");

    var trackA = new SoundCloudTrack(10, "Track", 180_000, null, user, new SoundCloudMedia([transcoding]));
    var trackB = new SoundCloudTrack(10, "Track", 180_000, null, user, new SoundCloudMedia([transcoding]));
    var trackDiff = new SoundCloudTrack(10, "Track", 180_000, null, user, new SoundCloudMedia([]));

    Assert.Equal(trackA, trackB);
    Assert.Equal(trackA.GetHashCode(), trackB.GetHashCode());
    Assert.NotEqual(trackA, trackDiff);

    var playlistA = new SoundCloudPlaylist(20, "Playlist", [trackA]);
    var playlistB = new SoundCloudPlaylist(20, "Playlist", [trackB]);
    Assert.Equal(playlistA, playlistB);
    Assert.Equal(playlistA.GetHashCode(), playlistB.GetHashCode());

    var searchA = new SoundCloudSearchResponse<SoundCloudTrack>([trackA], "https://next");
    var searchB = new SoundCloudSearchResponse<SoundCloudTrack>([trackB], "https://next");
    Assert.Equal(searchA, searchB);
    Assert.Equal(searchA.GetHashCode(), searchB.GetHashCode());
  }
}
