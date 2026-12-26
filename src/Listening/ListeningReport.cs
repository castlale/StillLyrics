using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Web.Script.Serialization;

namespace StillLyrics
{
    // All three lists page over one ordered snapshot, even while new plays are being recorded.
    internal sealed class ListeningReport
    {
        internal const int PageSize = 100;
        private readonly int period;
        private readonly ListeningStats stats;
        private readonly Dictionary<string, int> songCounts;
        private readonly JavaScriptSerializer serializer = new JavaScriptSerializer { MaxJsonLength = 8 * 1024 * 1024 };

        internal ListeningReport(List<ListenEntry> entries, int period, DateTime today)
        {
            if (period != -1 && period != 0 && period != 1 && period != 7 && period != 30)
                throw new ArgumentOutOfRangeException("period");
            this.period = period;
            stats = new ListeningStats(entries, period, today);
            // Count grouped songs instead of parsing the localized rank label.
            songCounts = stats.Songs.GroupBy(song => song.Detail).ToDictionary(g => g.Key, g => g.Count());
        }

        private static List<T> Page<T>(List<T> rows, int offset)
        {
            if (offset >= rows.Count) return new List<T>();
            return rows.GetRange(offset, Math.Min(PageSize, rows.Count - offset));
        }

        internal string Json(int offset, bool recording, string writeError, string notice)
        {
            if (offset < 0) throw new ArgumentOutOfRangeException("offset");
            return serializer.Serialize(new {
                period, offset, pageSize = PageSize, recording, writeError, notice,
                start = stats.Start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                end = stats.End.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                unit = stats.Unit, totalMs = stats.Total, playCount = stats.Plays.Count,
                songCount = stats.Songs.Count, artistCount = stats.Artists.Count, days = stats.Days,
                bins = stats.Values.Select((ms, i) => new { label = stats.Labels[i], ms }),
                songs = Page(stats.Songs, offset).Select((r, i) => new {
                    rank = offset + i + 1, title = r.Name, artist = r.Detail, count = r.Count, ms = r.Milliseconds
                }),
                artists = Page(stats.Artists, offset).Select((r, i) => new {
                    rank = offset + i + 1, artist = r.Name, songCount = songCounts[r.Name],
                    count = r.Count, ms = r.Milliseconds
                }),
                plays = Page(stats.Plays, offset).Select(p => new {
                    end = p.EndUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                    title = p.Title, artist = p.Artist, source = p.Id[0] == 'S' ? "Spotify" : "本机",
                    ms = p.Milliseconds
                })
            });
        }
    }
}
