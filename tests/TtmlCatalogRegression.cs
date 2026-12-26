using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace StillLyrics
{
    internal static class TtmlCatalogRegression
    {
        private const string Id = "3352471160";
        private const string Header =
            "<tt xmlns='http://www.w3.org/ns/ttml' xmlns:ttm='http://www.w3.org/ns/ttml#metadata' " +
            "xmlns:amll='http://www.example.com/ns/amll'><head><metadata>" +
            "<amll:meta key='ncmMusicId' value='" + Id + "'/></metadata></head>" +
            "<body><div><p begin='00:01.000' end='00:03.000'>";
        private const string Footer = "</p></div></body></tt>";
        private const string Ttml = Header +
            "<span begin='00:01.000' end='00:02.000'>Vo</span><span begin='00:02.000' end='00:03.000'>cals</span>" +
            "<span ttm:role='x-translation' xml:lang='zh-Hans'>译文</span>" + Footer;
        private const string Yrc = "[1000,2000](1000,1000,0)Voc(2000,1000,0)als";

        private sealed class Fixture : HttpMessageHandler
        {
            internal string Xml = Ttml;
            internal bool MissingYrc, NativeWords, Limited, Transient;
            internal string MirrorId = Id;
            internal CancellationTokenSource CancelOnTtml;
            internal TaskCompletionSource<HttpResponseMessage> Delayed;
            internal readonly List<string> Requests = new List<string>();

            internal CatalogResult Find(bool all = false, bool words = true)
            {
                var song = new Playback { Title = "Fixture", Artist = "Singer", LeadArtist = "Singer", Duration = 120 };
                var token = CancelOnTtml == null ? CancellationToken.None : CancelOnTtml.Token;
                using (var client = new HttpClient(this))
                    return Catalog.Find(song, song.Title, all, words, true, token, requests: new CatalogHttp(client))
                        .GetAwaiter().GetResult();
            }

            private static Task<HttpResponseMessage> Reply(string body, string type = "application/json")
            {
                if (body == null) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
                if (type == "application/json") body = body.Replace('\'', '"');
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) {
                    Content = new StringContent(body, Encoding.UTF8, type)
                });
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                var uri = request.RequestUri;
                if (uri.Host == "lrclib.net") return Reply("[]");
                if (uri.Host == "music.163.com" && uri.AbsolutePath == "/api/search/get/web")
                    return Reply("{'code':200,'result':{'songs':[{'id':" + Id +
                        ",'name':'Fixture','artists':[{'name':'Singer'}],'duration':120000}]}}");
                if (uri.Host == "music.163.com" && uri.AbsolutePath == "/api/song/lyric/v1" &&
                    uri.Query.Contains("id=" + Id + "&"))
                    return Reply("{'code':200,'lrc':{'lyric':'[00:01]Vocals'}" +
                        (NativeWords ? ",'yrc':{'lyric':'" + Yrc + "'}" : "") + "}");

                const string path = "/amll-dev/amll-ttml-db/refs/heads/main/ncm-lyrics/" + Id;
                if (uri.Host == "api.amllhub.bikonoo.com" && uri.PathAndQuery == "/v1/lyrics/get?ncmMusicId=" + Id)
                {
                    Requests.Add("hub");
                    var json = new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(new {
                        status = 200, data = new { ncmMusicIds = new[] { MirrorId }, format = "ttml", lyrics = Xml }
                    });
                    return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) {
                        Content = new StringContent(json, Encoding.UTF8, "application/json")
                    });
                }
                if (uri.Host == "raw.githubusercontent.com" && uri.AbsolutePath == path + ".ttml")
                {
                    Requests.Add("ttml");
                    if (Transient && Requests.Count == 1)
                        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
                    if (Delayed != null) return Delayed.Task;
                    if (CancelOnTtml != null)
                    {
                        CancelOnTtml.Cancel();
                        token.ThrowIfCancellationRequested();
                    }
                    if (!Limited) return Reply(Xml, "application/ttml+xml");
                    var limited = new HttpResponseMessage((HttpStatusCode)429);
                    limited.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(60));
                    return Task.FromResult(limited);
                }
                if (uri.Host == "raw.githubusercontent.com" && uri.AbsolutePath == path + ".yrc")
                {
                    Requests.Add("yrc");
                    return Reply(MissingYrc ? null : Yrc, "text/plain");
                }
                Requests.Add(uri.AbsoluteUri);
                throw new NotSupportedException(uri.AbsoluteUri);
            }
        }

        private static void Check(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }

        private static void CheckYrcFallback(string xml, string reason)
        {
            var handler = new Fixture { Xml = xml };
            var best = handler.Find().Items.FirstOrDefault();
            string next;
            var line = best == null ? null : best.Decode().Current(1.25, out next);
            Check(handler.Requests.SequenceEqual(new[] { "ttml", "yrc" }) &&
                best != null && best.Source.Contains("AMLL") && best.WordTiming == Yrc &&
                line != null && line.Text == "Vocals" && line.Highlight(1.25) == 3, reason);
        }

        private static void CheckOriginal(Fixture handler, string[] requests, string reason)
        {
            var best = handler.Find().Items.SingleOrDefault();
            Check(handler.Requests.SequenceEqual(requests) && best != null && best.Source == "网易云" &&
                best.Decode().At(1.25) == "Vocals" && !best.Decode().HasWords, reason);
        }

        internal static void Run()
        {
            CheckCache();
            var handler = new Fixture();
            var best = handler.Find().Items.FirstOrDefault();
            string next;
            var line = best == null ? null : best.Decode().Current(1.25, out next);
            Check(handler.Requests.SequenceEqual(new[] { "ttml" }) && best != null && best.Id == Id &&
                best.Source.Contains("AMLL") && best.Ttml == Ttml && line != null && line.Text == "Vocals" &&
                line.Highlight(1.25) == 2 && line.Highlight(2.25) == 6 && line.Translation == "译文",
                "Prefer the matching TTML, including word timing and translation, without a YRC request");

            var transient = new Fixture { Transient = true };
            Check(transient.Find().Items.First().Source == Catalog.HubWordSource && transient.Requests.SequenceEqual(new[] { "ttml", "hub" }),
                "Recover from a 503 by recording ID within the original deadline");
            CheckOriginal(new Fixture { Transient = true, MirrorId = "42" }, new[] { "ttml", "hub" }, "Reject conflicting mirror ID");
            CheckYrcFallback(null, "Missing TTML falls back to YRC");
            CheckYrcFallback("<tt><body>", "Malformed TTML falls back to YRC");
            CheckYrcFallback(Header + "Vocals" + Footer, "Line-only TTML falls back to YRC");
            CheckYrcFallback(Header + "Vocals<span ttm:role='x-bg'>" +
                "<span begin='00:01.500' end='00:02.000'>echo</span></span>" + Footer,
                "Backing vocal timestamps must not count as lead word timing");
            CheckYrcFallback(Ttml.Replace(Id, "42"), "Conflicting ncmMusicId must not supply word timing");
            CheckOriginal(new Fixture { Xml = null, MissingYrc = true }, new[] { "ttml", "yrc" },
                "Missing both AMLL formats retains the original timed line");
            CheckOriginal(new Fixture { Limited = true }, new[] { "ttml" },
                "Retry-After blocks YRC on the same host and preserves the original lyrics");

            using (var cancel = new CancellationTokenSource())
            {
                handler = new Fixture { CancelOnTtml = cancel };
                bool cancelled = false;
                try { handler.Find(); }
                catch (OperationCanceledException) { cancelled = true; }
                Check(cancelled && cancel.IsCancellationRequested && handler.Requests.SequenceEqual(new[] { "ttml" }),
                    "Cancellation during TTML must propagate without a fallback request");
            }

            handler = new Fixture { NativeWords = true };
            best = handler.Find().Items.SingleOrDefault();
            Check(handler.Requests.Count == 0 && best != null && best.Decode().HasWords,
                "Native word timing needs no AMLL request");
            handler = new Fixture();
            best = handler.Find(words: false).Items.SingleOrDefault();
            Check(handler.Requests.Count == 0 && best != null && !best.Decode().HasWords,
                "Automatic lookup skips AMLL when word highlighting is disabled");
            handler = new Fixture();
            var versions = handler.Find(all: true, words: false).Items;
            Check(handler.Requests.SequenceEqual(new[] { "ttml" }) &&
                versions.Any(e => e.Ttml == Ttml && e.Decode().HasWords) && versions.Any(e => e.Source == "网易云"),
                "Manual lookup offers both TTML and the original version even with highlighting disabled");
        }

        private static void CheckCache()
        {
            var song = new Playback { Title = "Fixture", Artist = "Singer", LeadArtist = "Singer", Duration = 120 };
            var original = new Edition { Source = "网易云", Id = Id, Title = song.Title,
                Artist = song.Artist, Duration = 120, Lrc = "[00:01]Vocals" };
            var path = Path.Combine(Path.GetTempPath(), "StillLyrics-TtmlCache-" + Guid.NewGuid().ToString("N"));
            var disk = new LyricCache(path);
            var handler = new Fixture { Xml = null, MissingYrc = true };
            try
            {
                disk.Write(song, original);
                using (var client = new HttpClient(handler))
                {
                    var queue = new LyricsCoordinator(path, new CatalogHttp(client));
                    CatalogResult current = null;
                    Action<CatalogResult> show = r => current = r;
                    queue.Load(song, false, true, true, true, null, show).GetAwaiter().GetResult();
                    Check(current.NeedsWordLookup && current.Items[0].Lrc == original.Lrc && handler.Requests.Count == 0,
                        "Publish the saved line before starting a supplemental lookup");
                    queue.UpgradeCachedWords(song, current, true, show).GetAwaiter().GetResult();
                    queue.Load(song, false, true, true, true, null, show).GetAwaiter().GetResult();
                    Check(!current.NeedsWordLookup && !current.Items[0].Decode().HasWords &&
                        handler.Requests.SequenceEqual(new[] { "ttml", "yrc" }) && disk.Read(song).Lrc == original.Lrc,
                        "Do not repeat cache misses or erase the saved version");
                    var until = DateTimeOffset.UtcNow.AddSeconds(65);
                    current.WordLookupFailed(new CatalogCooldown(until));
                    Check(!current.NeedsWordLookup && current.WordRetryAt == until, "Wait for the host's cooldown");
                    current.WordRetryAt = DateTimeOffset.UtcNow.AddSeconds(-1);
                    Check(current.NeedsWordLookup, "Retry a transient word lookup on a future cache hit");
                    queue = new LyricsCoordinator(path, new CatalogHttp(client));
                    queue.Load(song, false, true, true, true, null, show).GetAwaiter().GetResult();
                    Check(!current.NeedsWordLookup && current.Items[0].Lrc == original.Lrc,
                        "A completed word miss should survive restart");
                    // An older line with no completed check can still be upgraded.
                    disk.Write(song, original);
                    queue = new LyricsCoordinator(path, new CatalogHttp(client));
                    queue.Load(song, false, true, true, true, null, show).GetAwaiter().GetResult();
                    handler.Delayed = new TaskCompletionSource<HttpResponseMessage>();
                    var stale = queue.UpgradeCachedWords(song, current, true, show);
                    Check(queue.Busy && current.Items[0].Lrc == original.Lrc, "Retain the line during an upgrade");
                    queue.Cancel();
                    handler.Delayed.SetResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Ttml) });
                    stale.GetAwaiter().GetResult();
                    Check(!queue.Busy && current.NeedsWordLookup && disk.Read(song).Lrc == original.Lrc,
                        "A cancelled upgrade must not overwrite a new selection or its file");
                    handler.Delayed = null;
                    handler.Xml = Ttml;
                    queue.UpgradeCachedWords(song, current, true, show).GetAwaiter().GetResult();
                    Check(current.Items[0].Ttml == Ttml && !current.NeedsWordLookup && disk.Read(song).Decode().HasWords,
                        "Persist an improved automatic version for offline playback");
                    original.Source = "LRCLIB";
                    var other = new CatalogResult();
                    other.Items.Add(original);
                    Check(!other.NeedsWordLookup, "Never treat another catalog ID as a NetEase ID");
                }
            }
            finally
            {
                if (Directory.Exists(path)) Directory.Delete(path, true);
            }
        }
    }
}
