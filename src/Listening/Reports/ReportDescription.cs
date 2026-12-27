using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Web.Script.Serialization;

namespace StillLyrics
{
    // Read the same period snapshot used for the artwork. Never rank a second time or
    // infer missing dates from the songs that happen to be visible in the picker.
    internal sealed class ReportDescription
    {
        internal sealed class Track
        {
            public string Title { get; set; }
            public string Artist { get; set; }
            public long Ms { get; set; }
            public int Count { get; set; }
            public int Days { get; set; }
            public int Ties { get; set; }
            public int[] MonthlyCounts { get; set; }
            public Track[] Leaders { get; set; }
            public string PreviousDate { get; set; }
            public string FirstDate { get; set; }
            public int GapDays { get; set; }

            internal string Name { get { return Artist + "《" + Title + "》"; } }
            internal string Tied { get { return Ties > 1 ? " · " + CountText(Ties) + " 首并列之一" : ""; } }
            internal bool Same(Track other) { return Title == other.Title && Artist == other.Artist; }
        }

        internal sealed class MonthData
        {
            public int Month { get; set; }
            public int SongCount { get; set; }
            public long Ms { get; set; }
            public int Days { get; set; }
            public string TopArtist { get; set; }
            public int ArtistTies { get; set; }
        }

        internal class Span
        {
            public string Start { get; set; }
            public string End { get; set; }
            public int Days { get; set; }
        }

        internal class Totals : Span
        {
            public long TotalMs { get; set; }
            public int PlayCount { get; set; }
            public int ArtistCount { get; set; }
            public int SongCount { get; set; }
        }

        internal sealed class Slice : Totals
        {
            public bool MissingMonth { get; set; }
            public int Over30Count { get; set; }
            public long Over30Ms { get; set; }
        }

        internal sealed class Group
        {
            public int SongCount { get; set; }
            public long TotalMs { get; set; }
            public Track Top { get; set; }
        }

        internal sealed class Groups
        {
            public Group Common { get; set; }
            public Group Returning { get; set; }
            public Group NewHere { get; set; }
            public long PriorCommonMs { get; set; }
        }

        internal sealed class PreviousPeriod
        {
            public Slice Prior { get; set; }
            public Slice Current { get; set; }
            public int OverlapSongs { get; set; }
            public int OverlapArtists { get; set; }
            public Groups Groups { get; set; }
        }

        internal sealed class Snapshot : Totals
        {
            public string Kind { get; set; }
            public string Key { get; set; }
            public string First { get; set; }
            public string Last { get; set; }
            public bool Ongoing { get; set; }
            public long[] Daily { get; set; }
            public long[] Hours { get; set; }
            public MonthData[] Months { get; set; }
            public Span Streak { get; set; }
            public Track TopPlays { get; set; }
            public Track TopTime { get; set; }
            public Track TopDays { get; set; }
            public Track TopArtist { get; set; }
            public Track ArtistTrack { get; set; }
            public Track Reunion { get; set; }
            public Track[] Choices { get; set; }
            public int RepeatSongs { get; set; }
            public long RepeatMs { get; set; }
            public int ActiveMonths { get; set; }
            public int SharedSongs { get; set; }
            public long SharedMs { get; set; }
            public Track SharedTop { get; set; }
            public int SharedArtists { get; set; }
            public PreviousPeriod Previous { get; set; }
        }

        internal readonly Snapshot d;
        internal readonly Track automatic;
        internal readonly string[] Choices, ChoiceKeys, BreakdownHeaders;
        internal readonly string[][] Leaders, Breakdown;
        internal readonly string Basis;
        internal string Coverage
        {
            get
            {
                return Short(d.First) + (d.First == d.Last ? "" : " – " + Short(d.Last)) + " 有记录" +
                    (d.Ongoing ? " · 截至 " + Short(d.End) : "") +
                    (d.Kind == "year" ? " · 共 " + d.ActiveMonths + " 个月" : "");
            }
        }
        internal string TotalsLine
        {
            get { return Duration(d.TotalMs) + " · " + CountText(d.PlayCount) + " 次播放 · " + CountText(d.SongCount) + " 首歌"; }
        }
        internal static readonly string Help = String.Join(Environment.NewLine + Environment.NewLine, new[] {
            "统计只使用本机记录和已导入的历史。每次播放按结束时的本地日期归类，本期统计到今天。每条记录算一次播放，可能只听了歌曲的一部分。空白日期表示没有记录。",
            "歌名和艺人署名都相同才合并。不同语言的署名可能分开计数。每项榜首最多列出 50 个并列结果。可从累计时长前 50 首中自选代表曲，不改变榜单。重逢曲从上月无记录、再之前听过且本月跨天播放的歌中按本月时长选取。",
            "跨天重听指至少两个不同日期播放，同日多次只算一天。跨月指本期每个有记录的月都听过。两类歌曲的时长都包含首次播放。对比从相邻两期第一天起取相同天数，排除尚未结束的今天。整月缺少记录时不计算增幅。变化率用未经舍入的数值计算，每次平均时长四舍五入到秒。",
            "分享歌名和艺人的开关仅影响预览与导出，本机解读仍保留完整信息。具体日期开关只用于音乐故事，回顾和分析保留统计时间。",
            "唱片和月亮的外圈从正上方起顺时针表示 24 小时，线越长，累计听得越久。季报的每个圆环代表一个月，从正上方的 1 日顺时针读。年历从周一排到周日，橙色表示超过本期单日最高时长的六成。空心圆或灰点表示没有记录。"
        });

        internal ReportDescription(string json)
        {
            d = new JavaScriptSerializer { MaxJsonLength = 8 * 1024 * 1024 }.Deserialize<Snapshot>(json);
            // Keep automatic selection and choice keys in lockstep with musicStory.make.
            automatic = d.Kind == "year" && d.SharedTop != null ? d.SharedTop :
                d.Kind == "month" && d.ArtistTrack != null && d.ArtistTrack.Ms >= d.TopArtist.Ms * .25 ?
                    d.ArtistTrack : d.TopPlays;
            var choices = new List<string> { "自动 · " + automatic.Title };
            var keys = new List<string> { "" };
            if (d.Reunion != null)
            {
                choices.Add("又听见 · " + d.Reunion.Name);
                keys.Add("again");
            }
            for (int i = 0; i < d.Choices.Length; ++i)
            {
                choices.Add("自选 · " + d.Choices[i].Title + " — " + d.Choices[i].Artist);
                keys.Add(i.ToString(CultureInfo.InvariantCulture));
            }
            Choices = choices.ToArray();
            ChoiceKeys = keys.ToArray();

            var ranks = new List<string[]>();
            AddLeaders(ranks, "播放最多的歌", d.TopPlays, CountText(d.TopPlays.Count) + " 次");
            AddLeaders(ranks, "听得最久的歌", d.TopTime, Duration(d.TopTime.Ms));
            AddLeaders(ranks, "听过天数最多的歌", d.TopDays, d.TopDays.Days + " 天");
            AddLeaders(ranks, "听得最久的艺人", d.TopArtist, Duration(d.TopArtist.Ms));
            Leaders = ranks.ToArray();
            Basis = "听歌日均只按有播放记录的天数计算。统计截至 " + d.End.Replace('-', '.') + "，缺少记录的日期不参与平均。";
            if (d.Kind == "month")
            {
                BreakdownHeaders = new[] { "星期", "有记录的天数", "听歌日均" };
                int offset = ((int)Date(d.Start).DayOfWeek + 6) % 7;
                Breakdown = Enumerable.Range(0, 7).Select(i => {
                    var values = d.Daily.Where((ms, k) => ms > 0 && (k + offset) % 7 == i).ToArray();
                    return new[] { "周" + "一二三四五六日"[i], values.Length == 0 ? "无记录" : values.Length + " 天",
                        Average(values.Sum(), values.Length) };
                }).ToArray();
            }
            else
            {
                BreakdownHeaders = new[] { "月份", "听歌日均", "听得最久的艺人" };
                Breakdown = d.Months.Select(m => new[] { m.Month + " 月", Average(m.Ms, m.Days),
                    m.Days == 0 ? "无记录" : (m.ArtistTies > 1 ? "并列 · " : "") + m.TopArtist }).ToArray();
            }
        }

        private static void AddLeaders(List<string[]> rows, string label, Track top, string value)
        {
            if (top.Ties > 1) label += "（" + CountText(top.Ties) + (top.Title == null ? " 位" : " 首") + "并列）";
            var listed = top.Leaders ?? new[] { top };
            foreach (var item in listed)
                rows.Add(new[] { label, item.Title ?? item.Artist, item.Title == null ? "" : item.Artist, value });
            if (top.Ties > listed.Length)
                rows.Add(new[] { label, "另有 " + CountText(top.Ties - listed.Length) + " 项并列", "", value });
        }

        private static DateTime Date(string iso) { return DateTime.ParseExact(iso, "yyyy-MM-dd", CultureInfo.InvariantCulture); }
        internal static string Short(string iso) { return iso.Substring(5).Replace('-', '.'); }
        internal static string CountText(long n) { return n.ToString("N0", CultureInfo.InvariantCulture); }
        private static string DecimalText(double x) { return x.ToString("F1", CultureInfo.InvariantCulture); }
        internal static string Percent(long n, long total) { return DecimalText(100.0 * n / total) + "%"; }
        internal static string Duration(long ms) { return ListeningStats.Duration(ms); }
        internal static string Average(long ms, int count)
        {
            return count == 0 ? "—" : Duration((long)Math.Round((double)ms / count, MidpointRounding.AwayFromZero));
        }

        internal string Summary(string sheet, string choiceKey)
        {
            var lines = new List<string>();
            switch (sheet)
            {
                case "story": Story(lines, choiceKey); break;
                case "review": Review(lines); break;
                case "insights": Insights(lines); Compare(lines); break;
                default: throw new ArgumentException("未知报告类型。", "sheet");
            }
            if (sheet != "review") Findings(lines, sheet == "story");
            return String.Join(Environment.NewLine, lines);
        }

        private string SharedMonths()
        {
            return (d.Kind == "quarter" && d.ActiveMonths == 3 ? "这个季度的三个月" : "有记录的 " + d.ActiveMonths + " 个月") +
                "里，" + (d.SharedSongs > 0 ? "有 " + CountText(d.SharedSongs) + " 首歌每月都听过" : "没有每月都出现的歌曲") +
                (d.SharedArtists > 0 ? "，还有 " + CountText(d.SharedArtists) + " 位艺人月月在听。" : "。");
        }

        internal void Story(List<string> lines, string key)
        {
            int index;
            var track = key == "again" && d.Reunion != null ? d.Reunion :
                Int32.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out index) && index >= 0 && index < d.Choices.Length ?
                    d.Choices[index] : automatic;
            string tag = "播放次数最多" + track.Tied;
            string detail = "这首歌一共听了 " + Duration(track.Ms) + "，占本期时长的 " + Percent(track.Ms, d.TotalMs) + "。";
            if (track == d.Reunion)
            {
                tag = "又听见这首歌";
                detail = null;
            }
            else if (track != automatic) tag = "我选的代表曲";
            else if (track == d.SharedTop)
            {
                tag = "每月都听的歌中，累计时长最长" + track.Tied;
                detail = CountText(d.SharedSongs) + " 首歌在有记录的 " + d.ActiveMonths + " 个月里月月出现，占本期曲目的 " +
                    Percent(d.SharedSongs, d.SongCount) + "，占听歌时长的 " + Percent(d.SharedMs, d.TotalMs) + "。";
            }
            else if (d.Kind == "quarter" && !track.Same(d.TopDays) && track.Days < d.TopDays.Days)
                detail = d.TopDays.Name + " 听了 " + CountText(d.TopDays.Count) + " 次，分布在 " + d.TopDays.Days +
                    " 天，出现天数" + (d.TopDays.Ties > 1 ? "并列" : "") + "最多。";
            else if (d.Kind == "month" && d.TopArtist.Ties == 1 && track.Artist == d.TopArtist.Artist)
            {
                if (track == d.ArtistTrack) tag = "本月艺人榜首 · 听得最久的一首" + track.Tied;
                detail = "这个月听 " + track.Artist + " 的 " + Duration(d.TopArtist.Ms) + " 里，有 " +
                    Percent(track.Ms, d.TopArtist.Ms) + " 给了这首歌。";
            }
            lines.Add(track.Name);
            lines.Add(tag + "，" + CountText(track.Count) + " 次，分布在 " + track.Days + " 天。");
            if (detail != null) lines.Add(detail);
            if (d.Kind == "quarter" && d.ActiveMonths > 1) lines.Add(SharedMonths());
        }

        internal void Review(List<string> lines)
        {
            var active = d.Months.Where(m => m.Days > 0).ToArray();
            if (d.Kind == "month")
            {
                long best = d.Daily.Max();
                lines.Add((Array.IndexOf(d.Daily, best) + 1) + " 日" + (d.Daily.Count(t => t == best) > 1 ? "并列" : "") +
                    "听得最久，共 " + Duration(best) + "。" + (d.RepeatSongs > 0 ? "有 " + CountText(d.RepeatSongs) +
                    " 首歌在不同日期听过，占本月曲目的 " + Percent(d.RepeatSongs, d.SongCount) + "。" : ""));
            }
            else if (active.Length > 1)
            {
                lines.Add(SharedMonths());
                if (d.Kind == "quarter")
                {
                    var best = active.OrderByDescending(m => (decimal)m.Ms / m.Days).First();
                    bool tied = active.Any(m => m != best && (decimal)m.Ms * best.Days == (decimal)best.Ms * m.Days);
                    lines.Add("只算有记录的日子，" + best.Month + " 月日均听歌时间" + (tied ? "并列" : "") +
                        "最长，平均 " + Average(best.Ms, best.Days) + "。");
                }
                else
                {
                    var best = active.OrderByDescending(m => m.Ms).First();
                    lines.Add(best.Month + " 月占全年已记录时长的 " + Percent(best.Ms, d.TotalMs) + "。");
                }
            }
            else lines.Add("目前只有 " + active[0].Month + " 月有记录。这个月共播放 " + CountText(d.PlayCount) + " 次。");
            if (d.Streak.Days > 1)
                lines.Add(Date(d.Streak.Start).ToString("M月d日", CultureInfo.InvariantCulture) + "到 " +
                    Date(d.Streak.End).ToString("M月d日", CultureInfo.InvariantCulture) + "，连续 " + d.Streak.Days + " 天有音乐。");
            long high = d.Hours.Max();
            int h = Array.IndexOf(d.Hours, high);
            lines.Add(h.ToString("00") + ":00–" + (h + 1).ToString("00") + ":00 听得" +
                (d.Hours.Count(t => t == high) > 1 ? "并列" : "") + "最久，累计 " + Duration(high) + "。");
        }

        internal void Insights(List<string> lines)
        {
            bool shared = d.ActiveMonths >= 2;
            int count = shared ? d.SharedSongs : d.RepeatSongs;
            string where = shared ? "在有记录的 " + d.ActiveMonths + " 个月里，每个月都听过" : "在不同的日子里听过";
            lines.Add(count > 0 ? CountText(count) + " 首歌" + where + "。它们占曲目数的 " + Percent(count, d.SongCount) +
                "，占听歌时长的 " + Percent(shared ? d.SharedMs : d.RepeatMs, d.TotalMs) + "。" :
                shared ? "没有一首歌在每个有记录的月份都出现。" : "这段时间还没有跨天重听的歌。");
            var p = d.TopPlays;
            var b = d.TopDays;
            if (p.Ties == 1 && b.Ties == 1 && !p.Same(b))
                lines.Add(p.Name + "在 " + p.Days + " 天里播放 " + CountText(p.Count) + " 次。" + b.Name + "的 " +
                    CountText(b.Count) + " 次播放分布在 " + b.Days + " 天里。");
            else if (p.Ties == 1)
                lines.Add(p.Name + "听了 " + CountText(p.Count) + " 次，分布在 " + p.Days +
                    " 天。听这首歌的日子里，平均每天播放 " + DecimalText((double)p.Count / p.Days) + " 次。");
            var top = d.SharedTop;
            if (shared && top != null)
                lines.Add("在这些跨月的歌里，" + top.Name + "累计时长" + (top.Ties > 1 ? "并列" : "") + "最长，共 " + Duration(top.Ms) + "。");
            long night = d.Hours.Take(6).Sum();
            lines.Add("在零点至早上 6 点前结束的播放，累计 " + Duration(night) + "，占总时长的 " + Percent(night, d.TotalMs) + "。");
        }

        internal static string Change(double current, double prior)
        {
            if (current == prior) return "持平";
            double delta = Math.Abs((double)(current - prior) / prior) * 100;
            return (current > prior ? "增加" : "减少") + (delta < .05 ? "不到 0.1" : DecimalText(delta)) + "%";
        }

        internal static string PerPlay(Slice s)
        {
            double ms = (double)s.TotalMs / s.PlayCount;
            return Duration(ms < 1000 ? Math.Max(1, (long)Math.Round(ms, MidpointRounding.AwayFromZero)) :
                1000 * (long)Math.Round(ms / 1000, MidpointRounding.AwayFromZero));
        }

        internal void Compare(List<string> lines)
        {
            var prev = d.Previous;
            lines.Add("");
            lines.Add("和上" + (d.Kind == "month" ? "个月" : d.Kind == "year" ? "年" : "季度") + "比");
            if (prev == null)
            {
                lines.Add("缺少对应日期的记录，暂不计算变化。");
                return;
            }
            var a = prev.Prior;
            var b = prev.Current;
            lines.Add(a.Start.Replace('-', '.') + " – " + Short(a.End) + "  →  " + b.Start.Replace('-', '.') + " – " + Short(b.End));
            lines.Add("听歌时长　" + Duration(a.TotalMs) + " → " + Duration(b.TotalMs));
            lines.Add("播放次数　" + CountText(a.PlayCount) + " 次 → " + CountText(b.PlayCount) + " 次");
            lines.Add("每次平均　" + PerPlay(a) + " → " + PerPlay(b));
            lines.Add("不同歌曲　" + CountText(a.SongCount) + " 首 → " + CountText(b.SongCount) + " 首");
            lines.Add("有记录的天数　" + a.Days + " 天 → " + b.Days + " 天");
            lines.Add((a.MissingMonth || b.MissingMonth ? "比较范围内有整月缺少记录，未计算增幅。" :
                "和上期相比，播放次数" + Change(b.PlayCount, a.PlayCount) + "，总时长" + Change(b.TotalMs, a.TotalMs) + "。") +
                "两段时间都听过的有 " + CountText(prev.OverlapSongs) + " 首歌、" + CountText(prev.OverlapArtists) + " 位艺人。");
            lines.Add("比较从两期第一天起相同天数的记录，排除未结束的今天。缺失日期可能影响比较。");
        }

        private static string Delta(int count)
        {
            return count == 0 ? "持平" : (count > 0 ? "增加 " : "减少 ") + CountText(Math.Abs(count)) + " 次";
        }

        private static string DescribeGroup(string title, Group g, long total)
        {
            return title + "　" + CountText(g.SongCount) + " 首 · " + Percent(g.TotalMs, total) +
                (g.Top == null ? "" : "，时长" + (g.Top.Ties > 1 ? "并列" : "") + "第一　" + g.Top.Name + " · " + Duration(g.Top.Ms));
        }

        internal void Findings(List<string> lines, bool story)
        {
            var prev = d.Previous;
            if (d.Kind == "month" && prev != null && prev.Groups != null)
            {
                var groups = prev.Groups;
                var a = prev.Prior;
                var b = prev.Current;
                int n = Date(b.End).Day;
                long diff = b.TotalMs - a.TotalMs;
                lines.Add("");
                lines.Add("两个月的前 " + n + " 天");
                lines.Add("本月比上月同期" + (diff == 0 ? "时长相同" : (diff > 0 ? "多听了 " : "少听了 ") + Duration(Math.Abs(diff))) +
                    "。两期都出现的 " + CountText(groups.Common.SongCount) + " 首歌，时长占比从 " + Percent(groups.PriorCommonMs, a.TotalMs) +
                    " 变为 " + Percent(groups.Common.TotalMs, b.TotalMs) + "。");
                lines.Add(DescribeGroup("两期都听过", groups.Common, b.TotalMs));
                lines.Add(DescribeGroup("此前听过，上月同期未出现", groups.Returning, b.TotalMs));
                lines.Add(DescribeGroup("记录中首次出现", groups.NewHere, b.TotalMs));
                lines.Add("占比按本月前 " + n + " 天的听歌时长计算。首次出现只针对本机已有记录。");
                int all = b.PlayCount - a.PlayCount, over = b.Over30Count - a.Over30Count;
                lines.Add("");
                lines.Add((long)all * over < 0 ? "短记录改变了次数趋势" : "短记录有多少影响？");
                lines.Add("按全部记录，播放" + Delta(all) + "。只看超过 30 秒的记录，次数" + Delta(over) +
                    "，时长从 " + Duration(a.Over30Ms) + " 变为 " + Duration(b.Over30Ms) + "。短记录不一定是切歌。");
            }
            var t = d.Reunion;
            if (t != null)
            {
                lines.Add("");
                lines.Add("隔了 " + CountText(t.GapDays) + " 天，又听见");
                lines.Add(t.Name + " 从 " + t.PreviousDate.Replace('-', '.') + " 到 " + Short(t.FirstDate) +
                    " 再次出现。本月听了 " + CountText(t.Count) + " 次，分布在 " + t.Days + " 天。");
            }
            if (d.Kind == "quarter")
            {
                MonthlyCounts(lines, "循环次数最多", d.TopPlays);
                if (!d.TopDays.Same(d.TopPlays)) MonthlyCounts(lines, "出现天数最多", d.TopDays);
            }
            if (d.Kind == "year")
            {
                lines.Add("");
                lines.Add("每月听得最久的艺人");
                lines.Add(String.Join("　/　", d.Months.Where(m => m.Days > 0).Select(m => m.Month + " 月 " +
                    m.TopArtist + (m.ArtistTies > 1 ? "（并列）" : ""))));
                if (story && d.ActiveMonths >= 2 && d.SharedSongs == 0)
                    lines.Add("没有一首歌在每个有记录的月份都出现。");
            }
        }

        private void MonthlyCounts(List<string> lines, string title, Track t)
        {
            lines.Add("");
            lines.Add(title + t.Tied + "　" + t.Name);
            lines.Add(String.Join("　/　", d.Months.Select((m, i) => m.Month + " 月 " +
                (m.Days > 0 ? CountText(t.MonthlyCounts[i]) + " 次" : "无记录"))));
        }
    }
}
