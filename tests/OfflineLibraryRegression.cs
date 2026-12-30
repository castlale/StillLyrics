using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace StillLyrics
{
    internal static class OfflineLibraryRegression
    {
        private sealed class Fixture : HttpMessageHandler
        {
            internal int Count;
            internal TaskCompletionSource<HttpResponseMessage> Delayed;
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                Interlocked.Increment(ref Count);
                string host = request.RequestUri.Host;
                if (host == "music.163.com" && Delayed != null) return Delayed.Task;
                if (host == "raw.githubusercontent.com")
                    return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
                string json = host == "lrclib.net" ?
                    "[{'id':'1','trackName':'Test','artistName':'Singer','duration':120,'syncedLyrics':'[00:01]Online'}]" :
                    "{'code':200,'result':{'songs':[]}}";
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) {
                    Content = new StringContent(json.Replace('\'', '"'))
                });
            }
        }

        private static Playback Song(string album, int seconds = 120)
        {
            return new Playback { Title = "Test", Artist = "Singer", LeadArtist = "Singer", Album = album, Duration = seconds };
        }

        private static Edition Match(Playback song)
        {
            return new Edition { Source = "LRCLIB", Title = song.Title, Artist = song.Artist,
                Duration = song.Duration, Lrc = "[00:01]" + song.Album + song.Duration };
        }

        private static void Check(bool ok, string reason)
        {
            if (!ok) throw new InvalidOperationException(reason);
        }

        private static void CheckMissingAlbum(LyricCache disk)
        {
            var saved = Song("First");
            saved.Title = "Short clock";
            var edition = Match(saved);
            edition.Album = saved.Album;
            edition.Duration += 10;
            disk.Write(saved, edition);
            var bar = Song(null, 121);
            bar.Title = saved.Title;
            Check(!Catalog.Rank(new[] { edition }, bar, bar.Title).Any(), "Online search still needs album evidence");
            var hit = disk.ReadResult(bar);
            Check(hit != null && hit.Items.Single().Lrc == edition.Lrc && hit.CachedAlbum == saved.Album && bar.Album == null,
                "Recover a unique cached release when the playback bar omits its album");
            bar.Album = "Other";
            Check(!bar.CompatibleAlbum(hit.CachedAlbum) && disk.Read(bar) == null, "Known album conflicts override saved evidence");
            bar.Album = null;
            bar.IsExcluded = e => true;
            Check(disk.Read(bar) == null, "Missing album cannot bypass exclusions");
            bar.IsExcluded = null;
            bar.Duration += 2;
            Check(disk.Read(bar) == null, "Reject changed player duration");
            bar.Duration -= 2;
            saved.Album = "Second";
            edition.Album = saved.Album;
            disk.Write(saved, edition);
            Check(disk.Read(bar) == null, "Do not infer an album between two longer releases");
        }

        internal static void Run()
        {
            string folder = Path.Combine(Path.GetTempPath(), "StillLyrics-Library-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(folder);
                var disk = new LyricCache(folder);
                var first = Song("First");
                string legacy;
                using (var sha = SHA256.Create())
                    legacy = Path.Combine(folder, BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(first.Key))).Replace("-", "") + ".json");
                var notice = Match(first);
                notice.Source = "网易云";
                notice.Lrc = "[00:05.00]纯音乐，请欣赏";
                File.WriteAllText(legacy, new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(
                    new { Duration = first.Duration, Album = first.Album, Match = notice }));
                var preview = new LyricCache(folder, readOnly: true);
                preview.Write(first, Match(first));
                Check(preview.Read(first) == null && File.Exists(legacy) &&
                    Directory.GetFiles(folder, "*.json", SearchOption.AllDirectories).Length == 1,
                    "A parallel fullscreen preview cannot add or remove entries in the live library");
                Check(disk.Read(first) == null, "Skip previously cached catalog notices");
                disk.Write(first, notice);
                Check(!Directory.GetFiles(folder, "*.json", SearchOption.AllDirectories).Any(),
                    "Never save a catalog notice as timed lyrics");
                File.WriteAllText(legacy, new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(
                    new { Duration = first.Duration, Album = first.Album, Match = Match(first) }));
                File.SetLastWriteTimeUtc(legacy, DateTime.UtcNow.AddDays(-365));
                Check(disk.Read(first).Lrc == Match(first).Lrc, "Read existing old-format files without expiry");
                Check(preview.Read(first).Lrc == Match(first).Lrc, "Read-only fullscreen preview reuses local lyrics");
                var second = Song("Second");
                var longer = Song("Second", 180);
                disk.Write(second, Match(second));
                disk.Write(longer, Match(longer));
                for (int i = 0; i < 205; i++)
                {
                    var item = Song("Album");
                    item.Title += i;
                    disk.Write(item, Match(item));
                }
                foreach (var item in new[] { first, second, longer })
                    Check(new LyricCache(folder).Read(item).Lrc == Match(item).Lrc, "Retain distinct recordings past 200 entries");
                Check(disk.Read(Song(null)) == null, "Do not guess between ambiguous albums");
                Check(disk.Read(Song("Second", 122)).Lrc == Match(second).Lrc, "Tolerate two seconds of clock rounding");
                CheckMissingAlbum(disk);
                var handler = new Fixture();
                using (var client = new HttpClient(handler))
                {
                    var http = new CatalogHttp(client);
                    var track = Song("Third");
                    track.SpotifyId = "2Rk4JlNc2TPmZe2af99d45";
                    CatalogResult result = null;
                    Action<bool> play = refresh => new LyricsCoordinator(folder, http)
                        .Load(track, refresh, false, true, false, null, r => result = r).GetAwaiter().GetResult();
                    play(false);
                    Check(result.Items.First().Lrc == "[00:01]Online" && handler.Count == 3, "A miss searches both catalogs and checks the Spotify ID");
                    result = null;
                    play(false);
                    Check(result.Items.First().Lrc == "[00:01]Online" && !result.NeedsWordLookup && handler.Count == 3,
                        "Restart must not search or repeat a completed word lookup");
                    play(true);
                    Check(handler.Count == 6, "Manual refresh bypasses the library");

                    var skipped = Song("Skipped");
                    var queue = new LyricsCoordinator(folder, http);
                    handler.Delayed = new TaskCompletionSource<HttpResponseMessage>();
                    var shown = new TaskCompletionSource<Edition>();
                    var pending = queue.Load(skipped, false, false, false, false, e => shown.TrySetResult(e),
                        r => { throw new InvalidOperationException("Skipped song updated the UI"); });
                    try
                    {
                        Check(shown.Task.Wait(3000), "Expected early preview before the second provider");
                        queue.Cancel();
                        Check(pending.Wait(3000) && disk.Read(skipped).Lrc == shown.Task.Result.Lrc,
                            "Keep a trusted timed preview on skip without waiting for the slow provider");
                    }
                    finally { handler.Delayed.TrySetCanceled(); }
                }
                Console.WriteLine("Offline library: legacy, 205 additional songs, album and duration isolation, restart, zero repeat requests, refresh and skip passed.");
            }
            finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
        }
    }
}
