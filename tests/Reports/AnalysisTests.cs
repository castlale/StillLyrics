using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Web.Script.Serialization;
using Fields = System.Collections.Generic.Dictionary<string, object>;

namespace StillLyrics
{
    internal static class AnalysisTests
    {
        private static int checks;

        private static void Check(bool condition, string reason)
        {
            if (!condition) throw new InvalidOperationException(reason);
            ++checks;
        }

        private static ListenEntry Entry(DateTime local, string title, string artist, long ms)
        {
            return new ListenEntry { EndUtc = local.ToUniversalTime(), Id = Guid.NewGuid().ToString("N"),
                Title = title, Artist = artist, Milliseconds = ms };
        }

        private static Fields Parse(string json)
        {
            return new JavaScriptSerializer().Deserialize<Fields>(json);
        }

        private static T[] Items<T>(Fields data, string key)
        {
            return ((IEnumerable)data[key]).Cast<T>().ToArray();
        }

        private static void Reject(ReportAnalysis analysis, string key)
        {
            try { analysis.Report(key); }
            catch (ArgumentException) { ++checks; return; }
            throw new InvalidOperationException("Unexpected report for " + key);
        }

        private static void TiedLeaders()
        {
            var rows = new List<ListenEntry>();
            var jan = new DateTime(2024, 1, 1);
            for (int i = 54; i >= 0; --i)
            {
                string n = i.ToString("D2");
                rows.Add(Entry(jan, "Track" + n, "Artist" + n, 10));
                rows.Add(Entry(jan.AddMonths(1), "Track" + n, "Artist" + n, 20));
            }
            var json = new ReportAnalysis(rows, jan.AddMonths(2)).Report("2024-Q1");
            var data = Parse(json);
            var native = new ReportDescription(json);
            Check(native.Leaders.Length == 204 && native.Leaders[50][1].Contains("另有 5 项") &&
                native.ChoiceKeys.Length == 51 && native.ChoiceKeys.Last() == "49", "native bounded ties and choices");
            Check(native.Breakdown.Length == 3 && native.Breakdown[2][2] == "无记录" &&
                native.Summary("story", "49").Contains("Track49"), "native quiet month and custom track");
            foreach (string field in new[] { "topPlays", "topDays", "topTime", "topArtist" })
            {
                var best = (Fields)data[field];
                var leaders = Items<Fields>(best, "leaders");
                Check((int)best["ties"] == 55 && leaders.Length == 50 &&
                    (string)best["artist"] == "Artist00" && (string)leaders[0]["artist"] == "Artist00" &&
                    (string)leaders[49]["artist"] == "Artist49" &&
                    leaders.All(r => (int)r["count"] == 2 && (int)r["ms"] == 30 && (int)r["days"] == 2 &&
                        r.ContainsKey("title") == (field != "topArtist") && !r.ContainsKey("ties") && !r.ContainsKey("leaders")),
                    field + " bounded ties in ordinal order");
            }
            var shared = (Fields)data["sharedTop"];
            Check((int)shared["ties"] == 55 && (string)shared["title"] == "Track00" &&
                !shared.ContainsKey("leaders") && (int)data["sharedMs"] == 1650 &&
                (int)data["repeatMs"] == 1650, "shared song ties include first plays and skip an empty month");
            var picks = Items<Fields>(data, "choices");
            Check(picks.Length == 50 && (string)picks[0]["title"] == "Track00" &&
                (string)picks[49]["title"] == "Track49", "bounded choice set with deterministic tie order");
            Check(data["artistTrack"] == null, "avoid picking a solo artist from a tied artist lead");
        }

        private static void Stories()
        {
            var mar = new DateTime(2024, 3, 1);
            var feb = mar.AddMonths(-1);
            var today = mar.AddDays(4);
            var rows = new List<ListenEntry> {
                Entry(mar.AddDays(-60), "Return", "A", 80000),
                Entry(mar.AddDays(-100), "Return", "A", 70000),
                Entry(feb, "Common", "A", 30000),
                Entry(feb, "Common", "A", 30001),
                Entry(feb.AddDays(1), "Return", "B", 10),
                Entry(feb.AddDays(27), "Tail", "B", 90000),
                Entry(mar, "Zero", "Zero", 0),
                Entry(mar.AddDays(1), "Common", "A", 50000),
                Entry(mar.AddDays(1), "Tail", "B", 30000),
                Entry(mar.AddDays(1), "Common", "B", 30001),
                Entry(mar.AddDays(3), "Return", "A", 60000),
                Entry(mar.AddDays(2), "Return", "A", 70000),
                Entry(today, "Today", "A", 200000)
            };
            var history = new ReportAnalysis(rows, today);
            var monthly = Parse(history.Report("2024-03"));
            var native = new ReportDescription(history.Report("2024-03"));
            Check(native.ChoiceKeys[0] == "" && native.ChoiceKeys[1] == "again" &&
                native.Summary("story", "again").Contains("A《Return》"), "native reunion selection");
            Check(native.Breakdown.Length == 7 && native.BreakdownHeaders[0] == "星期" &&
                native.Summary("insights", "").Contains("和上个月比") && native.TotalsLine.Contains("6 次播放"),
                "native weekday rows, comparison and coverage");
            Check((string)monthly["first"] == "2024-03-02" && (string)monthly["last"] == "2024-03-05" &&
                (bool)monthly["ongoing"] && (int)monthly["playCount"] == 6, "record extent distinct from selected period");
            Check(!(bool)Parse(history.Report("2024-02"))["ongoing"] &&
                (bool)Parse(new ReportAnalysis(rows, mar.AddDays(-1)).Report("2024-02"))["ongoing"],
                "last calendar day is still in progress until midnight");
            var comparison = (Fields)monthly["previous"];
            var prior = (Fields)comparison["prior"];
            var current = (Fields)comparison["current"];
            Check((int)prior["over30Count"] == 1 && (int)prior["over30Ms"] == 30001 &&
                  (int)current["over30Count"] == 4 && (int)current["over30Ms"] == 210001,
                  "strict 30 second threshold with identical date cutoffs");
            var groups = (Fields)comparison["groups"];
            var common = (Fields)groups["common"];
            var returning = (Fields)groups["returning"];
            var newHere = (Fields)groups["newHere"];
            Check((int)groups["priorCommonMs"] == 60001 && (int)common["songCount"] == 1 &&
                (int)common["totalMs"] == 50000 && (string)((Fields)common["top"])["title"] == "Common",
                "common songs use both periods' own duration");
            Check((int)returning["songCount"] == 2 && (int)returning["totalMs"] == 160000 &&
                (string)((Fields)returning["top"])["title"] == "Return", "prior tail counts as history but not as overlap");
            Check((int)newHere["songCount"] == 1 && (int)newHere["totalMs"] == 30001 &&
                (string)((Fields)newHere["top"])["artist"] == "B", "first seen in history is scoped by artist and excludes today");
            Check(new[] { common, returning, newHere }.Sum(r => (int)r["totalMs"]) == (int)current["totalMs"] &&
                new[] { common, returning, newHere }.Sum(r => (int)r["songCount"]) == (int)current["songCount"],
                "comparative groups partition both duration and distinct songs");
            var reunion = (Fields)monthly["reunion"];
            Check((string)reunion["artist"] == "A" && (string)reunion["title"] == "Return" &&
                (string)reunion["previousDate"] == "2024-01-01" && (string)reunion["firstDate"] == "2024-03-03" &&
                (int)reunion["gapDays"] == 62 && (int)reunion["count"] == 2 && (int)reunion["days"] == 2,
                "reunion uses latest prior date for the same artist, then first day back");
            var contribution = (Fields)monthly["artistTrack"];
            Check((string)contribution["title"] == "Today" && (int)contribution["ms"] == 200000 &&
                (int)((Fields)monthly["topArtist"])["ms"] == 380000, "artist contribution includes today");
            var quarter = Parse(history.Report("2024-Q1"));
            Check(quarter["reunion"] == null && ((Fields)quarter["previous"])["groups"] == null, "monthly story boundaries");
            var choice = Items<Fields>(quarter, "choices").Single(r => (string)r["title"] == "Return" && (string)r["artist"] == "A");
            Check(Items<int>(choice, "monthlyCounts").SequenceEqual(new[] { 1, 0, 2 }) &&
                  Items<int>((Fields)quarter["topPlays"], "monthlyCounts").Length == 3, "per-song timeline including zeroes");
            rows.Reverse();
            Check(new ReportAnalysis(rows, today).Report("2024-03") == history.Report("2024-03"), "monthly story is input-order independent");
            rows.RemoveAll(r => r.EndUtc.ToLocalTime().Month == 2);
            Check(Parse(new ReportAnalysis(rows, today).Report("2024-03"))["reunion"] == null, "no reunion with a missing previous month");
            rows = new List<ListenEntry> {
                Entry(feb, "Older", "Other", 1234),
                Entry(mar, "Long" + new string('界', 1020), "A", 500),
                Entry(mar, "Brief", "A", 500),
                Entry(mar, "Other", "Other", 800)
            };
            monthly = Parse(new ReportAnalysis(rows, today).Report("2024-03"));
            groups = (Fields)((Fields)monthly["previous"])["groups"];
            Check((int)((Fields)groups["common"])["totalMs"] == 0 && ((Fields)groups["common"])["top"] == null &&
                ((Fields)groups["returning"])["top"] == null && (int)groups["priorCommonMs"] == 0,
                "zero overlap and no returning songs have no fictitious leaders");
            Check((int)((Fields)monthly["artistTrack"])["ties"] == 2 &&
                (string)((Fields)monthly["artistTrack"])["artist"] == "A" &&
                (string)((Fields)monthly["topTime"])["artist"] == "Other",
                "artist contribution is scoped to the winning artist, preserving ties");
            Check(((string)Items<Fields>(monthly, "choices")[2]["title"]).Length == 1024,
                "keep full original titles distinct when choosing a track");
        }

        private static void Comparisons()
        {
            var jan = new DateTime(2024, 1, 1);
            var feb = jan.AddMonths(1);
            var mar = jan.AddMonths(2);
            var rows = new List<ListenEntry> {
                Entry(jan.AddMonths(-3), "A", "P", 1), Entry(jan.AddDays(-2), "B", "Q", 2),
                Entry(jan.AddDays(-1), "A", "P", 4), Entry(jan, "A", "P", 8),
                Entry(jan.AddDays(28), "B", "Q", 16), Entry(jan.AddDays(29), "C", "R", 32),
                Entry(feb, "A", "P", 64), Entry(feb.AddDays(15), "B", "Q", 128),
                Entry(feb.AddDays(16), "C", "R", 256), Entry(feb.AddDays(28), "D", "S", 512),
                Entry(mar, "A", "P", 1024), Entry(mar.AddHours(1), "B", "P", 2048),
                Entry(mar.AddDays(16).AddSeconds(-1), "F", "Q", 4096), Entry(mar.AddDays(16), "G", "T", 8192),
                Entry(mar.AddDays(29), "H", "U", 16384), Entry(jan.AddMonths(12).AddDays(-1), "I", "V", 32768)
            };
            var history = new ReportAnalysis(rows, new DateTime(2025, 1, 2));
            var comparison = (Fields)Parse(history.Report("2024-01"))["previous"];
            var prior = (Fields)comparison["prior"];
            Check((string)prior["start"] == "2023-12-01" && (string)prior["end"] == "2023-12-31" &&
                (int)prior["totalMs"] == 6 && (int)comparison["overlapSongs"] == 2, "month across calendar years");
            comparison = (Fields)Parse(history.Report("2024-02"))["previous"];
            prior = (Fields)comparison["prior"];
            var current = (Fields)comparison["current"];
            Check((string)prior["end"] == "2024-01-29" && (int)prior["totalMs"] == 24 &&
                (string)current["end"] == "2024-02-29" && (int)current["totalMs"] == 960, "shorter current month");
            comparison = (Fields)Parse(history.Report("2024-03"))["previous"];
            current = (Fields)comparison["current"];
            Check((string)current["end"] == "2024-03-29" && (int)current["totalMs"] == 15360 &&
                (int)((Fields)comparison["prior"])["totalMs"] == 960, "longer current month");
            comparison = (Fields)Parse(history.Report("2024-Q1"))["previous"];
            prior = (Fields)comparison["prior"];
            Check((string)prior["start"] == "2023-10-01" && (string)prior["end"] == "2023-12-30" &&
                (int)prior["totalMs"] == 3 && (string)((Fields)comparison["current"])["end"] == "2024-03-31",
                "91 days of the previous quarter, not the last 91 days");
            Check((bool)prior["missingMonth"] && !(bool)((Fields)comparison["current"])["missingMonth"],
                  "detect months without records even when the date windows are equally long");
            comparison = (Fields)Parse(history.Report("2024"))["previous"];
            prior = (Fields)comparison["prior"];
            current = (Fields)comparison["current"];
            Check((string)prior["start"] == "2023-01-01" && (string)prior["end"] == "2023-12-31" &&
                (string)current["end"] == "2024-12-30" && (int)current["totalMs"] == 32760,
                "complete leap year vs shorter prior year");

            var partial = Parse(new ReportAnalysis(rows, mar.AddDays(16)).Report("2024-03"));
            comparison = (Fields)partial["previous"];
            prior = (Fields)comparison["prior"];
            current = (Fields)comparison["current"];
            Check((string)prior["end"] == "2024-02-16" && (int)prior["totalMs"] == 192 &&
                (string)current["end"] == "2024-03-16" && (int)current["totalMs"] == 7168 &&
                (int)current["days"] == 2 && (int)current["playCount"] == 3 &&
                (int)current["songCount"] == 3 && (int)current["artistCount"] == 2 &&
                (int)partial["totalMs"] == 15360, "exclude today only from comparison");
            Check((int)comparison["overlapSongs"] == 1 && (int)comparison["overlapArtists"] == 2,
                "a matching title by a different artist is not an overlapping song");
            Check(Parse(new ReportAnalysis(rows, mar).Report("2024-03"))["previous"] == null, "first day");
            rows.RemoveAll(row => row.EndUtc.ToLocalTime().Month == 3 && row.EndUtc.ToLocalTime() < mar.AddDays(16));
            Check(Parse(new ReportAnalysis(rows, mar.AddDays(16)).Report("2024-03"))["previous"] == null,
                "current slice empty even with plays today");
        }

        private static void Main()
        {
            var today = new DateTime(2024, 3, 17);
            var rows = new List<ListenEntry>();
            var empty = new ReportAnalysis(rows, today);
            var catalog = Parse(empty.Catalog());
            Check((string)catalog["today"] == "2024-03-17" &&
                new[] { "month", "quarter", "year" }.All(k => Items<string>(catalog, k).Length == 0), "empty");
            Reject(empty, "2024");

            var jan = new DateTime(2024, 1, 1);
            var mar = new DateTime(2024, 3, 1);
            rows.Add(Entry(jan.AddSeconds(-1), "Old", "Other", 1));
            for (int i = 0; i < 4; ++i) rows.Add(Entry(jan.AddMinutes(i), "A", "Alpha", 60000));
            rows.Add(Entry(jan.AddDays(1), "B", "Beta", 700000));
            foreach (int i in new[] { 0, 1, 3 }) rows.Add(Entry(jan.AddDays(i).AddHours(13), "C", "Alpha", 10));
            rows.Add(Entry(jan.AddDays(4), "A", "Beta", 10));
            rows.Add(Entry(mar, "C", "Alpha", 20));
            rows.Add(Entry(mar.AddDays(1), "B", "Gamma", 30));
            rows.Add(Entry(today.AddHours(23), "A", "Alpha", 40));
            rows.Add(Entry(today.AddDays(1), "Future", "Future", 1000000));
            rows.Add(Entry(mar.AddMonths(1), "Future", "Future", 1000000));
            rows.Add(Entry(jan.AddYears(1), "Future", "Future", 1000000));
            var analysis = new ReportAnalysis(rows, today);
            rows.Clear();
            catalog = Parse(analysis.Catalog());
            Check(Items<string>(catalog, "month").SequenceEqual(new[] { "2024-03", "2024-01", "2023-12" }) &&
                Items<string>(catalog, "quarter").SequenceEqual(new[] { "2024-Q1", "2023-Q4" }) &&
                Items<string>(catalog, "year").SequenceEqual(new[] { "2024", "2023" }), "catalog order, gaps, future");
            foreach (var bad in new[] { null, "", "2024-Q0", "2024-1", "2024-02", "2024-Q2", "2025", "2024 " })
                Reject(analysis, bad);

            var prev = Parse(analysis.Report("2023-Q4"));
            Check((string)prev["start"] == "2023-10-01" && (string)prev["end"] == "2023-12-31" &&
                (int)prev["totalMs"] == 1 && Items<int>(prev, "hours")[23] == 1, "midnight and previous quarter");
            var month = Parse(analysis.Report("2024-01"));
            Check((string)month["kind"] == "month" && (string)month["end"] == "2024-01-31" &&
                (int)month["days"] == 4 && (int)month["playCount"] == 9 && (int)month["totalMs"] == 940040 &&
                (int)month["songCount"] == 4 && (int)month["artistCount"] == 2, "distinct song and artist pairs");
            Check((int)month["repeatSongs"] == 1 && (int)month["sharedSongs"] == 0 &&
                (int)month["sharedArtists"] == 0, "replays on one day do not count as repeated days");
            Check((int)month["repeatMs"] == 30 && (int)month["sharedMs"] == 0 && month["sharedTop"] == null,
                "one active month, repeat time includes first day");
            Check(Parse(analysis.Report("2024-03"))["previous"] == null && prev["previous"] == null,
                "no recorded prior month or quarter, never skip back an extra period");
            var streak = (Fields)month["streak"];
            Check((int)streak["days"] == 2 && (string)streak["start"] == "2024-01-01" &&
                (string)streak["end"] == "2024-01-02" && (int)streak["ties"] == 2, "first longest streak");
            var count = (Fields)month["topPlays"];
            var time = (Fields)month["topTime"];
            var days = (Fields)month["topDays"];
            var artist = (Fields)month["topArtist"];
            Check((string)count["title"] == "A" && (int)count["count"] == 4 && (int)count["days"] == 1 &&
                (int)count["ties"] == 1 && (string)time["title"] == "B" && (int)time["ms"] == 700000 &&
                (string)days["title"] == "C" && (int)days["days"] == 3, "three distinct song winners");
            Check(!artist.ContainsKey("title") && (string)artist["artist"] == "Beta" &&
                (int)artist["ms"] == 700010 && (int)artist["days"] == 2, "artist aggregation");
            var quarter = Parse(analysis.Report("2024-Q1"));
            var byMonth = Items<Fields>(quarter, "months");
            Check((string)quarter["kind"] == "quarter" && (string)quarter["end"] == "2024-03-17" &&
                byMonth.Length == 3 && (int)byMonth[1]["ms"] == 0 && byMonth[1]["topArtist"] == null &&
                (int)byMonth[1]["artistTies"] == 0 && (int)byMonth[2]["playCount"] == 3, "current quarter, empty month");
            Check((int)quarter["activeMonths"] == 2 && (int)quarter["sharedSongs"] == 2 &&
                (int)quarter["repeatSongs"] == 2 && (int)quarter["sharedArtists"] == 1, "active month intersection");
            var shared = (Fields)quarter["sharedTop"];
            Check((int)quarter["sharedMs"] == 240090 && (int)quarter["repeatMs"] == 240090 &&
                (string)shared["title"] == "A" && (string)shared["artist"] == "Alpha" &&
                (int)shared["ms"] == 240040 && (int)shared["days"] == 2 && (int)shared["count"] == 5 &&
                (int)shared["ties"] == 1, "leading shared song by cumulative time");
            Check(quarter["previous"] == null, "prior slice excludes activity after matching cutoff");
            var annual = Parse(analysis.Report("2024"));
            var daily = Items<int>(annual, "daily");
            var hours = Items<int>(annual, "hours");
            Check((string)annual["kind"] == "year" && (string)annual["key"] == "2024" &&
                Items<Fields>(annual, "months").Length == 3 && daily.Length == 77 && daily[59] == 0 &&
                daily[60] == 20 && daily[76] == 40 && hours.Length == 24 && hours[13] == 30 &&
                hours.Sum() == 940130 && daily.Sum() == hours.Sum() && (int)annual["totalMs"] == daily.Sum() &&
                byMonth.Sum(m => (int)m["ms"]) == daily.Sum(), "leap year indexing and consistent sums");

            string special = "<b>🎵</b>\n\"\t";
            rows.Add(Entry(mar, "Z", "Beta", 12));
            rows.Add(Entry(mar.AddDays(-1), "Z", "Beta", 12));
            rows.Add(Entry(mar.AddDays(-1), special, "Alpha", 12));
            var leap = new ReportAnalysis(rows, today);
            var feb = Parse(leap.Report("2024-02"));
            var tied = (Fields)feb["topTime"];
            Check((string)feb["end"] == "2024-02-29" && Items<int>(feb, "daily").Length == 29 &&
                (int)tied["ties"] == 2 && (string)tied["title"] == special &&
                (int)Items<Fields>(feb, "months")[0]["artistTies"] == 2 &&
                (string)Items<Fields>(feb, "months")[0]["topArtist"] == "Alpha", "ties and escaped unicode");
            streak = (Fields)Parse(leap.Report("2024-Q1"))["streak"];
            Check((int)streak["days"] == 2 && (string)streak["end"] == "2024-03-01" &&
                (int)streak["ties"] == 1, "streak across leap day");
            rows.Reverse();
            Check(new ReportAnalysis(rows, today).Report("2024-02") == leap.Report("2024-02"), "stable winners");

            rows.Clear();
            for (int i = 0; i < 300; ++i)
                rows.Add(Entry(jan.AddMinutes(i), "All", "One", 10000000));
            var full = Parse(new ReportAnalysis(rows, today).Report("2024"));
            Check((long)full["totalMs"] == 3000000000L && (int)full["playCount"] == 300 &&
                (int)((Fields)full["topPlays"])["count"] == 300, "full history and 64-bit totals");
            TiedLeaders();
            Comparisons();
            Stories();
            Console.WriteLine("AnalysisTests: {0} checks passed", checks);
        }
    }
}
