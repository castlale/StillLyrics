using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace StillLyrics
{
    internal sealed partial class Island
    {
        internal static void CheckFullscreen(string path, string evidence = null)
        {
            CheckTurntable();
            var library = new Library();
            library.View.WeChatAlerts = library.View.Glass = library.View.HoverHide = false;
            library.View.HideFullscreen = false;
            using (var host = new Island(library, path))
            {
                host.nextRead = long.MaxValue;
                // Exercise asynchronous seek completion on the same WinForms loop as the player.
                Exception failure = null;
                host.Shown += (s, e) =>
                {
                    host.timer.Stop();
                    try { host.CheckFullscreenWindow(evidence); }
                    catch (Exception ex) { failure = ex; }
                    finally { if (!host.IsDisposed) host.Close(); }
                };
                Application.Run(host);
                if (failure != null) throw new InvalidOperationException(failure.Message, failure);
            }
            Console.WriteLine("Fullscreen: idle, playback, wrap, words, translation, live, replacement and restore passed.");
        }

        private void CheckFullscreenWindow(string evidence)
        {
            var home = Bounds;
            var item = menu.Items.OfType<ToolStripMenuItem>().Single(i => i.Text == "全屏歌词");
            if (tray.ContextMenuStrip != menu) throw new InvalidOperationException("Missing tray entry");
            CheckFullscreenShortcut(evidence);
            Application.DoEvents();
            var window = fullscreen;
            if (window == null || !window.Visible || Visible ||
                window.Bounds != Screen.FromRectangle(home).Bounds || window.ClientRectangle.Size != window.Size ||
                window.FormBorderStyle != FormBorderStyle.None) throw new InvalidOperationException("Fullscreen monitor bounds");
            Console.WriteLine("Fullscreen window {0} no non-client border", window.Bounds);
            window.CheckState(evidence);
            if (fullscreen != null || !window.IsDisposed) throw new InvalidOperationException("Escape failed");
            Application.DoEvents();
            if (!Visible || Bounds != home || coverImage == null || coverImage.Width != 160)
                throw new InvalidOperationException("Restore island and thumbnail after exit");
            item.PerformClick();
            fullscreen.Controls.OfType<Button>().Single(b => b.AccessibleName.Contains("Esc")).PerformClick();
            if (fullscreen != null) throw new InvalidOperationException("Exit button failed");
            item.PerformClick();
            window = fullscreen;
            Close();
            if (!window.IsDisposed) throw new InvalidOperationException("Fullscreen leaked on exit");
        }

        private void CheckFullscreenShortcut(string evidence)
        {
            bool shift = false;
            var previousShift = shiftHeld;
            var previousPointer = hoverPointer;
            shiftHeld = () => shift;
            hoverPointer = () => PointToScreen(new Point(Width / 2, transport.Height / 2));
            var initialZoom = View.Zoom;
            bool animate = animationsAllowed;
            animationsAllowed = false;
            if (evidence != null)
            {
                track = new Playback { Artist = "北岸来信", Title = "岛屿夜航", Playing = true, Duration = 246, Position = 96 };
                playbackClock.Observe(track, clock.ElapsedMilliseconds);
                lyrics = Lyrics.Parse("[00:10]月光落在无人的岸");
                using (var scene = Nightfall.Illustration())
                    coverImage = scene.Clone(new Rectangle((int)(scene.Width * .705) - scene.Height / 2,
                        0, scene.Height, scene.Height), PixelFormat.Format32bppPArgb);
            }
            foreach (int zoom in new[] { 100, 125, 150 })
            foreach (bool cover in new[] { false, true })
            {
                View.Zoom = zoom;
                View.ShowCover = cover;
                View.CenterText = cover;
                View.HoverHide = false;
                ApplyAppearance(true);
                var p = new Point(FullscreenX, transport.Height / 2);
                var speaker = new Point(SpeakerX, p.Y);
                shift = false;
                RefreshVisibility(new Point(Right + 50, Bottom + 50));
                if (OverFullscreen(p) || fullscreenKeyShown) throw new InvalidOperationException("Fullscreen visible at rest");
                if (cover && zoom == 150) CaptureShortcut(evidence, "island-default");
                RefreshVisibility(PointToScreen(speaker));
                if (!OverSpeaker(speaker) || OverFullscreen(p) || fullscreenKeyShown)
                    throw new InvalidOperationException("Volume hover exposed Shift-only button");
                View.HoverHide = true;
                shift = true;
                RefreshVisibility(hoverPointer());
                RefreshVisibility(PointToScreen(p));
                if (!OverFullscreen(p) || OverSpeaker(p) || OverFullscreen(speaker) || !OverSpeaker(speaker) ||
                    OverFullscreen(new Point(p.X, ProgressBounds.Top + 1)) || TextColumn.Right > p.X - Px(10) ||
                    Cursor != Cursors.Hand) throw new InvalidOperationException("Fullscreen button overlap");
                if (cover && zoom == 150) CaptureShortcut(evidence, "island-shift");
                var click = new MouseEventArgs(MouseButtons.Left, 1, p.X, p.Y, 0);
                OnMouseDown(click);
                shift = false;
                OnMouseUp(click);
                if (fullscreen != null || Capture || pressedFullscreen) throw new InvalidOperationException("Shift released before click");
                shift = true;
                OnMouseDown(click);
                OnMouseUp(new MouseEventArgs(MouseButtons.Left, 1, speaker.X, p.Y, 0));
                if (fullscreen != null || volumeOpen || Capture) throw new InvalidOperationException("Release on speaker");
                OnMouseDown(click);
                Capture = false;
                OnMouseUp(click);
                if (fullscreen != null || pressedFullscreen) throw new InvalidOperationException("Lost fullscreen capture");
            }
            if (evidence != null)
            {
                ResetCover();
                track = null;
                lyrics = null;
                playbackClock.Clear();
            }
            View.Zoom = initialZoom;
            View.ShowCover = View.CenterText = true;
            ApplyAppearance(true);
            RefreshVisibility(hoverPointer());
            var activation = new MouseEventArgs(MouseButtons.Left, 1, FullscreenX, transport.Height / 2, 0);
            OnMouseDown(activation);
            OnMouseUp(activation);
            if (fullscreen == null || Capture) throw new InvalidOperationException("Shift shortcut did not open fullscreen");
            shiftHeld = previousShift;
            hoverPointer = previousPointer;
            View.HoverHide = false;
            animationsAllowed = animate;
            Console.WriteLine("Shift-only fullscreen button: 3 scales, cover on/off, speaker isolation, cancellation and activation passed.");
        }

        private void CaptureShortcut(string folder, string name)
        {
            if (folder == null) return;
            Refresh();
            using (var shot = new Bitmap(Width, Height))
            {
                DrawToBitmap(shot, ClientRectangle);
                using (var g = Graphics.FromImage(shot))
                {
                    g.ExcludeClip(Region);
                    g.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
                    g.FillRectangle(Brushes.Transparent, ClientRectangle);
                }
                shot.Save(Path.Combine(folder, name + ".png"), ImageFormat.Png);
            }
        }

        private static void CheckTurntable()
        {
            var reel = new FullscreenMotion();
            reel.Set(0, true, true, true, true);
            reel.Advance(800);
            if (reel.Travel != 400 || reel.Extension != .5f) throw new InvalidOperationException("Spin up");
            float angle = reel.Angle;
            reel.Set(18800, true, false, false, true);
            if (angle != reel.Angle) throw new InvalidOperationException("Expected one turn in 18 seconds");
            reel.Advance(19200);
            double half = reel.Travel;
            float inset = reel.Extension;
            reel.Set(19200, true, true, false, true);
            if (reel.Travel != half || reel.Extension != inset || inset <= .34f || inset >= .5f)
                throw new InvalidOperationException("Abrupt restart");
            reel.Advance(19600);
            reel.Set(19600, true, false, false, true);
            reel.Advance(20400);
            double stopped = reel.Travel;
            reel.Advance(60000);
            if (reel.Moving || reel.Extension != .34f || reel.Travel != stopped)
                throw new InvalidOperationException("Motion leaked through pause");
            reel.Set(60000, true, true, true, true);
            reel.Advance(60180);
            float midway = reel.Extension;
            reel.Set(60180, true, true, true, true);
            if (!reel.Retracting || reel.Extension != midway) throw new InvalidOperationException("Interrupted withdrawal");
            reel.Advance(60540);
            if (reel.Retracting || reel.Extension != 0) throw new InvalidOperationException("Record not inside sleeve");
            reel.Advance(61220);
            if (reel.Extension != .5f) throw new InvalidOperationException("New record failed to emerge");
            reel.Set(61220, true, true, false, false);
            if (reel.Moving) throw new InvalidOperationException("Continuous animation disabled");
        }

        private sealed partial class FullscreenLyrics
        {
            private void Settle(Func<bool> done)
            {
                long deadline = island.clock.ElapsedMilliseconds + 1900;
                while (!done() && island.clock.ElapsedMilliseconds < deadline)
                {
                    Application.DoEvents();
                    System.Threading.Thread.Sleep(7);
                }
                if (!done()) throw new InvalidOperationException("Fullscreen motion timed out");
            }

            private void CaptureWindow(string folder, string name)
            {
                Refresh();
                if (folder == null) return;
                using (var image = new Bitmap(Width, Height))
                {
                    DrawToBitmap(image, ClientRectangle);
                    image.Save(Path.Combine(folder, name + ".png"), ImageFormat.Png);
                }
            }

            private void CheckPause(Playback track, string folder)
            {
                var lightBefore = lightOrigin;
                double before = motion.Travel;
                track.Playing = false;
                track.Position = 96;
                island.playbackClock.Observe(track, island.clock.ElapsedMilliseconds);
                island.UpdateText();
                if (motionAllowed && !turntable.Enabled) throw new InvalidOperationException("Pause skipped coast");
                Settle(() => !turntable.Enabled);
                if (motion.Extension != .34f || (motionAllowed && (motion.Travel <= before || lightOrigin == lightBefore)))
                    throw new InvalidOperationException(string.Format(
                        "Coast failure, extension={0:R}, travel={1}->{2}, light={3}->{4}, state={5}, visible={6}",
                        motion.Extension, before, motion.Travel, lightBefore, lightOrigin, WindowState, Visible));
                CaptureWindow(folder, "paused");
                double stopped = motion.Travel;
                Point still = lightOrigin;
                island.UpdateText();
                Application.DoEvents();
                if (turntable.Enabled || motion.Travel != stopped || lightOrigin != still || position != 96)
                    throw new InvalidOperationException("Paused view kept moving");
                CheckSeekBar(track, folder);
                track.Playing = true;
                island.playbackClock.Observe(track, island.clock.ElapsedMilliseconds);
                island.UpdateText();
                if (motion.Travel != stopped) throw new InvalidOperationException("Resume changed angle");
                Settle(() => motion.Extension == .5f);
                if (motionAllowed && (!turntable.Enabled || motion.Travel <= stopped))
                    throw new InvalidOperationException("Disc did not resume");
                CheckPlayingSeek(track);
                Console.WriteLine("Album light and vinyl: pause, rest, resume and rapid reversal passed.");
            }

            private void CheckPlayingSeek(Playback track)
            {
                int delivered = -1;
                island.seekPlayer = (item, seconds, token) =>
                {
                    delivered = seconds;
                    return System.Threading.Tasks.Task.FromResult(true);
                };
                // Send the normal WinForms mouse messages directly to this test window.
                var bar = SeekBounds;
                Action<int, int> mouse = (id, x) =>
                {
                    var msg = Message.Create(Handle, id, (IntPtr)(id == 0x202 ? 0 : 1), (IntPtr)((SeekY << 16) | x));
                    WndProc(ref msg);
                };
                mouse(0x201, bar.Left + bar.Width / 2);
                mouse(0x200, bar.Left + bar.Width / 4);
                if (!Capture || !playing || scrolling || delivered != -1 || rows[3].At != 52)
                    throw new InvalidOperationException("Playing drag did not preview immediately");
                mouse(0x202, bar.Left + bar.Width / 4);
                Settle(() => island.confirmSeekBy > 0);
                if (Capture || !playing || Math.Abs(delivered - duration / 4.0) > 1)
                    throw new InvalidOperationException("Playing release did not seek");
                track.Position = delivered + 1;
                island.ObserveSeek(track);
                island.playbackClock.Observe(track, island.clock.ElapsedMilliseconds);
                island.UpdateText();
                if (island.pendingSeek != null || !playing) throw new InvalidOperationException("Playing readback");
                Console.WriteLine("Native mouse messages while playing: preview, release and advancing readback passed.");
            }

            private MouseEventArgs TimelinePoint(int x)
            {
                return new MouseEventArgs(MouseButtons.Left, 1, x, SeekY, 0);
            }

            private void CheckSeekBar(Playback track, string folder)
            {
                var home = Bounds;
                if (folder != null) Size = new Size(1366, 768);
                int calls = 0, fallback = 0, sent = -1;
                bool accept = true;
                island.seekPlayer = (item, seconds, token) =>
                {
                    calls++;
                    sent = seconds;
                    return System.Threading.Tasks.Task.FromResult(accept);
                };
                island.seekSlider = (item, seconds, token) => { fallback++; return false; };
                var bar = SeekBounds;
                var start = TimelinePoint(bar.Left + bar.Width / 4);
                var target = TimelinePoint(bar.Left + (int)Math.Round(bar.Width * 119.0 / duration));
                island.View.HoverHide = true;
                island.shiftHeld = () => false;
                OnMouseDown(new MouseEventArgs(MouseButtons.Left, 1, start.X, bar.Top + 1, 0));
                OnMouseMove(TimelinePoint(bar.Left - 100));
                if (!Capture || elapsed != 0) throw new InvalidOperationException("Drag start or left clamp");
                OnMouseMove(TimelinePoint(bar.Right + 100));
                if (elapsed != duration) throw new InvalidOperationException("Right clamp");
                OnMouseMove(target);
                island.UpdateText();
                if (calls != 0 || island.pendingSeek != null || Math.Abs(elapsed - 119) > 1 ||
                    rows[3].At != 111 || scrolling || track.Playing || island.playbackClock.Position(island.clock.ElapsedMilliseconds) != 96)
                    throw new InvalidOperationException("Scrub preview moved the player or lost the preview");
                CaptureWindow(folder, "seek-drag");
                OnMouseUp(target);
                Settle(() => island.confirmSeekBy > 0);
                if (Capture || island.scrubTrack != null || calls != 1 || fallback != 0 || sent != elapsed || track.Playing)
                    throw new InvalidOperationException("Unexpected fullscreen seek delivery");
                island.ObserveSeek(track);
                island.UpdateText();
                if (island.pendingSeek == null || sent != elapsed || rows[3].At != 111)
                    throw new InvalidOperationException("Stale read displaced seek preview");
                track.Position = sent;
                island.ObserveSeek(track);
                island.playbackClock.Observe(track, island.clock.ElapsedMilliseconds);
                island.UpdateText();
                if (island.pendingSeek != null || position != sent) throw new InvalidOperationException("Seek not confirmed");

                OnMouseDown(start);
                var key = new Message();
                ProcessCmdKey(ref key, Keys.Escape);
                if (!Visible || Capture || elapsed != sent || rows[3].At != 111)
                    throw new InvalidOperationException("Escape should cancel drag and keep fullscreen");
                OnMouseDown(start);
                Capture = false;
                OnMouseUp(start);
                if (island.scrubTrack != null || elapsed != sent || calls != 1)
                    throw new InvalidOperationException("Lost capture failed to restore time");
                OnMouseDown(start);
                island.ObserveSeek(new Playback { Title = "另一首" });
                OnMouseUp(target);
                island.UpdateText();
                if (Capture || island.scrubTrack != null || calls != 1)
                    throw new InvalidOperationException("Selection changed during fullscreen drag");
                accept = false;
                OnMouseDown(start);
                OnMouseUp(start);
                OnMouseDoubleClick(start);
                Settle(() => island.pendingSeek == null);
                if (!Visible || calls != 2 || fallback != 1 || elapsed != track.Position || rows[3].At != 111 || seekErrorUntil == 0)
                    throw new InvalidOperationException("Rejected click must restore the reported lyric and time");
                CaptureWindow(folder, "seek-rejected");
                seekErrorUntil = 0;
                SetSeekHover(false);
                island.View.HoverHide = false;
                track.Position = 96;
                island.playbackClock.Observe(track, island.clock.ElapsedMilliseconds);
                island.UpdateText();
                Bounds = home;
                Console.WriteLine("Fullscreen drag, limits, timed preview, release, stale read, escape, lost capture, song change, fallback and rollback passed.");
            }

            private void CheckRapidSelection()
            {
                // The player disposes each decoded cover before the old record has
                // finished withdrawing. Only the last selection is allowed to emerge.
                for (int i = 0; i < 3; i++)
                {
                    island.ResetCover();
                    island.coverImage = new Bitmap(640, 640);
                    using (var g = Graphics.FromImage(island.coverImage))
                        g.Clear(i == 0 ? Color.White : i == 1 ? Color.Black : Color.Coral);
                    island.track = new Playback { Title = "海岸 " + i, Artist = "北岸来信",
                        Duration = 78, Position = 5, Playing = true };
                    island.playbackClock.Observe(island.track, island.clock.ElapsedMilliseconds);
                    island.UpdateText();
                    Refresh();
                    if (i == 0) Settle(() => motion.Extension == .5f && !motion.Retracting);
                }
                Settle(() => motion.Extension == .5f && !motion.Retracting);
                Refresh();
                if (paintedCover != island.coverImage || song.Title != "海岸 2" || sleeve == null)
                    throw new InvalidOperationException("Rapid track selection left stale artwork");
                bool permitted = island.animationsAllowed;
                island.animationsAllowed = false;
                island.UpdateText();
                if (turntable.Enabled || motion.Moving) throw new InvalidOperationException("System animation toggle");
                island.animationsAllowed = permitted;
                island.track.Playing = false;
                island.playbackClock.Observe(island.track, island.clock.ElapsedMilliseconds);
                island.UpdateText();
                Console.WriteLine("Rapid replacement of decoded covers and system reduced motion passed.");
            }

            internal void CheckState(string folder)
            {
                CaptureWindow(folder, "idle");
                if (song != null || toggle.Visible || status != "等待 Spotify 同步曲目")
                    throw new InvalidOperationException("Idle state");
                var track = island.track = new Playback { Artist = "北岸来信", Title = "岛屿夜航",
                    Duration = 246, Position = 96, Playing = true };
                island.playbackClock.Observe(track, island.clock.ElapsedMilliseconds);
                using (var scene = Nightfall.Illustration())
                {
                    int side = scene.Height;
                    island.coverImage = scene.Clone(new Rectangle((int)(scene.Width * .705) - side / 2, 0,
                        side, side), PixelFormat.Format32bppPArgb);
                }
                island.lyrics = Lyrics.Parse("[00:40]末班船经过蓝色的海湾\n[00:52]我看见风把灯火吹远\n" +
                    "[01:04]在起雾的甲板上\n[01:18]有人轻轻说了晚安\n[01:34]月光落在无人的岸\n" +
                    "[01:44]潮水把脚印还给沙滩\n[01:51]远处的灯一盏一盏\n[02:04]亮成回家的路\n[02:20]夜色慢慢靠岸");
                island.UpdateText();
                Settle(() => motion.Extension == .5f);
                CaptureWindow(folder, "fullscreen");
                if (rows[0] == null || rows[6] == null || rows[3].At != 94 || !toggle.Visible ||
                    cover.IntersectsWith(verses) || footer.IntersectsWith(verses) ||
                    (Width >= Height * 1.1f && cover.Right > verses.Left))
                    throw new InvalidOperationException("Context or layout");
                island.RefreshVisibility(Point.Empty);
                if (island.Visible) throw new InvalidOperationException("Island resurfaced during fullscreen");
                CheckPause(track, folder);
                var original = Screen.FromControl(island);
                foreach (var display in Screen.AllScreens.Where(s => s.DeviceName != original.DeviceName).Concat(new[] { original }))
                {
                    island.View.DisplayDevice = display.DeviceName;
                    island.ApplyAppearance(true);
                    Application.DoEvents();
                    if (Bounds != display.Bounds || ClientSize != Size || island.Visible)
                        throw new InvalidOperationException("Fullscreen display move: " + display.Bounds + " got " + Bounds);
                    Console.WriteLine("Fullscreen moved to {0} at scale {1}", Bounds, DisplayScale(display));
                }
                if (folder != null)
                {
                    var home = Bounds;
                    Size = new Size(1366, 768);
                    CaptureWindow(folder, "laptop");
                    Size = new Size(900, 1440);
                    CaptureWindow(folder, "portrait");
                    if (cover.IntersectsWith(verses) || footer.IntersectsWith(verses))
                        throw new InvalidOperationException("Portrait overlap");
                    Bounds = home;
                }
                track.Position = 103.92;
                island.playbackClock.Clear();
                island.playbackClock.Observe(track, island.clock.ElapsedMilliseconds);
                island.UpdateText();
                var prior = rows[3];
                track.Position = 104.03;
                island.playbackClock.Observe(track, island.clock.ElapsedMilliseconds);
                island.UpdateText();
                if (rows[2] != prior || rows[3].At != 104 || motionAllowed != scrolling)
                    throw new InvalidOperationException("Next lyric was not promoted");
                var start = island.clock.ElapsedMilliseconds;
                while (scrolling && island.clock.ElapsedMilliseconds - start < 1000)
                {
                    Application.DoEvents();
                    System.Threading.Thread.Sleep(7);
                }
                if (scrolling || ScrollProgress != 1) throw new InvalidOperationException("Scrolling did not settle");
                Console.WriteLine("Scroll settled in {0}ms, animations {1}", island.clock.ElapsedMilliseconds - start, island.animationsAllowed);
                island.View.AnimateLines = false;
                track.Position = 110.97;
                island.playbackClock.Clear();
                island.playbackClock.Observe(track, island.clock.ElapsedMilliseconds);
                island.UpdateText();
                track.Position = 111.03;
                island.playbackClock.Observe(track, island.clock.ElapsedMilliseconds);
                island.UpdateText();
                if (scrolling || rows[3].At != 111 || motion.Moving || turntable.Enabled)
                    throw new InvalidOperationException("Reduced motion ignored");
                island.View.AnimateLines = true;
                track.Position = 96;
                island.playbackClock.Clear();
                island.playbackClock.Observe(track, island.clock.ElapsedMilliseconds);
                island.lyrics = Lyrics.Parse("[00:05]Early light\n[01:34]<01:34>Every <01:35>window <01:39>holds a little of the sea\n[01:44]Far from shore",
                    "[01:34]每一扇窗都留住了一小片海", null);
                island.UpdateText();
                CaptureWindow(folder, "bilingual");
                if (translated == null || !timed || highlight <= 0 || highlight >= status.Length)
                    throw new InvalidOperationException("Timed words or translation missing");
                track.Playing = false;
                track.Position = 108;
                island.playbackClock.Observe(track, island.clock.ElapsedMilliseconds);
                island.UpdateText();
                if (playing || status != "Far from shore" || scrolling) throw new InvalidOperationException("Seek while paused");
                island.lyrics = Lyrics.Parse("[00:02]开头\n[01:00]" + new string('潮', 126) + "\n[01:58]结尾");
                island.UpdateText();
                CaptureWindow(folder, "long-line");
                if (page <= 0 || page >= layouts[3].Rows.Count) throw new InvalidOperationException("Long-line paging");
                island.lyrics = null;
                island.liveVerse = new SpotifyVerse { Translation = "窗边" };
                island.liveLine = new Line { Text = "By the window" };
                island.liveNext = new Line { Text = "A breeze" };
                island.UpdateText();
                island.liveLine = island.liveNext;
                island.liveNext = null;
                island.UpdateText();
                if (rows[2] == null || rows[2].Text != "By the window" || rows[3].Text != "A breeze" || rows[4] != null)
                    throw new InvalidOperationException("Spotify live preview promotion");
                island.ClearLive();
                island.ResetCover();
                island.track = new Playback { Title = "白昼", Artist = "北岸来信", Duration = 78, Position = 0 };
                island.playbackClock.Observe(island.track, island.clock.ElapsedMilliseconds);
                island.message = "纯音乐";
                island.UpdateText();
                CaptureWindow(folder, "instrumental");
                if (paintedCover != null || rows.Any(row => row != null) || status != "纯音乐" || song.Title != "白昼")
                    throw new InvalidOperationException("Old track remained visible");
                CheckRapidSelection();
                int sent = 9;
                island.sendTransport = (direction, play) =>
                {
                    sent = direction == 0 && !play ? 8 : direction;
                    return System.Threading.Tasks.Task.FromResult(true);
                };
                var key = new Message();
                foreach (int direction in new[] { -1, 1, 0 })
                {
                    if (direction == 0) ProcessCmdKey(ref key, Keys.Space);
                    else (direction < 0 ? previous : nextSong).PerformClick();
                    var deadline = island.clock.ElapsedMilliseconds + 1500;
                    while (island.sendingControl && island.clock.ElapsedMilliseconds < deadline)
                    {
                        Application.DoEvents();
                        System.Threading.Thread.Sleep(5);
                    }
                    if (sent != direction || island.sendingControl)
                        throw new InvalidOperationException("Unexpected transport request for " + direction);
                }
                if (island.timer.Enabled || island.reading) throw new InvalidOperationException("Unexpected player poll");
                island.nextRead = long.MaxValue;
                Console.WriteLine("Previous, next and Space routed to simulated Spotify controls.");
                ProcessCmdKey(ref key, Keys.Escape);
            }
        }
    }
}
