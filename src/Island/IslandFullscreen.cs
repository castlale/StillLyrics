using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace StillLyrics
{
    internal sealed partial class Island
    {
        private FullscreenLyrics fullscreen;
        private bool fullscreenKeyShown, pressedFullscreen;
        private int FullscreenX { get { return SpeakerX - Px(23); } }

        private bool OverFullscreen(Point point)
        {
            return fullscreenKeyShown && point.X < SpeakerX - Px(11) &&
                shiftHeld() && OverSideControl(point, FullscreenX);
        }

        private void ShowFullscreenKey(bool show)
        {
            if (fullscreenKeyShown == show) return;
            fullscreenKeyShown = show;
            if (!show && pressedFullscreen && Capture) Capture = false;
            Invalidate();
        }

        private void PaintFullscreenKey(Graphics g)
        {
            if (!fullscreenKeyShown || !View.ShowTransport || compactReveal <= 0 || notice.Active) return;
            int x = FullscreenX, y = transport.Height / 2;
            int alpha = (int)(255 * compactReveal);
            if (pressedFullscreen)
                using (var glow = new SolidBrush(Color.FromArgb(alpha / 6, Ink)))
                    g.FillEllipse(glow, x - Px(10), y - Px(10), Px(20), Px(20));
            var state = g.Save();
            g.TranslateTransform(x, y);
            int outer = Px(6), inner = Px(2);
            using (var pen = new Pen(Color.FromArgb(alpha, Ink), Math.Max(1.2f, Px(15) / 10f)) {
                StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                for (int i = 0; i < 4; i++)
                {
                    g.DrawLines(pen, new[] { new Point(inner, outer), new Point(outer, outer), new Point(outer, inner) });
                    g.RotateTransform(90);
                }
            g.Restore(state);
        }

        private void ToggleFullscreen()
        {
            if (fullscreen != null) { fullscreen.Close(); return; }
            CloseVolume(true);
            CancelScrub();
            fullscreenKeyShown = pressedFullscreen = false;
            moving = false;
            var screen = Screen.FromControl(this);
            var window = new FullscreenLyrics(this);
            fullscreen = window;
            window.FormClosed += (s, e) =>
            {
                CancelScrub();
                fullscreen = null;
                if (closed || Disposing) return;
                if (coverLookup != null) { coverLookup.Cancel(); coverLookup = null; }
                if (!WantsCover) ResetCover();
                else if (coverImage != null && coverImage.Width > 160)
                {
                    using (var original = coverImage) coverImage = new Bitmap(original, 160, 160);
                }
                UpdateText();
                // Let Windows remove the fullscreen HWND before applying "hide for fullscreen apps".
                BeginInvoke((Action)(() => { if (!closed) RefreshVisibility(hoverPointer()); }));
            };
            Hide();
            UpdateSlide(clock.Elapsed.TotalMilliseconds, false, true);
            ApplyVisibility();
            SetCompactControlsOpen(false);
            window.FillScreen(screen);
            UpdateText();
            window.Show();
            window.Activate();
            if (recording != null)
            {
                if (coverLookup != null) coverLookup.Cancel();
                FetchCover(recording);
            }
        }

        // The island continues to own playback, lyric selection, cover lifetime and timing.
        // No additional player poll, library or topmost window is needed for this view.
        private sealed partial class FullscreenLyrics : Form
        {
            private readonly Island island;
            private readonly Line[] rows = new Line[7];
            private Line following;
            private Playback song;
            private string status, subtitle;
            private int highlight, elapsed, duration;
            private bool timed, playing, scrolling;
            private double position, start, end, scrollStart;
            private readonly FullscreenMotion motion = new FullscreenMotion();
            // Reserve the display-paced clock for short lyric changes. The slow turntable
            // does not need to wake the renderer at a high-refresh monitor's full rate.
            private readonly Timer turntable = new Timer { Interval = 31 };
            private bool motionAllowed;
            private readonly ScreenButton exit, toggle, previous, nextSong;

            internal FullscreenLyrics(Island island)
            {
                this.island = island;
                Text = "全屏歌词 · 定格词岛";
                Icon = island.tray.Icon;
                FormBorderStyle = FormBorderStyle.None;
                StartPosition = FormStartPosition.Manual;
                AutoScaleMode = AutoScaleMode.None;
                BackColor = Color.FromArgb(13, 21, 33);
                DoubleBuffered = ResizeRedraw = true;
                turntable.Tick += (s, e) => AdvanceArtwork(island.clock.Elapsed.TotalMilliseconds);
                ContextMenuStrip = island.menu;
                exit = new ScreenButton("退出全屏歌词 (Esc)", 2);
                exit.Click += (s, e) => Close();
                toggle = new ScreenButton("播放 Spotify", 0);
                toggle.Click += (s, e) => island.ChangePlayback();
                previous = new ScreenButton("上一首", -1);
                previous.Click += (s, e) => island.ChangePlayback(-1);
                nextSong = new ScreenButton("下一首", 1);
                nextSong.Click += (s, e) => island.ChangePlayback(1);
                Controls.AddRange(new Control[] { exit, previous, toggle, nextSong });
                previous.Visible = toggle.Visible = nextSong.Visible = false;
            }

            internal void FillScreen(Screen display)
            {
                if (WindowState == FormWindowState.Normal && Bounds != display.Bounds)
                    Bounds = display.Bounds;
                else
                {
                    ResetLayout();
                    Invalidate();
                }
            }

            protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
            {
                if (keyData == Keys.Escape && island.scrubTrack != null)
                {
                    CancelDrag();
                    return true;
                }
                if (keyData == Keys.Escape || keyData == Keys.F11)
                {
                    Close();
                    return true;
                }
                if (keyData == Keys.Space)
                {
                    island.ChangePlayback();
                    return true;
                }
                return base.ProcessCmdKey(ref msg, keyData);
            }

            protected override void OnMouseDoubleClick(MouseEventArgs e)
            {
                base.OnMouseDoubleClick(e);
                if (e.Button == MouseButtons.Left && !OverTimeline(e.Location) && island.scrubTrack == null) Close();
            }

            internal bool Animating { get { return scrolling && Visible && WindowState != FormWindowState.Minimized; } }

            private void UpdateTurntable()
            {
                turntable.Interval = motion.Cruising ? 42 : 31;
                turntable.Enabled = motion.Moving && Visible && WindowState != FormWindowState.Minimized;
            }

            protected override void OnVisibleChanged(EventArgs e)
            {
                base.OnVisibleChanged(e);
                UpdateTurntable();
            }

            internal void Advance()
            {
                if (!scrolling) return;
                if (ScrollProgress >= 1) scrolling = false;
                Invalidate(verses);
            }

            private float ScrollProgress
            {
                get
                {
                    if (!scrolling) return 1;
                    double t = Math.Max(0, Math.Min(1, (island.clock.Elapsed.TotalMilliseconds - scrollStart) / 380));
                    // A little quicker out of the previous line, with a soft landing at the centre.
                    return (float)(t * t * (6 + t * (3 * t - 8)));
                }
            }

            internal void Synchronize(Line current, Line next, double time, string text, string translation,
                int lit, bool waiting)
            {
                var item = waiting ? null : island.track;
                bool switched = item == null ? song != null : !item.SameRecording(song);
                if (switched || (seekErrorUntil != 0 && island.clock.ElapsedMilliseconds >= seekErrorUntil))
                {
                    seekErrorUntil = 0;
                    Invalidate(footer);
                }
                if (switched)
                {
                    island.CancelScrub();
                    SetSeekHover(false);
                }
                bool isPlaying = item != null && item.Playing;
                bool allowed = island.animationsAllowed && island.View.AnimateLines && !SystemInformation.HighContrast;
                if (switched || playing != isPlaying || motionAllowed != allowed)
                {
                    motionAllowed = allowed;
                    motion.Set(island.clock.Elapsed.TotalMilliseconds, item != null, isPlaying, switched, allowed);
                    UpdateTurntable();
                    if (!allowed || (switched && !motion.Retracting)) ReleaseArtwork();
                    Invalidate();
                }
                bool karaoke = current != null && island.View.Karaoke && current.Words.Count > 0;
                bool changed = switched || current != rows[3] || next != following ||
                    text != status || translation != subtitle;
                song = item;
                position = time;
                start = current == null ? 0 : island.UsingLive ? island.livePosition : current.At;
                end = current == null ? 0 : island.UsingLive ? start + Math.Max(2, text.Length / 6.0) :
                    Math.Min(current.Until, next != null ? next.At : item.Duration);
                if (changed)
                {
                    scrolling = allowed && isPlaying && !switched && rows[3] != null &&
                        rows[3] == island.lineTransition.Outgoing;
                    if (scrolling) scrollStart = island.clock.Elapsed.TotalMilliseconds;
                    outgoingTranslation = scrolling ? translated : null;
                    outgoingPage = scrolling ? page : 0;
                    outgoingTranslationPage = scrolling ? translationPage : 0;
                    if (item != null && island.UsingLive)
                    {
                        // Only carry over a line when Spotify promoted exactly the preview we saw.
                        if (!switched && current == following) Array.Copy(rows, 1, rows, 0, 3);
                        else if (switched || current != rows[3]) Array.Clear(rows, 0, 3);
                        rows[4] = next;
                        rows[5] = rows[6] = null;
                    }
                    else if (item != null && island.lyrics != null)
                    {
                        var source = island.lyrics;
                        rows[2] = source.AdjacentVocal(current ?? next, -1);
                        rows[4] = next != null && string.IsNullOrWhiteSpace(next.Text)
                            ? source.AdjacentVocal(next, 1) : next;
                        for (int i = 1; i >= 0; i--) rows[i] = source.AdjacentVocal(rows[i + 1], -1);
                        for (int i = 5; i < 7; i++) rows[i] = source.AdjacentVocal(rows[i - 1], 1);
                    }
                    else Array.Clear(rows, 0, rows.Length);
                    rows[3] = current;
                    following = next;
                    status = text;
                    subtitle = translation;
                    AccessibleName = item == null ? text : item.Title + " · " + item.Artist + " · " + text;
                    AccessibleDescription = AccessibleName;
                    if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.DescriptionChange, -1);
                    ResetLayout();
                }
                bool stop = scrolling && (!allowed || island.scrubTrack != null || ScrollProgress >= 1);
                if (stop) scrolling = false;
                if (PageChanged() || changed || stop || highlight != lit || timed != karaoke)
                    Invalidate(verses);
                highlight = lit;
                timed = karaoke;
                if (switched || playing != isPlaying || elapsed != island.elapsedSeconds || duration != island.totalSeconds)
                {
                    playing = isPlaying;
                    elapsed = island.elapsedSeconds;
                    duration = island.totalSeconds;
                    previous.Visible = toggle.Visible = nextSong.Visible = item != null;
                    toggle.AccessibleName = isPlaying ? "暂停 Spotify" : "播放 Spotify";
                    toggle.Invalidate();
                    Invalidate(Rectangle.Inflate(footer, U(13), 0));
                }
                if (UpdateBackdrop()) Invalidate();
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) { turntable.Dispose(); ResetLayout(); ReleaseArtwork(); }
                base.Dispose(disposing);
            }
        }
    }
}
