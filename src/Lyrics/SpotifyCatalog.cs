using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;

namespace StillLyrics
{
    internal static partial class Catalog
    {
        internal const string SpotifySource = "Spotify / AMLL TTML";

        internal static bool ValidSpotifyId(string id)
        {
            return id != null && SpotifyTrackId.Parse(id) == id;
        }

        internal static bool ReadSpotifyHeader(XElement head, Edition edition)
        {
            if (head == null || !ValidSpotifyId(edition.Id)) return false;
            var fields = head.Descendants().Where(e => e.Name.LocalName == "meta" &&
                !string.IsNullOrWhiteSpace((string)e.Attribute("value")))
                .ToLookup(e => (string)e.Attribute("key"), e => ((string)e.Attribute("value")).Trim());
            // Files can list several releases and several platforms. Only a Spotify ID is evidence here.
            if (!fields["spotifyId"].Contains(edition.Id, StringComparer.Ordinal)) return false;
            if (edition.Title == null)
            {
                edition.Title = fields["musicName"].FirstOrDefault();
                edition.Aliases = fields["musicName"].Skip(1).ToArray();
                edition.Artist = string.Join("、", fields["artists"].Distinct());
                edition.Album = fields["album"].FirstOrDefault();
            }
            return true;
        }

        internal static async Task<Edition> SpotifyWords(Playback song, string id, CancellationToken token,
            CatalogHttp http = null)
        {
            token.ThrowIfCancellationRequested();
            if (song == null || !ValidSpotifyId(id)) return null;
            bool trusted = song.SpotifyId == id;
            if (!trusted && !string.IsNullOrEmpty(song.SpotifyId)) return null;
            var edition = new Edition { Source = SpotifySource, Id = id, Duration = song.Duration };
            if (trusted)
            {
                edition.Title = song.Title;
                edition.Artist = song.Artist;
                edition.Album = song.Album;
            }
            if (!Allowed(song, edition)) return null;
            using (var budget = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                budget.CancelAfter(TimeSpan.FromSeconds(3));
                edition.Ttml = await ReadAmll("spotify-lyrics/" + id + ".ttml", budget.Token, http).ConfigureAwait(false);
                if (edition.Ttml == null || !edition.Decode().HasWords) return null;
                budget.Token.ThrowIfCancellationRequested();
            }
            if (!trusted)
            {
                // A pasted URL identifies the file, not necessarily the recording being played.
                if (string.IsNullOrWhiteSpace(edition.Title) || string.IsNullOrWhiteSpace(edition.Artist) ||
                    !Full(edition.Artist, song)) return null;
                var titles = new[] { edition.Title }.Concat(edition.Aliases);
                edition.Title = titles.FirstOrDefault(t => SearchTitle(t) == SearchTitle(song.Title));
                if (edition.Title == null || !Rank(new[] { edition }, song, song.Title, true).Any()) return null;
            }
            return Allowed(song, edition) ? edition : null;
        }
    }
}
