using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace StillLyrics
{
    internal static class CatalogRegression
    {
        private sealed class Fixture : HttpMessageHandler
        {
            internal bool EmptyNetease, MixedLyrics, LimitLr, AlternateAlbum;
            internal int LrQueries, NeteaseQueries, FailedLyrics;
            internal string Agent;

            private static Task<HttpResponseMessage> Json(string data)
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) {
                    Content = new StringContent(data.Replace('\'', '"'), Encoding.UTF8, "application/json")
                });
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                var uri = request.RequestUri;
                if (uri.Host == "api.amllhub.bikonoo.com") return Json("{'status':200,'data':{'items':[]}}");
                if (uri.Host == "unison.betterlyrics.org")
                    return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
                if (uri.Host == "lrclib.net")
                {
                    LrQueries++;
                    Agent = request.Headers.UserAgent.ToString();
                    if (AlternateAlbum)
                        return Json("[{'id':'3','trackName':'Test','artistName':'A','albumName':'Other','duration':222,'instrumental':true}]");
                    if (LimitLr)
                    {
                        var response = new HttpResponseMessage((HttpStatusCode)429);
                        response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(60));
                        return Task.FromResult(response);
                    }
                    return Json(MixedLyrics ?
                        "[{'id':'3','trackName':'Test','artistName':'A','duration':100,'syncedLyrics':'[00:01]Good'}," +
                        "{'id':'4','trackName':'Other','artistName':'B','duration':200,'syncedLyrics':'[00:0１]Bad'}," +
                        "{'id':'5','duration':'invalid','syncedLyrics':'[00:02]Bad'}]" : "[]");
                }
                if (uri.Host != "music.163.com") throw new NotSupportedException();
                if (uri.AbsolutePath == "/api/search/get/web")
                {
                    NeteaseQueries++;
                    if (EmptyNetease) return Json("{'code':200,'result':{'songs':[]}}");
                    if (AlternateAlbum)
                        return Json("{'code':200,'result':{'songs':[" +
                            "{'id':9,'name':'Test','artists':[{'name':'A'}],'album':{'name':'Other'},'duration':219040}," +
                            "{'id':1,'name':'Test','artists':[{'name':'A'}],'album':{'name':'Original'},'duration':227207}]}}");
                    return Json("{'code':200,'result':{'songs':[" +
                        "{'id':1,'name':'Test','artists':[{'name':'A'}],'duration':100000}," +
                        "{'id':3,'name':'Broken','duration':'invalid'}," +
                        "{'id':2,'name':'Test','artists':[{'name':'A'}],'duration':101000}]}}");
                }
                if (uri.Query.Contains("id=9&")) return Json("{'code':200,'lrc':{'lyric':'[00:05.00]纯音乐，请欣赏'}}");
                if (uri.Query.Contains("id=1&")) return Json("{'code':200,'lrc':{'lyric':'[00:01]<00:01>First'}}");
                if (!uri.Query.Contains("id=2&")) throw new NotSupportedException();
                FailedLyrics++;
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
            }
        }

        private static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        internal static void Run()
        {
            CheckShortPlayback();
            CheckLiveEpisode();
            CheckBilingualSingle();
            CheckInstrumentalFallback();
            var timed = Lyrics.Parse("[00:00]<00:00>Timed");
            var translated = Lyrics.Parse("[00:00]Text", "[00:00]Translation", null);
            Check(LyricsCoordinator.ImprovesLayers(timed, translated, false, true) &&
                LyricsCoordinator.ImprovesLayers(translated, timed, true, false) &&
                !LyricsCoordinator.ImprovesLayers(timed, translated, true, true) &&
                !LyricsCoordinator.ImprovesLayers(translated, timed, true, true),
                "Protect enabled layers but allow a disabled layer to be traded for a requested one");
            var song = new Playback { Title = "Test", Artist = "A", LeadArtist = "A", Duration = 100 };
            var handler = new Fixture();
            using (var client = new HttpClient(handler))
            {
                var http = new CatalogHttp(client);
                Func<bool, CatalogResult> find = all => Catalog.Find(song, song.Title, all, false, false,
                    CancellationToken.None, requests: http).GetAwaiter().GetResult();
                var partial = find(true);
                Check(handler.FailedLyrics == 1 && partial.Items.Count == 1 && partial.Items[0].Id == "1" &&
                    partial.Items[0].Decode().At(1) == "First" && partial.NeteaseStatus.Contains("部分失败"),
                    "Malformed search metadata and a later 503 must not erase an earlier NetEase candidate");
                Check(handler.Agent == "StillLyrics/" + typeof(Catalog).Assembly.GetName().Version.ToString(3),
                    "Identify the running build in the catalog User-Agent");

                handler.EmptyNetease = handler.MixedLyrics = true;
                var mixed = find(false);
                Check(mixed.Items.Count == 1 && mixed.Items[0].Decode().At(1) == "Good" && mixed.LrStatus.Contains("部分失败"),
                    "Malformed LRCLIB records must not discard a match");

                handler.LimitLr = true;
                var sent = DateTimeOffset.UtcNow;
                var limited = find(false);
                Check(limited.Items.Count == 0 && limited.RetryAt >= sent.AddSeconds(60) &&
                    limited.NextRetrySeconds(0) >= 59, "Honor Retry-After instead of the first five-second retry");
                int lr = handler.LrQueries, netease = handler.NeteaseQueries;
                handler.EmptyNetease = false;
                var retry = find(false);
                Check(handler.LrQueries == lr && handler.NeteaseQueries == netease + 1 &&
                    retry.Items.Count == 1 && retry.Items[0].Id == "1", "Rate limits apply only to the affected catalog");
            }

            var byName = new Edition { Title = "Test (with Wanted)", Artist = "A", Duration = 100 };
            var byArtist = new Edition { Title = "Test", Artist = "A、Wanted", Duration = 100 };
            var wrong = new Edition { Title = "Test (feat. Other)", Artist = "A", Duration = 100 };
            var wrongArtist = new Edition { Title = "Test", Artist = "A、Other", Duration = 100 };
            var solo = new Edition { Title = "Test", Artist = "A", Duration = 100 };
            var hits = Catalog.Rank(new[] { wrong, byName, byArtist, wrongArtist, solo }, song, "Test (feat. Wanted)").ToList();
            Check(hits.Count == 2 && hits.Contains(byName) && hits.Contains(byArtist),
                "Manual guest credits must match either the title or the artist field");
            song.Title = "Test (feat. Wanted)";
            Check(Catalog.Rank(new[] { solo, byArtist }, song, song.Title, true).Single() == byArtist,
                "An explicit guest in an unchanged manual query must still be honored");
            song.Title = "花";
            var instrumental = new Edition { Title = "花", Artist = "A", Duration = 100, Instrumental = true };
            var vocal = new Edition { Title = "花 (Flower)", Artist = "A", Duration = 100, Lrc = "[00:01]Song" };
            var choices = new[] { instrumental, vocal };
            Check(Catalog.Rank(choices, song, song.Title).Single() == instrumental &&
                Catalog.Rank(choices, song, song.Title, true).Contains(vocal),
                "A manual search may surface vocal alternatives without changing automatic selection");
        }

        private static void CheckInstrumentalFallback()
        {
            var song = new Playback { Title = "Test", Artist = "A", LeadArtist = "A", Album = "Original", Duration = 218 };
            var handler = new Fixture { AlternateAlbum = true };
            using (var client = new HttpClient(handler))
            {
                var http = new CatalogHttp(client);
                Func<CatalogResult> find = () => Catalog.Find(song, song.Title, false, false, false,
                    CancellationToken.None, requests: http).GetAwaiter().GetResult();
                var result = find();
                Check(!result.Instrumental && result.Items.Count == 1 && result.Items[0].Id == "1",
                    "A 219.04s placeholder must yield to the same-album 227.207s vocal for 218s playback");
                handler.EmptyNetease = true;
                result = find();
                Check(!result.Instrumental && result.Items.Count == 0,
                    "A different album cannot confirm instrumental status");
                song.Album = "Other";
                Check(find().Instrumental, "Retain an explicit instrumental indication for the matching release");
            }
        }

        private static void CheckBilingualSingle()
        {
            var song = new Playback { Title = "夜航Night Flight", Artist = "Singer", LeadArtist = "Singer",
                Album = "夜航Night Flight", Duration = 201, PlayerMinimized = true };
            var original = new Edition { Title = "夜航 (越过海面)", Artist = song.Artist, Album = "夜航",
                Duration = 210.461, Lrc = "[00:17]One\n[03:14]Two" };
            Func<bool> matched = () => Catalog.Rank(new[] { original }, song, song.Title).Any();
            Check(matched(), "Recognize a translated single with a different Chinese subtitle");
            var exact = new Edition { Title = song.Title, Artist = song.Artist, Album = song.Album, Duration = 201 };
            Check(Catalog.Rank(new[] { original, exact }, song, song.Title).Single() == exact, "Exact recording first");
            foreach (string variant in new[] { "伴奏", "越过海面伴奏", "粤语版", "合唱版", "现场", "Live", "Remix", "翻唱" })
            {
                original.Title = "夜航 (" + variant + ")";
                Check(!matched(), "Reject alternate recording: " + variant);
            }
            original.Title = "夜航";
            Check(matched(), "Recognize the plain Chinese single title");
            var late = new Edition { Title = original.Title, Artist = song.Artist, Album = original.Album,
                Duration = 210, Lrc = "[00:17]One\n[03:28]Two" };
            Check(!Catalog.Rank(new[] { late }, song, song.Title).Any(), "Check final timestamp after fetching lyrics");
            song.Album = null;
            Check(!matched(), "Do not infer a single without release evidence");
            song.Album = "Other";
            Check(!matched(), "Do not shorten a bilingual album track");
            song.Album = song.Title;
            original.Album = "Another";
            Check(!matched(), "Different release");
            original.Album = "夜航";
            original.Artist = "Singer、Guest";
            Check(!matched(), "Different credits");
            original.Artist = song.Artist;
            original.Duration = 214;
            Check(!matched(), "Respect the longer-release cap");
            original.Duration = 210;
            song.Title = song.Album = "夜航 (Night Flight)";
            Check(matched(), "Parenthesized English translation on the player");
            song.Title = song.Album = "夜航Live";
            Check(!matched(), "An English version label is not a translation");
            int count = 0;
            Catalog.SearchSpellings("夜航Night Flight", "Singer", CancellationToken.None, (title, artist) => {
                count++;
                Check(title == (count == 1 ? "夜航Night Flight" : "夜航"), "Full name before shorter query");
                return Task.FromResult(new System.Collections.Generic.List<Edition>());
            }).GetAwaiter().GetResult();
            Check(count == 2, "Try the Chinese name once on a miss");
        }

        private static void CheckLiveEpisode()
        {
            var song = new Playback { Title = "Test - Live", Artist = "Singer", LeadArtist = "Singer",
                Album = "Show 2026 第6期 (Live)", Duration = 262, PlayerMinimized = true };
            var duet = new Edition { Title = "Test (Live)", Artist = "Singer、Guest",
                Album = "Show 2026 第六期", Duration = 271, Lrc = "[00:17]First\n[03:18]Second\n[04:21.67]End" };
            Func<bool> matched = () => Catalog.Rank(new[] { duet }, song, song.Title).Any();
            Check(matched(), "Live episode: Spotify may omit a guest, spell out the episode differently and end early");
            var late = new Edition { Title = duet.Title, Artist = duet.Artist, Album = duet.Album, Duration = 271,
                Lrc = "[00:17]First\n[04:29]End" };
            Check(!Catalog.Rank(new[] { late }, song, song.Title).Any(), "Reject a vocal extending past playback");
            song.Album = "Show 2026 第12期 (Live)";
            duet.Album = "Show 2026 第十二期";
            Check(matched(), "Recognize two-digit episode numbers");
            song.Album = "Show 2026 第6期 (Live)";
            duet.Album = "Show 2026 第六期";
            var closer = new Edition { Title = song.Title, Artist = song.Artist, Album = song.Album, Duration = 262 };
            Check(Catalog.Rank(new[] { duet, closer }, song, song.Title).First() == closer, "Prefer an ordinary exact match");
            foreach (var album in new[] { null, "Show 2026 第七期", "Show 2025 第六期", "Show 2026 第六期 Remix" })
            {
                duet.Album = album;
                Check(!matched(), "Require the same show, season and episode");
            }
            duet.Album = "Show 2026 第六期";
            duet.Title = "Test";
            Check(!matched(), "Reject a studio version");
            duet.Title = "Test (Live)";
            duet.Artist = "Other、Singer";
            Check(!matched(), "Reject a different lead");
            duet.Artist = "Singer、Guest";
            song.Artist = "Singer、Other";
            Check(!matched(), "Do not override an explicit guest");
            song.Artist = "Singer";
            duet.Duration = 275;
            Check(!matched(), "Keep the 12 second cap");
            duet.Duration = 271;
            duet.Instrumental = true;
            Check(!matched(), "Do not infer an instrumental from partial credits");
        }

        private static void CheckShortPlayback()
        {
            var song = new Playback { Title = "Test", Artist = "Singer", LeadArtist = "Singer",
                Album = "First (Deluxe)", Duration = 198 };
            var longer = new Edition { Title = "Test", Artist = "Singer", Album = "First  (Deluxe)", Duration = 207.199 };
            var nearer = new Edition { Title = "Test", Artist = "Singer", Album = "First", Duration = 201 };
            var candidates = new[] {
                longer, nearer,
                new Edition { Title = "Test", Artist = "Singer", Album = song.Album, Duration = 211 },
                new Edition { Title = "Test", Artist = "Singer", Album = song.Album, Duration = 189 },
                new Edition { Title = "Test", Artist = "Singer", Album = "Other", Duration = 207 },
                new Edition { Title = "Test (Live)", Artist = "Singer", Album = song.Album, Duration = 207 },
                new Edition { Title = "Test", Artist = "Guest", Album = song.Album, Duration = 207 },
                new Edition { Title = "Test", Artist = "Singer", Album = song.Album, Duration = 207, Instrumental = true }
            };
            Check(Catalog.Rank(candidates, song, song.Title).SequenceEqual(new[] { nearer, longer }),
                "Only a full release match may extend the duration window, after ordinary hits");
            song.Artist = "Singer、Guest";
            Check(!Catalog.Rank(candidates, song, song.Title).Any(), "Lead alone cannot justify a longer release");
            song.Artist = "Singer";
            song.Album = null;
            Check(Catalog.Rank(candidates, song, song.Title).Single() == nearer, "No longer release without album evidence");
        }
    }
}
