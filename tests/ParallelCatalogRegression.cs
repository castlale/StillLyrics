using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace StillLyrics
{
    internal static class ParallelCatalogRegression
    {
        private const string Id = "2Rk4JlNc2TPmZe2af99d45";
        private const string Other = "2rk4JlNc2TPmZe2af99d45";
        private const string SpotifyPath = "spotify-lyrics/" + Id + ".ttml";
        private const string NcmPath = "ncm-lyrics/123.ttml";
        private const string SpotifyTag = "<amll:meta key='spotifyId' value='" + Id + "'/>";
        private const string Ttml = "<tt xmlns='http://www.w3.org/ns/ttml' xmlns:amll='http://www.example.com/ns/amll'>" +
            "<head><metadata><amll:meta key='ncmMusicId' value='123'/>" + SpotifyTag +
            "<amll:meta key='musicName' value='Test'/><amll:meta key='artists' value='Singer'/></metadata></head>" +
            "<body><div><p begin='1' end='3'><span begin='1' end='2'>Vo</span>" +
            "<span begin='2' end='3'>cals</span></p></div></body></tt>";

        private sealed class Preview : IProgress<Edition>
        {
            internal readonly List<Edition> Seen = new List<Edition>();
            internal readonly TaskCompletionSource<Edition> Timed = new TaskCompletionSource<Edition>();
            public void Report(Edition value)
            {
                Seen.Add(value);
                if (value.Decode().HasWords) Timed.TrySetResult(value);
            }
        }

        private sealed class Fixture : HttpMessageHandler
        {
            internal string SpotifyXml = Ttml;
            internal readonly List<string> Paths = new List<string>();
            internal TaskCompletionSource<HttpResponseMessage> Delayed;

            internal static HttpResponseMessage Reply(string body)
            {
                return body == null ? new HttpResponseMessage(HttpStatusCode.NotFound) :
                    new HttpResponseMessage(HttpStatusCode.OK) {
                        Content = new StringContent(body, Encoding.UTF8, "application/ttml+xml")
                    };
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                const string root = "https://raw.githubusercontent.com/amll-dev/amll-ttml-db/refs/heads/main/";
                var url = request.RequestUri.AbsoluteUri;
                string path = url.StartsWith(root, StringComparison.Ordinal) ? url.Substring(root.Length) : url;
                Paths.Add(path);
                if (Delayed != null) return Delayed.Task;
                if (path == SpotifyPath) return Task.FromResult(Reply(SpotifyXml));
                if (path == NcmPath) return Task.FromResult(Reply(Ttml));
                throw new NotSupportedException(url);
            }
        }

        private static Playback Song(string id = null)
        {
            return new Playback { Title = "Test", Artist = "Singer", LeadArtist = "Singer",
                Album = "Studio", Duration = 120, SpotifyId = id };
        }

        private static Edition Line(string source, string id)
        {
            return new Edition { Title = "Test", Artist = "Singer", Source = source, Id = id,
                Duration = 120, Lrc = "[00:01]Vocals" };
        }

        private static Task<List<Edition>> Hits(params Edition[] items)
        {
            return Task.FromResult(items.ToList());
        }

        private static void Check(bool condition, string reason)
        {
            if (!condition) throw new InvalidOperationException(reason);
        }

        internal static void Run()
        {
            CheckEarlyUpgrade();
            CheckCancellation();
            CheckSpotify();
            CheckFallback();
            CheckExclusions();
            CheckCache();
        }

        private static void CheckEarlyUpgrade()
        {
            var handler = new Fixture();
            using (var client = new HttpClient(handler))
            {
                var lr = new TaskCompletionSource<List<Edition>>();
                var original = Line("网易云", "123");
                var preview = new Preview();
                var search = Catalog.Collect(Song(), "Test", true, false, CancellationToken.None, preview,
                    lr.Task, Hits(original), new CatalogHttp(client));
                var exact = Line("LRCLIB", "44");
                exact.Album = "Studio";
                try
                {
                    Check(preview.Timed.Task.Wait(1500) && !search.IsCompleted &&
                        preview.Seen.Count == 2 && preview.Seen[0] == original && preview.Seen[1].Ttml == Ttml &&
                        handler.Paths.SequenceEqual(new[] { NcmPath }),
                        "NetEase preview and TTML upgrade must both arrive while LRCLIB is pending");
                }
                finally { lr.TrySetResult(new List<Edition> { exact }); }
                var result = search.GetAwaiter().GetResult();
                Check(result.Items.Count == 3 && result.Items[0] == exact && preview.Seen.Count == 2,
                    "A late album match still participates in final ranking without a third preview");
            }
        }

        private static void CheckCancellation()
        {
            var handler = new Fixture { Delayed = new TaskCompletionSource<HttpResponseMessage>() };
            using (var client = new HttpClient(handler))
            using (var cancel = new CancellationTokenSource())
            {
                var lr = new TaskCompletionSource<List<Edition>>();
                var preview = new Preview();
                var pending = Catalog.Collect(Song(), "Test", true, false, cancel.Token, preview, lr.Task,
                    Hits(Line("网易云", "123")), new CatalogHttp(client));
                try
                {
                    Check(handler.Paths.SequenceEqual(new[] { NcmPath }), "Begin TTML before cancellation");
                    cancel.Cancel();
                    Check(Task.WhenAny(pending, Task.Delay(1500)).GetAwaiter().GetResult() == pending && pending.IsCanceled,
                        "Skipping must not wait for unresponsive providers");
                }
                finally
                {
                    handler.Delayed.TrySetResult(Fixture.Reply(Ttml));
                    lr.TrySetResult(new List<Edition>());
                }
                Check(preview.Seen.Count == 1 && !preview.Seen[0].Decode().HasWords,
                    "A cancelled word lookup must not update the preview");
            }
        }

        private static void CheckSpotify()
        {
            var handler = new Fixture { Delayed = new TaskCompletionSource<HttpResponseMessage>() };
            using (var client = new HttpClient(handler))
            {
                var http = new CatalogHttp(client);
                var preview = new Preview();
                var lr = new TaskCompletionSource<List<Edition>>();
                var pending = Catalog.Collect(Song(Id), "Test", true, false, CancellationToken.None, preview, lr.Task,
                    Hits(Line("网易云", "123")), http);
                Check(handler.Paths.SequenceEqual(new[] { SpotifyPath }), "Do not overlap two AMLL ID requests");
                handler.Delayed.SetResult(Fixture.Reply(Ttml));
                handler.Delayed = null;
                try
                {
                    Check(preview.Timed.Task.Wait(1500) && !pending.IsCompleted && preview.Timed.Task.Result.Id == Id,
                        "The direct Spotify match must not wait for text search");
                }
                finally { lr.TrySetResult(new List<Edition>()); }
                var result = pending.GetAwaiter().GetResult();
                Check(result.Items[0].Source == Catalog.SpotifySource && result.Items[0].Id == Id &&
                    result.Items[0].Decode().HasWords && handler.Paths.Count == 1,
                    "A verified Spotify TTML needs no second word lookup");
                handler.Paths.Clear();
                Catalog.Collect(Song(Id), "Other", true, false, CancellationToken.None, null,
                    Hits(), Hits(), http, true).GetAwaiter().GetResult();
                Check(Catalog.SpotifyWords(Song(Other), Id, CancellationToken.None, http).GetAwaiter().GetResult() == null &&
                    handler.Paths.Count == 0, "Edited titles and conflicting playback IDs must not reuse the original ID");
                var manual = Catalog.SpotifyWords(Song(), Id, CancellationToken.None, http).GetAwaiter().GetResult();
                Check(manual != null && manual.Title == "Test" && manual.Artist == "Singer",
                    "A pasted ID without a playback ID must match the recording metadata");
                handler.SpotifyXml = Ttml.Replace("value='Singer'", "value='Another'");
                Check(Catalog.SpotifyWords(Song(), Id, CancellationToken.None, http).GetAwaiter().GetResult() == null,
                    "A pasted ID for a different singer cannot bind to the playing track");
            }
        }

        private static void CheckFallback()
        {
            foreach (var xml in new[] { null, Ttml.Replace(Id, Other), Ttml.Replace(SpotifyTag, "") })
            {
                var handler = new Fixture { SpotifyXml = xml };
                using (var client = new HttpClient(handler))
                {
                    var result = Catalog.Collect(Song(Id), "Test", true, false, CancellationToken.None, null, Hits(),
                        Hits(Line("网易云", "123")), new CatalogHttp(client)).GetAwaiter().GetResult();
                    Check(handler.Paths.SequenceEqual(new[] { SpotifyPath, NcmPath }) &&
                        result.Items[0].Id == "123" && result.Items[0].Decode().HasWords,
                        "Missing or mismatched Spotify metadata falls back to the NetEase ID");
                }
            }
        }

        private static void CheckExclusions()
        {
            var handler = new Fixture();
            using (var client = new HttpClient(handler))
            {
                var song = Song(Id);
                song.IsExcluded = e => e.Id == Id || e.Id == "123";
                var rejected = Line("网易云", "123");
                var valid = Line("LRCLIB", "44");
                var preview = new Preview();
                var result = Catalog.Collect(song, song.Title, true, false, CancellationToken.None, preview,
                    Hits(valid), Hits(rejected), new CatalogHttp(client)).GetAwaiter().GetResult();
                Check(!Catalog.Rank(new[] { rejected }, song, song.Title).Any() && handler.Paths.Count == 0 &&
                    preview.Seen.Single() == valid && result.Items.Single() == valid,
                    "Excluded IDs cannot trigger downloads, preview, or win final ranking");
            }
        }

        private static void CheckCache()
        {
            var folder = Path.Combine(Path.GetTempPath(), "StillLyrics-Spotify-" + Guid.NewGuid().ToString("N"));
            var disk = new LyricCache(folder);
            var handler = new Fixture();
            try
            {
                using (var client = new HttpClient(handler))
                {
                    var queue = new LyricsCoordinator(folder, new CatalogHttp(client));
                    var song = Song(Id);
                    CatalogResult current = null;
                    Action<CatalogResult> show = result => current = result;
                    Action load = () => queue.Load(song, false, true, true, false, null, show).GetAwaiter().GetResult();
                    Action upgrade = () => queue.UpgradeCachedWords(song, current, false, show).GetAwaiter().GetResult();
                    var generic = Line("LRCLIB", "44");
                    disk.Write(Song(), generic);
                    load();
                    Check(current.Items[0].Id == "44" && current.NeedsWordLookup && handler.Paths.Count == 0,
                        "An older generic cache hit stays visible before checking a newly available Spotify ID");
                    upgrade();
                    load();
                    upgrade();
                    Check(current.Items[0].Id == Id && disk.Read(song).Id == Id &&
                        handler.Paths.SequenceEqual(new[] { SpotifyPath }), "Verify and persist a direct ID only once");
                    var other = Song(Other);
                    disk.Write(other, Line("网易云", "123"));
                    Check(disk.Read(song).Id == Id && disk.Read(other).Id == "123",
                        "Two Spotify IDs with identical names and duration must not overwrite each other");
                    var otherCache = new CatalogResult();
                    otherCache.Items.Add(disk.Read(other));
                    queue.Remember(other, otherCache);
                    queue.Load(Song(), false, true, true, false, null, show).GetAwaiter().GetResult();
                    Check(current.Items.Single().Id == "44" && queue.Origin == "磁盘缓存",
                        "Without an ID, do not pick either of two ID-specific memory entries");
                    song.IsExcluded = e => e.Id == Id;
                    load();
                    Check(current.Items[0].Id == "44", "Exclusions must bypass memory and disk");
                    disk.Write(song, Line("网易云", "123"));
                    queue.Forget(song);
                    song.IsExcluded = null;
                    load();
                    Check(current.Items[0].Id == Id && handler.Paths.Count == 1,
                        "Undo can reuse the previously excluded cache entry");

                    handler.Paths.Clear();
                    handler.SpotifyXml = null;
                    queue.Forget(song);
                    song = Song(Id);
                    song.Title = "New";
                    var saved = Line("网易云", "123");
                    saved.Title = song.Title;
                    var old = Song();
                    old.Title = song.Title;
                    var lines = new CatalogResult();
                    lines.Items.Add(saved);
                    queue.Remember(old, lines);
                    load();
                    Check(current.Items.Single() == saved && current.CheckSpotify,
                        "Known ID may upgrade an older unlabelled memory entry");
                    upgrade();
                    load();
                    upgrade();
                    Check(current.Items[0].Id == "123" && current.Items[0].Decode().HasWords &&
                        handler.Paths.SequenceEqual(new[] { SpotifyPath, NcmPath }),
                        "A successful fallback upgrade must remember the Spotify miss for this session");
                }
            }
            finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
        }
    }
}
