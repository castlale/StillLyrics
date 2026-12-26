using System;
using System.Collections.Generic;
using System.Linq;

namespace StillLyrics
{
    internal sealed class ListeningRank
    {
        internal string Name, Detail;
        internal int Count;
        internal long Milliseconds;
    }

    // Match the Spotify export: whole plays belong to their local end date, including midnight crossings.
    internal sealed class ListeningStats
    {
        internal readonly List<ListenEntry> Plays;
        internal readonly List<ListeningRank> Songs, Artists;
        internal readonly long[] Values;
        internal readonly string[] Labels;
        internal readonly DateTime Start, End;
        internal readonly int Days;
        internal readonly long Total;
        internal readonly string Unit;

        internal ListeningStats(IEnumerable<ListenEntry> entries, int period, DateTime today)
        {
            today = today.Date;
            // -1 all, 0 this calendar year, otherwise a rolling number of days.
            var lower = period < 0 ? DateTime.MinValue : period == 0 ? new DateTime(today.Year, 1, 1) : today.AddDays(1 - period);
            var rows = entries.Select(e => new { Play = e, End = e.EndUtc.ToLocalTime() })
                .Where(r => r.End.Date >= lower && r.End.Date <= today)
                .OrderByDescending(r => r.End).ToList();
            Plays = rows.Select(r => r.Play).ToList();
            Days = rows.Select(r => r.End.Date).Distinct().Count();
            Start = period < 0 ? (rows.Count == 0 ? today : rows.Last().End.Date) : lower;
            End = period < 0 && rows.Count > 0 ? rows[0].End.Date : today;
            Total = Plays.Sum(e => e.Milliseconds);
            Songs = Plays.GroupBy(e => new { e.Title, e.Artist }).Select(g => new ListeningRank {
                Name = g.Key.Title, Detail = g.Key.Artist, Count = g.Count(), Milliseconds = g.Sum(e => e.Milliseconds)
            }).OrderByDescending(r => r.Milliseconds).ThenBy(r => r.Name).ToList();
            Artists = Plays.GroupBy(e => e.Artist).Select(g => new ListeningRank {
                Name = g.Key, Detail = g.Select(e => e.Title).Distinct().Count().ToString("N0") + " 首",
                Count = g.Count(), Milliseconds = g.Sum(e => e.Milliseconds)
            }).OrderByDescending(r => r.Milliseconds).ThenBy(r => r.Name).ToList();

            int span = (End - Start).Days + 1;
            bool hourly = span == 1, monthly = span > 120;
            int months = (End.Year - Start.Year) * 12 + End.Month - Start.Month + 1;
            var firstMonth = new DateTime(Start.Year, Start.Month, 1);
            bool yearly = monthly && months > 120;
            int count = hourly ? 24 : yearly ? End.Year - Start.Year + 1 : monthly ? months : span;
            Unit = hourly ? "小时" : yearly ? "年" : monthly ? "月" : "天";
            Values = new long[count];
            Labels = new string[count];
            for (int i = 0; i < count; i++)
                Labels[i] = hourly ? i.ToString("00") + ":00" : yearly ? (Start.Year + i) + "年" :
                    monthly ? firstMonth.AddMonths(i).ToString("yyyy.MM") : Start.AddDays(i).ToString("MM.dd");
            foreach (var r in rows)
            {
                int bin = hourly ? r.End.Hour : yearly ? r.End.Year - Start.Year :
                    monthly ? (r.End.Year - Start.Year) * 12 + r.End.Month - Start.Month : (r.End.Date - Start).Days;
                Values[bin] += r.Play.Milliseconds;
            }
        }

        internal static string Duration(long ms)
        {
            long seconds = ms / 1000;
            if (seconds == 0) return ms == 0 ? "0 秒" : "< 1 秒";
            if (seconds < 60) return seconds + " 秒";
            if (seconds < 3600) return seconds / 60 + " 分 " + (seconds % 60).ToString("00") + " 秒";
            long minutes = (seconds + 30) / 60;
            return minutes / 60 + " 小时 " + (minutes % 60).ToString("00") + " 分";
        }
    }
}
