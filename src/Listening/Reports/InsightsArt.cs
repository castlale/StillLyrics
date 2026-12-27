using System;
using System.Drawing;
using System.Globalization;
using System.Linq;

namespace StillLyrics
{
    // The analysis and recap share the same paper, night sky, typography and period palette.
    internal sealed partial class ReportPoster
    {
        private void DrawInsights()
        {
            bool shared = d.ActiveMonths >= 2;
            int count = shared ? d.SharedSongs : d.RepeatSongs;
            long ms = shared ? d.SharedMs : d.RepeatMs;
            string share = ReportDescription.Percent(ms, d.TotalMs);
            Type(shared ? "每月都听的歌占了" : "跨天重听的歌占了", 73, 226, 46, "book", light, 600, "left", 470);
            Type(share, 65, 411, 175, "num", highlight, 400, "left", 482);
            Type("的听歌时间", 76, 493, 47, "book", light, 600);
            string sentence = shared ? "有记录的 " + d.ActiveMonths + " 个月里，" + Fmt(count) + " 首歌每个月都听过" :
                count > 0 ? Fmt(count) + " 首歌，在不止一天听过" : "本期没有跨天重听的歌";
            Type(sentence, 74, 604, 36, "sans", light, 500, "left", 1052);
            ShareBar("曲目占比", 667, count, d.SongCount, Color.FromArgb(201, 215, 232));
            ShareBar("时长占比", 735, ms, d.TotalMs, highlight);

            string closing = "依据本机记录   ·   时长含首次播放";
            if (d.Kind == "month" && d.Previous != null)
                closing = MonthComparison();
            else if (d.Kind == "year" && months.Length > 1)
            {
                RecentMonths();
                closing = "跨天重听的 " + Fmt(d.RepeatSongs) + " 首歌，占时长的 " + ReportDescription.Percent(d.RepeatMs, d.TotalMs);
            }
            else if (d.TopPlays.Same(d.TopDays)) HourDistribution();
            else
            {
                TwoSongs();
                if (shared) closing = "这 " + Fmt(count) + " 首歌，共听了 " + Duration(ms);
            }

            Line(74, 1391, 1126, 1391, Color.FromArgb(0x40, ink));
            if (d.Kind == "month" && d.Previous != null && d.Previous.Groups != null)
                MonthGroups();
            else TopRecording();
            Line(74, 1772, 1126, 1772, Color.FromArgb(0x40, ink));
            Star(92, 1839, 17, accent);
            Type(Range(), 131, 1851, 29, "sans", ink, 500, "left", 375);
            Type(closing, 1126, 1851, 30, "sans", accent, 600, "right", 583);
        }

        private void RatioBar(float x, float y, float width, float height, double ratio, Color track, Color fill)
        {
            using (var bg = new SolidBrush(track)) g.FillRectangle(bg, x, y, width, height);
            using (var fg = new SolidBrush(fill)) g.FillRectangle(fg, x, y, (float)(width * ratio), height);
        }

        private void ShareBar(string text, float y, long value, long total, Color fill)
        {
            Type(text, 74, y + 8, 29, "sans", light);
            RatioBar(222, y - 11, 705, 17, (double)value / total, Color.FromArgb(0x33, Color.White), fill);
            Type(ReportDescription.Percent(value, total), 1126, y + 10, 39, "book", light, 600, "right", 175);
        }

        private int ComparisonDays()
        {
            return int.Parse(d.Previous.Current.End.Substring(8), CultureInfo.InvariantCulture);
        }

        private string MonthComparison()
        {
            var a = d.Previous.Prior;
            var b = d.Previous.Current;
            Chapter("上月同期对比", "取两个自然月前 " + ComparisonDays() + " 天");
            Type(Short(a.Start) + " – " + Short(a.End), 538, 991, 30, "sans", ink, 400, "right", 280);
            Type(Short(b.Start) + " – " + Short(b.End), 849, 991, 30, "sans", ink, 400, "right", 280);
            Type("变化", 1126, 991, 31, "sans", accent, 600, "right", 244);
            Line(74, 1014, 1126, 1014, Color.FromArgb(0x4a, ink), 1.5f);
            ComparisonRow(1073, "听歌时长", Duration(a.TotalMs), Duration(b.TotalMs), ReportDescription.Change(b.TotalMs, a.TotalMs));
            ComparisonRow(1155, "播放次数", Fmt(a.PlayCount) + " 次", Fmt(b.PlayCount) + " 次", ReportDescription.Change(b.PlayCount, a.PlayCount));
            // Show rounded times but compute the change from the original, unrounded averages.
            ComparisonRow(1237, "每次平均", ReportDescription.PerPlay(a), ReportDescription.PerPlay(b),
                ReportDescription.Change((double)b.TotalMs / b.PlayCount, (double)a.TotalMs / a.PlayCount));
            ComparisonRow(1319, "不同歌曲", Fmt(a.SongCount) + " 首", Fmt(b.SongCount) + " 首", ReportDescription.Change(b.SongCount, a.SongCount));
            if (Math.Sign(b.PlayCount - a.PlayCount) * Math.Sign(b.TotalMs - a.TotalMs) < 0)
                return "比上月同期" + (b.PlayCount < a.PlayCount ? "少" : "多") + "播 " + Fmt(Math.Abs(b.PlayCount - a.PlayCount)) +
                    " 次，时长" + (b.TotalMs > a.TotalMs ? "多" : "少") + "了 " + Duration(Math.Abs(b.TotalMs - a.TotalMs));
            return "两段时间都听过的歌有 " + Fmt(d.Previous.OverlapSongs) + " 首";
        }

        private void ComparisonRow(int y, string title, string prior, string current, string delta)
        {
            Type(title, 74, y, 32, "sans", ink, 500, "left", 196);
            Type(prior, 538, y, 34, "sans", ink, 600, "right", 280);
            Type(current, 849, y, 34, "sans", ink, 600, "right", 280);
            Type(delta, 1126, y, 31, "sans", accent, 600, "right", 244);
        }

        private void RecentMonths()
        {
            var recent = months.Skip(Math.Max(0, months.Length - 4)).ToArray();
            double peak = recent.Max(m => (double)m.Ms / m.Days);
            Chapter("每月的变化", names ? "听歌日均  /  当月听得最久的艺人" : "听歌日均  /  当月听过的歌");
            for (int i = 0; i < recent.Length; i++)
            {
                var month = recent[i];
                float y = 969 + (i + .5f) * 380 / recent.Length;
                Type(month.Month + " 月", 74, y + 9, 35, "book", ink, 600, "left", 100);
                RatioBar(202, y - 12, 235, 19, (double)month.Ms / month.Days / peak, Color.FromArgb(0x22, ink), accent);
                Type(ReportDescription.Average(month.Ms, month.Days), 719, y + 9, 32, "sans", ink, 500, "right", 248);
                string artist = names ? (month.ArtistTies > 1 ? "并列 · " : "") + month.TopArtist : Fmt(month.SongCount) + " 首";
                Type(Label(artist, 370, 32), 1126, y + 9, 32, "sans", accent, 600, "right", 363);
            }
            if (months.Length > 4) Type("最近 4 个有记录的月份", 76, 964, 24, "sans", ink);
        }

        private void HourDistribution()
        {
            Chapter("一天里的音乐", "按播放结束时间统计");
            long peak = d.Hours.Max();
            using (var normal = new SolidBrush(ink))
            using (var high = new SolidBrush(accent))
                for (int i = 0; i < d.Hours.Length; i++)
                {
                    int x = 75 + i * 44;
                    float height = 260f * d.Hours[i] / peak;
                    g.FillRectangle(d.Hours[i] == peak ? high : normal, x, 1249 - height, 30, height);
                    if (i % 6 == 0 || i == 23)
                        Type(i.ToString("00", CultureInfo.InvariantCulture) + " 时", x + 15, 1312, 27, "sans", ink, 500, "center", 95);
                }
        }

        private void TwoSongs()
        {
            Chapter("两首歌，两种听法", "只算听过这首歌的日子");
            var tracks = new[] { d.TopPlays, d.TopDays };
            double peak = tracks.Max(t => (double)t.Count / t.Days);
            for (int i = 0; i < tracks.Length; i++)
            {
                var t = tracks[i];
                int y = 1003 + i * 193;
                string caption = (i == 0 ? "播放次数最多" : "听过天数最多") + (t.Ties > 1 ? " · 并列之一" : "");
                Type(caption, 74, y, 30, "sans", accent, 600);
                Type(Fmt(t.Count) + " 次    /    " + t.Days + " 天", 1126, y, 34, "sans", ink, 600, "right", 440);
                string name = names ? Credit(t, 1045, 40) : "累计 " + Duration(t.Ms);
                Type(Label(name, 1045, 40), 74, y + 60, 40, "sans", ink, 600, "left", 1048);
                double rate = (double)t.Count / t.Days;
                RatioBar(74, y + 98, 736, 15, rate / peak, Color.FromArgb(0x22, ink), accent);
                Type("日均 " + rate.ToString("F1", CultureInfo.InvariantCulture) + " 次", 1126, y + 117, 31, "sans", accent, 600, "right", 290);
            }
        }

        private void MonthGroups()
        {
            var groups = d.Previous.Groups;
            Type("本月前 " + ComparisonDays() + " 天", 74, 1465, 39, "book", ink, 700);
            Type("曲数  /  时长占比" + (names ? "  /  组内时长第一" : "  /  累计时长"), 1126, 1465, 30, "sans", accent, 500, "right");
            GroupRow(1536, "两期都听过", groups.Common);
            GroupRow(1610, "此前听过¹", groups.Returning);
            GroupRow(1684, "记录中初见", groups.NewHere);
            Type("¹ 此前有记录，但上月同期未出现。首次出现只针对本机记录。", 74, 1742, 26, "sans", ink);
        }

        private void GroupRow(int y, string title, ReportDescription.Group group)
        {
            Type(title, 74, y, 33, "sans", ink, 600);
            Type(Fmt(group.SongCount) + " 首", 405, y, 32, "sans", ink, 500, "right", 136);
            Type(ReportDescription.Percent(group.TotalMs, d.Previous.Current.TotalMs), 570, y, 33, "sans", accent, 600, "right", 147);
            var t = group.Top;
            string value = t == null ? "—" : names ? (t.Ties > 1 ? "并列 · " : "") + Credit(t, t.Ties > 1 ? 430 : 518, 31) : Duration(group.TotalMs);
            Type(value, 1126, y, 31, "sans", ink, 600, "right", 518);
        }

        private void TopRecording()
        {
            Record();
            var t = d.TopTime;
            Type("累计听得最久的歌" + (t.Ties > 1 ? " · 并列之一" : ""), 421, 1473, 30, "sans", accent, 600);
            Type(names ? Label(t.Title, 712, 42) : "单曲总时长", 421, 1545, 46, "book", ink, 700, "left", 704);
            Type(names ? Label(t.Artist, 685, 31) : "占本期时长 " + ReportDescription.Percent(t.Ms, d.TotalMs),
                421, 1605, 31, "sans", ink, 500, "left", 685);
            Type(Duration(t.Ms) + "   ·   " + Fmt(t.Count) + " 次   ·   " + t.Days + " 天", 421, 1696, 37, "sans", ink, 600, "left", 703);
        }
    }
}
