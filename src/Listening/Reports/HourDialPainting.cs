using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace StillLyrics
{
    internal sealed partial class HourDialWindow
    {
        private static void DrawFocus(Graphics g, Rectangle rect)
        {
            using (var pen = new Pen(Lemon, 1.5f) { DashStyle = DashStyle.Dot })
                g.DrawRectangle(pen, 2, 2, rect.Width - 4, rect.Height - 4);
        }

        private float Fraction(int hour)
        {
            return MaximumMilliseconds > 0 ? (float)((double)values[hour] / MaximumMilliseconds) : 0;
        }

        private void PaintRing(Graphics g)
        {
            float d = ring.Width, c = d / 2, s = d / 620f;
            var state = g.Save();
            g.TranslateTransform(c, c);
            g.ScaleTransform(s, s);
            using (var hair = new Pen(Hair, 1))
            using (var tick = new Pen(Sky, 2))
            using (var bar = new Pen(Cool, 12))
            using (var pick = new SolidBrush(Lemon))
            using (var hover = new Pen(Lemon, 2))
            {
                foreach (int r in new[] { 177, 199, 275 }) g.DrawEllipse(hair, -r, -r, 2*r, 2*r);
                for (int i = 0; i < 120; i++)
                {
                    bool major = i % 5 == 0;
                    g.DrawLine(major ? tick : hair, 0, -177, 0, major ? -188 : -182);
                    if (major)
                    {
                        int hour = i / 5;
                        bar.Color = hour == SelectedHour ? Lemon : Cool;
                        if (values[hour] > 0) g.DrawLine(bar, 0, -199, 0, -199 - 76*Fraction(hour));
                        if (hour == SelectedHour)
                            g.FillPolygon(pick, new[] { new Point(-7,-164), new Point(7,-164), new Point(0,-174) });
                        if (hour == ring.HoverHour) g.DrawArc(hover, -284, -284, 568, 568, -93, 6);
                    }
                    g.RotateTransform(3);
                }
            }
            g.Restore(state);
            float digits = Math.Max(11*scale, 16*s);
            for (int i = 0; i < 24; i += 3)
            {
                double radians = i * Math.PI / 12;
                float radius = Math.Min(c - digits*.82f, s*296);
                float x = c + radius*(float)Math.Sin(radians);
                float y = c - radius*(float)Math.Cos(radians);
                ReportInk.Text(g, Hour(i), x, y+digits*.34f, digits, Sky, "Consolas", 400, "center");
            }
            float note = Math.Max(scale*11, Math.Min(d*.028f, scale*19));
            string value = Minutes(values[SelectedHour]);
            ReportInk.Text(g, "选 中 时 段", c, c - .14f*d, note, Sky, "sans", 400, "center");
            ReportInk.Text(g, Hour(SelectedHour)+":00", c, c+.018f*d, d*.15f, Lemon, "num", 400, "center");
            float size = .11f*d;
            float avail = d*.428f - 5.4f*note;
            float number = ReportInk.Measure(g, value, size, "num", 400, true);
            if (number > avail)
            {
                size *= avail / number;
                number = avail;
            }
            float y0 = c + d*.127f;
            ReportInk.Text(g, "累计", c - number*.5f - note*.6f, y0+note*.36f, note, Paper, "sans", 400, "right");
            ReportInk.Text(g, value, c, y0+size*.32f, size, Paper, "num", 400, "center", 0, .6f, true);
            ReportInk.Text(g, "分钟", c + number*.5f + note*.6f, y0+note*.36f, note, Paper);
        }

        private float NumberSize { get { return rows.Width < Px(350) ? 13*scale : Math.Min(18*scale, rows.Width*.009f+11*scale); } }
        private float StartX { get { return rows.Width < Px(350) ? 54*scale : 70*scale; } }
        private float FinishX { get { return rows.Width - Math.Max(57*scale, NumberSize*(Minutes(MaximumMilliseconds).Length*.61f + 1.6f)); } }

        private void PaintRows(Graphics g)
        {
            float w = rows.Width, h = rows.Height / (float)VisibleHours;
            float a = StartX, z = FinishX, font = NumberSize;
            using (var line = new Pen(Hair, scale))
            using (var fill = new SolidBrush(Cool))
            {
                for (int row = 0; row < VisibleHours; row++)
                {
                    int i = FirstVisibleHour + row;
                    bool on = i == SelectedHour;
                    float y = (row + .5f)*h;
                    if (on || i == rows.HoverHour)
                    {
                        fill.Color = Color.FromArgb(on ? 14 : 8, Paper);
                        g.FillRectangle(fill, 0, row*h, w, h);
                    }
                    if (on)
                    {
                        fill.Color = Lemon;
                        g.FillRectangle(fill, 0, y - h*.25f, 4*scale, h*.5f);
                    }
                    Color ink = on ? Lemon : Sky;
                    ReportInk.Text(g, Hour(i)+":00", 10*scale, y+font*.34f, font, ink, "Consolas", on ? 700 : 400);
                    ReportInk.Text(g, Minutes(values[i]), w-10*scale, y+font*.34f, font, ink, "Consolas", on ? 700 : 400,
                        "right", w - z - 14*scale);
                    float bar = Math.Max(4*scale, Math.Min(10*scale, .2f*h));
                    fill.Color = Color.FromArgb(32, Sky);
                    g.FillRectangle(fill, a, y - bar/2, z - a, bar);
                    for (int j = 0; j < 3; j++)
                    {
                        float x = a + (z-a) * j*.5f;
                        g.DrawLine(line, x, y-bar, x, y+bar);
                    }
                    fill.Color = on ? Lemon : Cool;
                    g.FillRectangle(fill, a, y-bar/2, (z-a)*Fraction(i), bar);
                }
                g.DrawLine(line, 0, .5f, w, .5f);
                g.DrawLine(line, 0, rows.Height-.5f, w, rows.Height-.5f);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (!ready || WindowState == FormWindowState.Minimized) return;
            var g = e.Graphics;
            ReportInk.Setup(g);
            float u = scale, mid = head*.5f;
            var state = g.Save();
            g.TranslateTransform(margin, mid - 17*u);
            g.ScaleTransform(u, u);
            using (var pen = new Pen(Lemon, 2.7f))
            using (var brush = new SolidBrush(Lemon))
            {
                g.DrawBeziers(pen, new[] { new Point(3,28), new Point(10,27), new Point(12,16), new Point(18,14),
                    new Point(24,12), new Point(25,22), new Point(31,21), new Point(34,21), new Point(37,19), new Point(41,16) });
                g.DrawBeziers(pen, new[] { new Point(3,34), new Point(15,32), new Point(15,24), new Point(20,23),
                    new Point(25,22), new Point(26,30), new Point(34,29), new Point(39,28), new Point(40,28), new Point(41,27) });
                g.FillEllipse(brush, 23.5f, 1.5f, 11, 11);
            }
            g.Restore(state);
            ReportInk.Text(g, "词 岛", margin+54*u, mid+8*u, 24*u, Lemon, "book", 600);
            ReportInk.Text(g, "一天的轮廓", margin+145*u, mid+6*u, 17*u, Paper, "book");
            int end = ClientSize.Width - Px(131);
            ReportInk.Text(g, period, end, mid+6*u, 16*u, Sky, "sans", 400, "right", end-margin-249*u);

            float x = rows.Left, y = rows.Top, z = rows.Right;
            float title = Math.Min(29*u, Math.Max(19*u, rows.Width*.055f));
            ReportInk.Text(g, "每小时的收听时长", x, earlier.Top+27*u, title, Paper, "book", 400, "left", earlier.Left-x-43*u);
            ReportInk.Text(g, "滚动", earlier.Left-9*u, earlier.Top+24*u, 12*u, Sky, "sans", 400, "right");
            float a = x + StartX, b = x + FinishX;
            ReportInk.Text(g, "时段", x+10*u, y-11*u, 12*u, Sky);
            ReportInk.Text(g, "分钟", z-10*u, y-11*u, 12*u, Sky, "sans", 400, "right");
            ReportInk.Text(g, "0", a, y-11*u, 13*u, Sky, "Consolas");
            if (MaximumMilliseconds > 0)
            {
                string max = Minutes(MaximumMilliseconds), half = Minutes(MaximumMilliseconds / 2);
                if (max != half && MaximumMilliseconds >= 120000 && b-a > Math.Max(max.Length,half.Length)*29*u)
                    ReportInk.Text(g, half, (a+b)/2, y-11*u, 13*u, Sky, "Consolas", 400, "center");
                ReportInk.Text(g, max, b, y-11*u, 13*u, Sky, "Consolas", 400, "right");
            }
            string range = Hour(FirstVisibleHour) + "–" + Hour(FirstVisibleHour+VisibleHours-1) + " 时";
            ReportInk.Text(g, range, x, rows.Bottom+25*u, 13*u, Sky);
            ReportInk.Text(g, MaximumMilliseconds == 0 ? "这个时段没有记录" : Interval(SelectedHour), z,
                rows.Bottom+25*u, 13*u, Sky, "sans", 400, "right", rows.Width-82*u);
            float bottom = ClientSize.Height-20*u;
            ReportInk.Text(g, "沿环拖动或按方向键选时，滚动列表只移动视野。", margin, bottom, 13*u, Sky, "sans", 400,
                "left", rows.Left-margin-8*u);
            ReportInk.Text(g, "按播放结束时间统计", z, bottom, 13*u, Sky, "sans", 400, "right");
        }
    }
}
