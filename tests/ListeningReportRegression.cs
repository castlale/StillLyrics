using System;
using System.Collections.Generic;
using System.Linq;
using System.Web.Script.Serialization;
using Fields = System.Collections.Generic.Dictionary<string, object>;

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

        private static Fields Read(ListeningReport report, int offset)
        {
            return new JavaScriptSerializer().Deserialize<Fields>(report.Json(offset, true, null, null));
        }

        private static Fields[] Rows(Fields data, string key)
        {
            return ((System.Collections.IEnumerable)data[key]).Cast<Fields>().ToArray();
        }

        internal static void Run()
        {
            var today = new DateTime(2025, 12, 15, 0, 0, 0, DateTimeKind.Local);
            var data = new List<ListenEntry>();
            var empty = new ListeningReport(data, -1, today);
            var state = new JavaScriptSerializer().Deserialize<Fields>(empty.Json(0, false, "写入失败", "已暂停"));
            Check(!(bool)state["recording"] && (string)state["writeError"] == "写入失败" &&
                (string)state["notice"] == "已暂停" && !state.ContainsKey("preview") &&
                !state.ContainsKey("importedCount"), "recording state, warning and operation feedback");
            Check((int)state["playCount"] == 0 && (int)state["days"] == 0 &&
                (string)state["start"] == "2025-12-15" && (string)state["end"] == "2025-12-15" &&
                Rows(state, "bins").Length == 24 && Rows(state, "bins").All(b => (int)b["ms"] == 0) &&
                new[] { "songs", "artists", "plays" }.All(key => Rows(state, key).Length == 0), "empty report");

            string title = "<a>标记</a>\n\"🎵\"\t" + new string('音', 4096);
            data.Add(Play(today, title, "甲", 4000, true));
            data.Add(Play(today.AddSeconds(-1), title, "甲", 5000, false));
            data.Add(Play(today.AddDays(-6), "C", "甲", 1000, false));
            data.Add(Play(today.AddDays(-7), "D", "乙", 2000, false));
            data.Add(Play(today.AddDays(-30), "E", "丙", 3000, false));
            data.Add(Play(today.AddYears(-12), "F", "丁", 6000, false));
            data.Add(Play(today.AddDays(1), "G", "戊", 7000, false));
            var day = Read(new ListeningReport(data, 1, today), 0);
            Check((bool)day["recording"] && day["writeError"] == null && day["notice"] == null &&
                (int)day["playCount"] == 1 && (int)Rows(day, "bins")[0]["ms"] == 4000, "local midnight");
            var play = Rows(day, "plays")[0];
            Check((string)play["end"] == "2025-12-15 00:00:00" && (string)play["title"] == title &&
                (string)play["source"] == "Spotify" && !play.ContainsKey("preview") && !play.ContainsKey("id"),
                "long text, timestamp and source without private identifiers");
            var week = Read(new ListeningReport(data, 7, today), 0);
            Check((int)week["days"] == 3 && (int)week["totalMs"] == 10000 &&
                (int)Rows(week, "songs")[0]["count"] == 2 && (int)Rows(week, "artists")[0]["songCount"] == 2 &&
                (string)Rows(week, "plays")[1]["source"] == "本机" && Rows(week, "bins").Length == 7,
                "weekly cutoff, repeated song and artist totals");
            Check((int)Read(new ListeningReport(data, 30, today), 0)["playCount"] == 4, "rolling month");
            var year = Read(new ListeningReport(data, 0, today), 0);
            Check((int)year["playCount"] == 5 && Rows(year, "bins").Length == 12, "calendar year");
            var all = Read(new ListeningReport(data, -1, today), 0);
            Check((int)all["playCount"] == 6 && (string)all["unit"] == "年" &&
                Rows(all, "bins").Sum(b => (int)b["ms"]) == (int)all["totalMs"], "annual buckets and future exclusion");

            data.Clear();
            for (int i = 0; i < 203; i++)
                data.Add(Play(today.AddMinutes(i), "Title " + i, "Artist " + i, 1000 + i, false));
            var snapshot = new ListeningReport(data, -1, today);
            data.Reverse();
            data.Add(Play(today.AddHours(12), "Later", "Other", 60000, false));
            foreach (int offset in new[] { 0, 100, 200, 300 })
            {
                var page = Read(snapshot, offset);
                int count = Math.Max(0, Math.Min(100, 203 - offset));
                Check((int)page["offset"] == offset && (int)page["pageSize"] == 100 &&
                    (int)page["playCount"] == 203 && (int)page["artistCount"] == 203 &&
                    (int)page["songCount"] == 203, "stable snapshot and page metadata");
                foreach (string key in new[] { "songs", "artists", "plays" })
                {
                    var rows = Rows(page, key);
                    Check(rows.Length == count, "full, partial and out-of-range pages");
                    for (int i = 0; i < count; i++)
                        Check((int)rows[i]["ms"] == 1202 - offset - i &&
                            (key == "plays" || (int)rows[i]["rank"] == offset + i + 1), "continuous ranks and order");
                }
            }
            Console.WriteLine("Listening report: states, local ranges, escaped text, stable paging and ranks passed.");
        }
    }
}
