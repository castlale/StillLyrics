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
        public bool Instrumental { get; set; }

        private Lyrics decoded;
        internal Lyrics Decode()
        {
            return decoded ?? (decoded = Lyrics.Parse(Lrc, Translation, WordTiming));
        }
    }

    internal sealed class CatalogResult
    {
        internal readonly List<Edition> Items = new List<Edition>();
        internal int Failures;
        internal bool Instrumental;
        internal string LrStatus, NeteaseStatus, WordStatus;

        internal int NextRetrySeconds(int previous)
        {
            if (Failures == 0 || Instrumental || Items.Count > 0) return 0;
            return previous == 0 ? 5 : Math.Min(60, previous * 2);
        }
    }

    internal static class Catalog
    {
        private static readonly HttpClient Http = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(8)
        };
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

        internal static IEnumerable<Edition> Rank(IEnumerable<Edition> editions, Playback track, string title)
        {
            string target = SearchTitle(title);
            var soundtrack = SoundtrackTitle.Match(Simplify(title));
            string expected = GuestCredit.Match(Simplify(track.Title)).Groups[1].Value;
            var candidates = editions.ToList();
            var matches = candidates.Where(e => CompatibleGuests(e, track, expected) && (SoundtrackMatch(e, track, soundtrack) ||
                ((SearchTitle(e.Title) == target || (e.Aliases != null &&
                    e.Aliases.Any(alias => SearchTitle(e.Title + " (" + alias + ")") == target))) &&
                (Full(e.Artist, track) || ArtistKey(e.Artist) == ArtistKey(track.LeadArtist) ||
                    (expected.Length > 0 && ArtistKey(track.LeadArtist + "、" + expected) == ArtistKey(e.Artist))) &&
                Math.Abs(e.Duration - track.Duration) <= (Full(e.Artist, track) ? 6 : 2)))).ToList();
            if (matches.Count == 0 && expected.Length == 0)
                matches = candidates.Where(e => TranslatedTitle(e, track, title)).ToList();
            return matches
                .OrderBy(e => Math.Abs(e.Duration - track.Duration) > 2)
                .ThenByDescending(e => Full(e.Artist, track))
                .ThenByDescending(e => AlbumMatches(e, track))
                .ThenBy(e => Math.Abs(e.Duration - track.Duration))
                .ThenByDescending(e => !string.IsNullOrWhiteSpace(e.WordTiming));
        }

        private static async Task<T> Json<T>(string url, CancellationToken token, bool netease)
        {
            using (var request = new HttpRequestMessage(HttpMethod.Get, url))
            {
                request.Headers.UserAgent.ParseAdd("StillLyrics/2.0");
                if (netease)
                    request.Headers.Referrer = new Uri("https://music.163.com/");
                using (var response = await Http.SendAsync(request, token).ConfigureAwait(false))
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
            public Song[] songs { get; set; }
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
            if (soundtrack.Success && !hits.Any(e => !e.Instrumental))
            {
                token.ThrowIfCancellationRequested();
                var shorter = await search(soundtrack.Groups[1].Value.Trim(), simpleArtist).ConfigureAwait(false);
                if (shorter.Count > 0) hits = shorter;
            }
            if ((simpleTitle == title && simpleArtist == artist) || hits.Any(e => !e.Instrumental)) return hits;
            token.ThrowIfCancellationRequested();
            var original = await search(title, artist).ConfigureAwait(false);
            return original.Count > 0 ? original : hits;
        }

        private static async Task<List<Edition>> Lr(Playback track, string title, string query, string artist, CancellationToken token)
        {
            var rows = await Json<LrRecord[]>("https://lrclib.net/api/search?track_name=" + Uri.EscapeDataString(query)
                + "&artist_name=" + Uri.EscapeDataString(artist), token, false).ConfigureAwait(false);
            return Rank((rows ?? new LrRecord[0]).Where(r => r.instrumental || !string.IsNullOrWhiteSpace(r.syncedLyrics))
                .Select(r => new Edition { Source = "LRCLIB", Id = r.id,
                Title = r.trackName, Artist = r.artistName, Album = r.albumName, Duration = r.duration ?? 0,
                Lrc = r.syncedLyrics, Instrumental = r.instrumental })
                .Where(e => e.Instrumental || e.Decode().Count > 0), track, title).ToList();
        }

        private static async Task<List<Edition>> Netease(Playback track, string title, string query, string artist, CancellationToken token, bool all)
        {
            var data = await Json<SearchReply>("https://music.163.com/api/search/get/web?type=1&limit=12&s=" + Uri.EscapeDataString(query + " " + artist), token, true).ConfigureAwait(false);
            if (data == null || data.code != 200)
                throw new HttpRequestException("网易云查询失败");
            var songs = data.result == null ? null : data.result.songs;
            var editions = (songs ?? new Song[0]).Select(s => new Edition { Source = "网易云", Id = s.id.ToString(), Title = s.name, Aliases = s.alias, Artist = string.Join("、", (s.artists ?? new Person[0]).Select(p => p.name)), Album = s.album == null ? "" : s.album.name, Duration = s.duration / 1000 });
            var hits = new List<Edition>();
            bool unavailable = false;
            foreach (var e in Rank(editions, track, title).Take(3))
            {
                var t = await Json<Timings>("https://music.163.com/api/song/lyric/v1?id=" + e.Id + "&cp=false&lv=0&kv=0&tv=0&rv=0&yv=0&ytv=0&yrv=0", token, true).ConfigureAwait(false);
                if (t == null || t.code != 200)
                {
                    unavailable = true;
                    continue;
                }
                e.Lrc = StripCredits(t.lrc == null ? "" : t.lrc.lyric);
                e.WordTiming = t.yrc == null ? null : t.yrc.lyric;
                e.Translation = t.tlyric == null ? null : t.tlyric.lyric;
                if (e.Decode().Count == 0)
                    continue;
                hits.Add(e);
                if (!all)
                    break;
            }

            if (hits.Count == 0 && unavailable) throw new HttpRequestException("网易云歌词暂不可用");
            return hits;
        }

        private static async Task<Edition> SupplementWords(Edition song, CancellationToken token)
        {
            // AMLL indexes authored word timings by the NetEase recording ID.
            if (song == null || song.Decode().HasWords)
                return null;
            using (var budget = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                budget.CancelAfter(TimeSpan.FromSeconds(3));
                var url = "https://raw.githubusercontent.com/amll-dev/amll-ttml-db/refs/heads/main/ncm-lyrics/" + song.Id + ".yrc";
                using (var response = await Http.GetAsync(url, budget.Token).ConfigureAwait(false))
                {
                    if (response.StatusCode == System.Net.HttpStatusCode.NotFound) return null;
                    response.EnsureSuccessStatusCode();
                    var raw = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    var rich = new Edition
                    {
                        Source = "网易云 / AMLL",
                        Id = song.Id,
                        Title = song.Title,
                        Aliases = song.Aliases,
                        Artist = song.Artist,
                        Album = song.Album,
                        Duration = song.Duration,
                        Translation = song.Translation,
                        WordTiming = raw
                    };
                    return rich.Decode().HasWords ? rich : null;
                }
            }
        }

        private static string StripCredits(string lrc)
        {
            return Regex.Replace(lrc ?? "", @"(?im)^\[[\d:.]+\]\s*(?:作词|作曲|编曲|制作人|混音|母带|发行|监制|Producer|Composer|Lyricist|OP|SP)(?:\s+[a-z ]+)?\s*[:：][^\n]*(?:\n|$)", "");
        }

        internal static Task<CatalogResult> Find(Playback track, string title, bool all, bool wantWords, bool wantTranslation,
            CancellationToken token, IProgress<Edition> preview = null)
        {
            var lr = SearchSpellings(title, track.LeadArtist, token,
                (name, artist) => Lr(track, title, name, artist, token));
            var netease = SearchSpellings(title, track.LeadArtist, token,
                (name, artist) => Netease(track, title, name, artist, token, all));
            return Collect(track, title, wantWords || all, wantTranslation, token, preview, lr, netease);
        }

        internal static async Task<CatalogResult> Collect(Playback track, string title, bool wantWords, bool wantTranslation,
            CancellationToken token, IProgress<Edition> preview, Task<List<Edition>> lr, Task<List<Edition>> netease)
        {
            var result = new CatalogResult();
            var pending = new List<Task<List<Edition>>> { lr, netease };
            Edition local = null;
            while (pending.Count > 0)
            {
                var ready = await Task.WhenAny(pending).ConfigureAwait(false);
                pending.Remove(ready);
                List<Edition> hits;
                try
                {
                    hits = await ready.ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    token.ThrowIfCancellationRequested();
                    string cause = ex is OperationCanceledException ? "请求超时" : "查询失败";
                    if (ready == netease) result.NeteaseStatus = cause;
                    else result.LrStatus = cause;
                    result.Failures++;
                    continue;
                }
                token.ThrowIfCancellationRequested();
                hits = hits.Where(e => e.Instrumental || e.Decode().Count > 0).ToList();
                string status = hits.Count == 0 ? "未匹配" : hits.All(e => e.Instrumental) ? "纯音乐" : "已匹配";
                if (ready == netease)
                {
                    result.NeteaseStatus = status;
                    local = hits.FirstOrDefault();
                }
                else result.LrStatus = status;
                result.Items.AddRange(hits);
                if (preview == null) continue;
                var first = hits.FirstOrDefault(e => !e.Instrumental && Math.Abs(e.Duration - track.Duration) <= 2 &&
                    Full(e.Artist, track) && !TranslatedTitle(e, track, title));
                if (first == null) continue;
                preview.Report(first);
                preview = null;
            }

            if (wantWords && local != null && !local.Decode().HasWords)
            {
                try
                {
                    var rich = await SupplementWords(local, token).ConfigureAwait(false);
                    result.WordStatus = rich == null ? "无逐字版本" : "已匹配";
                    if (rich != null) result.Items.Add(rich);
                }
                catch (Exception ex)
                {
                    token.ThrowIfCancellationRequested();
                    result.WordStatus = ex is OperationCanceledException ? "请求超时" : "查询失败";
                    result.Failures++;
                }
            }
            token.ThrowIfCancellationRequested();
            // Keep equal matches deterministic regardless of which provider responded first.
            var ranked = Rank(result.Items.OrderBy(e => e.Source == "LRCLIB" ? 0 : 1), track, title).ToList();
            result.Instrumental = ranked.Count > 0 && ranked.All(e => e.Instrumental) && result.Failures == 0;
            result.Items.Clear();
            // Among equally trustworthy exact recordings, prefer a requested timing or translation layer.
            result.Items.AddRange(ranked.Where(e => !e.Instrumental)
                .OrderBy(e => Math.Abs(e.Duration - track.Duration) > 2)
                .ThenByDescending(e => Full(e.Artist, track))
                .ThenByDescending(e => AlbumMatches(e, track))
                .ThenByDescending(e => Math.Abs(e.Duration - track.Duration) <= 2 && wantWords && e.Decode().HasWords)
                .ThenByDescending(e => Math.Abs(e.Duration - track.Duration) <= 2 && wantTranslation && e.Decode().HasTranslation));
            return result;
        }
    }
}
