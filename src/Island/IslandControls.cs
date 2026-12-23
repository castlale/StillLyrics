using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace StillLyrics
{
    internal sealed partial class Island
    {
        // Keep Button's keyboard, capture and accessibility behavior. Its default paint
        // pass can draw a rectangular frame before a Paint event handler gets control.
        private sealed class TransportButton : Button
        {
            internal readonly int Direction;
            internal TransportButton(int direction)
            {
                Direction = direction;
                FlatStyle = FlatStyle.Flat;
                UseVisualStyleBackColor = false;
                BackColor = Color.Transparent;
                // ButtonBase normally paints the background as part of its own face.
                SetStyle(ControlStyles.Opaque, false);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var island = Parent as Island;
                if (island == null) return;
                island.PaintTransportGlyph(e.Graphics, this, false);
                island.PaintTopShade(e.Graphics, Bounds, local: true);
            }

            internal bool KeyboardFocus { get { return Focused && ShowFocusCues; } }
        }

        private readonly TransportButton transport = new TransportButton(0);
        private readonly TransportButton previous = new TransportButton(-1), nextSong = new TransportButton(1);
        private readonly ToolTip transportTip = new ToolTip();
        private ToolStripMenuItem transportMenu;
        private bool sendingControl;
        private Bitmap pressedCover;
        private bool openingSpotify;
        private Func<Task<bool>> activateSpotify = () => Task.Run(() => SpotifyWindow.Activate());
        private bool? expectedPlaying;
        private long confirmUntil;
        private Func<int, bool, Task<bool>> sendTransport = (direction, play) =>
            direction == 0 ? BackgroundPlayback.SetPlaying(play) : BackgroundPlayback.Skip(direction > 0);

        private Rectangle CoverBounds
        {
            get
            {
                int size = Px(23);
                return new Rectangle(Width - size - Px(21), (Height - size - Px(TimelineHeight)) / 2, size, size);
            }
        }

        private bool OverCover(Point point)
        {
            return !moving && !notice.Active && !glassEditorOpen && View.ShowCover && coverImage != null &&
                CoverBounds.Contains(point.X, point.Y + slidePixels);
        }

        private async void OpenSpotify()
        {
            if (openingSpotify) return;
            openingSpotify = true;
            try
            {
                if (!await activateSpotify() && !closed)
                    tray.ShowBalloonTip(3000, "定格词岛", "未能切换到 Spotify，请从任务栏或开始菜单打开。", ToolTipIcon.Info);
            }
            finally { openingSpotify = false; }
        }

        internal Rectangle TextColumn
        {
            get { return TextColumnAt(compactReveal); }
        }

        private Rectangle TextColumnAt(float reveal)
        {
            int left = View.ShowTransport ? Px(53) + (int)Math.Round(Px(39) * reveal) : Px(18);
            int right = Px(View.ShowCover ? 50 : 18);
            if (View.ShowTransport && !View.CenterText)
                right += (int)Math.Round((Width - SpeakerX + Px(13) - right) * reveal);
            if (View.CenterText) left = right = Math.Max(left, right);
            return new Rectangle(left, 0, Math.Max(1, Width - left - right), Height - Px(TimelineHeight));
        }

        private void InitializeTransport()
        {
            compactLogoTimer.Tick += (s, e) => Invalidate(transport.Bounds);
            SetupButton(previous, "上一首");
            SetupButton(transport, "播放 Spotify");
            SetupButton(nextSong, "下一首");
        }

        private void SetupButton(TransportButton button, string label)
        {
            button.Cursor = Cursors.Hand;
            button.AccessibleRole = AccessibleRole.PushButton;
            button.AccessibleName = label;
            transportTip.SetToolTip(button, label);
            button.MouseEnter += (s, e) => { if (Visible) RefreshVisibility(hoverPointer()); };
            button.Click += (s, e) => { if (CanUsePlaybackControls) ChangePlayback(button.Direction); };
            Controls.Add(button);
        }

        private void PaintCollapsedTransport(Graphics g)
        {
            // The parent already translated Y with the lyrics. Apply the screen shade once,
            // after the logo and any fading controls have been drawn in the same buffer.
            if (compactReveal == 0)
            {
                PaintCompactLogo(g, transport.Left + transport.Width / 2, transport.Height / 2);
                return;
            }
            PaintTransportGlyph(g, previous, true);
            PaintTransportGlyph(g, transport, true);
            PaintTransportGlyph(g, nextSong, true);
        }

        private void PaintTransportGlyph(Graphics g, TransportButton button, bool inline)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int direction = button.Direction;
            int x = button.Width / 2, y = button.Height / 2;
            if (inline) x += button.Left;
            bool hot = !inline && button.ClientRectangle.Contains(button.PointToClient(Cursor.Position));
            float reveal = compactReveal;
            if (direction == 0 && reveal < 1)
            {
                PaintCompactLogo(g, x, y);
            }
            if (reveal == 0) return;
            x -= direction * (int)Math.Round(Px(7) * (1 - reveal));
            if (View.Glass && hot && button.Capture && MouseButtons == MouseButtons.Left && button.Enabled)
                y += Math.Max(1, Px(1));
            using (var ring = new SolidBrush(Color.FromArgb((int)((hot && button.Enabled ? 45 : 22) * reveal), Ink)))
            using (var glyph = new SolidBrush(Color.FromArgb((int)((button.Enabled ? 255 : 110) * reveal), Ink)))
            {
                int radius = Px(10);
                if (direction == 0 || hot) g.FillEllipse(ring, x - radius, y - radius, radius * 2, radius * 2);
                if (!inline && reveal == 1 && button.KeyboardFocus)
                {
                    // Keep the antialiased stroke inside even the narrower previous button.
                    int cue = Math.Min(Px(9), button.Width / 2 - 2);
                    using (var focus = new Pen(glyph, Math.Max(1, Px(1))))
                        g.DrawEllipse(focus, x - cue, y - cue, cue * 2, cue * 2);
                }
                if (direction != 0)
                {
                    int tip = x + direction * Px(4), tail = x - direction * Px(6);
                    g.FillPolygon(glyph, new[] { new Point(tail, y - Px(6)), new Point(tip, y), new Point(tail, y + Px(6)) });
                    g.FillRectangle(glyph, direction > 0 ? tip : tip - Px(2), y - Px(6), Px(2), Px(12));
                }
                else if (track != null && track.Playing)
                {
                    g.FillRectangle(glyph, x - Px(6), y - Px(7), Px(4), Px(14));
                    g.FillRectangle(glyph, x + Px(2), y - Px(7), Px(4), Px(14));
                }
                else
                    g.FillPolygon(glyph, new[] { new Point(x - Px(4), y - Px(8)),
                        new Point(x + Px(8), y), new Point(x - Px(4), y + Px(8)) });
            }
        }

        private void RefreshTransport()
        {
            bool playing = track != null && track.Playing;
            if (expectedPlaying.HasValue && (track == null || expectedPlaying == playing ||
                clock.ElapsedMilliseconds >= confirmUntil)) expectedPlaying = null;
            bool enabled = track != null && !sendingControl && !expectedPlaying.HasValue;
            string label = playing ? "暂停 Spotify" : "播放 Spotify";
            if (transport.AccessibleName != label)
            {
                transport.AccessibleName = label;
                transportTip.SetToolTip(transport, label);
                Invalidate(transport.Bounds, true);
            }
            previous.Enabled = transport.Enabled = nextSong.Enabled = enabled;
            transportMenu.Text = label;
            transportMenu.Enabled = enabled;
        }

        private async void ChangePlayback(int direction = 0)
        {
            if (track == null || sendingControl || expectedPlaying.HasValue) return;
            CancelRehearsal();
            bool play = !track.Playing;
            sendingControl = true;
            RefreshTransport();
            bool accepted;
            try { accepted = await Task.Run(() => sendTransport(direction, play)); }
            catch (Exception) { accepted = false; }
            if (closed) return;
            sendingControl = false;
            if (accepted && direction == 0)
            {
                expectedPlaying = play;
                confirmUntil = clock.ElapsedMilliseconds + 2500;
            }
            else if (!accepted) tray.ShowBalloonTip(2500, "Spotify 播放控制", "Spotify 未接受操作，请确认已打开播放器并选择了播放设备。", ToolTipIcon.Info);
            nextRead = 0;
            RefreshTransport();
        }

        private void RefreshCoverOptions()
        {
            if (!WantsCover) ResetCover();
            else if (recording != null && coverImage == null && coverLookup == null) FetchCover(recording);
            ApplyAppearance(false);
        }
    }
}
