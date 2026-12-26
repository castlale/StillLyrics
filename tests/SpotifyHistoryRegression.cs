using System;
using System.IO;
using System.Linq;

namespace StillLyrics
{
    internal static class SpotifyHistoryRegression
    {
        private static void Check(bool pass, string message)
        {
            if (!pass) throw new InvalidOperationException("Spotify history: " + message);
        }

        private static void Invalid(string file)
        {
            try { SpotifyHistory.Read(new[] { file }); }
            catch (InvalidDataException) { return; }
            throw new InvalidOperationException("Invalid Spotify history accepted");
        }

        private static ListenEntry Local(string title, DateTime utc, long ms)
        {
            return new ListenEntry { Id = Guid.NewGuid().ToString("N"), Title = title, Artist = "Artist",
                EndUtc = utc, Milliseconds = ms };
        }

        internal static void Run()
        {
            var folder = Path.Combine(Path.GetTempPath(), "StillLyrics-History-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            string a = Path.Combine(folder, "a.json"), b = Path.Combine(folder, "b.json");
            try
            {
                string song = "{'endTime':'2025-05-02 10:02','msPlayed':10000,'artistName':'Artist','trackName':'示例'}".Replace('\'', '"');
                string ext = ("{'ts':'2025-05-02T10:02:59Z','ms_played':10000,'master_metadata_album_artist_name':'Artist'," +
                    "'master_metadata_track_name':'示例','episode_name':null,'spotify_episode_uri':null}").Replace('\'', '"');
                string episode = "{\"ts\":\"2025-05-03T00:00:01Z\",\"ms_played\":123,\"episode_name\":\"节目\"}";
                string later = song.Replace("05-02", "05-03");
                File.WriteAllText(a, "[" + string.Join(",", song, song, song.Replace("10000", "0")) + "]", System.Text.Encoding.UTF8);
                File.WriteAllText(b, "[" + song + "," + later + "]");
                var simple = SpotifyHistory.Read(new[] { a, b, a });
                var utc = new DateTime(2025, 5, 2, 10, 2, 0, DateTimeKind.Utc);
                Check(simple.Count == 3 && simple.Select(e => e.Id).Distinct().Count() == 3 &&
                    simple.Count(e => e.EndUtc == utc && e.EndUtc.Kind == DateTimeKind.Utc) == 2, "frequency and UTC");
                Check(simple.All(e => e.Id.Length == 34 && e.Id.StartsWith("SM")) &&
                    simple.Select(e => e.Id).OrderBy(id => id).SequenceEqual(SpotifyHistory.Read(new[] { b, a })
                        .Select(e => e.Id).OrderBy(id => id)), "stable IDs");
                File.WriteAllText(b, "[" + ext + "," + episode + "," + ext.Replace("\"示例\"", "null") + "]");
                var precise = SpotifyHistory.Read(new[] { b });
                Check(precise.Count == 1 && precise[0].EndUtc == utc.AddSeconds(59) && precise[0].Id.StartsWith("SE"),
                    "extended timestamps, unavailable metadata and podcasts");
                var raw = SpotifyHistory.Read(new[] { a, b, b });
                Check(raw.Count == 3 && raw.Count(e => e.Id.StartsWith("SM")) == 2, "keep both source formats for storage");
                var combined = SpotifyHistory.Combine(new ListenEntry[0], raw);
                Check(combined.Count == 2 && combined.Count(e => e.Id.StartsWith("SE")) == 1 &&
                    combined.Sum(e => e.Milliseconds) == 20000, "only pair formats once after loading stored data");
                Check(SpotifyHistory.Combine(new ListenEntry[0], raw.Concat(SpotifyHistory.Read(new[] { a, b })))
                    .Select(e => e.Id).SequenceEqual(combined.Select(e => e.Id)), "query after repeated import is stable");
                var local = new[] { Local("示例", utc.AddSeconds(61), 9800), Local("示例", utc.AddSeconds(23), 9900),
                    Local("示例", utc.AddSeconds(32), 2000), Local("另一首", utc, 10000), Local("示例", utc.AddDays(2), 10000) };
                var merged = SpotifyHistory.Combine(local, precise.Concat(simple).Concat(simple));
                Check(merged.Count == 6 && merged.Contains(local[2]) && merged.Contains(local[3]) && merged.Contains(local[4]) &&
                    merged.Contains(precise[0]) && !merged.Contains(local[0]) && !merged.Contains(local[1]), "one-to-one matching");
                Check(local[1].Milliseconds == 9900 && simple.Count == 3 && precise.Count == 1, "inputs untouched");
                File.WriteAllText(b, "[" + song.Replace("10:02", "10:03") + "]");
                var minute = SpotifyHistory.Read(new[] { b }).Single();
                var edge = Local("示例", utc.AddMilliseconds(59800), 9800);
                Check(SpotifyHistory.Combine(new[] { edge }, new[] { minute }).SequenceEqual(new[] { minute }),
                    "sample immediately before a minute boundary belongs to the official play");
                var other = Local("示例", edge.EndUtc, 9800);
                other.Artist = "Other";
                var excluded = new[] { Local("示例", utc.AddMilliseconds(57999), 10000),
                    Local("示例", edge.EndUtc, 7999), Local("其他", edge.EndUtc, 9800), other };
                Check(SpotifyHistory.Combine(excluded, new[] { minute }).Count == 5, "boundary requires both tolerances and song identity");
                var older = Local("示例", utc.AddSeconds(20), 5000);
                var previous = simple.First(e => e.EndUtc == utc);
                var priority = SpotifyHistory.Combine(new[] { older, edge }, new[] { minute, previous });
                Check(priority.Count == 3 && priority.Contains(older), "complete all same-minute matches before looking backwards");
                var exact = Local("示例", utc.AddSeconds(75), 9400);
                Check(SpotifyHistory.Combine(new[] { edge, exact }, new[] { minute }).Contains(edge), "prefer the current minute");
                foreach (var data in new[] { "{}", "[", "[null]", "[{\"name\":\"Unknown\"}]", "[" + song.Replace("10000","-1") + "]",
                    "[" + song.Replace("10000", "1.25") + "]", "[" + song.Replace("2025-05","2025-15") + "]",
                    "[" + song.Replace("Artist", new string('x', 1025)) + "]" })
                {
                    File.WriteAllText(b, data);
                    Invalid(b);
                }
                File.WriteAllBytes(b, new byte[] { 0xff, 0x1e });
                Invalid(b);
                using (var f = File.Create(b)) f.SetLength(32L * 1024 * 1024 + 1);
                Invalid(b);
            }
            finally
            {
                File.Delete(a);
                File.Delete(b);
                Directory.Delete(folder);
            }
        }
    }
}
