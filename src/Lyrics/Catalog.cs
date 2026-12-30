using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace StillLyrics
{
    internal sealed class Edition
    {
        public string Source { get; set; }
        public string Id { get; set; }
        public string Title { get; set; }
        public string Artist { get; set; }
        public string Album { get; set; }
        public string[] Aliases { get; set; }
        public double Duration { get; set; }
        public string Lrc { get; set; }
        public string Translation { get; set; }
        public string WordTiming { get; set; }
        public string Ttml { get; set; }
        public bool Instrumental { get; set; }
        public string HubSpotifyId { get; set; }
        public UnisonCredit Credit { get; set; }

        private Lyrics decoded;
        private string digest;
        internal string TtmlDigest
        {
            get
            {
                if (string.IsNullOrEmpty(Ttml)) return null;
                if (digest == null)
                {
                    // The Spotify and NetEase indexes can return the very same authored file.
                    using (var hash = System.Security.Cryptography.SHA256.Create())
                        digest = Convert.ToBase64String(hash.ComputeHash(Encoding.UTF8.GetBytes(Ttml)));
                }
                return digest;
            }
        }
        internal Lyrics Decode()
        {
            if (decoded != null) return decoded;
            if (string.IsNullOrWhiteSpace(Ttml))
                return decoded = Lyrics.Parse(Lrc, Translation, WordTiming, Source == "网易云" || Source == "LRCLIB" || Source == Catalog.UnisonSource);
            if (Source == Catalog.SpotifySource)
                return decoded = Lyrics.ParseTtml(Ttml, Translation, acceptHeader: head => Catalog.ReadSpotifyHeader(head, this), catalog: true);
            return decoded = Lyrics.ParseTtml(Ttml, Translation,
                Source == "本地" || Source == Catalog.HubSource || Source == Catalog.UnisonSource ? null : Id,
                catalog: Source != "本地");
        }
    }

    internal sealed class CatalogResult
    {
        internal readonly List<Edition> Items = new List<Edition>();
        internal int Failures;
        internal bool Instrumental;
        internal string LrStatus, NeteaseStatus, WordStatus;
        internal string HubStatus, UnisonStatus;
        internal DateTimeOffset RetryAt;
        internal DateTimeOffset? WordRetryAt;
        internal string SpotifyLookupId;
        internal string CachedAlbum;
        internal bool CheckSpotify;

        internal bool NeedsWordLookup
        {
            get
            {
                return Items.Count > 0 && (CheckSpotify ||
                    (WordStatus == null || WordRetryAt <= DateTimeOffset.UtcNow) &&
                    Items[0].Source == "网易云" && !string.IsNullOrEmpty(Items[0].Id) && !Items[0].Decode().HasWords);
            }
        }

        internal void WordLookupFailed(Exception error)
        {
            var limited = error as CatalogCooldown;
            WordStatus = limited != null ? "词库限流" : error is OperationCanceledException ? "请求超时" : "查询失败";
            // Retry transient failures only on a future cache hit, never in a loop on the current song.
            WordRetryAt = limited == null ? DateTimeOffset.UtcNow.AddMinutes(1) : limited.Until;
        }

        internal int NextRetrySeconds(int previous)
        {
            if (Failures == 0 || Instrumental || Items.Count > 0) return 0;
            int backoff = previous == 0 ? 5 : Math.Min(30, previous) * 2;
            double wait = (RetryAt - DateTimeOffset.UtcNow).TotalSeconds;
            return (int)Math.Min(int.MaxValue, Math.Max(backoff, Math.Ceiling(wait)));
        }
    }

    internal static partial class Catalog
    {
        private static readonly CatalogHttp DefaultHttp = new CatalogHttp(new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(8),
            MaxResponseContentBufferSize = 8 * 1024 * 1024
        });
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int LCMapStringEx(string locale, uint flags, string source, int length,
            StringBuilder destination, int capacity, IntPtr version, IntPtr reserved, IntPtr sortHandle);

        private static string Simplify(string s)
        {
            string value = (s ?? "").Normalize(NormalizationForm.FormKC);
            if (Regex.IsMatch(value, @"[\u3400-\u9fff]"))
            {
                var mapped = new StringBuilder(value.Length * 2);
                const uint simplifiedChinese = 0x02000000;
                if (LCMapStringEx("zh-CN", simplifiedChinese, value, -1, mapped,
                    mapped.Capacity, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero) > 0) value = mapped.ToString();
            }
            return value;
        }

        private static string Canon(string s)
        {
            return Regex.Replace(Simplify(s), @"[\s\p{P}]", "").ToLowerInvariant();
        }

        private static string ArtistKey(string name)
        {
            var key = Canon(name);
            // NetEase artist 37044972 includes the real name in its display credit.
            return key == "菲菲公主陆绮菲" ? "菲菲公主" : key;
        }

        private static bool Full(string credit, Playback track)
        {
            if (ArtistKey(credit) == ArtistKey(track.Artist)) return true;
            const string separators = @"\s*[,;&/、，]\s*";
            return Regex.Split(credit ?? "", separators).Select(ArtistKey)
                .SequenceEqual(Regex.Split(track.Artist ?? "", separators).Select(ArtistKey));
        }

        private static readonly Regex GuestCredit = new Regex(
            @"\s*[\(\[](?:feat(?:uring)?\.?|with)\s+([^\)\]]+)[\)\]]", RegexOptions.IgnoreCase);

        private static string SearchTitle(string s)
        {
            return Canon(GuestCredit.Replace(Simplify(s), ""));
        }

        private static readonly Regex SoundtrackTitle = new Regex(
            @"^(.+?)\s*\(\s*《([^《》]+)》\s*(主题曲|片头曲|片尾曲|插曲)\s*\)$");

        private static bool SoundtrackMatch(Edition e, Playback track, Match title)
        {
            if (!title.Success || SearchTitle(e.Title) != SearchTitle(title.Groups[1].Value) ||
                Math.Abs(e.Duration - track.Duration) > 6) return false;
            string work = Canon(title.Groups[2].Value), album = Canon(e.Album);
            bool sameWork = album == work || album == work + "动画电影原声带" || album == work + "电影原声带" ||
                (e.Aliases ?? new string[0]).Any(a => Canon(a) == work + title.Groups[3].Value);
            return sameWork && (Full(e.Artist, track) || (ArtistKey(track.Artist) == ArtistKey(track.LeadArtist) &&
                ArtistKey(Regex.Split(e.Artist ?? "", @"[,;&/、，]")[0]) == ArtistKey(track.LeadArtist)));
        }

        // Some catalogs move a featured artist from the credits into the title.
        private static bool CompatibleGuests(Edition edition, Playback track, string expected)
        {
            string guest = GuestCredit.Match(Simplify(edition.Title)).Groups[1].Value;
            if (expected.Length > 0 && guest.Length > 0) return ArtistKey(expected) == ArtistKey(guest);
            if (guest.Length > 0 && ArtistKey(track.Artist) != ArtistKey(track.LeadArtist))
                return Full(track.LeadArtist + "、" + guest, track);
            if (guest.Length > 0 && expected.Length == 0)
                return Math.Abs(edition.Duration - track.Duration) <= 2;
            if (expected.Length > 0 && ArtistKey(edition.Artist) != ArtistKey(track.LeadArtist))
                return ArtistKey(track.LeadArtist + "、" + expected) == ArtistKey(edition.Artist);
            return true;
        }

        private static readonly Regex BilingualTitle = new Regex(
            @"^([\u3400-\u9fff ]+)\s*\(\s*([A-Za-z][A-Za-z '’-]*)\s*\)$");
        private static readonly Regex VersionLabel = new Regex(
            @"\b(live|remix|mix|edit|version|ver|cover|instrumental|karaoke|acoustic|demo|remaster(?:ed)?|radio|extended|sped|slowed|reverb|concert|piano|unplugged|feat|featuring|with|ost|dj|original|bonus|mono|stereo|reprise|english|mandarin|cantonese|" +
            @"ktv|backing[\s-]*track|tv[\s-]*(?:size|cut)|a[\s-]*cap{1,2}ella|off[\s-]*vocals?|no[\s-]*vocals?|minus[\s-]*one)\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static readonly Regex JoinedTitle = new Regex(
            @"^([\u3400-\u9fff]{2,})\s*([A-Za-z][A-Za-z '’-]*[A-Za-z])$");
        private static readonly Regex ChineseSubtitle = new Regex(
            @"^([\u3400-\u9fff]{2,})\s*\(([\u3400-\u9fff]{3,})\)$");
        private static readonly Regex AlternateRecording = new Regex(
            @"版|伴奏|合唱|对唱|翻唱|现场|清唱|纯音|重制|混音|改编|串烧|语言|粤语|国语|普通话|方言|闽南|演唱会|加速|慢速|片头|片尾|主题曲|插曲");

        private static string ChineseTitle(string simplified)
        {
            var match = JoinedTitle.Match(simplified);
            if (!match.Success) match = BilingualTitle.Match(simplified);
            return match.Success && !VersionLabel.IsMatch(match.Groups[2].Value)
                ? match.Groups[1].Value.Trim() : null;
        }

        // A bilingual single can have a local subtitle in place of its English name.
        // Require both album names to identify the single. Never shorten arbitrary album tracks.
        private static bool SameSingle(Edition e, Playback track, string key)
        {
            if (e.Instrumental || e.Duration < track.Duration - 6 || e.Duration > track.Duration + 12 ||
                !Full(e.Artist, track) || Canon(e.Album) != key) return false;
            if (Canon(e.Title) != key)
            {
                var subtitle = ChineseSubtitle.Match(Simplify(e.Title));
                if (!subtitle.Success || Canon(subtitle.Groups[1].Value) != key ||
                    AlternateRecording.IsMatch(subtitle.Groups[2].Value)) return false;
            }
            // Metadata-only candidates are checked again after downloading their timings.
            return (e.Lrc == null && e.WordTiming == null && e.Ttml == null) ||
                (e.Decode().LastVocal > 0 && e.Decode().LastVocal <= track.Duration + 2);
        }

        // Only consider a possible translation after ordinary recording matches fail.
        private static bool TranslatedTitle(Edition e, Playback track, string title)
        {
            if (e.Instrumental || Math.Abs(e.Duration - track.Duration) > 6 || !Full(e.Artist, track)) return false;
            var match = BilingualTitle.Match(Simplify(e.Title));
            return match.Success && Canon(match.Groups[1].Value) == Canon(title) &&
                !VersionLabel.IsMatch(match.Groups[2].Value);
        }

        private static bool AlbumMatches(Edition edition, Playback track)
        {
            return !string.IsNullOrWhiteSpace(track.Album) && Canon(edition.Album) == Canon(track.Album);
        }

        // Spotify may report a shorter playback interval than the catalog recording.
        // Only a full release match can justify a longer file. Keep the player's clock.
        private static bool LongerRelease(Edition e, Playback track, string title)
        {
            return !e.Instrumental && track.Duration > 0 && e.Duration > track.Duration + 6 &&
                e.Duration <= track.Duration + 12 && title == track.Title &&
                Canon(e.Title) == Canon(track.Title) && Full(e.Artist, track) &&
                AlbumMatches(e, track) && Canon(track.Album).Length > 0;
        }

        private static readonly Regex LiveSuffix = new Regex(@"(?:-\s*live|\(live\))\s*$", RegexOptions.IgnoreCase);
        private static readonly Regex Episode = new Regex(
            @"^(.+?)\s*第\s*([1-9][0-9]?|[一二三四五六七八九]?十[一二三四五六七八九]?|[一二三四五六七八九])\s*期\s*(?:\(live\))?\s*$",
            RegexOptions.IgnoreCase);

        private static string EpisodeKey(string album)
        {
            var match = Episode.Match(Simplify(album));
            if (!match.Success) return null;
            string show = Canon(match.Groups[1].Value), number = match.Groups[2].Value;
            if (show.Length == 0) return null;
            const string digits = "零一二三四五六七八九";
            int value;
            if (!int.TryParse(number, out value))
            {
                var parts = number.Split('十');
                value = parts.Length == 1 ? digits.IndexOf(number[0]) :
                    (parts[0].Length == 0 ? 1 : digits.IndexOf(parts[0][0])) * 10 +
                    (parts[1].Length == 0 ? 0 : digits.IndexOf(parts[1][0]));
            }
            return show + "/" + value;
        }

        // A media session may list only the lead for a live TV duet. Never drop a known guest.
        private static bool LiveEpisodeMatch(Edition e, Playback track, string episode)
        {
            if (episode == null || e.Instrumental || e.Duration < track.Duration - 2 || e.Duration > track.Duration + 12 ||
                !LiveSuffix.IsMatch(Simplify(e.Title)) || Canon(e.Title) != Canon(track.Title) ||
                EpisodeKey(e.Album) != episode) return false;
            // NetEase ranks metadata before fetching lyrics, then ranks the timed record again.
            if ((e.Lrc != null || e.WordTiming != null || e.Ttml != null) && e.Decode().LastVocal > track.Duration + 2)
                return false;
            if (Full(e.Artist, track)) return true;
            var credits = Regex.Split(e.Artist ?? "", @"\s*[,;&/、，]\s*");
            return credits.Length == 2 && ArtistKey(credits[0]).Length > 0 && ArtistKey(credits[1]).Length > 0 &&
                ArtistKey(track.Artist) == ArtistKey(track.LeadArtist) && ArtistKey(credits[0]) == ArtistKey(track.LeadArtist);
        }

        internal static bool Allowed(Playback track, Edition edition)
        {
            return edition != null && (track.IsExcluded == null || !track.IsExcluded(edition)) &&
                (edition.Source != UnisonSource || (edition.Credit != null && edition.Credit.Valid)) &&
                (edition.Source != HubSource || string.IsNullOrEmpty(edition.HubSpotifyId) || edition.HubSpotifyId == track.SpotifyId) &&
                (edition.Source != SpotifySource || string.IsNullOrEmpty(track.SpotifyId) || edition.Id == track.SpotifyId);
        }

        internal static IEnumerable<Edition> Rank(IEnumerable<Edition> editions, Playback track, string title, bool manual = false)
        {
            string target = SearchTitle(title);
            var soundtrack = SoundtrackTitle.Match(Simplify(title));
            string expected = GuestCredit.Match(Simplify(title)).Groups[1].Value;
            bool requireGuest = expected.Length > 0 && (manual || title != track.Title);
            if (expected.Length == 0) expected = GuestCredit.Match(Simplify(track.Title)).Groups[1].Value;
            string episode = title == track.Title && track.Duration > 0 && expected.Length == 0 &&
                !string.IsNullOrWhiteSpace(track.LeadArtist) && LiveSuffix.IsMatch(Simplify(title)) ? EpisodeKey(track.Album) : null;
            var candidates = editions.Where(e => Allowed(track, e)).ToList();
            var matches = candidates.Where(e => CompatibleGuests(e, track, expected) &&
                (!requireGuest || GuestCredit.IsMatch(Simplify(e.Title)) ||
                    ArtistKey(track.LeadArtist + "、" + expected) == ArtistKey(e.Artist)) &&
                (SoundtrackMatch(e, track, soundtrack) || LiveEpisodeMatch(e, track, episode) ||
                ((SearchTitle(e.Title) == target || (e.Aliases != null &&
                    e.Aliases.Any(alias => SearchTitle(e.Title + " (" + alias + ")") == target))) &&
                (Full(e.Artist, track) || ArtistKey(e.Artist) == ArtistKey(track.LeadArtist) ||
                    (expected.Length > 0 && ArtistKey(track.LeadArtist + "、" + expected) == ArtistKey(e.Artist))) &&
                (Math.Abs(e.Duration - track.Duration) <= (Full(e.Artist, track) ? 6 : 2) ||
                    LongerRelease(e, track, title))))).ToList();
            // An instrumental exact hit must not hide a plausible vocal version in the manual picker.
            if (expected.Length == 0 && (matches.Count == 0 || (manual && matches.All(e => e.Instrumental))))
                matches.AddRange(candidates.Where(e => TranslatedTitle(e, track, title)));
            if (matches.Count == 0 && expected.Length == 0 && title == track.Title && track.Duration > 0)
            {
                string key = Canon(ChineseTitle(Simplify(title)));
                if (key.Length >= 2 && (Canon(track.Album) == target || Canon(track.Album) == key))
                    matches.AddRange(candidates.Where(e => SameSingle(e, track, key)));
            }
            return matches
                .OrderBy(e => Math.Abs(e.Duration - track.Duration) > 6)
                .ThenBy(e => Math.Abs(e.Duration - track.Duration) > 2)
                .ThenByDescending(e => Full(e.Artist, track))
                .ThenByDescending(e => AlbumMatches(e, track))
                .ThenBy(e => Math.Abs(e.Duration - track.Duration))
                .ThenByDescending(e => !string.IsNullOrWhiteSpace(e.WordTiming) || !string.IsNullOrWhiteSpace(e.Ttml));
        }

        private static async Task<T> Json<T>(CatalogHttp http, string url, CancellationToken token)
        {
            using (var response = await http.Get(url, token).ConfigureAwait(false))
            {
                response.EnsureSuccessStatusCode();
                var data = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                return new JavaScriptSerializer
                {
                    MaxJsonLength = 8 * 1024 * 1024
                }.Deserialize<T>(data);
            }
        }

        private sealed class LrRecord
        {
            public string id { get; set; }
            public string trackName { get; set; }
            public string artistName { get; set; }
            public string albumName { get; set; }
            public string syncedLyrics { get; set; }
            public double? duration { get; set; }
            public bool instrumental { get; set; }
        }

        private sealed class SearchReply
        {
            public SearchBody result { get; set; }
            public int code { get; set; }
        }

        private sealed class SearchBody
        {
            public object[] songs { get; set; }
        }

        private sealed class Song
        {
            public string[] alias { get; set; }
            public long id { get; set; }
            public string name { get; set; }
            public Person[] artists { get; set; }
            public Person album { get; set; }
            public double duration { get; set; }
        }

        private sealed class Person
        {
            public string name { get; set; }
        }

        private sealed class TextBody
        {
            public string lyric { get; set; }
        }

        private sealed class Timings
        {
            public TextBody lrc { get; set; }
            public TextBody yrc { get; set; }
            public TextBody tlyric { get; set; }
            public TextBody ytlrc { get; set; }
            public int code { get; set; }
        }

        internal static async Task<List<Edition>> SearchSpellings(string title, string artist, CancellationToken token,
            Func<string, string, Task<List<Edition>>> search)
        {
            title = title ?? "";
            artist = artist ?? "";
            string simpleTitle = Simplify(title), simpleArtist = Simplify(artist);
            token.ThrowIfCancellationRequested();
            var hits = await search(simpleTitle, simpleArtist).ConfigureAwait(false);
            var soundtrack = SoundtrackTitle.Match(simpleTitle);
            string shorterTitle = soundtrack.Success ? soundtrack.Groups[1].Value.Trim() : ChineseTitle(simpleTitle);
            if (shorterTitle != null && !hits.Any(e => !e.Instrumental))
            {
                token.ThrowIfCancellationRequested();
                var shorter = await search(shorterTitle, simpleArtist).ConfigureAwait(false);
                if (shorter.Count > 0) hits = shorter;
            }
            if ((simpleTitle == title && simpleArtist == artist) || hits.Any(e => !e.Instrumental)) return hits;
            token.ThrowIfCancellationRequested();
            var original = await search(title, artist).ConfigureAwait(false);
            return original.Count > 0 ? original : hits;
        }

        private static bool InvalidCandidate(Exception ex)
        {
            // Framework number converters wrap invalid JSON fields in a plain Exception.
            ex = ex.GetBaseException();
            return ex is FormatException || ex is OverflowException || ex is ArgumentException ||
                ex is InvalidOperationException || ex is InvalidCastException;
        }

        // Convert each row separately. A malformed duration must not invalidate the full response.
        private static IEnumerable<T> Candidates<T>(object[] rows, CancellationToken token, Action partial) where T : class
        {
            var serializer = new JavaScriptSerializer();
            foreach (var row in rows ?? new object[0])
            {
                token.ThrowIfCancellationRequested();
                T candidate;
                try { candidate = serializer.ConvertToType<T>(row); }
                catch (Exception ex)
                {
                    if (!InvalidCandidate(ex)) throw;
                    partial();
                    continue;
                }
                if (candidate != null) yield return candidate;
            }
        }

        private static async Task<List<Edition>> Lr(Playback track, string title, string query, string artist,
            CancellationToken token, CatalogHttp http, bool all, Action partial)
        {
            var rows = await Json<object[]>(http, "https://lrclib.net/api/search?track_name=" + Uri.EscapeDataString(query)
                + "&artist_name=" + Uri.EscapeDataString(artist), token).ConfigureAwait(false);
            var hits = new List<Edition>();
            foreach (var r in Candidates<LrRecord>(rows, token, partial))
            {
                if (!r.instrumental && string.IsNullOrWhiteSpace(r.syncedLyrics)) continue;
                var e = new Edition { Source = "LRCLIB", Id = r.id, Title = r.trackName, Artist = r.artistName,
                    Album = r.albumName, Duration = r.duration ?? 0, Lrc = r.syncedLyrics, Instrumental = r.instrumental };
                if (e.Instrumental || e.Decode().Count > 0) hits.Add(e);
            }
            return Rank(hits, track, title, all).ToList();
        }

        private static async Task<List<Edition>> Netease(Playback track, string title, string query, string artist,
            CancellationToken token, bool all, CatalogHttp http, Action partial)
        {
            var data = await Json<SearchReply>(http, "https://music.163.com/api/search/get/web?type=1&limit=12&s=" + Uri.EscapeDataString(query + " " + artist), token).ConfigureAwait(false);
            if (data == null || data.code != 200)
                throw new HttpRequestException("网易云查询失败");
            var songs = data.result == null ? null : data.result.songs;
            var editions = Candidates<Song>(songs, token, partial).Select(s => new Edition {
                Source = "网易云", Id = s.id.ToString(), Title = s.name, Aliases = s.alias,
                Artist = string.Join("、", (s.artists ?? new Person[0]).Where(p => p != null).Select(p => p.name)),
                Album = s.album == null ? "" : s.album.name, Duration = s.duration / 1000 });
            var hits = new List<Edition>();
            bool unavailable = false;
            foreach (var e in Rank(editions, track, title, all).Take(3))
            {
                try
                {
                    var t = await Json<Timings>(http, "https://music.163.com/api/song/lyric/v1?id=" + e.Id + "&cp=false&lv=0&kv=0&tv=0&rv=0&yv=0&ytv=0&yrv=0", token).ConfigureAwait(false);
                    if (t == null || t.code != 200) { unavailable = true; continue; }
                    e.Lrc = StripCredits(t.lrc == null ? "" : t.lrc.lyric);
                    e.WordTiming = t.yrc == null ? null : t.yrc.lyric;
                    e.Translation = t.tlyric == null ? null : t.tlyric.lyric;
                    if (e.Decode().Count == 0) continue;
                    hits.Add(e);
                    if (!all) break;
                }
                catch (CatalogCooldown)
                {
                    if (hits.Count == 0) throw;
                    unavailable = true;
                    break;
                }
                catch (Exception ex)
                {
                    token.ThrowIfCancellationRequested();
                    if (!(ex is HttpRequestException || ex is OperationCanceledException || InvalidCandidate(ex))) throw;
                    unavailable = true;
                }
            }

            if (hits.Count == 0 && unavailable) throw new HttpRequestException("网易云歌词暂不可用");
            if (unavailable) partial();
            return hits;
        }

        private const string AmllRepository = "https://raw.githubusercontent.com/amll-dev/amll-ttml-db/refs/heads/main/";

        private static async Task<string> ReadAmll(string path, CancellationToken token, CatalogHttp http)
        {
            using (var response = await (http ?? DefaultHttp).Get(AmllRepository + path, token).ConfigureAwait(false))
            {
                if (response.StatusCode == System.Net.HttpStatusCode.NotFound) return null;
                response.EnsureSuccessStatusCode();
                if (response.Content == null || response.Content.Headers.ContentLength > 1024 * 1024) return null;
                var raw = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                return raw.Length > 1024 * 1024 || raw.IndexOf('\uFFFD') >= 0 ? null : raw;
            }
        }

        internal static async Task<Edition> SupplementWords(Edition song, CancellationToken token, CatalogHttp http)
        {
            // AMLL indexes authored word timings by the NetEase recording ID.
            if (song == null || song.Source != "网易云" || !Regex.IsMatch(song.Id ?? "", @"\A[0-9]{1,19}\z") ||
                song.Decode().HasWords)
                return null;
            using (var budget = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                budget.CancelAfter(TimeSpan.FromSeconds(3));
                // Both formats share a deadline. Never continue to YRC on a failed host or cooldown.
                foreach (var extension in new[] { ".ttml", ".yrc" })
                {
                    bool ttml = extension == ".ttml";
                    string raw = null;
                    bool viaHub = false;
                    try { raw = await ReadAmll("ncm-lyrics/" + song.Id + extension, budget.Token, http).ConfigureAwait(false); }
                    catch (HttpRequestException ex)
                    {
                        if (!ttml || ex is CatalogCooldown) throw;
                        viaHub = true;
                    }
                    if (viaHub)
                    {
                        // Only use the same recording, under the original deadline. A mirror miss remains retryable.
                        var reply = await Json<HubResponse<HubRow>>(http ?? DefaultHttp,
                            HubUrl + "get?ncmMusicId=" + song.Id, budget.Token).ConfigureAwait(false);
                        var row = reply == null || reply.status != 200 ? null : reply.data;
                        if (row == null || row.format != "ttml" || row.ncmMusicIds == null ||
                            !row.ncmMusicIds.Contains(song.Id) || string.IsNullOrWhiteSpace(row.lyrics))
                            throw new HttpRequestException();
                        raw = row.lyrics;
                    }
                    if (raw == null) continue;
                    var rich = new Edition
                    {
                        Source = viaHub ? HubWordSource : ttml ? "网易云 / AMLL TTML" : "网易云 / AMLL YRC",
                        Id = song.Id,
                        Title = song.Title,
                        Aliases = song.Aliases,
                        Artist = song.Artist,
                        Album = song.Album,
                        Duration = song.Duration,
                        Translation = song.Translation,
                        Ttml = ttml ? raw : null,
                        WordTiming = ttml ? null : raw
                    };
                    if (rich.Decode().HasWords) return rich;
                    if (viaHub) throw new HttpRequestException();
                }
                return null;
            }
        }

        private static string StripCredits(string lrc)
        {
            return Regex.Replace(lrc ?? "", @"(?im)^\[[\d:.]+\]\s*(?:作词|作曲|编曲|制作人|混音|母带|发行|监制|Producer|Composer|Lyricist|OP|SP)(?:\s+[a-z ]+)?\s*[:：][^\n]*(?:\n|$)", "");
        }

        internal static async Task<CatalogResult> Find(Playback track, string title, bool all, bool wantWords, bool wantTranslation,
            CancellationToken token, IProgress<Edition> preview = null, CatalogHttp requests = null, bool fallback = true,
            Edition revalidate = null)
        {
            var http = requests ?? DefaultHttp;
            bool partialLr = false, partialNetease = false;
            var lr = SearchSpellings(title, track.LeadArtist, token,
                (name, artist) => Lr(track, title, name, artist, token, http, all, () => partialLr = true));
            var netease = SearchSpellings(title, track.LeadArtist, token,
                (name, artist) => Netease(track, title, name, artist, token, all, http, () => partialNetease = true));
            var result = await Collect(track, title, wantWords || all, wantTranslation, token, preview, lr, netease, http, all).ConfigureAwait(false);
            if (partialLr) { result.LrStatus += "（部分失败）"; result.Failures++; }
            if (partialNetease) { result.NeteaseStatus += "（部分失败）"; result.Failures++; }
            if (fallback && result.Items.Count == 0)
                await FindCommunity(track, title, all, result, http, token, revalidate).ConfigureAwait(false);
            return result;
        }

        internal static async Task<CatalogResult> Collect(Playback track, string title, bool wantWords, bool wantTranslation,
            CancellationToken token, IProgress<Edition> preview, Task<List<Edition>> lr, Task<List<Edition>> netease,
            CatalogHttp http = null, bool manual = false)
        {
            var result = new CatalogResult();
            var pending = new List<Task> { netease, lr };
            Edition local = null, shown = null;
            Task<Edition> words = null;
            bool tryNetease = wantWords;
            if (wantWords && title == track.Title && ValidSpotifyId(track.SpotifyId))
            {
                result.SpotifyLookupId = track.SpotifyId;
                words = SpotifyWords(track, track.SpotifyId, token, http);
                pending.Add(words);
            }
            // A provider can finish late even after the song has changed.
            var cancelled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            pending.Add(cancelled.Task);
            using (token.Register(() => cancelled.TrySetResult(true)))
            while (pending.Count > 1)
            {
                var ready = await Task.WhenAny(pending).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                pending.Remove(ready);
                Edition candidate = null;
                if (ready == words)
                {
                    try
                    {
                        var rich = await words.ConfigureAwait(false);
                        token.ThrowIfCancellationRequested();
                        if (Allowed(track, rich))
                        {
                            tryNetease = false;
                            result.WordStatus = rich.Ttml == null ? "已匹配 YRC" : "已匹配 TTML";
                            if (rich.Source == HubWordSource) result.HubStatus = "已按录音 ID 匹配";
                            result.Items.Add(rich);
                            candidate = rich;
                        }
                        else result.WordStatus = "无逐字版本";
                    }
                    catch (Exception ex)
                    {
                        token.ThrowIfCancellationRequested();
                        // Both indices use the same host. Do not repeat a transport failure or cooldown.
                        tryNetease = false;
                        result.WordLookupFailed(ex);
                        result.Failures++;
                    }
                    words = null;
                }
                else
                {
                    List<Edition> hits;
                    try
                    {
                        hits = await (ready == netease ? netease : lr).ConfigureAwait(false);
                    }
                    catch (Exception ex)
                    {
                        token.ThrowIfCancellationRequested();
                        string cause = ex is OperationCanceledException ? "请求超时" : "查询失败";
                        var cooldown = ex as CatalogCooldown;
                        if (cooldown != null)
                        {
                            cause = "词库限流";
                            if (result.RetryAt == default(DateTimeOffset) || cooldown.Until < result.RetryAt)
                                result.RetryAt = cooldown.Until;
                        }
                        if (ready == netease) result.NeteaseStatus = cause;
                        else result.LrStatus = cause;
                        result.Failures++;
                        continue;
                    }
                    hits = hits.Where(e => Allowed(track, e) && (e.Instrumental || e.Decode().Count > 0)).ToList();
                    string status = hits.Count == 0 ? "未匹配" : hits.All(e => e.Instrumental) ? "纯音乐" : "已匹配";
                    if (ready == netease)
                    {
                        result.NeteaseStatus = status;
                        local = hits.FirstOrDefault(e => !e.Instrumental);
                    }
                    else result.LrStatus = status;
                    result.Items.AddRange(hits);
                    if (preview != null) candidate = hits.FirstOrDefault(e => TrustedPreview(e, track, title));
                }

                // Publish the first trustworthy line, then at most one word-timed upgrade.
                if (preview != null && candidate != null && TrustedPreview(candidate, track, title) &&
                    (shown == null || (wantWords && !shown.Decode().HasWords && candidate.Decode().HasWords)))
                {
                    token.ThrowIfCancellationRequested();
                    preview.Report(candidate);
                    shown = candidate;
                }
                // Start as soon as NetEase resolves. Only one AMLL download may be in flight.
                if (tryNetease && local != null && words == null)
                {
                    tryNetease = false;
                    if (!local.Decode().HasWords)
                    {
                        words = SupplementWords(local, token, http);
                        pending.Add(words);
                    }
                }
            }
            token.ThrowIfCancellationRequested();
            // Keep equal matches deterministic regardless of which provider responded first.
            var ranked = Rank(result.Items.OrderBy(e => e.Source == "LRCLIB" ? 0 : 1), track, title, manual).ToList();
            // A compilation or backing track can be closer in duration than the vocal release.
            result.Instrumental = result.Failures == 0 && ranked.All(e => e.Instrumental) &&
                ranked.Any(e => Full(e.Artist, track) && AlbumMatches(e, track));
            result.Items.Clear();
            // Among equally trustworthy exact recordings, prefer a requested timing or translation layer.
            result.Items.AddRange(ranked.Where(e => !e.Instrumental)
                .OrderByDescending(e => e.Source == SpotifySource && e.Id == track.SpotifyId)
                .ThenBy(e => Math.Abs(e.Duration - track.Duration) > 6)
                .ThenBy(e => Math.Abs(e.Duration - track.Duration) > 2)
                .ThenByDescending(e => Full(e.Artist, track))
                .ThenByDescending(e => AlbumMatches(e, track))
                .ThenByDescending(e => Math.Abs(e.Duration - track.Duration) <= 2 && wantWords && e.Decode().HasWords)
                .ThenByDescending(e => Math.Abs(e.Duration - track.Duration) <= 2 && wantTranslation && e.Decode().HasTranslation));
            return result;
        }

        private static bool TrustedPreview(Edition edition, Playback track, string title)
        {
            return Allowed(track, edition) && !edition.Instrumental && Math.Abs(edition.Duration - track.Duration) <= 2 &&
                Full(edition.Artist, track) && !TranslatedTitle(edition, track, title);
        }
    }
}
