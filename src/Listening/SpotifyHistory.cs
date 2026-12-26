using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace StillLyrics
{
    internal static class SpotifyHistory
    {
        private const int FileLimit = 32 * 1024 * 1024;
        private const string Longer = "SE", Shorter = "SM";

        internal static List<ListenEntry> Read(string[] paths)
        {
            if (paths == null || paths.Length == 0 || paths.Length > 128)
                throw new InvalidDataException("请选择 1 至 128 个 Spotify 播放历史 JSON 文件。");
            long bytes = 0;
            int count = 0;
            var entries = new List<ListenEntry>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            using (var hash = SHA256.Create())
            foreach (var path in paths)
            {
                try
                {
                    if (string.IsNullOrWhiteSpace(path) || !".json".Equals(Path.GetExtension(path), StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("请选择解压后的 Spotify 音乐播放历史 JSON 文件。");
                    object[] rows;
                    using (var file = File.OpenRead(path))
                    {
                        if (file.Length > FileLimit || (bytes += file.Length) > 128L * 1024 * 1024)
                            throw new InvalidDataException("单个文件不能超过 32 MiB，每批不能超过 128 MiB。请分批导入。");
                        using (var reader = new StreamReader(file, new UTF8Encoding(false, true), false))
                        {
                            var json = new JavaScriptSerializer { MaxJsonLength = FileLimit, RecursionLimit = 6 };
                            rows = json.DeserializeObject(reader.ReadToEnd().TrimStart('\uFEFF')) as object[];
                        }
                    }
                    if (rows == null || rows.Length == 0)
                        throw new InvalidDataException("请选择 Spotify 的音乐播放历史数组。");
                    if ((count += rows.Length) > 300000)
                        throw new InvalidDataException("一次最多读取 30 万条记录，请分批导入。");
                    // Identical short plays can occur within the same UTC minute. Preserve their
                    // multiplicity within one file, while a second copy gets the same IDs.
                    var copies = new Dictionary<string, int>();
                    foreach (var row in rows)
                    {
                        var data = row as Dictionary<string, object>;
                        if (data == null) throw new InvalidDataException("播放历史包含无效记录。");
                        var entry = Parse(data);
                        if (entry == null) continue;
                        string key = string.Format(CultureInfo.InvariantCulture, "{0}\t{1}\t{2}\t{3}",
                            entry.EndUtc.Ticks, entry.Milliseconds, entry.Artist, entry.Title);
                        int n;
                        copies.TryGetValue(key, out n);
                        copies[key] = n + 1;
                        var digest = hash.ComputeHash(Encoding.UTF8.GetBytes(key + "\t" + n.ToString(CultureInfo.InvariantCulture)));
                        entry.Id += BitConverter.ToString(digest, 0, 16).Replace("-", "");
                        // Keep both source formats intact on disk. Pairing them here and
                        // again at query time would consume two replays for one SE row.
                        if (seen.Add(entry.Id)) entries.Add(entry);
                    }
                }
                catch (InvalidDataException) { throw; }
                catch (IOException) { throw new InvalidDataException("播放历史文件无法读取，请确认文件存在且可访问。"); }
                catch (UnauthorizedAccessException) { throw new InvalidDataException("没有权限读取播放历史文件。"); }
                catch (ArgumentException) { throw new InvalidDataException("无法解析播放历史，请使用原始 UTF-8 JSON 文件。"); }
                catch (InvalidOperationException) { throw new InvalidDataException("播放历史文件的格式不正确。"); }
                catch (FormatException) { throw new InvalidDataException("播放历史文件的格式不正确。"); }
                catch (OverflowException) { throw new InvalidDataException("播放历史中的数值超出范围。"); }
            }
            return entries;
        }

        private static object Field(Dictionary<string, object> data, string name)
        {
            object value;
            data.TryGetValue(name, out value);
            return value;
        }

        private static string Name(object value)
        {
            var text = value as string;
            if (string.IsNullOrWhiteSpace(text) || text.Length > 1024 || text.Contains("\0"))
                throw new InvalidDataException("歌曲或艺人名称无效。请选择 Spotify 音乐播放历史。");
            return text.Trim().Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
        }

        private static ListenEntry Parse(Dictionary<string, object> row)
        {
            bool extended = row.ContainsKey("ts");
            var time = Field(row, extended ? "ts" : "endTime") as string;
            var ms = Field(row, extended ? "ms_played" : "msPlayed");
            DateTime end;
            if (!DateTime.TryParseExact(time, extended ? "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'" : "yyyy-MM-dd HH:mm",
                CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out end)
                || end.Year < 2006 || end > DateTime.UtcNow.AddDays(1) || !(ms is int) || (int)ms < 0 || (int)ms > 86400000)
                throw new InvalidDataException("请检查播放结束时间和毫秒数，或改选 Spotify 的音乐播放历史文件。");
            if (Field(row, "episode_name") != null || Field(row, "episode_show_name") != null || Field(row, "spotify_episode_uri") != null ||
                Field(row, "episodeName") != null || Field(row, "podcastName") != null) return null;
            string title = extended ? "master_metadata_track_name" : "trackName";
            string artist = extended ? "master_metadata_album_artist_name" : "artistName";
            if (!row.ContainsKey(title) || !row.ContainsKey(artist))
                throw new InvalidDataException("记录中缺少 Spotify 曲名或艺人字段。");
            // Spotify's extended files may contain local files or unavailable items without metadata.
            if ((int)ms == 0 || (extended && (row[title] == null || row[artist] == null))) return null;
            return new ListenEntry { Id = extended ? Longer : Shorter, Title = Name(row[title]), Artist = Name(row[artist]),
                Milliseconds = (int)ms, EndUtc = end };
        }

        private static string MinuteKey(ListenEntry e, long offset)
        {
            return (e.EndUtc.Ticks / TimeSpan.TicksPerMinute + offset).ToString(CultureInfo.InvariantCulture)
                + "\t" + e.Artist + "\t" + e.Title;
        }

        internal static List<ListenEntry> Combine(IEnumerable<ListenEntry> local, IEnumerable<ListenEntry> imported)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var official = imported.Where(e => seen.Add(e.Id)).ToList();
            if (official.Count == 0) return local.ToList();
            // Cross-format duplicates agree to the minute and millisecond duration. Consume
            // one counterpart at a time, preferring the more precise extended timestamp.
            var result = official.Where(e => e.Id.StartsWith(Longer, StringComparison.Ordinal)).ToList();
            var copies = result.GroupBy(e => Tuple.Create(MinuteKey(e, 0), e.Milliseconds))
                .ToDictionary(g => g.Key, g => g.Count());
            foreach (var e in official.Where(e => !e.Id.StartsWith(Longer, StringComparison.Ordinal)))
            {
                var key = Tuple.Create(MinuteKey(e, 0), e.Milliseconds);
                int count;
                if (copies.TryGetValue(key, out count) && count > 0) copies[key] = count - 1;
                else result.Add(e);
            }

            var pending = local.GroupBy(e => MinuteKey(e, 0), StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);
            var unmatched = new List<ListenEntry>();
            foreach (var e in result)
            {
                if (pending.Count == 0) break;
                bool precise = e.Id.StartsWith(Longer, StringComparison.Ordinal);
                // Local end times are sampled. Allow three seconds of jitter for precise
                // matches. For minute-only timestamps choose the most similar duration.
                List<ListenEntry> candidates;
                if (pending.TryGetValue(MinuteKey(e, 0), out candidates) && Match(candidates, e, precise)) continue;
                if (precise && pending.TryGetValue(MinuteKey(e, e.EndUtc.Second < 30 ? -1 : 1), out candidates))
                    Match(candidates, e, true);
                else if (!precise) unmatched.Add(e);
            }
            // The final poll may precede a minute boundary. Never take a local
            // play until every official row has had a chance in its own minute.
            foreach (var e in unmatched)
            {
                List<ListenEntry> previous;
                if (!pending.TryGetValue(MinuteKey(e, -1), out previous)) continue;
                var best = previous.Where(p => (e.EndUtc - p.EndUtc).TotalSeconds <= 2 &&
                    Math.Abs(e.Milliseconds - p.Milliseconds) <= 2000)
                    .OrderBy(p => Math.Abs(e.Milliseconds - p.Milliseconds)).FirstOrDefault();
                if (best != null) previous.Remove(best);
            }
            result.AddRange(pending.Values.SelectMany(v => v));
            return result;
        }

        private static bool Match(List<ListenEntry> candidates, ListenEntry official, bool precise)
        {
            var best = candidates.Where(e => !precise || Math.Abs((e.EndUtc - official.EndUtc).TotalSeconds) <= 3)
                .OrderBy(e => Math.Abs(e.Milliseconds - official.Milliseconds)).FirstOrDefault();
            return best != null && candidates.Remove(best);
        }
    }
}
