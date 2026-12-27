using System;
using System.Collections.Generic;
using System.Linq;

namespace StillLyrics
{
    internal static class ListeningReportRegression
    {
        private static void Check(bool ok, string reason)
        {
            if (!ok) throw new InvalidOperationException("Listening report: " + reason);
        }

        private static ListenEntry Play(DateTime local, string title, string artist, long ms, bool spotify)
        {
            return new ListenEntry { Id = (spotify ? "SE" : "") + Guid.NewGuid().ToString("N"),
                EndUtc = local.ToUniversalTime(), Title = title, Artist = artist, Milliseconds = ms };
        }

        internal static void Run()
        {
            var today = new DateTime(2025, 12, 15, 0, 0, 0, DateTimeKind.Local);
            var data = new List<ListenEntry>();
            var empty = new ListeningStats(data, -1, today);
            Check(empty.Plays.Count == 0 && empty.Days == 0 && empty.Start == today && empty.End == today &&
                empty.Values.Length == 24 && empty.Values.All(ms => ms == 0) &&
                empty.Songs.Count == 0 && empty.Artists.Count == 0, "empty report");

            string title = "<a>标记</a>\n\"🎵\"\t" + new string('音', 4096);
            data.Add(Play(today, title, "甲", 4000, true));
            data.Add(Play(today.AddSeconds(-1), title, "甲", 5000, false));
            data.Add(Play(today.AddDays(-6), "C", "甲", 1000, false));
            data.Add(Play(today.AddDays(-7), "D", "乙", 2000, false));
            data.Add(Play(today.AddDays(-30), "E", "丙", 3000, false));
            data.Add(Play(today.AddYears(-12), "F", "丁", 6000, false));
            data.Add(Play(today.AddDays(1), "G", "戊", 7000, false));
            var day = new ListeningStats(data, 1, today);
            Check(day.Plays.Count == 1 && day.Values[0] == 4000 && day.Plays[0].Title == title &&
                day.Plays[0].EndUtc.ToLocalTime() == today, "local midnight and long text");
            var other = new ListeningStats(new List<ListenEntry> { Play(today, "另一个标题", "乙", 4000, false) }, 1, today);
            Check(ListeningChart.Landscape(day).SequenceEqual(ListeningChart.Landscape(other)),
                "landscape excludes song, artist and playback identifiers");
            var week = new ListeningStats(data, 7, today);
            Check(week.Days == 3 && week.Total == 10000 && week.Songs[0].Count == 2 &&
                week.Artists[0].Detail == "2 首" && week.Values.Length == 7, "weekly cutoff and ranking");
            Check(new ListeningStats(data, 30, today).Plays.Count == 4, "rolling month");
            var year = new ListeningStats(data, 0, today);
            Check(year.Plays.Count == 5 && year.Values.Length == 12, "calendar year");
            var all = new ListeningStats(data, -1, today);
            Check(all.Plays.Count == 6 && all.Unit == "年" && all.Values.Sum() == all.Total,
                "annual buckets and future exclusion");

            data.Clear();
            for (int i = 0; i < 203; i++)
                data.Add(Play(today.AddMinutes(i), "Title " + i, "Artist " + i, 1000 + i, false));
            var snapshot = new ListeningStats(data, -1, today);
            data.Reverse();
            data.Add(Play(today.AddHours(12), "Later", "Other", 60000, false));
            Check(snapshot.Plays.Count == 203 && snapshot.Artists.Count == 203 && snapshot.Songs.Count == 203,
                "stable snapshot for virtual tables");
            for (int i = 0; i < snapshot.Plays.Count; i++)
            {
                Check(snapshot.Plays[i].Title == "Title " + (202 - i) && snapshot.Songs[i].Name == snapshot.Plays[i].Title &&
                    snapshot.Artists[i].Name == snapshot.Plays[i].Artist, "rank order and full list");
            }
            Console.WriteLine("Listening report: local ranges, landscape privacy, snapshot and ranks passed.");
        }
    }
}
