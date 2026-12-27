using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Web.Script.Serialization;

namespace StillLyrics
{
    // One snapshot of already merged plays, using the same local end time as ListeningStats.
    internal sealed class ReportAnalysis
    {
        private sealed class Play
        {
            internal DateTime End;
            internal string Title, Artist;
            internal long Ms;
            internal Tuple<string, string> Song;
        }

        private sealed class Rank
        {
            internal string Title, Artist;
            internal long Ms;
            internal int Count, Days, Months;
            internal int[] MonthlyCounts;
            internal DateTime First;
        }

        private readonly DateTime today;
        private readonly List<Play> plays = new List<Play>();
        private readonly Dictionary<string, DateTime> months = new Dictionary<string, DateTime>();
        private readonly Dictionary<string, DateTime> quarters = new Dictionary<string, DateTime>();
        private readonly Dictionary<string, DateTime> years = new Dictionary<string, DateTime>();

        private static string Date(DateTime value)
        {
            return value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        internal ReportAnalysis(List<ListenEntry> entries, DateTime today)
        {
            this.today = today.Date;
            foreach (var entry in entries)
            {
                DateTime end = entry.EndUtc.ToLocalTime();
                if (end.Date > this.today || entry.Milliseconds <= 0) continue;
                plays.Add(new Play { End = end, Title = entry.Title, Artist = entry.Artist,
                    Song = Tuple.Create(entry.Title, entry.Artist), Ms = entry.Milliseconds });
            }
            foreach (var first in plays.Select(p => new DateTime(p.End.Year, p.End.Month, 1)).Distinct())
            {
                string year = first.ToString("yyyy", CultureInfo.InvariantCulture);
                int quarter = (first.Month - 1) / 3;
                months[first.ToString("yyyy-MM", CultureInfo.InvariantCulture)] = first;
                quarters[year + "-Q" + (quarter + 1)] = new DateTime(first.Year, 3 * quarter + 1, 1);
                years[year] = new DateTime(first.Year, 1, 1);
            }
        }

        internal Dictionary<string, string[]> Periods()
        {
            return new Dictionary<string, string[]> {
                { "month", months.Keys.OrderByDescending(k => k, StringComparer.Ordinal).ToArray() },
                { "quarter", quarters.Keys.OrderByDescending(k => k, StringComparer.Ordinal).ToArray() },
                { "year", years.Keys.OrderByDescending(k => k, StringComparer.Ordinal).ToArray() }
            };
        }

        internal string Catalog()
        {
            var keys = Periods();
            return new JavaScriptSerializer().Serialize(new {
                today = Date(today),
                month = keys["month"], quarter = keys["quarter"], year = keys["year"]
            });
        }

        private static Rank[] Ranks(IEnumerable<Play> rows, bool byArtist, int firstMonth, int months)
        {
            return rows.GroupBy(p => new { p.Artist, Title = byArtist ? null : p.Title })
                .Select(g => {
                    var rank = new Rank { Artist = g.Key.Artist, Title = g.Key.Title, First = DateTime.MaxValue,
                        MonthlyCounts = new int[months] };
                    var days = new HashSet<DateTime>();
                    foreach (var row in g)
                    {
                        if (row.End.Date < rank.First) rank.First = row.End.Date;
                        if (rank.MonthlyCounts[row.End.Month - firstMonth]++ == 0) rank.Months++;
                        rank.Ms += row.Ms;
                        rank.Count++;
                        days.Add(row.End.Date);
                    }
                    rank.Days = days.Count;
                    return rank;
                }).ToArray();
        }

        private static Dictionary<string, object> Details(Rank rank)
        {
            var fields = new Dictionary<string, object> {
                { "artist", rank.Artist }, { "ms", rank.Ms }, { "count", rank.Count }, { "days", rank.Days }
            };
            if (rank.Title != null)
            {
                fields.Add("title", rank.Title);
                fields.Add("monthlyCounts", rank.MonthlyCounts);
            }
            return fields;
        }

        private static object Leader(Rank[] ranks, Func<Rank, long> measure, bool listTies = true)
        {
            if (ranks.Length == 0) return null;
            long highest = ranks.Max(measure);
            var tied = ranks.Where(r => measure(r) == highest)
                .OrderBy(r => r.Title, StringComparer.Ordinal).ThenBy(r => r.Artist, StringComparer.Ordinal).ToArray();
            var first = Details(tied[0]);
            first.Add("ties", tied.Length);
            if (listTies) first.Add("leaders", tied.Take(50).Select(Details));
            return first;
        }

        private sealed class Slice
        {
            internal readonly HashSet<Tuple<string, string>> Songs = new HashSet<Tuple<string, string>>();
            internal readonly HashSet<string> Artists = new HashSet<string>(StringComparer.Ordinal);
            internal readonly object Stats;
            internal readonly Play[] Rows;

            internal Slice(IEnumerable<Play> source, DateTime start, int length)
            {
                var stop = start.AddDays(length);
                Rows = source.Where(p => p.End >= start && p.End < stop).ToArray();
                int over30Count = 0;
                long over30Ms = 0;
                foreach (var p in Rows)
                {
                    Songs.Add(p.Song);
                    Artists.Add(p.Artist);
                    if (p.Ms > 30000) { over30Count++; over30Ms += p.Ms; }
                }
                Stats = new {
                    start = Date(start), end = Date(stop.AddDays(-1)),
                    days = Rows.Select(p => p.End.Date).Distinct().Count(), totalMs = Rows.Sum(p => p.Ms),
                    missingMonth = Rows.Select(p => p.End.Month).Distinct().Count() <
                        stop.AddDays(-1).Month - start.Month + 1,
                    songCount = Songs.Count, artistCount = Artists.Count, playCount = Rows.Length,
                    over30Count, over30Ms
                };
            }
        }

        // Full history before the current month, including days beyond the prior comparison window.
        private Dictionary<Tuple<string, string>, DateTime> LastDates(DateTime start)
        {
            var result = new Dictionary<Tuple<string, string>, DateTime>();
            foreach (var p in plays)
            {
                if (p.End >= start) continue;
                DateTime previous;
                if (!result.TryGetValue(p.Song, out previous) || p.End.Date > previous)
                    result[p.Song] = p.End.Date;
            }
            return result;
        }

        private static object Reunion(Rank[] songs, DateTime start, Dictionary<Tuple<string, string>, DateTime> last)
        {
            if (last == null || last.Count == 0) return null;
            var before = start.AddMonths(-1);
            if (!last.Values.Any(d => d >= before)) return null;
            // Pick a cross-day return by listening time, only after a whole intervening month.
            var candidate = songs.Where(s => {
                DateTime date;
                return s.Days > 1 && last.TryGetValue(Tuple.Create(s.Title, s.Artist), out date) && date < before;
            }).OrderByDescending(s => s.Ms).ThenBy(s => s.Title, StringComparer.Ordinal)
                .ThenBy(s => s.Artist, StringComparer.Ordinal).FirstOrDefault();
            if (candidate == null) return null;
            DateTime prior = last[Tuple.Create(candidate.Title, candidate.Artist)];
            var result = Details(candidate);
            result.Add("previousDate", Date(prior));
            result.Add("firstDate", Date(candidate.First));
            result.Add("gapDays", (candidate.First - prior).Days);
            return result;
        }

        private static object Group(Rank[] songs)
        {
            return new { songCount = songs.Length, totalMs = songs.Sum(r => r.Ms),
                         top = Leader(songs, r => r.Ms, false) };
        }

        private static object Groups(Slice current, Slice prior, Dictionary<Tuple<string, string>, DateTime> last)
        {
            // Partition *this prefix*, not the entire month (it may contain today or a longer tail).
            var songs = Ranks(current.Rows, false, current.Rows[0].End.Month, 1)
                .ToLookup(r => {
                    var song = Tuple.Create(r.Title, r.Artist);
                    return prior.Songs.Contains(song) ? 0 : last.ContainsKey(song) ? 1 : 2;
                });
            return new {
                common = Group(songs[0].ToArray()), returning = Group(songs[1].ToArray()),
                newHere = Group(songs[2].ToArray()),
                priorCommonMs = prior.Rows.Where(p => current.Songs.Contains(p.Song)).Sum(p => p.Ms)
            };
        }

        private object Previous(DateTime start, DateTime end, int monthCount, Play[] rows,
                                Dictionary<Tuple<string, string>, DateTime> last)
        {
            // Compare equal calendar prefixes. Today's plays count in the report, never in this comparison.
            if (start == DateTime.MinValue) return null;
            var before = start.AddMonths(-monthCount);
            int complete = (end - start).Days + (end < today ? 1 : 0);
            int length = Math.Min(complete, (start - before).Days);
            if (length == 0) return null;
            var prior = new Slice(plays, before, length);
            if (prior.Songs.Count == 0) return null;
            var current = new Slice(rows, start, length);
            if (current.Songs.Count == 0) return null;
            return new {
                current = current.Stats, prior = prior.Stats,
                overlapSongs = current.Songs.Count(prior.Songs.Contains),
                overlapArtists = current.Artists.Count(prior.Artists.Contains),
                groups = last == null ? null : Groups(current, prior, last)
            };
        }

        private static object Streak(DateTime start, long[] daily)
        {
            int days = 0, end = 0, ties = 0, run = 0;
            for (int i = 0; i < daily.Length; ++i)
            {
                if (daily[i] == 0) { run = 0; continue; }
                ++run;
                if (run == days) ++ties;
                if (run > days) { days = run; end = i; ties = 1; }
            }
            return new { days, start = Date(start.AddDays(end + 1 - days)), end = Date(start.AddDays(end)), ties };
        }

        private static object Month(int month, IEnumerable<Play> rows)
        {
            var artists = rows.GroupBy(p => p.Artist)
                .Select(g => new { name = g.Key, ms = g.Sum(p => p.Ms) })
                .OrderByDescending(a => a.ms).ThenBy(a => a.name, StringComparer.Ordinal).ToArray();
            return new {
                month, ms = artists.Sum(a => a.ms), days = rows.Select(p => p.End.Date).Distinct().Count(),
                songCount = rows.Select(p => new { p.Title, p.Artist }).Distinct().Count(), playCount = rows.Count(),
                topArtist = artists.Length == 0 ? null : artists[0].name,
                artistTies = artists.Length == 0 ? 0 : artists.Count(a => a.ms == artists[0].ms)
            };
        }

        internal string Report(string key)
        {
            DateTime start;
            string kind;
            int length;
            // Only keys from this snapshot may select a period, including for malformed or future requests.
            if (months.TryGetValue(key, out start)) { kind = "month"; length = 1; }
            else if (quarters.TryGetValue(key, out start)) { kind = "quarter"; length = 3; }
            else if (years.TryGetValue(key, out start)) { kind = "year"; length = 12; }
            else throw new ArgumentException("该时段没有听歌记录。", "key");
            int last = start.Month + length - 1;
            var end = new DateTime(start.Year, last, DateTime.DaysInMonth(start.Year, last));
            if (end > today) end = today;
            var rows = plays.Where(p => p.End >= start && p.End.Date <= end).ToArray();
            var daily = new long[(end - start).Days + 1];
            var hours = new long[24];
            foreach (var p in rows)
            {
                daily[(p.End.Date - start).Days] += p.Ms;
                hours[p.End.Hour] += p.Ms;
            }
            int visibleMonths = end.Month - start.Month + 1;
            var songs = Ranks(rows, false, start.Month, visibleMonths);
            var artists = Ranks(rows, true, start.Month, visibleMonths);
            long bestMs = artists.Max(a => a.Ms);
            var topArtists = artists.Where(a => a.Ms == bestMs).ToArray();
            var artistTrack = topArtists.Length == 1
                ? Leader(songs.Where(s => s.Artist == topArtists[0].Artist).ToArray(), r => r.Ms, false) : null;
            var previousDates = length == 1 ? LastDates(start) : null;
            // The period never spans two years. Keep empty months on the chart, but do not
            // treat them as evidence against a track appearing in every recorded month.
            var byMonth = rows.ToLookup(p => p.End.Month);
            int activeMonths = byMonth.Count;
            var repeats = songs.Where(r => r.Days >= 2).ToArray();
            var shared = songs.Where(r => activeMonths >= 2 && r.Months == activeMonths).ToArray();
            var serializer = new JavaScriptSerializer { MaxJsonLength = 8 * 1024 * 1024 };
            return serializer.Serialize(new {
                key, kind, start = Date(start), end = Date(end),
                first = Date(rows.Min(p => p.End)), last = Date(rows.Max(p => p.End)), ongoing = today == end,
                artistTrack, reunion = Reunion(songs, start, previousDates),
                choices = songs.OrderByDescending(s => s.Ms).ThenBy(s => s.Title, StringComparer.Ordinal)
                    .ThenBy(s => s.Artist, StringComparer.Ordinal).Take(50).Select(Details),
                days = daily.Count(ms => ms > 0), playCount = rows.Length,
                songCount = songs.Length, artistCount = artists.Length, totalMs = daily.Sum(),
                daily, hours, months = Enumerable.Range(start.Month, end.Month - start.Month + 1)
                    .Select(m => Month(m, byMonth[m])),
                streak = Streak(start, daily),
                topPlays = Leader(songs, r => r.Count), topTime = Leader(songs, r => r.Ms),
                topDays = Leader(songs, r => r.Days), topArtist = Leader(artists, r => r.Ms),
                repeatSongs = repeats.Length, repeatMs = repeats.Sum(r => r.Ms), activeMonths,
                sharedSongs = shared.Length, sharedMs = shared.Sum(r => r.Ms), sharedTop = Leader(shared, r => r.Ms, false),
                sharedArtists = activeMonths < 2 ? 0 : artists.Count(r => r.Months == activeMonths),
                previous = Previous(start, end, length, rows, previousDates)
            });
        }
    }
}
