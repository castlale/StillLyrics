using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace StillLyrics
{
    internal sealed partial class Island
    {
        private readonly IslandSpring volumeSpring = new IslandSpring();
        private VolumeStrip strip;
        private SpotifyVolume audio;
        private bool pressedSpeaker, volumeOpen, reachedStrip;
        private int localLevel = -1;

        private int SpeakerX { get { return Width - Px(View.ShowCover ? 58 : 33); } }

        private bool OverSpeaker(Point point)
        {
            return OverSideControl(point, SpeakerX);
        }

        private bool OverSideControl(Point point, int center)
        {
            if (!compactControlsOpen || compactReveal < .8f || !View.ShowTransport ||
                moving || notice.Active || glassEditorOpen || !CanUsePlaybackControls) return false;
            int y = point.Y + slidePixels;
            return y >= 0 && y < transport.Height && Math.Abs(point.X - center) <= Px(11);
        }

        private void PaintSpeaker(Graphics g)
        {
            if (!View.ShowTransport || compactReveal <= 0 || notice.Active) return;
            int y = transport.Height / 2, x = SpeakerX;
            var old = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int alpha = (int)(255 * compactReveal);
            using (var fill = new SolidBrush(Color.FromArgb(alpha, Ink)))
            using (var pen = new Pen(fill, Math.Max(1.2f, Px(15)/10f)) { StartCap=LineCap.Round, EndCap=LineCap.Round })
            {
                if (volumeOpen || pressedSpeaker)
                {
                    using (var glow = new SolidBrush(Color.FromArgb(alpha/6, Ink)))
                        g.FillEllipse(glow, x-Px(10), y-Px(10), Px(20), Px(20));
                }
                g.FillPolygon(fill,new[]{new Point(x-Px(7),y-Px(3)),new Point(x-Px(4),y-Px(3)),
                    new Point(x,y-Px(6)),new Point(x,y+Px(6)),new Point(x-Px(4),y+Px(3)),new Point(x-Px(7),y+Px(3))});
                g.DrawArc(pen,x-Px(3),y-Px(4),Px(7),Px(8),-48,96);
                g.DrawArc(pen,x-Px(7),y-Px(7),Px(14),Px(14),-45,90);
            }
            g.Restore(old);
        }

        private async void OpenVolume()
        {
            if (volumeOpen) { CloseVolume(); return; }
            if (strip == null) strip = new VolumeStrip(this);
            var session = new SpotifyVolume();
            audio = session;
            localLevel = -1;
            volumeOpen = true;
            reachedStrip = false;
            double now = clock.Elapsed.TotalMilliseconds;
            if (!strip.Visible) volumeSpring.Update(now, true, false);
            AdvanceVolume(now);
            Invalidate();
            UpdateAnimationClock();
            try
            {
                int value = await session.Ready;
                if (audio == session) { localLevel = value; strip.Invalidate(); }
                await session.Completion;
            }
            catch (Exception ex)
            {
                if (closed || IsDisposed || (audio != null && audio != session)) return;
                if (audio == session) CloseVolume();
                tray.ShowBalloonTip(3000, "Spotify 本机音量", ex is InvalidOperationException ? ex.Message :
                    "无法调节本机 Spotify 音量，请检查播放设备。", ToolTipIcon.Info);
            }
        }

        private void CloseVolume(bool immediate = false)
        {
            if (strip == null || strip.IsDisposed) return;
            if (!volumeOpen && !immediate) return;
            volumeOpen = false;
            if (audio != null) { audio.Dispose(); audio = null; }
            strip.ReleaseDrag();
            if (immediate)
            {
                volumeSpring.Update(clock.Elapsed.TotalMilliseconds, true, false);
                strip.Hide();
                return;
            }
            AdvanceVolume(clock.Elapsed.TotalMilliseconds);
            Invalidate();
            UpdateAnimationClock();
        }

        private void AdvanceVolume(double now)
        {
            if (strip == null || strip.IsDisposed) return;
            volumeSpring.Update(now, !volumeOpen, animationsAllowed && !SystemInformation.HighContrast);
            if ((!volumeOpen && !volumeSpring.Moving) || !Visible || notice.Active)
            {
                strip.Hide();
                return;
            }
            strip.Place(volumeSpring.Pose);
            if (!strip.Visible) strip.Show(this);
        }

        private bool KeepVolume(Point screen)
        {
            if (!volumeOpen) return false;
            if (notice.Active || !View.ShowTransport || moving || !Visible ||
                (View.HidePaused && (track==null || !track.Playing)) || (View.HideFullscreen && FullScreenWindow()))
            { CloseVolume(true); return false; }
            if (strip.Adjusting) return true;
            int x = screen.X - Left, y = screen.Y - Top;
            bool above = strip.Top < Top;
            int dy = above ? -y : y - Height;
            if (dy >= 0 && dy <= Px(37) && x >= Px(151) && x <= Px(355))
            {
                reachedStrip = true;
                return true;
            }
            // Allow a diagonal path from the speaker across the timeline, including at low polling rates.
            int center = transport.Height / 2;
            double progress = above ? (center-y)/(double)Math.Max(1,center) :
                (y-center)/(double)Math.Max(1,Height-center);
            if (!reachedStrip && y >= 0 && y < Height && x >= SpeakerX-Px(14)-(SpeakerX-Px(151))*Math.Max(0,progress)
                && x <= SpeakerX+Px(14)+Px(20)*Math.Max(0,progress)) return true;
            CloseVolume();
            return false;
        }

        private sealed class VolumeStrip : Form
        {
            private readonly Island island;
            private SpringPose pose;
            private bool above;
            internal bool Adjusting { get; private set; }
            protected override bool ShowWithoutActivation { get { return true; } }
            protected override CreateParams CreateParams
            {
                get { var p = base.CreateParams; p.ExStyle |= 0x08000000 | 0x80; return p; }
            }
            internal VolumeStrip(Island owner)
            {
                island = owner;
                FormBorderStyle = FormBorderStyle.None;
                ShowInTaskbar = false;
                StartPosition = FormStartPosition.Manual;
                AutoScaleMode = AutoScaleMode.None;
                TopMost = DoubleBuffered = true;
                Cursor = Cursors.Hand;
            }
            internal void Place(SpringPose next)
            {
                pose = next;
                int height = island.Px(43);
                above = island.Bottom + height > Screen.FromControl(island).Bounds.Bottom;
                Bounds = new Rectangle(island.Left, above ? island.Top-height : island.Bottom, island.Width, height);
                if (Opacity != island.Opacity) Opacity = island.Opacity;
                float scale = Width / 624f;
                float h = Math.Max(1,54*(float)pose.Depth);
                float d = Math.Min(1,(float)pose.Depth);
                float center = 376 + 48*(1-d*d*(3-2*d));
                float half = 177*(float)pose.Span;
                float l = center-half, r = Math.Min(559,center+half), w = Math.Min(66,(r-l)*.23f);
                using (var outline = new GraphicsPath())
                using (var m = new Matrix(scale,0,0,above ? -scale : scale,0,above ? height : 0))
                {
                    outline.AddBezier(l,0,l+w*.47f,0,l+w*.24f,h,l+w,h);
                    outline.AddLine(l+w,h,r-w,h);
                    outline.AddBezier(r-w,h,r-w*.24f,h,r-w*.47f,0,r,0);
                    outline.CloseFigure();
                    outline.Transform(m);
                    var old = Region;
                    Region = new Region(outline);
                    if (old != null) old.Dispose();
                }
                Invalidate();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                var lens = island.ActiveLens;
                if (lens == null) g.Clear(island.BackColor);
                else
                {
                    int rows = Math.Min(island.Height, island.Px(10));
                    g.DrawImage(lens.Surface, ClientRectangle, 0, above ? 0 : island.Height-rows,
                        Width,rows,GraphicsUnit.Pixel);
                }
                float scale = Width / 624f;
                g.ScaleTransform(scale,scale);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                float y = 27 + ((float)pose.Content-1)*44;
                if (above) y = Height/scale-y;
                double t = Math.Max(0,Math.Min(1,(pose.Content-.46)/.43));
                int alpha = (int)(255*t*t*(3-2*t));
                int level = island.localLevel;
                float thumb = 252+194*Math.Max(0,level)/100f;
                var accent = island.CompactColor(Color.FromArgb(87,228,162),island.Ink,3);
                using (var pen = new Pen(Color.FromArgb(alpha,accent),2) { StartCap=LineCap.Round, EndCap=LineCap.Round })
                using (var brush = new SolidBrush(Color.FromArgb(alpha,island.Ink)))
                using (var font = new Font("Consolas",18,FontStyle.Regular,GraphicsUnit.Pixel))
                using (var format = new StringFormat { Alignment=StringAlignment.Far, LineAlignment=StringAlignment.Center })
                {
                    g.DrawString(level<0 ? "…" : level+"%", font,brush,new PointF(504,y),format);
                    for (int i=0;i<=40;i++)
                    {
                        float x = 252+194*i/40f, delta = i%5==0 ? 6 : 3;
                        pen.Color = x<=thumb && level>=0 ? Color.FromArgb(alpha,accent) : Color.FromArgb(alpha/3,island.Ink);
                        g.DrawLine(pen,x,y-delta,x,y+delta);
                    }
                    if (level>=0)
                    {
                        if (Adjusting) { brush.Color=Color.FromArgb(alpha/4,accent); g.FillEllipse(brush,thumb-15,y-15,30,30); }
                        pen.Width=7;
                        pen.Color=Color.FromArgb(alpha,accent);
                        g.DrawLine(pen,thumb,y-9,thumb,y+9);
                    }
                }
            }
            private void SetLevel(int x)
            {
                int value = Math.Max(0,Math.Min(100,(int)Math.Round((x*624.0/Width-252)*100/194)));
                if (value==island.localLevel || island.audio==null) return;
                island.localLevel=value;
                island.audio.Set(value);
                Invalidate();
            }
            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                double x=e.X*624.0/Width;
                if (!island.volumeOpen || island.localLevel<0 || pose.Depth<.86) return;
                if (e.Button!=MouseButtons.Left || x<242 || x>456) { island.CloseVolume(); return; }
                Adjusting=true;
                Capture=true;
                SetLevel(e.X);
                Invalidate();
            }
            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                if (Adjusting) SetLevel(e.X);
                else island.reachedStrip=true;
            }
            protected override void OnMouseUp(MouseEventArgs e)
            {
                base.OnMouseUp(e);
                if (!Adjusting || e.Button!=MouseButtons.Left) return;
                SetLevel(e.X);
                island.CloseVolume();
            }
            internal void ReleaseDrag() { Adjusting=false; if (Capture) Capture=false; }
            protected override void OnMouseCaptureChanged(EventArgs e)
            {
                base.OnMouseCaptureChanged(e);
                if (Adjusting && !Capture) island.CloseVolume();
            }
        }
    }
}
