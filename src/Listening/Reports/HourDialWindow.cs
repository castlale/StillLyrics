using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace StillLyrics
{
    internal sealed partial class HourDialWindow : NativeFrame
    {
        private static readonly Color Blue = ReportInk.ColorOf("242477"), Lemon = ReportInk.ColorOf("E8FA8A"),
            Paper = ReportInk.ColorOf("F3F0FA"), Sky = ReportInk.ColorOf("C6C7F8"),
            Cool = ReportInk.ColorOf("999DE0"), Hair = ReportInk.ColorOf("5656A0");
        private const int VisibleHours = 7;
        private readonly long[] values;
        private readonly string period;
        private readonly HourView ring, rows;
        private readonly DialButton earlier, later, locate, peak;
        private float scale;
        private int head, margin, wheelDelta;
        private bool ready;

        internal int SelectedHour { get; private set; }
        internal int FirstVisibleHour { get; private set; }
        internal int PeakHour { get; private set; }
        internal long MaximumMilliseconds { get { return values[PeakHour]; } }
        internal long MillisecondsAt(int hour) { return values[hour]; }

        internal HourDialWindow(string periodLabel, long[] milliseconds)
        {
            if (milliseconds == null || milliseconds.Length != 24)
                throw new ArgumentException("需要 24 个时段的累计时长。", "milliseconds");
            values = (long[])milliseconds.Clone();
            for (int i = 0; i < values.Length; i++)
            {
                if (values[i] < 0) throw new ArgumentOutOfRangeException("milliseconds");
                if (values[i] > MaximumMilliseconds) PeakHour = i;
            }
            period = (periodLabel ?? "").Trim();
            Text = "一天的轮廓 · " + period + " · 定格词岛";
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.None;
            ShowIcon = false;
            DoubleBuffered = true;
            BackColor = Blue;
            ForeColor = Paper;
            ring = new HourView(this, true) { TabIndex = 0 };
            rows = new HourView(this, false) { TabIndex = 3 };
            locate = new DialButton("HourLocate", "定位所选", 1);
            peak = new DialButton("HourPeak", "去最高峰", 2) { Enabled = MaximumMilliseconds != 0 };
            earlier = new DialButton("HourEarlier", "向前滚动一小时", 4, -1);
            later = new DialButton("HourLater", "向后滚动一小时", 5, 1);
            Controls.AddRange(new Control[] { ring, locate, peak, rows, earlier, later });
            locate.Click += (s, e) => { ScrollTo(SelectedHour - VisibleHours / 2); rows.Focus(); };
            peak.Click += (s, e) => { Pick(PeakHour); rows.Focus(); };
            earlier.Click += (s, e) => ScrollTo(FirstVisibleHour - 1);
            later.Click += (s, e) => ScrollTo(FirstVisibleHour + 1);
            using (var g = CreateGraphics()) SetMetrics(g.DpiX / 96f);
            var size = Screen.FromControl(this).WorkingArea.Size;
            Size = new Size(Math.Min(size.Width, Px(1150)), Math.Min(size.Height, Px(742)));
            ready = true;
            Arrange();
            Pick(PeakHour);
            ScrollTo(PeakHour - VisibleHours / 2);
            ActiveControl = ring;
        }

        private static int Clamp(int value, int max) { return Math.Min(max, Math.Max(0, value)); }
        private int Px(float n) { return (int)Math.Round(n * scale); }
        private static string Hour(int n) { return n.ToString("00", CultureInfo.InvariantCulture); }
        private static string Interval(int n) { return Hour(n) + ":00 – " + (n == 23 ? "次日 00:00" : Hour(n + 1) + ":00"); }

        private static string Minutes(long ms)
        {
            if (ms == 0) return "0";
            if (ms < 60000) return "<1";
            // Keep short durations legible without rounding a non-empty bucket to zero.
            decimal minutes = ms / 60000m;
            if (minutes >= 100000000) return (minutes / 100000000).ToString("0.##", CultureInfo.InvariantCulture) + "亿";
            if (minutes >= 1000000) return (minutes / 10000).ToString("0.##", CultureInfo.InvariantCulture) + "万";
            return minutes.ToString(minutes < 10 ? "0.#" : "0", CultureInfo.InvariantCulture);
        }

        private void Pick(int hour)
        {
            SelectedHour = Clamp(hour, 23);
            if (SelectedHour < FirstVisibleHour) ScrollTo(SelectedHour);
            else if (SelectedHour >= FirstVisibleHour + VisibleHours) ScrollTo(SelectedHour - VisibleHours + 1);
            string value = period + "，" + Interval(SelectedHour) + "，累计 " +
                Minutes(values[SelectedHour]).Replace("<", "不足 ") + " 分钟";
            ring.Announce(value);
            rows.Announce(value);
            Invalidate();
        }

        // Scrolling only moves the viewport. The selected hour and denominator never follow it.
        private void ScrollTo(int first)
        {
            FirstVisibleHour = Clamp(first, 24 - VisibleHours);
            earlier.Enabled = FirstVisibleHour > 0;
            later.Enabled = FirstVisibleHour + VisibleHours < 24;
            rows.Invalidate();
            Invalidate();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            wheelDelta += e.Delta;
            int step = wheelDelta / SystemInformation.MouseWheelScrollDelta;
            wheelDelta %= SystemInformation.MouseWheelScrollDelta;
            if (step != 0) ScrollTo(FirstVisibleHour - step);
            base.OnMouseWheel(e);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape)
            {
                if (!ring.CancelDrag() && !rows.CancelDrag()) Close();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void SetMetrics(float dpi)
        {
            var area = Screen.FromControl(this).WorkingArea;
            scale = Math.Min(dpi, Math.Min(area.Width / 620f, area.Height / 475f));
            MinimumSize = new Size(Px(620), Px(475));
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == 0x02e0 && ready && !IsDisposed)
            {
                SetMetrics((m.WParam.ToInt32() & 0xffff) / 96f);
                Arrange();
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (ready) Arrange();
        }

        private void Arrange()
        {
            if (WindowState == FormWindowState.Minimized || ClientSize.Width <= 0 || ClientSize.Height <= 0) return;
            int w = ClientSize.Width, h = ClientSize.Height;
            head = Math.Min(Px(92), Math.Max(Px(56), h / 10));
            FrameHeader(head, Blue, scale);
            margin = Math.Max((w - Px(1480)) / 2, Math.Min(w / 18, Math.Max(Px(16), (w - Px(580)) / 4)));
            int usable = w - 2 * margin;
            int gap = Math.Min(Px(110), Math.Max(Px(18), (usable - Px(570)) / 7));
            int left = Math.Min((usable - gap) * 112 / 212, usable - gap - Px(282));
            int right = usable - gap - left;
            int top = head + Px(5), available = h - top - Px(51);
            int diameter = Math.Min(left, available - Px(52));
            int center = top + available / 2;
            int cx = margin + left / 2;
            ring.SetBounds(cx - diameter / 2, center - (diameter + Px(46)) / 2, diameter, diameter);
            int offset = Math.Max(Px(58), Math.Min(Px(100), diameter / 6));
            locate.SetBounds(cx - offset - Px(50), ring.Bottom + Px(4), Px(100), Px(40));
            peak.SetBounds(cx + offset - Px(50), locate.Top, locate.Width, locate.Height);
            int row = Math.Min(Px(74), Math.Min((available - Px(116)) / VisibleHours, (int)(h * .071)));
            int tableHeight = row * VisibleHours;
            rows.SetBounds(w - margin - right, center - tableHeight / 2 + Px(23), right, tableHeight);
            later.SetBounds(rows.Right - Px(40), rows.Top - Px(82), Px(40), Px(40));
            earlier.SetBounds(later.Left - Px(48), later.Top, later.Width, later.Height);
            Invalidate(true);
        }

        private sealed class DialButton : Button
        {
            private readonly int direction;
            private bool hot;
            internal DialButton(string name, string title, int order, int direction = 0)
            {
                this.direction = direction;
                Name = name;
                Text = AccessibleName = title;
                TabIndex = order;
                FlatStyle = FlatStyle.Flat;
                FlatAppearance.BorderSize = 0;
                BackColor = Blue;
                DoubleBuffered = true;
                Cursor = Cursors.Hand;
            }
            protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); base.OnMouseEnter(e); }
            protected override void OnMouseLeave(EventArgs e) { hot = false; Invalidate(); base.OnMouseLeave(e); }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                ReportInk.Setup(g);
                g.Clear(Blue);
                float x = Width / 2f, y = Height / 2f, u = Height / 40f;
                Color color = !Enabled ? Cool : hot ? Lemon : Paper;
                if (direction == 0)
                {
                    ReportInk.Text(g, Text, x - 9*u, y + 5*u, 14*u, color, "sans", 400, "center");
                    using (var pen = new Pen(Enabled ? Lemon : Cool, 1.45f*u))
                    {
                        g.DrawLine(pen, x + 28*u, y + 5*u, x + 38*u, y - 5*u);
                        g.DrawLines(pen, new[] { new PointF(x+31*u,y-5*u), new PointF(x+38*u,y-5*u), new PointF(x+38*u,y+2*u) });
                    }
                }
                else
                {
                    using (var pen = new Pen(Enabled && hot ? Lemon : Hair, u))
                        g.DrawEllipse(pen, 1.5f*u, 1.5f*u, Width-3*u, Height-3*u);
                    using (var pen = new Pen(color, 1.6f*u))
                        g.DrawLines(pen, new[] { new PointF(x-7*u,y-direction*3*u),new PointF(x,y+direction*4*u),new PointF(x+7*u,y-direction*3*u) });
                }
                if (Focused && ShowFocusCues) DrawFocus(g, ClientRectangle);
            }
        }
    }
}
