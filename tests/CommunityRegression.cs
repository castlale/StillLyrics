using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace StillLyrics
{
    internal static class CommunityRegression
    {
        private sealed class Fixture : HttpMessageHandler
        {
            internal string HubAlbum = "Album", Sync = "linesync", Artist = "Singer";
            internal bool Primary, FailHub, Revalidated;
            internal string Video = "ABCDEFGHIJK";
            internal string[] SpotifyIds;
            internal int HubCalls, UnisonCalls;
            internal CancellationTokenSource Cancel;
            private static Task<HttpResponseMessage> Reply(object body)
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) {
                    Content = new StringContent(new JavaScriptSerializer().Serialize(body))
                });
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                var uri = request.RequestUri;
                if (uri.Host == "lrclib.net")
                    return Reply(Primary ? new object[] { new { id = 4, trackName = "Song", artistName = "Singer",
                        duration = 120, syncedLyrics = "[00:02]Primary" } } : new object[0]);
                if (uri.Host == "music.163.com") return Reply(new { code = 200, result = new { songs = new object[0] } });
                if (uri.Host == "api.amllhub.bikonoo.com")
                {
                    HubCalls++;
                    if (FailHub) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
                    var row = new { id = 1234567890123456L, musicNames = new[] { "Song" }, artistNames = new[] { Artist },
                        albumNames = new[] { HubAlbum }, spotifyIds = SpotifyIds, format = "ttml",
                        lyrics = "<tt><body><div><p begin='2s' end='4s'>First</p><p begin='108s' end='112s'>Last</p></div></body></tt>" };
                    if (uri.AbsolutePath == "/v1/lyrics/search") return Reply(new { status = 200, data = new { items = new[] { row } } });
                    if (uri.Query.Contains("1234567890123456")) return Reply(new { status = 200, data = row });
                }
                if (uri.Host == "unison.betterlyrics.org")
                {
                    UnisonCalls++;
                    if (Cancel != null) Cancel.Cancel();
                    if (request.Headers.IfNoneMatch.Any(h => h.Tag == "\"abc\""))
                    {
                        Revalidated = true;
                        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotModified));
                    }
                    if (!uri.Query.Contains("duration=120")) throw new InvalidOperationException("Duration missing");
                    var reply = Reply(new { success = true, data = new { song = "Song", artist = Artist, album = "Album",
                        id = 77, videoId = Video, syncType = Sync, format = "lrc", lyrics = "[00:02]One\n[01:48]Two",
                        submitter = new { keyId = new string('a',64), displayName = "Tester" } } });
                    reply.Result.Headers.ETag = new System.Net.Http.Headers.EntityTagHeaderValue("\"abc\"");
                    return reply;
                }
                throw new NotSupportedException();
            }
        }

        private static void Check(bool valid, string reason)
        {
            if (!valid) throw new InvalidOperationException(reason);
        }

        internal static void Run()
        {
            var notice = new Edition { Source = Catalog.HubSource,
                Ttml = "<tt><body><div><p begin='1s' end='118s'>纯音乐，请欣赏</p></div></body></tt>" };
            Check(notice.Decode().Count == 0, "Reject instrumental notices in online TTML and cached entries");
            var song = new Playback { Title = "Song", Artist = "Singer", LeadArtist = "Singer", Album = "Album", Duration = 120 };
            var provider = new Fixture { Primary = true };
            using (var client = new HttpClient(provider))
            {
                var http = new CatalogHttp(client);
                Func<CatalogResult> find = () => Catalog.Find(song, song.Title, false, false, false,
                    CancellationToken.None, requests: http).GetAwaiter().GetResult();
                Check(find().Items.Single().Source == "LRCLIB" && provider.HubCalls + provider.UnisonCalls == 0,
                    "Do not contact fallback hosts for a primary hit");
                provider.Primary = false;
                var result = find();
                Check(result.Items.Count == 2 && result.Items.Any(e => e.Source == "AMLL Hub" && e.Decode().At(3) == "First") &&
                    result.Items.Any(e => e.Source == "Unison" && e.Decode().At(3) == "One"),
                    "Recover timed community lyrics without a platform ID or word highlighting");
                var hub = result.Items.Single(e => e.Source == Catalog.HubSource);
                var unison = result.Items.Single(e => e.Source == Catalog.UnisonSource);
                Check(TrackChoice.VersionKey(hub) != null && TrackChoice.VersionKey(unison) != null, "Support exclusions");
                song.IsExcluded = e => e.Source == Catalog.HubSource;
                Check(find().Items.Single().Source == Catalog.UnisonSource, "An excluded Hub version cannot reappear");
                song.IsExcluded = null;
                song.SpotifyId = new string('a', 22);
                provider.SpotifyIds = new[] { new string('b', 22) };
                Check(find().Items.Single().Source == Catalog.UnisonSource, "Reject a conflicting Hub recording ID");
                song.SpotifyId = null;
                provider.SpotifyIds = null;
                provider.HubAlbum = "Other";
                provider.Sync = "plain";
                Check(find().Items.Count == 0, "Do not auto-use a different album or plain lyrics");
                var manual = Catalog.Find(song, song.Title, true, false, false, CancellationToken.None, requests: http)
                    .GetAwaiter().GetResult();
                Check(manual.Items.Single().Source == Catalog.HubSource, "Manual search can review an unverified album");
                provider.Sync = "linesync";
                provider.Video = "../not-safe";
                Check(find().Items.Count == 0, "Reject untrusted credit links");
                provider.Video = "ABCDEFGHIJK";
                provider.Artist = "Cover";
                Check(find().Items.Count == 0, "Reject a different singer");
                provider.Artist = "Singer";
                provider.FailHub = true;
                provider.Sync = "plain";
                var uncertain = new CatalogResult { Instrumental = true };
                Catalog.FindCommunity(song, song.Title, false, uncertain, http, CancellationToken.None, null).GetAwaiter().GetResult();
                Check(!uncertain.Instrumental && uncertain.NextRetrySeconds(0) > 0, "An incomplete lookup should retry");
                provider.Sync = "linesync";
                var partial = find();
                Check(partial.Items.Single().Source == Catalog.UnisonSource && partial.Failures == 1 &&
                    partial.NextRetrySeconds(0) == 0, "One host failing must not discard working lyrics");
                string folder = Path.Combine(Path.GetTempPath(), "StillLyrics-Sources-" + Guid.NewGuid().ToString("N"));
                try
                {
                    var disk = new LyricCache(folder);
                    disk.Write(song, hub);
                    Check(disk.Read(song).Decode().At(3) == "First", "Hub cache must survive without fabricated duration");
                    disk.Write(song, unison);
                    int sent = provider.UnisonCalls;
                    var queue = new LyricsCoordinator(folder, http);
                    CatalogResult loaded = null;
                    queue.Load(song, false, false, false, false, null, x => loaded = x).GetAwaiter().GetResult();
                    Check(loaded.Items.Single().Credit.DisplayName == "Tester" && provider.UnisonCalls == sent,
                        "Restore credits and lyrics offline");
                    queue.Load(song, true, false, false, false, null, x => loaded = x).GetAwaiter().GetResult();
                    Check(provider.Revalidated && loaded.Items.Single().Decode().At(3) == "One",
                        "Forced refresh sends ETag and handles a 304");
                }
                finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
                using (provider.Cancel = new CancellationTokenSource())
                {
                    bool cancelled = false;
                    try { Catalog.Find(song, song.Title, false, false, false, provider.Cancel.Token, requests: http).GetAwaiter().GetResult(); }
                    catch (OperationCanceledException) { cancelled = true; }
                    Check(cancelled, "A skip must cancel the community lookup");
                }
            }
            Console.WriteLine("Community fallback: routing, exclusions, credits, cache, 304, failures and skip passed.");
        }

        internal static void Online()
        {
            using (var client = new HttpClient())
            {
                var http = new CatalogHttp(client);
                var chinese = new Playback { Title = "第57次取消发送", Artist = "菲菲公主", LeadArtist = "菲菲公主",
                    Album = "第57次取消发送", Duration = 175 };
                var english = new Playback { Title = "Blinding Lights", Artist = "The Weeknd", LeadArtist = "The Weeknd",
                    Album = "Blinding Lights", Duration = 202 };
                foreach (var song in new[] { chinese, english })
                {
                    var found = new CatalogResult();
                    Catalog.FindCommunity(song, song.Title, false, found, http, CancellationToken.None, null).GetAwaiter().GetResult();
                    var hit = found.Items.FirstOrDefault(e => e.Source == (song == chinese ? Catalog.HubSource : Catalog.UnisonSource));
                    Console.WriteLine("Online community: Hub {0}, Unison {1}, expected lines {2}",
                        found.HubStatus, found.UnisonStatus, hit == null ? 0 : hit.Decode().Count);
                    Check(hit != null && hit.Decode().Count >= 10 && hit.Decode().HasWords, "Expected synced community lyrics");
                }
            }
        }
    }
}
