using System;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace StillLyrics
{
    internal sealed class UnisonCredit
    {
        public string VideoId { get; set; }
        public string KeyId { get; set; }
        public string DisplayName { get; set; }
        public string ETag { get; set; }

        internal bool Valid
        {
            get
            {
                return Regex.IsMatch(VideoId ?? "", @"\A[A-Za-z0-9_-]{11}\z") &&
                    Regex.IsMatch(KeyId ?? "", @"\A[0-9a-fA-F]{64}\z") &&
                    !string.IsNullOrWhiteSpace(DisplayName) && DisplayName.Length <= 100 &&
                    !Regex.IsMatch(DisplayName, @"[\p{Cc}\u202A-\u202E\u2066-\u2069]");
            }
        }

        internal string Link(bool author)
        {
            return Valid ? "https://unison.betterlyrics.org/" + (author ? "curator/" + KeyId : "song/" + VideoId) : null;
        }
    }

    internal static partial class Catalog
    {
        internal const string HubSource = "AMLL Hub", UnisonSource = "Unison";
        internal const string HubWordSource = "网易云 / AMLL Hub TTML";
        private const string HubUrl = "https://api.amllhub.bikonoo.com/v1/lyrics/";

        private sealed class HubResponse<T>
        {
            public int status { get; set; }
            public T data { get; set; }
        }

        private sealed class HubPage
        {
            public HubRow[] items { get; set; }
        }

        private sealed class HubRow
        {
            public long id { get; set; }
            public string[] musicNames { get; set; }
            public string[] artistNames { get; set; }
            public string[] albumNames { get; set; }
            public string[] spotifyIds { get; set; }
            public string[] ncmMusicIds { get; set; }
            public string format { get; set; }
            public string lyrics { get; set; }
        }

        private sealed class UnisonResponse
        {
            public bool success { get; set; }
            public UnisonRow data { get; set; }
        }

        private sealed class UnisonRow
        {
            public long id { get; set; }
            public string videoId { get; set; }
            public string song { get; set; }
            public string artist { get; set; }
            public string album { get; set; }
            public string lyrics { get; set; }
            public string syncType { get; set; }
            public string format { get; set; }
            public bool hidden { get; set; }
            public Contributor submitter { get; set; }
        }

        private sealed class Contributor
        {
            public string keyId { get; set; }
            public string displayName { get; set; }
        }

        // Hub timestamps end at the last vocal. They are not a measurement of the recording length.
        private static string QueryName(string title)
        {
            var simple = Simplify(title);
            var film = SoundtrackTitle.Match(simple);
            return film.Success ? film.Groups[1].Value.Trim() : simple;
        }

        internal static bool HubMatches(Edition item, Playback track, string title, bool manual)
        {
            if (!Allowed(track, item) || track.Duration <= 0) return false;
            if (ValidSpotifyId(item.HubSpotifyId) && item.HubSpotifyId == track.SpotifyId && title == track.Title)
                return true;
            if (Canon(item.Title) != Canon(QueryName(title)) || !Full(item.Artist, track)) return false;
            return manual || (AlbumMatches(item, track) && Canon(track.Album).Length > 0);
        }

        private static Edition HubCandidate(HubRow row, Playback track, string title, bool manual)
        {
            if (row == null || row.id <= 0 || row.musicNames == null || row.artistNames == null) return null;
            string id = title == track.Title && ValidSpotifyId(track.SpotifyId) ? track.SpotifyId : null;
            var direct = id != null && row.spotifyIds != null && row.spotifyIds.Contains(id);
            if (id != null && !direct && row.spotifyIds != null && row.spotifyIds.Length > 0) return null;
            var names = row.musicNames.Where(n => !string.IsNullOrWhiteSpace(n));
            var albums = row.albumNames ?? new string[0];
            var candidate = new Edition {
                Source = HubSource, Id = row.id.ToString(CultureInfo.InvariantCulture),
                HubSpotifyId = direct ? id : null,
                Title = direct ? track.Title : names.FirstOrDefault(n => Canon(n) == Canon(QueryName(title))),
                Artist = direct ? track.Artist : string.Join("、", row.artistNames),
                Album = direct ? track.Album : albums.FirstOrDefault(a => Canon(a) == Canon(track.Album)) ?? albums.FirstOrDefault()
            };
            return candidate.Title != null && HubMatches(candidate, track, title, manual) ? candidate : null;
        }

        private static bool Timed(Edition item, Playback track)
        {
            var lyrics = item.Decode();
            return lyrics.Count > 0 && lyrics.LastVocal > 0 && lyrics.LastVocal <= track.Duration +
                (AlbumMatches(item, track) ? 12 : 6);
        }

        private static async Task<Edition> Hub(Playback track, string title, bool manual, CatalogHttp http, CancellationToken token)
        {
            var page = await Json<HubResponse<HubPage>>(http, HubUrl + "search?musicName=" +
                Uri.EscapeDataString(QueryName(title)) + "&page=1&pageSize=20", token).ConfigureAwait(false);
            if (page == null || page.status != 200 || page.data == null || page.data.items == null)
                throw new HttpRequestException();
            var entries = page.data.items.Select(r => HubCandidate(r, track, title, manual)).Where(e => e != null)
                .OrderByDescending(e => e.HubSpotifyId != null).ThenByDescending(e => AlbumMatches(e, track));
            foreach (var entry in entries.Take(2))
            {
                var reply = await Json<HubResponse<HubRow>>(http, HubUrl + "get?id=" + entry.Id, token).ConfigureAwait(false);
                if (reply == null || reply.status != 200 || reply.data == null) throw new HttpRequestException();
                var item = HubCandidate(reply.data, track, title, manual);
                if (item == null || item.Id != entry.Id || reply.data.format != "ttml") continue;
                item.Ttml = reply.data.lyrics;
                if (Allowed(track, item) && Timed(item, track) &&
                    (manual || item.HubSpotifyId != null || item.Decode().LastVocal >= track.Duration * .65)) return item;
            }
            return null;
        }

        private static async Task<Edition> Unison(Playback track, string title, CatalogHttp http, CancellationToken token,
            Edition prior)
        {
            // This endpoint filters by recording duration (±2 s), but omits duration from the response.
            string url = "https://unison.betterlyrics.org/lyrics?song=" + Uri.EscapeDataString(title) +
                "&artist=" + Uri.EscapeDataString(track.LeadArtist) + "&duration=" + track.Duration.ToString(CultureInfo.InvariantCulture);
            string tag = prior != null && prior.Source == UnisonSource && Allowed(track, prior) && prior.Duration == track.Duration
                ? prior.Credit.ETag : null;
            using (var response = await http.Get(url, token, tag).ConfigureAwait(false))
            {
                if (response.StatusCode == HttpStatusCode.NotModified && tag != null) return prior;
                if (response.StatusCode == HttpStatusCode.NotFound) return null;
                response.EnsureSuccessStatusCode();
                var body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                var reply = new JavaScriptSerializer().Deserialize<UnisonResponse>(body);
                if (reply == null || !reply.success || reply.data == null) throw new HttpRequestException();
                var row = reply.data;
                if (row.hidden || row.id <= 0 || row.submitter == null || string.IsNullOrWhiteSpace(row.lyrics) ||
                    row.lyrics.Length > 1024 * 1024 || (row.syncType != "linesync" && row.syncType != "richsync")) return null;
                var edition = new Edition {
                    Source = UnisonSource, Id = row.id.ToString(CultureInfo.InvariantCulture),
                    Title = row.song, Artist = row.artist, Album = row.album, Duration = track.Duration,
                    Ttml = row.format == "ttml" ? row.lyrics : null, Lrc = row.format == "lrc" ? row.lyrics : null,
                    Credit = new UnisonCredit { VideoId = row.videoId, KeyId = row.submitter.keyId,
                        DisplayName = row.submitter.displayName, ETag = response.Headers.ETag == null ? null : response.Headers.ETag.ToString() }
                };
                return Rank(new[] { edition }, track, title).Any() && Full(edition.Artist, track) &&
                    (track.CompatibleAlbum(edition.Album) || AlbumMatches(edition, track)) && Timed(edition, track) ? edition : null;
            }
        }

        private static async Task<Edition> TryCommunity(Func<Task<Edition>> fetch, Action<string> status,
            CancellationToken token, Action<Exception> failure)
        {
            try
            {
                var hit = await fetch().ConfigureAwait(false);
                status(hit == null ? "未匹配" : "已匹配");
                return hit;
            }
            catch (Exception ex)
            {
                token.ThrowIfCancellationRequested();
                status(ex is CatalogCooldown ? "词库限流" : ex is OperationCanceledException ? "请求超时" : "查询失败");
                failure(ex);
                return null;
            }
        }

        internal static async Task FindCommunity(Playback track, string title, bool manual, CatalogResult result,
            CatalogHttp http, CancellationToken token, Edition prior)
        {
            if (track.Duration <= 0 || string.IsNullOrWhiteSpace(track.LeadArtist) || string.IsNullOrWhiteSpace(title)) return;
            using (var budget = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                budget.CancelAfter(5000);
                Exception hubError = null, unisonError = null;
                var hub = TryCommunity(() => Hub(track, title, manual, http, budget.Token),
                    s => result.HubStatus = s, token, ex => hubError = ex);
                var unison = TryCommunity(() => Unison(track, title, http, budget.Token, prior),
                    s => result.UnisonStatus = s, token, ex => unisonError = ex);
                var found = await Task.WhenAll(hub, unison).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                foreach (var error in new[] { hubError, unisonError }.Where(e => e != null))
                {
                    result.Failures++;
                    var cooldown = error as CatalogCooldown;
                    if (cooldown != null && (result.RetryAt == default(DateTimeOffset) || cooldown.Until < result.RetryAt))
                        result.RetryAt = cooldown.Until;
                }
                result.Items.AddRange(found.Where(e => e != null).OrderByDescending(e => e.HubSpotifyId != null)
                    .ThenByDescending(e => AlbumMatches(e, track)).ThenByDescending(e => e.Decode().HasWords));
                if (result.Items.Count != 0 || result.Failures != 0) result.Instrumental = false;
            }
        }
    }
}
