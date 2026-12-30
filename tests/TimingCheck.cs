using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace StillLyrics
{
    // Exercise the real playback and paint paths with a local fixture; no Spotify session is needed.
    internal sealed partial class Island
    {
        internal void DisableLivePlaybackForGlassTest() { nextRead = long.MaxValue; }
        internal bool GlassSettledInFixture
        {
            get { return !SlideMoving && stationaryRegion == null && revealDeadline == 0 && ActiveLens != null; }
        }
        internal void CheckBackgroundLyrics()
        {
            View.ShowCover = View.CoverColors = false;
            probingSpotify = true; // No Spotify panel is available in this fixture.
            ObservePlayback(new Playback { Title = "第一首", Artist = "A", LeadArtist = "A", Duration = 60, Playing = true });
            coordinator.Cancel(); // The simulated failure below replaces the asynchronous disk read.
            var recovered = new CatalogResult();
            recovered.Items.Add(new Edition { Lrc = "[00:00.00]Recovered" });
            coordinator.Remember(recording, recovered);
            ApplyResult(new CatalogResult { Failures = 1 });
            CheckLyricsSource();
            if (!DiagnosticsSnapshot()[9].Contains("秒后")) throw new InvalidOperationException("Retry countdown missing");
            var command = menu.Items.Cast<ToolStripItem>().Single(i => i.Text == "歌词诊断…");
            command.PerformClick();
            var details = diagnostics.Controls.OfType<ListView>().Single();
            if (!diagnostics.Visible || details.Items[0].SubItems[1].Text != "第一首 / A" ||
                !details.ShowItemToolTips || details.Items[0].ToolTipText != "第一首 / A")
                throw new InvalidOperationException("Diagnostics menu and song details");
            diagnostics.WindowState = FormWindowState.Minimized;
            command.PerformClick();
            if (diagnostics.WindowState != FormWindowState.Normal ||
                diagnostics.Controls.OfType<ListView>().Single() != details)
                throw new InvalidOperationException("Reopen the same diagnostics window from the tray");
            diagnostics.Close();
            if (retrySeconds != 5 || !lastLine.Contains("自动重试") || fallbackAfter <= clock.ElapsedMilliseconds)
                throw new InvalidOperationException("Transient failure should wait before retry");
            fallbackAfter = 0; // Advance the scheduled deadline.
            CheckLyricsSource();
            if (lastLine != "Recovered" || retrySeconds != 0 || fallbackAfter != long.MaxValue)
                throw new InvalidOperationException("Due retry should load lyrics without the Spotify window");
            ApplyResult(new CatalogResult());
            if (!lastLine.Contains("已识别") || !lastLine.Contains("未匹配") || retrySeconds != 0 ||
                fallbackAfter != long.MaxValue)
                throw new InvalidOperationException("A clean catalog miss has a distinct status");
            track.Position = track.Duration;
            playbackClock.Clear();
            playbackClock.Observe(track, clock.ElapsedMilliseconds - 5000);
            UpdateText();
            if (lastLine != "等待 Spotify 更新曲目") throw new InvalidOperationException("Stale metadata after track end");
            ApplyResult(new CatalogResult { Failures = 1 });
            var song = new Playback { Title = "第二首", Artist = "B", LeadArtist = "B", Duration = 90, Position = 8, Playing = true };
            var second = new CatalogResult();
            second.Items.Add(new Edition { Lrc = "[00:01.00]Intro\n[00:07.00]New song" });
            coordinator.Remember(song, second);
            ObservePlayback(song);
            if (retrySeconds != 0 || lastLine.Contains("重试")) throw new InvalidOperationException("New track clears previous retry");
            fallbackAfter = 0;
            ObservePlayback(song);
            if (lastLine != "New song" || !lastInfo.Contains("第二首"))
                throw new InvalidOperationException("Background track change updates title and synchronized line");
            Use(new Edition { Lrc = "[00:07]First result\n[00:12]Next" });
            var upgraded = new CatalogResult();
            upgraded.Items.Add(new Edition { Lrc = "[00:07]Improved\n[00:12]New timing" });
            ApplyResult(upgraded);
            if (lastLine != "First result") throw new InvalidOperationException("Do not replace a line mid-phrase");
            playbackClock.Clear();
            song.Position = 13;
            ObservePlayback(song);
            UpdateText();
            if (lastLine != "New timing") throw new InvalidOperationException("Upgrade at next line");
            SetIdle();
            UpdateText();
            if (lastLine != "等待 Spotify 同步曲目") throw new InvalidOperationException("No track reported");
        }
        internal void CheckCompactGlass()
        {
            nextRead = long.MaxValue;
            // A real taskbar flash suspends glass sampling until its card disappears.
            View.WeChatAlerts = false;
            View.DockTop = View.Glass = View.CoverColors = true;
            View.HoverHide = View.HideFullscreen = View.HidePaused = View.ShowTransport = View.ShowCover = false;
            ApplyAppearance(false);
            Location = new Point(Screen.PrimaryScreen.WorkingArea.Left + 100, Screen.PrimaryScreen.WorkingArea.Top + 160);
            message = "紧凑词岛 · 中央透景";
            UpdateText();
            int pad = Px(16), y = Height / 2;
            int boundary = 0;
            while (boundary < Width && !Region.IsVisible(boundary, y)) boundary++;
            if (boundary == Width) throw new InvalidOperationException("Missing glass test region");
            int left = 0, middle = 0, right = 0;
            bool invert = false;
            var bounds = Rectangle.Inflate(Bounds, pad, pad);
            using (var backing = new Form { FormBorderStyle = FormBorderStyle.None, TopMost = true, ShowInTaskbar = false,
                StartPosition = FormStartPosition.Manual, Bounds = bounds })
            using (var evidence = new Bitmap(bounds.Width, bounds.Height * 3))
            using (var sheet = Graphics.FromImage(evidence))
            {
                backing.Paint += (s, e) =>
                {
                    e.Graphics.Clear(invert ? Color.White : Color.Black);
                    var stripe = invert ? Brushes.Black : Brushes.White;
                    e.Graphics.FillRectangle(stripe, pad + left, 0, middle - left, bounds.Height);
                    e.Graphics.FillRectangle(stripe, pad + right, 0, bounds.Width - pad - right, bounds.Height);
                };
                backing.Show();
                Show(backing);
                SetCoverPalette(Color.FromArgb(119, 183, 211));
                for (int step = 0; step < 3; step++)
                {
                    int shift = Px(step - 1);
                    left = boundary + Px(4) + shift;
                    middle = Width / 2 + shift * 10;
                    right = Width - 1 - boundary - Px(4) + shift;
                    using (var frame = new Bitmap(bounds.Width, bounds.Height))
                    using (var normal = new Bitmap(bounds.Width, bounds.Height))
                    {
                        for (int pass = 0; pass < 2; pass++)
                        {
                            invert = pass != 0;
                            int before = settledGlassFrames;
                            backing.Refresh();
                            var wait = Stopwatch.StartNew();
                            // A cold first capture can take 450 ms before the 340 ms return even begins.
                            // Require a new material frame at rest for each phase of the stripe test.
                            while (wait.ElapsedMilliseconds < 520 || (settledGlassFrames == before && wait.ElapsedMilliseconds < 1400))
                            { Application.DoEvents(); Thread.Sleep(10); }
                            if (settledGlassFrames == before || !GlassSettledInFixture)
                                throw new InvalidOperationException("No fresh glass frame after landing");
                            var dest = invert ? frame : normal;
                            using (var g = Graphics.FromImage(dest))
                                g.CopyFromScreen(bounds.Location, Point.Empty, dest.Size);
                            int refY = pad / 2;
                            foreach (int x in new[] { left, middle, right })
                                if (Math.Abs(dest.GetPixel(pad + x - 1, refY).R - dest.GetPixel(pad + x, refY).R) < 230)
                                    throw new InvalidOperationException("missing background reference edge");
                        }
                        if (ActiveLens == null) throw new InvalidOperationException("compact capture unavailable");
                        Func<int, int> diff = x => normal.GetPixel(pad + x, pad + y).R - frame.GetPixel(pad + x, pad + y).R;
                        Func<int,int,int,int> crossing = (from, to, sign) =>
                        {
                            for (int x = from; x < to; x++) if (sign * diff(x) <= 0 && sign * diff(x + 1) > 0) return x + 1;
                            return -1000;
                        };
                        int l = crossing(boundary, left + Px(10), 1), r = crossing(right - Px(10), Width - 2 - boundary, 1);
                        // Above the timeline, away from text, both phases must show a softened center step.
                        int cleanY = pad + Height - Px(4);
                        Func<int,int> centerDiff = x => normal.GetPixel(pad + x, cleanY).R - frame.GetPixel(pad + x, cleanY).R;
                        int reach = Px(22), lo = centerDiff(middle - reach), hi = centerDiff(middle + reach);
                        int soft = centerDiff(middle);
                        Console.WriteLine("Compact glass step {0}: left {1}->{2}, right {3}->{4}, center difference {5}/{6}/{7}, ink {8}",
                            step + 1, left, l, right, r, lo, soft, hi, Ink.Name);
                        if (l <= left || r >= right || r < right - Px(9) || l > left + Px(9))
                            throw new InvalidOperationException("both shoulder crossings must shift inward relative to visible reference");
                        if (lo < 35 || hi > -35 || soft <= hi + 8 || soft >= lo - 8)
                            throw new InvalidOperationException("center must follow the moving window with a blurred boundary");
                        sheet.DrawImageUnscaled(normal, 0, step * bounds.Height);
                    }
                }
                foreach (var cover in new[] { Color.LightCyan, Color.MidnightBlue })
                {
                    SetCoverPalette(cover);
                    AdvancePalette(350);
                    var paletteWait = Stopwatch.StartNew();
                    while (Ink != CoverColors.Ink(cover) && paletteWait.ElapsedMilliseconds < 600)
                    { Application.DoEvents(); Thread.Sleep(1); }
                    Refresh();
                    var lens = ActiveLens;
                    if (lens == null || Ink != CoverColors.Ink(cover)) throw new InvalidOperationException("composited cover ink");
                    double luminance = CoverColors.Luminance(lens.WorstTextBackground) + .05;
                    double contrast = Ink == Color.Black ? luminance / .05 : 1.05 / luminance;
                    Console.WriteLine("Compact cover {0}: {1} ink, worst text contrast {2:F2}:1", cover.Name, Ink.Name, contrast);
                    if (contrast < 4.5) throw new InvalidOperationException("insufficient compact contrast");
                }
                string path = Environment.GetEnvironmentVariable("STILLLYRICS_FROST_EVIDENCE");
                if (!string.IsNullOrEmpty(path)) evidence.Save(path, System.Drawing.Imaging.ImageFormat.Png);
                CheckGlassEditor(boundary, middle, y);
                Action moveStripe = () =>
                {
                    middle = Width / 3 + (int)(clock.ElapsedMilliseconds / 4 % (Width / 3));
                    backing.Refresh();
                };
                MeasureGlassFrames(moveStripe, 8);
                MeasureIdleGlass();
                MeasureIndependentStripes(backing.Handle, bounds.Size, pad, left, right);
                backing.Bounds = new Rectangle(bounds.Left - Width / 3, bounds.Top,
                    bounds.Width + Width * 2 / 3, bounds.Height);
                backing.Refresh();
                MeasureGlassFrames(() =>
                {
                    int travel = Width / 3;
                    int position = (int)(clock.ElapsedMilliseconds % (travel * 2));
                    backing.Left = bounds.Left - Math.Abs(position - travel);
                }, 1);
                backing.Bounds = bounds;
                Hide();
#if !COMPACT_PREVIEW
                // Make the lens distinguishable from both pure black and pure white behind it.
                View.GlassTransmission = 48;
                View.ShowTransport = true;
                ShowTransportButtons();
                // Exercise the reveal at the physical edge, with no capture margin above the island.
                Top = Screen.FromControl(this).Bounds.Top;
                backing.Top = Top;
#endif
                invert = !invert;
                backing.Refresh();
                Show();
                if (Opacity != 0) throw new InvalidOperationException("glass reveal exposed an unpainted window");
                var reveal = Stopwatch.StartNew();
                while (reveal.ElapsedMilliseconds < 1000 && Opacity == 0)
                { Application.DoEvents(); Thread.Sleep(1); }
                if (Opacity == 0 || backdrop == null || backdrop.Surface == null || ActiveLens == null)
                    throw new InvalidOperationException("first visible frame must already have the glass material");
                Console.WriteLine("Glass reveal: material present on first visible frame");
#if !COMPACT_PREVIEW
                if (animationsAllowed) CheckSpringGlass();
#endif
                invert = !invert;
                backing.Refresh();
                Close();
            }
        }

        private void CheckGlassEditor(int boundary, int middle, int y)
        {
            int step = 0, flat = 0, clear = 0;
            int priorFrame = settledGlassFrames;
            var frameWait = new Stopwatch();
            int[] unbent = null;
            Exception failure = null;
            Func<int, int, int> screenPixel = (x, row) =>
            {
                using (var image = new Bitmap(1, 1))
                using (var g = Graphics.FromImage(image))
                {
                    g.CopyFromScreen(PointToScreen(new Point(x, row)), Point.Empty, image.Size);
                    return image.GetPixel(0, 0).R;
                }
            };
            using (var drive = new System.Windows.Forms.Timer { Interval = 170 })
            {
                drive.Tick += (s, e) =>
                {
                    var panel = Application.OpenForms.Cast<Form>().Single(f => f.Text == "玻璃强度");
                    try
                    {
                        // The capture worker may still be presenting the preceding slider value.
                        if (step > 0 && (settledGlassFrames == priorFrame || !GlassSettledInFixture))
                        {
                            if (frameWait.ElapsedMilliseconds < 1400) return;
                            throw new InvalidOperationException("No fresh glass frame after slider step " + step);
                        }
                        if (panel.Bounds.IntersectsWith(Bounds)) throw new InvalidOperationException("editor covers island");
                        var sliders = panel.Controls.OfType<TrackBar>().ToDictionary(t => t.AccessibleName);
                        var transmission = sliders["中央透景"];
                        var bend = sliders["两侧折射"];
                        if (panel.AutoScaleMode != AutoScaleMode.Dpi || !panel.KeyPreview ||
                            transmission.Bottom > bend.Top || sliders.Values.Any(t => !panel.ClientRectangle.Contains(t.Bounds)))
                            throw new InvalidOperationException("native glass controls are clipped or overlap");
                        int x = middle + Px(28), clean = Height - Px(4);
                        priorFrame = settledGlassFrames;
                        frameWait.Restart();
                        if (step == 0) { transmission.Value = 0; bend.Value = 0; }
                        if (step == 1) { flat = screenPixel(x, clean); transmission.Value = 100; }
                        if (step == 2)
                        {
                            clear = screenPixel(x, clean);
                            if (Math.Abs(clear - flat) < 35) throw new InvalidOperationException("transmission preview did not change on screen");
                            unbent = Enumerable.Range(boundary, Px(14)).Select(i => screenPixel(i, y)).ToArray();
                            bend.Value = 100;
                        }
                        if (step == 3)
                        {
                            if (Math.Abs(clear - screenPixel(x, clean)) > 3 || !unbent.Where((v, i) =>
                                Math.Abs(v - screenPixel(boundary + i, y)) > 40).Any())
                                throw new InvalidOperationException("refraction preview did not independently change the shoulder");
                            panel.Close();
                        }
                        step++;
                    }
                    catch (Exception ex) { failure = ex; panel.Close(); }
                };
                drive.Start();
                var appearance = menu.Items.OfType<ToolStripMenuItem>().Single(x => x.Text == "词岛外观");
                appearance.DropDownItems.OfType<ToolStripMenuItem>().Single(x => x.Text == "玻璃强度…").PerformClick();
                drive.Stop();
            }
            if (failure != null) throw new InvalidOperationException("glass panel: " + failure.Message, failure);
            if (step != 4) throw new InvalidOperationException("glass panel was not exercised");
            var saved = Library.Load(settingsPath).View;
            if (saved.GlassRefraction != 100 || saved.GlassTransmission != 100)
                throw new InvalidOperationException("glass strength not saved on close");
            Console.WriteLine("Live slider screen test: center red {0} -> {1}, independent shoulder displacement and persistence passed", flat, clear);
            View.GlassTransmission = 48;
            View.GlassRefraction = 50;
        }

        private int testGlassSamples, testGlassChanges, testWindowSamples, settledGlassFrames;
        partial void OnGlassSample(bool changed)
        {
            testGlassSamples++;
            if (changed && !SlideMoving && revealDeadline == 0) settledGlassFrames++;
            if (motionSource.UsingWindow) testWindowSamples++;

            if (changed) testGlassChanges++;
        }

        private void MeasureIdleGlass()
        {
            var watch = Stopwatch.StartNew();
            while (watch.ElapsedMilliseconds < 1000) { Application.DoEvents(); Thread.Sleep(1); }
            int start = testGlassSamples, changes = testGlassChanges;
            watch.Restart();
            while (watch.ElapsedMilliseconds < 1200) { Application.DoEvents(); Thread.Sleep(1); }
            Console.WriteLine("Idle compact: {0:F1} samples/s, {1} changes",
                (testGlassSamples - start) / watch.Elapsed.TotalSeconds, testGlassChanges - changes);
            if (FollowGlassMotion || testGlassSamples - start > 25 || testGlassSamples == start)
                throw new InvalidOperationException(string.Format(
                    "idle sampling should be low but continue (visible={0}, notice={1}, moving={2}, next capture in {3:F0} ms, {4})",
                    Visible, notice.Active, FollowGlassMotion, nextCapture - clock.ElapsedMilliseconds, GlassStatus()));
        }

        private void MeasureIndependentStripes(IntPtr window, Size size, int pad, int left, int right)
        {
            int width = size.Width - 2 * pad, draws = 0;
            using (var stop = new ManualResetEvent(false))
            {
                // A video or another application presents independently of the island's message pump.
                var producer = new Thread(() =>
                {
                    using (var frame = new Bitmap(size.Width, size.Height))
                    using (var buffer = Graphics.FromImage(frame))
                    using (var surface = Graphics.FromHwnd(window))
                    {
                        var watch = Stopwatch.StartNew();
                        do
                        {
                            int middle = width / 3 + (int)(watch.ElapsedMilliseconds / 4 % (width / 3));
                            buffer.Clear(Color.White);
                            buffer.FillRectangle(Brushes.Black, pad + left, 0, middle - left, size.Height);
                            buffer.FillRectangle(Brushes.Black, pad + right, 0, size.Width - pad - right, size.Height);
                            surface.DrawImageUnscaled(frame, 0, 0);
                            Interlocked.Increment(ref draws);
                        } while (!stop.WaitOne(1));
                    }
                }) { IsBackground = true };
                producer.Start();
                try { MeasureGlassFrames(null, 1, () => Volatile.Read(ref draws)); }
                finally { stop.Set(); producer.Join(); }
            }
        }

        [System.Runtime.InteropServices.DllImport("winmm.dll")]
        private static extern uint timeBeginPeriod(uint period);
        [System.Runtime.InteropServices.DllImport("winmm.dll")]
        private static extern uint timeEndPeriod(uint period);

        private void MeasureGlassFrames(Action moveBackdrop, int sourceInterval, Func<int> independentDraws = null)
        {
            // Only the synthetic producer and test message pump use 1 ms waits.
            // A coarse Windows timer otherwise caps the moving source itself at ~64 Hz.
            bool precise = timeBeginPeriod(1) == 0;
            try { MeasureStripeMotion(moveBackdrop, sourceInterval, independentDraws); }
            finally { if (precise) timeEndPeriod(1); }
        }

        private void MeasureStripeMotion(Action moveBackdrop, int sourceInterval, Func<int> independentDraws)
        {
            int refresh;
            using (var monitor = new DisplayFrameClock())
            {
                string device = Screen.FromControl(this).DeviceName;
                monitor.SelectOutput(device, 0);
                refresh = monitor.RefreshHz;
                Console.WriteLine("Target display {0}: {1} Hz, output clock available: {2}", device, monitor.RefreshHz, monitor.HasOutputClock);
            }
            var times = new List<double>();
            int revision = testGlassChanges, directStart = testWindowSamples;
            PaintEventHandler painted = (s, e) =>
            {
                if (backdrop == null || revision == testGlassChanges || !e.ClipRectangle.Contains(Width / 2, Height / 2)) return;
                revision = testGlassChanges;
                times.Add(clock.Elapsed.TotalMilliseconds);
            };
            Paint += painted;
            var run = Stopwatch.StartNew();
            double nextMove = 0;
            int sources = 0, samples = testGlassSamples, changes = testGlassChanges;
            while (run.ElapsedMilliseconds < 2500)
            {
                if (moveBackdrop != null && run.Elapsed.TotalMilliseconds >= nextMove)
                { moveBackdrop(); sources++; nextMove = run.Elapsed.TotalMilliseconds + sourceInterval; }
                Application.DoEvents();
                Thread.Sleep(1);
            }
            Paint -= painted;
            if (independentDraws != null) sources = independentDraws();
            if (independentDraws != null && refresh >= 120 && sources / run.Elapsed.TotalSeconds <= 120)
                throw new InvalidOperationException("inconclusive high-refresh test: stripe producer did not exceed 120 fps");
            if (times.Count < 5 || !FollowGlassMotion) throw new InvalidOperationException("glass failed to follow moving background");
            var gaps = times.Skip(1).Select((t, i) => t - times[i]).OrderBy(x => x).ToArray();
            Console.WriteLine("Full interval: {0:F1} changed paints/s, {1}/{2} verified window samples",
                times.Count / run.Elapsed.TotalSeconds, testWindowSamples - directStart, testGlassSamples - samples);
            Console.WriteLine("Moving compact, stripe interval {0} ms: {1:F1} source draws/s, {2:F1} samples/s, {3:F1} distinct painted fps, p95 {4:F1} ms, {5:F1} source changes captured/s",
                sourceInterval, sources / run.Elapsed.TotalSeconds,
                (testGlassSamples - samples) / run.Elapsed.TotalSeconds, 1000 / gaps.Average(), gaps[(int)Math.Ceiling(gaps.Length * .95) - 1],
                (testGlassChanges - changes) / run.Elapsed.TotalSeconds);
            if (independentDraws != null && refresh >= 120 && sources / run.Elapsed.TotalSeconds > 120 &&
                testWindowSamples - directStart > (testGlassSamples - samples) / 2 && times.Count / run.Elapsed.TotalSeconds <= 60)
                throw new InvalidOperationException("verified high-refresh background is still limited to 60 changes/s");
        }

        private EventHandler sampleSlide;
        internal double VisibilityInFixture
        {
            get
            {
                return 1 - (double)slidePixels / Height;
            }
        }
        partial void OnFadeSample() { if (sampleSlide != null) sampleSlide(this, EventArgs.Empty); }

        internal void MeasureAppearanceFrames()
        {
            nextRead = long.MaxValue;
            View.ShowTransport = View.DockTop = View.HoverHide = false;
            var samples = new[] { new List<double>(), new List<double>(), new List<double>() };
            int phase = -1;
            double previousValue = 0, previousTime = 0;
            EventHandler sample = (s, e) =>
            {
                if (phase < 0 || phase > 2) return;
                double value = phase == 0 ? BackColor.ToArgb() : VisibilityInFixture;
                if (value == previousValue) return;
                double now = clock.Elapsed.TotalMilliseconds;
                if (previousTime > 0) samples[phase].Add(now - previousTime);
                previousTime = now;
                previousValue = value;
            };
            using (var step = new System.Windows.Forms.Timer { Interval = 480 })
            {
                step.Tick += (s, e) =>
                {
                    phase++;
                    previousTime = 0;
                    if (phase == 0) SetCoverPalette(Color.WhiteSmoke);
                    else if (phase == 1)
                    {
                        // Hold a stationary pointer for the entire slide, even if the user moves the mouse.
                        hoverPointer = () => new Point(Left + Width / 2, Top + Height / 2);
                        shiftHeld = () => false;
                        View.HoverHide = true;
                        RefreshVisibility(hoverPointer());
                    }
                    else if (phase == 2)
                    {
                        if (Visible) throw new InvalidOperationException("hover slide did not finish");
                        View.HoverHide = false;
                        RefreshVisibility(Cursor.Position);
                        SetCoverPalette(Color.Navy);
                    }
                    else
                    {
                        // Glass can still sample for 650 ms after reveal. Its idle cutoff is tested separately.
                        if (!Visible || Opacity < .99 || PaletteAnimating || BackColor != Color.Navy ||
                            NeedsAnimationFrame() || (animationClockRunning && !FollowGlassMotion))
                            throw new InvalidOperationException(string.Format("slide/palette: visible={0}, opacity={1}, palette={2}, color={3}, UI={4}, moving={5}, hiding={6}, step={7}",
                                Visible, Opacity, PaletteAnimating, BackColor, NeedsAnimationFrame(), SlideMoving, SlideHiding, clock.ElapsedMilliseconds));
                        step.Stop();
                        Close();
                    }
                };
                // A continuously updating desktop may never raise Application.Idle.
                BackColorChanged += sample;
                sampleSlide = sample;
                try { step.Start(); Application.Run(this); }
                finally { BackColorChanged -= sample; sampleSlide = null; }
            }
            ReportFrameIntervals("cover color", samples[0]);
            ReportFrameIntervals("slide out", samples[1]);
            ReportFrameIntervals("slide in + cover", samples[2]);
        }

        internal void MeasureLyricFrames(bool secondary)
        {
            if (!animationsAllowed) return;
            nextRead = long.MaxValue;
            View.TwoLines = View.Translation = secondary;
            track = new Playback { Artist = "测试", Title = "双行换句", Duration = 15, Playing = true };
            var rows = Enumerable.Range(0, 7).Select(i => "[00:0" + i + ".00]第" + i + "句");
            var translations = Enumerable.Range(3, 4).Select(i => "[00:0" + i + ".00]译文" + i);
            lyrics = Lyrics.Parse(string.Join("\n", rows), string.Join("\n", translations), null);
            playbackClock.Observe(track, clock.ElapsedMilliseconds);
            var previewGaps = new List<double>();
            var translationGaps = new List<double>();
            Line previous = null;
            double lastPaint = 0;
            Paint += (s, e) =>
            {
                double now = clock.Elapsed.TotalMilliseconds;
                var outgoing = lineTransition.Outgoing;
                if (!e.ClipRectangle.Contains(TextColumn.Left + TextColumn.Width / 2, TextColumn.Height / 2)) return;
                if (outgoing == null || lineTransition.Progress(clock.ElapsedMilliseconds) >= 1) return;
                if (outgoing == previous)
                    (lineTransition.PromotePreview ? previewGaps : translationGaps).Add(now - lastPaint);
                previous = outgoing;
                lastPaint = now;
            };
            using (var deadline = new System.Windows.Forms.Timer { Interval = 6800 })
            {
                deadline.Tick += (s, e) => { deadline.Stop(); Close(); };
                deadline.Start();
                Application.Run(this);
            }
            if (!secondary) ReportFrameIntervals("compact single line", translationGaps);
            else
            {
                ReportFrameIntervals("lyric preview", previewGaps);
                ReportFrameIntervals("lyric translation", translationGaps);
            }
        }

        private static void ReportFrameIntervals(string mode, List<double> gaps)
        {
            if (gaps.Count < 3) throw new InvalidOperationException("Missing transition samples: " + mode);
            gaps.Sort();
            Console.WriteLine("{0}: {1} intervals, {2:F1} fps, p95 {3:F2} ms", mode, gaps.Count,
                1000 / gaps.Average(), gaps[(int)Math.Ceiling(gaps.Count * .95) - 1]);
        }

        internal void MeasureNoticeFrames()
        {
            nextRead = long.MaxValue;
            // Measure only animation on this disposable form, independent of Windows quiet mode or WeChat visibility.
            nextQuietCheck = long.MaxValue;
            if (!animationsAllowed || SystemInformation.HighContrast)
                throw new InvalidOperationException("Frame measurement needs Windows animations enabled.");
            var times = new List<double>();
            var exitTimes = new List<double>();
            var watch = new Stopwatch();
            Paint += (s, e) =>
            {
                if (!e.ClipRectangle.Contains(Width / 2, Height / 2)) return;
                if (watch.IsRunning && notice.Active && watch.ElapsedMilliseconds < NoticeMotionMs)
                    times.Add(watch.Elapsed.TotalMilliseconds);
                if (noticeExitStart.HasValue) exitTimes.Add(clock.Elapsed.TotalMilliseconds);
            };
            using (var step = new System.Windows.Forms.Timer { Interval = 350 })
            {
                int runs = 0;
                step.Tick += (s, e) =>
                {
                    if (exitTimes.Count > 0)
                    {
                        if (watch.IsRunning)
                            throw new InvalidOperationException("Notice exited before the scheduled animation check at " +
                                watch.ElapsedMilliseconds + " ms");
                        if (notice.Active) throw new InvalidOperationException("exit did not finish on the animation clock");
                        ReportFrameIntervals("notice exit", exitTimes.Skip(1).Select((t,i) => t - exitTimes[i]).ToList());
                        exitTimes.Clear();
                        if (runs == 3) { step.Stop(); Close(); return; }
                    }
                    if (watch.IsRunning && watch.ElapsedMilliseconds < NoticeMotionMs) return;
                    if (watch.IsRunning)
                    {
                        watch.Stop();
                        if (times.Count < 2) throw new InvalidOperationException("No active notice paint samples.");
                        var gaps = times.Skip(1).Select((t, i) => t - times[i]).OrderBy(t => t).ToArray();
                        Console.WriteLine("run {0}: {1} paints, {2:F1} fps, p95 interval {3:F2} ms, longest {4:F2} ms", ++runs, times.Count,
                            1000 / gaps.Average(), gaps[(int)Math.Ceiling(gaps.Length * .95) - 1], gaps.Last());
                        BeginNoticeExit();
                        if (!noticeExitStart.HasValue) throw new InvalidOperationException("exit did not start");
                        exitTimes.Add(clock.Elapsed.TotalMilliseconds);
                        return;
                    }
                    times.Clear();
                    Console.WriteLine("Notice benchmark: synthetic taskbar card (demo)");
                    watch.Restart();
                    PresentNotice(null, null, true, true);
                    if (!notice.Active || !notice.IsDemo) throw new InvalidOperationException("Synthetic notice did not start.");
                };
                step.Start();
                Application.Run(this);
            }
        }

        internal void CheckProgressAndFont()
        {
            View.Family = "Arial";
            View.FontSize = 20;
            View.Italic = true;
            View.Bold = false;
            ApplyAppearance(false);
            if (lyricFont.FontFamily.Name != View.Family || !lyricFont.Italic || lyricFont.Bold ||
                Math.Abs(lyricFont.SizeInPoints - 20) > .01 || TextColumn.Height < lyricFont.Height)
                throw new InvalidOperationException("compact font selection or layout");
            track = new Playback { Title = "First", Artist = "Test", Duration = 200, Position = 40, Playing = true };
            playbackClock.Observe(track, clock.ElapsedMilliseconds - 10000);
            UpdateText();
            var bar = ProgressBounds;
            if (Math.Abs(progressPixels - bar.Width * .25) > 1) throw new InvalidOperationException("playing progress");
            track = new Playback { Title = "First", Artist = "Test", Duration = 200, Position = 120, Playing = false };
            playbackClock.Observe(track, clock.ElapsedMilliseconds - 10000);
            UpdateText();
            if (Math.Abs(progressPixels - bar.Width * .6) > 1) throw new InvalidOperationException("paused seek progress");
            using (var frame = new Bitmap(Width, Height))
            {
                DrawToBitmap(frame, ClientRectangle);
                int y = bar.Top + bar.Height / 2;
                if (frame.GetPixel(bar.Left, y).ToArgb() == frame.GetPixel(bar.Right, y).ToArgb() ||
                    elapsedSeconds != 120 || TimeLabel(totalSeconds - elapsedSeconds) != "1:20")
                    throw new InvalidOperationException("timeline time or played/unplayed ticks");
            }
            track = new Playback { Title = "Next", Artist = "Test", Duration = 180 };
            playbackClock.Observe(track, clock.ElapsedMilliseconds);
            UpdateText();
            if (progressPixels != 0) throw new InvalidOperationException("next track resets progress");
            track.Duration = 0;
            UpdateText();
            if (progressPixels >= 0) throw new InvalidOperationException("unknown duration hides progress");
        }

        internal void CheckLongLyrics()
        {
            string first = "等最后一班列车开过，";
            string middle = "我们沿着河岸慢慢走回家，";
            string tail = "等远处的灯光落在水面上。";
            string sentence = first + middle + first + tail + middle + tail;
            lyrics = Lyrics.Parse("[00:02.00]<00:02.00>" + first + middle + first +
                "<00:11.00>" + tail + middle + "<00:15.00>" + tail + "\n[00:22.00]下一句");
            track = new Playback { Artist = "Test", Title = "Long lyric", Duration = 30, Position = 16 };
            playbackClock.Observe(track, clock.ElapsedMilliseconds);
            ApplyAppearance(false);
            UpdateText();
            var layout = lyricLayout;
            int row = lyricRow;
            if (row <= 0 || layout.Rows[row].Start < first.Length || lastLine != sentence)
                throw new InvalidOperationException("timed long lyric must display its later phrase");
            compactReveal = 1;
            UpdateText();
            if (lyricLayout != layout || lyricRow != row) throw new InvalidOperationException("Shift reflow lost active phrase");
            using (var frame = new Bitmap(Width, Height)) DrawToBitmap(frame, ClientRectangle);
            track.Position = 2;
            playbackClock.Observe(track, clock.ElapsedMilliseconds);
            UpdateText();
            if (lyricRow != 0) throw new InvalidOperationException("backward seek must restore the opening phrase");
            track.Position = 16;
            playbackClock.Observe(track, clock.ElapsedMilliseconds);
            UpdateText();
            if (lyricRow != row) throw new InvalidOperationException("paused forward seek must restore current phrase");
            lyrics = Lyrics.Parse("[00:02.00]" + sentence + "\n[00:22.00]Next");
            ApplyAppearance(false);
            if (lyricLayout.RowsPerPage != 1 || lyricLayout.Rows.Count <= 2 || lyricRow <= 0 ||
                lyricLayout.PageAt(21.99, 2, 22) != lyricLayout.Rows.Count - 1)
                throw new InvalidOperationException("untimed lyric must advance through each phrase before the next line");
            using (var frame = new Bitmap(Width, Height)) DrawToBitmap(frame, ClientRectangle);
            foreach (string body in new[] { sentence, "<span begin='2s' end='5s'>" + sentence + "</span>" })
            {
                lyrics = Lyrics.ParseTtml("<tt><body><p begin='2s' end='5s'>" + body +
                    "</p><p begin='22s'>Next</p></body></tt>");
                track.Position = 4.99;
                playbackClock.Observe(track, clock.ElapsedMilliseconds);
                UpdateText();
                if (lyricLayout.Rows.Count <= 2 || lyricRow != lyricLayout.Rows.Count - 1)
                    throw new InvalidOperationException("TTML must show the last page before an instrumental break");
                track.Position = 5;
                playbackClock.Observe(track, clock.ElapsedMilliseconds);
                UpdateText();
                if (lastLine != "♪" || lyricLayout != null) throw new InvalidOperationException("TTML instrumental break");
            }
            using (var g = CreateGraphics())
            {
                var en = new LyricLayout(g, new Line { Text = "Under the willow tree we waited for the morning light" },
                    lyricFont, smallLyricFont, (int)Math.Ceiling(g.MeasureString("Under the willow", lyricFont).Width), 1);
                for (int i = 1; i < en.Rows.Count; i++)
                    if (en.Line.Text[en.Rows[i].Start - 1] != ' ') throw new InvalidOperationException("English word was split");
                var small = new Line { Text = "Almost fits in a single row" };
                var fitted = new LyricLayout(g, small, lyricFont, smallLyricFont, (int)Math.Ceiling(g.MeasureString(small.Text, smallLyricFont).Width), 1);
                if (fitted.Rows.Count != 1 || !fitted.Smaller) throw new InvalidOperationException("slight overflow should use the smaller font");
            }
        }

        internal void HoldShiftInFixture() { shiftHeld = () => true; }

        internal void SettleTransportInFixture()
        {
            compactRevealStarted = clock.Elapsed.TotalMilliseconds - 200;
            AdvanceCompactControls();
        }

        private void CheckTransportHover(Form behind, Button backgroundButton)
        {
            bool shift = false;
            shiftHeld = () => shift;
            int calls = 0, direction = 0;
            bool requestedPlay = false;
            sendTransport = (d, play) =>
            {
                direction = d;
                requestedPlay = play;
                Interlocked.Increment(ref calls);
                return System.Threading.Tasks.Task.FromResult(true);
            };
            double now = 3000;
            ApplyAppearance(false);
            behind.Bounds = Bounds;
            var lyricsPoint = PointToScreen(new Point(Width / 2, TextColumn.Height / 2));
            var coverPoint = PointToScreen(new Point(CoverBounds.Left + CoverBounds.Width / 2, CoverBounds.Top + CoverBounds.Height / 2));
            var scalePoint = PointToScreen(new Point(Width / 2, ProgressBounds.Top + ProgressBounds.Height / 2));
            foreach (var point in new[] { lyricsPoint, coverPoint, scalePoint })
            {
                shift = false;
                RefreshVisibility(point, now += 300, false);
                RefreshVisibility(point, now += 300, false);
                if (Visible) throw new InvalidOperationException("plain island hover must finish hiding");
                shift = true;
                RefreshVisibility(point, now += 300, false);
                RefreshVisibility(point, now += 300, false);
                if (!Visible || passMouse || !previous.Visible || !nextSong.Visible || !compactControlsOpen)
                    throw new InvalidOperationException("Shift must expose transport from anywhere on the hidden island");
                RefreshVisibility(lyricsPoint, now += 300, false);
                if (passMouse || !compactControlsOpen) throw new InvalidOperationException("crossing lyrics must keep controls open");
                shift = false;
                RefreshVisibility(lyricsPoint, now += 300, false);
                if (WindowFromPoint(lyricsPoint) != backgroundButton.Handle || compactControlsOpen)
                    throw new InvalidOperationException("releasing Shift over lyrics must pass hits through during slide");
            }
            foreach (var control in new[] { previous, transport, transport, nextSong })
            {
                var point = PointToScreen(new Point(control.Left + control.Width / 2, control.Top + control.Height / 2));
                shift = false;
                RefreshVisibility(point, now += 300, false);
                if (WindowFromPoint(point) != backgroundButton.Handle)
                    throw new InvalidOperationException(string.Format("plain transport hover must pass hits to background, calls={0}, local={1}, offset={2}, visible={3}, moving={4}, hiding={5}, pass={6}, point in background={7}",
                        calls, PointToClient(point), slidePixels, Visible, SlideMoving, SlideHiding, passMouse, behind.Bounds.Contains(point)));
                RefreshVisibility(point, now += 300, false);
                if (Visible) throw new InvalidOperationException("plain transport hover must hide the island");
                shift = true;
                RefreshVisibility(point, now += 300, false);
                RefreshVisibility(point, now += 300, false);
                if (WindowFromPoint(point) != control.Handle) throw new InvalidOperationException("stationary Shift must reveal the selected transport button");
                // Check reachability at 300 ms, then finish the 340 ms synthetic clock before
                // pumping the real display clock in the asynchronous click below.
                RefreshVisibility(point, now += 40, false);
                if (SlideMoving || WindowFromPoint(point) != control.Handle)
                    throw new InvalidOperationException("Shift lost its button on landing");
                int before = calls;
                shift = false;
                control.PerformClick();
                if (sendingControl) throw new InvalidOperationException("release before click must suppress media command");
                shift = true;
                control.PerformClick();
                var wait = Stopwatch.StartNew();
                while (sendingControl && wait.ElapsedMilliseconds < 2500) { Application.DoEvents(); Thread.Sleep(5); }
                if (sendingControl || calls != before + 1 || direction != (control == previous ? -1 : control == nextSong ? 1 : 0))
                    throw new InvalidOperationException("Shift click must send the selected command once");
                if (control == transport)
                {
                    if (requestedPlay == track.Playing) throw new InvalidOperationException("incorrect play or pause request");
                    track.Playing = requestedPlay;
                    RefreshTransport();
                }
            }
            ApplyAppearance(false);
        }

        internal void CheckScrubbing()
        {
            View.Glass = false; // Synthetic seek and hit-test timestamps run without a desktop capture loop.
            var song = new Playback { Title = "Phone fixture", Artist = "Test", Duration = 200, Position = 20 };
            int sessionCalls = 0, sliderCalls = 0, received = -1;
            bool acceptSession = false;
            seekPlayer = (item, seconds, token) =>
            {
                Interlocked.Increment(ref sessionCalls);
                return System.Threading.Tasks.Task.FromResult(acceptSession);
            };
            seekSlider = (item, seconds, token) =>
            {
                received = item == song ? seconds : -1;
                Interlocked.Increment(ref sliderCalls);
                return true;
            };
            track = song;
            playbackClock.Observe(track, clock.ElapsedMilliseconds);
            View.HideFullscreen = View.HidePaused = false;
            nextRead = long.MaxValue;
            Show();
            Application.DoEvents();
            timer.Stop();
            var bar = ProgressBounds;
            Func<int, MouseEventArgs> mouse = x => new MouseEventArgs(MouseButtons.Left, 1, x, bar.Top + bar.Height / 2, 0);
            var target = mouse(bar.Left + 3 * bar.Width / 4);
            bool shift = false;
            shiftHeld = () => shift;
            View.HoverHide = true;
            Location = new Point(Screen.FromControl(this).WorkingArea.Left + 100, Screen.FromControl(this).WorkingArea.Top + 160);
            var screenPoint = PointToScreen(target.Location);
            using (var behind = new Form { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, Bounds = Bounds, TopMost = true })
            using (var button = new Button { Dock = DockStyle.Fill })
            {
                behind.Controls.Add(button);
                behind.Show();
                SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x13);
                RefreshVisibility(new Point(Right + 12, Top), 1000, false);
                RefreshVisibility(new Point(Right + 12, Top), 1400, false);
                if (WindowFromPoint(screenPoint) != Handle) throw new InvalidOperationException("scale starts above test button");
                RefreshVisibility(screenPoint, 1500, false);
                if (WindowFromPoint(screenPoint) != button.Handle) throw new InvalidOperationException("scale must pass hits to underlying button during slide");
                OnMouseDown(target);
                if (scrubTrack != null || dragging) throw new InvalidOperationException("ordinary click must not grab the scale");
                RefreshVisibility(screenPoint, 1800, false);
                if (Visible) throw new InvalidOperationException("scale must hide on plain hover");
                shift = true;
                RefreshVisibility(screenPoint, 1900, false);
                RefreshVisibility(screenPoint, 2150, false);
                if (!Visible || WindowFromPoint(screenPoint) != Handle) throw new InvalidOperationException("Shift must reveal the scale under a stationary pointer");
                OnMouseDown(target);
                shift = false;
                RefreshVisibility(screenPoint, 2200, false);
                if (scrubTrack != song || passMouse) throw new InvalidOperationException("releasing Shift must preserve an active drag");
                RefreshVisibility(screenPoint, 2240, false);
                if (SlideMoving || slidePixels != 0 || !Capture || scrubTrack != song || passMouse)
                    throw new InvalidOperationException("The island must finish landing while the dial is captured");
                CancelScrub();
                RefreshVisibility(screenPoint, 2250, false);
                if (!passMouse) throw new InvalidOperationException("scale must release hits after drag");
                CheckTransportHover(behind, button);
            }
            View.HoverHide = false;
            RefreshVisibility(screenPoint, 2600, false);
            RefreshVisibility(screenPoint, 2850, false);
            var originalBounds = Bounds;
            OnMouseDown(mouse(bar.Left));
            OnMouseMove(mouse(bar.Right + 20));
            if (elapsedSeconds != 200 || sessionCalls != 0 || sliderCalls != 0 || Bounds != originalBounds)
                throw new InvalidOperationException("drag must clamp and preview without sending");
            OnMouseUp(target);
            WaitForSeekReply();
            if (sessionCalls != 1 || sliderCalls != 1 || Math.Abs(received - 150) > 1 || pendingSeek != song || song.Playing)
                throw new InvalidOperationException("release must seek the paused recording via fallback");
            ObserveSeek(song);
            if (pendingSeek == null || elapsedSeconds != received)
                throw new InvalidOperationException("stale readback must not snap the dial back");
            var reply = new Playback { Title = song.Title, Artist = song.Artist, Duration = 200, Position = received };
            ObserveSeek(reply);
            playbackClock.Observe(reply, clock.ElapsedMilliseconds);
            if (pendingSeek != null) throw new InvalidOperationException("matching readback must finish seek");
            OnMouseDown(target);
            ObserveSeek(new Playback { Title = "Another track" });
            OnMouseUp(target);
            if (sessionCalls != 1 || sliderCalls != 1 || pendingSeek != null || scrubTrack != null)
                throw new InvalidOperationException("track change during drag must cancel seek");
            acceptSession = true;
            OnMouseDown(target);
            OnMouseUp(target);
            WaitForSeekReply();
            if (sessionCalls != 2 || sliderCalls != 1) throw new InvalidOperationException("accepted seek must wait for readback");
            confirmSeekBy = clock.ElapsedMilliseconds - 1;
            CheckSeekConfirmation();
            WaitForSeekReply();
            if (sliderCalls != 2) throw new InvalidOperationException("missing readback must try the desktop slider once");
            reply.Playing = true;
            reply.Position += 3;
            ObserveSeek(reply);
            if (pendingSeek != null) throw new InvalidOperationException("playing readback must allow elapsed time");
        }

        private void WaitForSeekReply()
        {
            var watch = Stopwatch.StartNew();
            while (confirmSeekBy == 0 && watch.ElapsedMilliseconds < 2500)
            {
                Application.DoEvents();
                Thread.Sleep(5);
            }
            if (confirmSeekBy == 0) throw new InvalidOperationException("mock seek response timed out");
        }

        internal void CheckLyricsDuringWeChat()
        {
            track = new Playback { Artist = "Artist", Title = "Song", Duration = 30, Playing = true, Position = 2 };
            lyrics = Lyrics.Parse("[00:01.00]Before\n[00:07.00]After");
            playbackClock.Observe(track, clock.ElapsedMilliseconds);
            UpdateText();
            if (lastLine != "Before") throw new InvalidOperationException("fixture starts on first lyric");
            PresentNotice(null, null, false, true);
            CheckNoticeFrames();
            BeginNoticeExit();
            track.Position = 10;
            playbackClock.Observe(track, clock.ElapsedMilliseconds);
            UpdateText();
            if (lastLine != "After") throw new InvalidOperationException("playback advances during exit");
            if (noticeExitStart.HasValue)
            {
                exitCardAge = NoticeMotionMs;
                if (NoticeExitEdge(0) != Width || NoticeExitEdge(110) != Width / 2f || NoticeExitEdge(220) != 0)
                    throw new InvalidOperationException("green retracts from right to left over 220 milliseconds");
                PresentNotice(null, null, false, true);
                if (noticeExitStart.HasValue || !notice.Active) throw new InvalidOperationException("new notice supersedes exit");
            }
            ClearNotice();
            if (notice.Active || lastLine != "After") throw new InvalidOperationException("dismissal reveals current lyric");
        }

        private void CheckNoticeFrames()
        {
            using (var frame = new Bitmap(Width, Height))
            using (var g = Graphics.FromImage(frame))
            {
                g.Clear(Color.Magenta);
                int x = Width * 3 / 4, y = Height / 2;
                PaintNotice(g, 0);
                if (frame.GetPixel(x, y).ToArgb() != Color.Magenta.ToArgb())
                    throw new InvalidOperationException("notice entrance starts on the left");
                PaintNotice(g, NoticeMotionMs);
                if (frame.GetPixel(x, y).ToArgb() == Color.Magenta.ToArgb())
                    throw new InvalidOperationException("resting card covers the island");
                bool saved = animationsAllowed;
                animationsAllowed = false;
                try
                {
                    UpdateAnimationClock();
                    if (NoticeAnimationAge() != NoticeMotionMs || animationClockRunning)
                        throw new InvalidOperationException("reduced motion shows a static card");
                }
                finally { animationsAllowed = saved; }
            }
        }
    }

    internal static class TimingCheck
    {
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern IntPtr WindowFromPoint(Point point);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();
        private static Playback Track(int pos, bool playing)
        {
            return new Playback
            {
                Title = "Test",
                Artist = "Artist",
                LeadArtist = "Artist",
                Duration = 60,
                Position = pos,
                Playing = playing
            };
        }

        private static void Check(bool pass, string label)
        {
            if (!pass)
            {
                Console.Error.WriteLine("Failed: " + label);
                throw new InvalidOperationException(label);
            }
        }

        [STAThread]
        public static void Main(string[] args)
        {
            try { RunChecks(args); }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex.GetType().Name + ": " + ex.Message);
                Console.Error.WriteLine(ex.StackTrace);
                Environment.ExitCode = 1;
            }
        }

        private sealed class Preview : IProgress<Edition>
        {
            internal Edition First;
            public void Report(Edition value) { First = value; }
        }

        private static void CheckLyricsPipeline()
        {
            var song = Track(15, true);
            var fallback = new SessionFallback();
            var bar = Track(3, true);
            bar.Title = "Next";
            Func<Playback> read = () => bar;
            Check(fallback.Resolve(song, 0, read) == song, "fresh system session");
            Check(fallback.Resolve(song, 6100, read) == song && fallback.Resolve(song, 7300, read) == song,
                "frozen minimized panel must not replace session");
            bar = Track(5, true);
            bar.Title = "Next";
            Check(fallback.Resolve(song, 8500, read) == bar, "advancing desktop track supersedes frozen timeline");
            var fresh = Track(9, true);
            fresh.Title = "Third";
            Check(fallback.Resolve(fresh, 8800, read) == fresh, "fresh system song clears bar override");
            fallback.Reset();
            Check(fallback.Resolve(song, 9000, read) == song, "reset desktop override on restore");
            bar = Track(40, true);
            Check(fallback.Resolve(song, 15500, read) == song, "do not trust a single seek reading");
            bar = Track(42, true);
            Check(fallback.Resolve(song, 17000, read) == bar, "advancing desktop seek corrects stale position");
            var advanced = Track(44, true);
            advanced.TimelineUpdated = DateTimeOffset.UtcNow;
            Check(fallback.Resolve(advanced, 18000, read) == advanced, "refreshed timeline reclaims same song");

            var candidate = new Edition { Title = song.Title, Artist = song.Artist, Duration = song.Duration,
                Lrc = "[00:00]Example", Source = "LRCLIB" };
            var blank = new Edition { Title = song.Title, Artist = song.Artist, Duration = song.Duration,
                Lrc = "[00:01] \n[00:02]\u200b", Source = "LRCLIB" };
            Check(blank.Decode().Count == 0, "empty timestamps must not count as lyrics");
            var pause = Lyrics.Parse("[00:00]A\n[00:03]\n[00:06]B");
            Check(pause.Count == 3 && pause.At(4) == "" && pause.At(6) == "B", "retain instrumental gaps between vocal lines");
            var valid = new Edition { Title = song.Title, Artist = song.Artist, Duration = song.Duration,
                Lrc = "[00:00]Valid", Source = "网易云" };
            var earlyChoice = new Preview();
            var filtered = Catalog.Collect(song, song.Title, false, false, CancellationToken.None, earlyChoice,
                Task.FromResult(new List<Edition> { blank }), Task.FromResult(new List<Edition> { valid })).GetAwaiter().GetResult();
            Check(filtered.Items.Single() == valid && earlyChoice.First == valid && filtered.LrStatus == "未匹配",
                "blank source cannot win preview, ranking or provider status");
            var ready = Task.FromResult(new List<Edition> { candidate });
            var slow = new TaskCompletionSource<List<Edition>>();
            var preview = new Preview();
            var search = Catalog.Collect(song, song.Title, false, true, CancellationToken.None, preview, ready, slow.Task);
            Check(preview.First == candidate && !search.IsCompleted, "preview before second source returns");
            slow.SetException(new IOException("Temporary error"));
            var result = search.GetAwaiter().GetResult();
            Check(result.Items.Single() == candidate && result.Failures == 1, "second provider failure preserves first match");
            Check(result.LrStatus == "已匹配" && result.NeteaseStatus == "查询失败", "report individual sources");
            using (var cancelled = new CancellationTokenSource())
            {
                var late = new TaskCompletionSource<List<Edition>>();
                var pending = Catalog.Collect(song, song.Title, false, false, cancelled.Token, null, ready, late.Task);
                cancelled.Cancel();
                late.SetResult(new List<Edition> { candidate });
                try { pending.GetAwaiter().GetResult(); throw new InvalidOperationException("Late result after skip"); }
                catch (OperationCanceledException) { }
            }

            var folder = Path.Combine(Path.GetTempPath(), "StillLyricsCache-" + Guid.NewGuid().ToString("N"));
            try
            {
                var cache = new LyricCache(folder);
                cache.Write(song, blank);
                Check(!Directory.Exists(folder) || !Directory.GetFiles(folder).Any(), "empty lyrics are never cached");
                song.Album = "First";
                cache.Write(song, candidate);
                string legacy = Directory.GetFiles(folder, "*.json", SearchOption.AllDirectories).Single();
                File.WriteAllText(legacy, File.ReadAllText(legacy).Replace("Example", " "));
                Check(cache.Read(song) == null && !File.Exists(legacy), "discard legacy timestamp-only cache");
                cache.Write(song, candidate);
                var reopened = new LyricCache(folder);
                Check(reopened.Read(song).Decode().At(2) == "Example", "cache survives restart and atomic update");
                var coordinator = new LyricsCoordinator(folder);
                CatalogResult restoredLyrics = null;
                coordinator.Load(song, false, true, false, false, null, r => restoredLyrics = r).GetAwaiter().GetResult();
                Check(coordinator.Origin == "磁盘缓存" && restoredLyrics.Items[0].Lrc == candidate.Lrc, "coordinator restores disk version");
                coordinator.Load(song, false, true, false, false, null, r => restoredLyrics = r).GetAwaiter().GetResult();
                Check(coordinator.Origin == "内存缓存" && !coordinator.Busy, "coordinator reuses memory");
                cache.Write(song, candidate);
                var otherAlbum = Track(15, true);
                otherAlbum.Album = "Second";
                Check(!song.SameRecording(otherAlbum) && cache.Read(otherAlbum) == null &&
                    cache.Read(song) != null && song.SameRecording(Track(15, true)), "known album conflict bypasses cache without erasing it");
                song.Album = null;
                Check(reopened.Read(fresh) == null, "different title cannot share cached lyrics");
                var longer = Track(1, true);
                longer.Duration += 10;
                Check(reopened.Read(longer) == null, "reject wrong recording duration");
                string file = Directory.GetFiles(folder, "*.json", SearchOption.AllDirectories).Single();
                File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddDays(-31));
                Check(reopened.Read(song) != null, "offline lyrics must survive more than 30 days");
                File.WriteAllText(file, "{");
                Check(reopened.Read(song) == null, "ignore damaged cache");
                string path = Path.Combine(folder, "settings.json");
                var settings = new Library();
                settings.View.Zoom = 120;
                settings.Choice(song, true).Pinned = candidate;
                settings.Save(path);
                settings.View.Zoom = 135;
                settings.Save(path);
                File.WriteAllText(path, "{\"View\":");
                var restored = Library.Load(path);
                Check(restored.View.Zoom == 120 && restored.Choice(song, false).Pinned.Lrc == candidate.Lrc &&
                    Library.Load(path).View.Zoom == 120, "restore and repair using previous valid settings");
                Check(Directory.GetFiles(folder, "*.damaged-*").Length == 1, "preserve damaged input");
                File.WriteAllText(path + ".bak", "{");
                File.WriteAllText(path, "null");
                Check(Library.Load(path).View.Zoom == 100 && Library.Load(path).Songs.Count == 0, "both invalid fall back to defaults");
            }
            finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }

            var featured = Track(10, true);
            featured.Title = "Test (feat. B)";
            var wrong = new Edition { Title = "Test (feat. C)", Artist = song.Artist, Duration = song.Duration };
            Check(!Catalog.Rank(new[] { wrong }, featured, featured.Title).Any(), "different featured artist excluded");
            wrong.Title = "Test (with B)";
            Check(Catalog.Rank(new[] { wrong }, featured, featured.Title).Any(), "equivalent guest credit");
            var library = new Library();
            var duet = Track(1, true);
            duet.Artist += "、B";
            library.Choice(duet, true).Pinned = candidate;
            Check(library.Choice(song, false).Pinned == candidate, "restore unique pin when session drops a guest");
            duet.Artist = song.Artist + "、C";
            library.Choice(duet, true).Pinned = wrong;
            Check(library.Choice(song, false) == null, "ambiguous guests cannot share a pin");
            Check(Lyrics.Parse("[ar:Artist]", null, "[2000,1000](2000,1000,0)Hello").At(3) == "Hello",
                "metadata-only LRC must not suppress timed YRC");
        }

        private static void RunChecks(string[] args)
        {
            // Match Program.Main: flat button focus painting depends on visual styles.
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            NoticeRegression.Run();
            PlaybackRegression.Run();
            ListeningTrackerRegression.Run();
            ListeningStoreRegression.Run();
            SpotifyHistoryRegression.Run();
            ListeningRegression.Run();
            ParsingRegression.Run();
            CatalogRegression.Run();
            CommunityRegression.Run();
            TtmlRegression.Run();
            TtmlImportRegression.Run();
            TtmlCatalogRegression.Run();
            ParallelCatalogRegression.Run();
            SpotifyIdRegression.Run();
            VoiceRegression.Run();
            SpringRegression.Run();
            Console.WriteLine("Spring poses, 180/340 ms timing, reduced motion and 1000 reversals passed.");
            Console.WriteLine("TTML import, persistence and catalog checks passed.");
            Console.WriteLine("Offline notice, playback, parsing and catalog regressions passed.");
            CheckLyricsPipeline();
            OfflineLibraryRegression.Run();
            if (args.Contains("--frames"))
            {
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
                var frameSettings = new Library();
                // Present the synthetic card explicitly, without accepting unrelated taskbar flashes.
                frameSettings.View.WeChatAlerts = false;
                frameSettings.View.HoverHide = frameSettings.View.HideFullscreen = false;
                using (var island = new Island(frameSettings, Path.Combine(Path.GetTempPath(), "StillLyricsFrameCheck.json")))
                    island.MeasureNoticeFrames();
                using (var island = new Island(frameSettings, Path.Combine(Path.GetTempPath(), "StillLyricsFrameCheck.json")))
                    island.MeasureLyricFrames(true);
                using (var island = new Island(frameSettings, Path.Combine(Path.GetTempPath(), "StillLyricsFrameCheck.json")))
                    island.MeasureAppearanceFrames();
            }
            CheckAppearance();
            CheckWeChat();
            var metadata = Track(14, true);
            Check(SpotifyLiveLyrics.MatchesCredits(new[] { metadata.Title, metadata.LeadArtist }, metadata)
                && !SpotifyLiveLyrics.MatchesCredits(new[] { "previous song", metadata.LeadArtist }, metadata), "Spotify panel must belong to the current recording");
            Check(SpotifyLiveLyrics.IsCurrentRow("J4_kkGYm5hjbZlztykxr SOT5gG00YqnGQ4uR7PwQ")
                && !SpotifyLiveLyrics.IsCurrentRow("J4_kkGYm5hjbZlztykxr y45YX8smwP4lW13IQulz"), "Spotify active and inactive row distinction");
            var clock = new PlaybackClock();
            clock.Observe(Track(12, true), 1000);
            clock.Observe(Track(12, true), 6000);
            Check(clock.Position(7000) == 18, "stale Connect reading");
            clock.Observe(Track(21, false), 8000);
            Check(clock.Position(16000) == 21, "pause");
            clock.Observe(Track(6, true), 17000);
            Check(clock.Position(18000) == 7, "seek and resume");
            Check(clock.Position(100000) == 60, "track end clamp");
            Check(clock.WaitingForTrack(100000), "old recording remains after expected end");
            var nextTrack = Track(1, true);
            nextTrack.Title = "Next";
            clock.Observe(nextTrack, 100100);
            Check(!clock.WaitingForTrack(100100) && clock.Position(101100) == 2, "new system track resumes timing");
            clock.Observe(Track(60, false), 102000);
            Check(!clock.WaitingForTrack(180000), "paused at end is not a pending track");
            var outage = new CatalogResult { Failures = 1 };
            Check(outage.NextRetrySeconds(0) == 5 && outage.NextRetrySeconds(5) == 10 && outage.NextRetrySeconds(40) == 60
                && outage.NextRetrySeconds(60) == 60, "provider retry backoff");
            outage.Instrumental = true;
            Check(outage.NextRetrySeconds(0) == 0, "confirmed instrumental stops retry");
            outage.Instrumental = false;
            outage.Items.Add(new Edition());
            Check(outage.NextRetrySeconds(10) == 0, "usable result stops retry even if another provider failed");
            var lyrics = Lyrics.Parse("[offset:100]\n[00:02.50][00:10.0]First\n[00:04.20]\n[00:06.000]Second");
            Check(lyrics.At(1) == "", "intro");
            Check(lyrics.At(2.45) == "First", "offset");
            Check(lyrics.At(5) == "", "instrumental gap");
            Check(lyrics.At(6) == "Second" && lyrics.At(11) == "First", "seek and repeated tag");
            var shifted = Track(12, true);
            shifted.Duration += 1;
            Check(shifted.SameRecording(Track(12, true)), "duration jitter");
            shifted.Duration += 40;
            Check(!shifted.SameRecording(Track(12, true)), "different recording length");
            var enhanced = Lyrics.Parse("[offset:100]\n[00:02.00]<00:02.00>你<00:02.60>好\n[00:03.00]再见", "[00:01.90]hello", null);
            string next;
            var line = enhanced.Current(2.3, out next);
            Check(next == "再见" && line.Translation == "hello" && line.Highlight(2.3) == 1 && line.Highlight(2.51) == 2, "word timing, translation, next line");
            var yrc = Lyrics.Parse("", null, "[1000,1000](1000,500,0)长(1500,500,0)句");
            Check(yrc.Current(1.2, out next).Highlight(1.2) == 1 && yrc.At(2) == "长句", "imported YRC");
            Check(!lyrics.HasWords, "line-only lyrics have no fabricated word timings");
            var sample = new Playback
            {
                Title = "一点",
                Artist = "Muyoi、Pezzi",
                LeadArtist = "Muyoi",
                Duration = 195
            };
            var editions = new[]
            {
                new Edition
                {
                    Artist = "Muyoi、Pezzi",
                    Title = "一点",
                    Duration = 200.655
                },
                new Edition
                {
                    Artist = "Muyoi & Pezzi",
                    Title = "一点",
                    Duration = 199
                },
                new Edition
                {
                    Artist = "Muyoi",
                    Title = "一点 (Live)",
                    Duration = 195
                }
            };
            var ranked = Catalog.Rank(editions, sample, sample.Title).ToList();
            var queries = new List<string>();
            Func<string, string, System.Threading.Tasks.Task<List<Edition>>> miss = (title, artist) =>
            {
                queries.Add(title + "/" + artist);
                return System.Threading.Tasks.Task.FromResult(new List<Edition>());
            };
            Catalog.SearchSpellings("手寫的過去", "周杰倫", CancellationToken.None, miss).GetAwaiter().GetResult();
            Check(queries.SequenceEqual(new[] { "手写的过去/周杰伦", "手寫的過去/周杰倫" }), "query simplified first then retry original spelling");
            queries.Clear();
            Catalog.SearchSpellings("手写的过去", "周杰伦", CancellationToken.None, miss).GetAwaiter().GetResult();
            Check(queries.Count == 1, "identical spellings queried once");
            queries.Clear();
            Catalog.SearchSpellings("說好不哭", "周杰倫", CancellationToken.None, (title, artist) =>
            {
                queries.Add(title + "/" + artist);
                return System.Threading.Tasks.Task.FromResult(new List<Edition> { new Edition { Lrc = "[00:01]test" } });
            }).GetAwaiter().GetResult();
            Check(queries.SequenceEqual(new[] { "说好不哭/周杰伦" }), "simplified hit skips the fallback lookup");
            Check(ranked.Count == 2 && ranked[0].Duration == 199, "both sources compared and live version excluded");
            var freedom = new Playback { Title = "想自由", Artist = "林宥嘉", LeadArtist = "林宥嘉", Duration = 277 };
            var bilingual = new Edition { Title = "想自由(Freedom)", Artist = freedom.Artist, Duration = 282 };
            var variants = new[] {
                new Edition { Title = "想自由（Live）", Artist = freedom.Artist, Duration = 277 },
                new Edition { Title = "想自由 (Club Remix)", Artist = freedom.Artist, Duration = 277 },
                new Edition { Title = "想自由 (Instrumental)", Artist = freedom.Artist, Duration = 277 },
                new Edition { Title = "想自由 (Freedom)", Artist = "徐佳莹", Duration = 277 },
                new Edition { Title = "想自由 (Freedom)", Artist = freedom.Artist, Duration = 284 },
                new Edition { Title = "想自由 (Freedom)", Artist = freedom.Artist, Duration = 277, Instrumental = true },
                bilingual
            };
            Check(Catalog.Rank(variants, freedom, freedom.Title).SequenceEqual(new[] { bilingual }), "Chinese title with English subtitle and matching singer");
            foreach (var label in new[] { "KTV", "Backing Track", "TV Size", "Acapella", "A Cappella", "Off Vocal", "Karaoke", "Live", "Radio Edit" })
            {
                var version = new Edition { Title = freedom.Title + " (" + label + ")", Artist = freedom.Artist, Duration = 277 };
                Check(!Catalog.Rank(new[] { version }, freedom, freedom.Title).Any(), "reject recording label " + label);
                Check(Catalog.Rank(new[] { version }, freedom, version.Title).Any(), "explicit query keeps " + label);
            }
            Check(!Catalog.Rank(variants, freedom, "想自由 (Acoustic)").Any(), "versioned query cannot fall back to another subtitle");
            var exactTitle = new Edition { Title = freedom.Title, Artist = freedom.Artist, Duration = 283, Lrc = "[00:01]Exact" };
            Check(Catalog.Rank(new[] { bilingual, exactTitle }, freedom, freedom.Title).First() == exactTitle, "exact title before translated subtitle");
            freedom.Album = "美妙生活";
            var albumMatch = new Edition { Title = freedom.Title, Artist = freedom.Artist, Album = "美妙生活", Duration = 278 };
            var compilation = new Edition { Title = freedom.Title, Artist = freedom.Artist, Album = "精选", Duration = 277 };
            Check(Catalog.Rank(new[] { compilation, albumMatch }, freedom, freedom.Title).First() == albumMatch,
                "prefer same album within the exact duration band");
            freedom.Album = null;
            var fastTranslation = new Edition { Title = "想自由（Freedom）", Artist = freedom.Artist, Duration = 277, Lrc = "[00:01]Alternate" };
            var exactPending = new TaskCompletionSource<List<Edition>>();
            var early = new Preview();
            var combined = Catalog.Collect(freedom, freedom.Title, false, false, CancellationToken.None, early,
                Task.FromResult(new List<Edition> { fastTranslation }), exactPending.Task);
            Check(early.First == null, "translated subtitle waits for the other source");
            exactPending.SetResult(new List<Edition> { exactTitle });
            Check(combined.GetAwaiter().GetResult().Items.First() == exactTitle, "exact title wins even if the other source responds first");
            var theme = new Playback { Title = "心湖 (《影之刃零》主题曲)", Artist = "張靚穎", LeadArtist = "張靚穎", Duration = 274 };
            var themeEdition = new Edition { Title = "心湖", Artist = "张靓颖", Aliases = new[] { "《影之刃零》主题曲" }, Duration = 279.05 };
            Check(Catalog.Rank(new[] { themeEdition }, theme, theme.Title).Any(), "catalog alias and simplified artist");
            Check(!Catalog.Rank(new[] { themeEdition }, theme, "心湖 (Live)").Any(), "unverified suffix still rejected");
            var filmSong = new Playback { Title = "我乘著風飛過來 (《熊出沒之熊心歸來》插曲)", Artist = "洪辰", LeadArtist = "洪辰", Duration = 227 };
            var filmEdition = new Edition { Title = "我乘着风飞过来", Artist = "洪辰、宁桓宇", Album = "熊出没之熊心归来 动画电影原声带", Duration = 232.268 };
            Check(Catalog.Rank(new[] { filmEdition }, filmSong, filmSong.Title).Any(), "same film soundtrack with an additional singer");
            filmEdition.Album = "另一部电影";
            Check(!Catalog.Rank(new[] { filmEdition }, filmSong, filmSong.Title).Any(), "different film not interchangeable");
            var duet = new Playback { Title = "說好不哭", Artist = "周杰倫、五月天 阿信", LeadArtist = "周杰倫", Duration = 216 };
            var duetEdition = new Edition { Title = "说好不哭 (with 五月天阿信)", Artist = "周杰伦", Duration = 217 };
            Check(Catalog.Rank(new[] { duetEdition }, duet, duet.Title).Any(), "guest credited in title");
            duetEdition.Title = "说好不哭 (with 其他歌手)";
            Check(!Catalog.Rank(new[] { duetEdition }, duet, duet.Title).Any(), "mismatched guest excluded");
            var cancelSong = new Playback { Title = "第57次取消发送", Artist = "菲菲公主", LeadArtist = "菲菲公主", Duration = 175 };
            var original = new Edition { Title = cancelSong.Title, Artist = "菲菲公主（陆绮菲）", Duration = 180.56 };
            var alternatives = new[] {
                new Edition { Title = cancelSong.Title + "（伴奏）", Artist = original.Artist, Duration = 176.5 },
                new Edition { Title = cancelSong.Title + "（加速版）", Artist = original.Artist, Duration = 155.62 },
                new Edition { Title = cancelSong.Title, Artist = "吃一口橙子", Duration = 175.306 },
                new Edition { Title = cancelSong.Title, Artist = "菲菲公主（另一位）", Duration = 175 },
                original
            };
            foreach (int reportedDuration in new[] { 175, 176 })
            {
                cancelSong.Duration = reportedDuration;
                Check(Catalog.Rank(alternatives, cancelSong, cancelSong.Title).SequenceEqual(new[] { original }), "verified artist credit selects the vocal original");
            }
            var lib = new Library();
            string path = Path.Combine(Path.GetTempPath(), "StillLyrics-check-" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                var saved = lib.Choice(sample, true);
                saved.OffsetMs = 250;
                saved.Pinned = new Edition
                {
                    Source = "本地",
                    Id = "sample.lrc",
                    Lrc = "[00:01]sample"
                };
                lib.View.Alpha = 60;
                lib.Save(path);
                lib.View.Alpha = 80;
                lib.View.CenterText = lib.View.ShowCover = lib.View.ShowTransport = false;
                lib.Save(path);
                var reopened = Library.Load(path);
                sample.Duration++;
                Check(reopened.View.Alpha == 80 && reopened.Choice(sample, false).Pinned.Decode().At(1) == "sample" && reopened.Choice(sample, false).OffsetMs == 250, "persistent pinned LRC, offset, atomic settings replace");
                Check(!reopened.View.CenterText && !reopened.View.ShowCover && !reopened.View.ShowTransport, "layout choices survive restart");
                File.WriteAllText(path, "{\"View\":{\"Compact\":false,\"Zoom\":129,\"TwoLines\":true},\"Songs\":[]}");
                var legacy = Library.Load(path);
                Check(legacy.View.Zoom == 129 && legacy.View.TwoLines, "retired layout preference must not reset saved options");
                legacy.Save(path);
                Check(!File.ReadAllText(path).Contains("\"Compact\""), "retired layout preference must not be written again");
            }
            finally
            {
                if (File.Exists(path))
                    File.Delete(path);
                if (File.Exists(path + ".bak")) File.Delete(path + ".bak");
            }

            if (args.Contains("--window"))
            {
                Island.CheckFullscreen(path);
                ListeningPanelRegression.CheckFramePainting();
                Island.CheckSnapBar(path);
                Island.CheckListeningMenu();
                Island.CheckSongActions();
                Island.CheckRehearsal();
                using (var island = new Island(new Library(), path)) island.CheckBackgroundLyrics();
                using (var chat = new Form { TopMost = true, StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(180, 240, 340, 260) })
                using (var cover = new Form { TopMost = true, StartPosition = FormStartPosition.Manual, Bounds = chat.Bounds })
                {
                    chat.Show();
                    Check(WeChatWindow.IsExposedOnDesktop(chat.Handle), "exposed chat area");
                    cover.Show();
                    Check(!WeChatWindow.IsExposedOnDesktop(chat.Handle), "fully obscured chat");
                    cover.Left += 120;
                    Check(WeChatWindow.IsExposedOnDesktop(chat.Handle), "visible chat beside another active window");
                    chat.WindowState = FormWindowState.Minimized;
                    Check(!WeChatWindow.IsExposedOnDesktop(chat.Handle), "minimized chat");
                    chat.Hide();
                    Check(!WeChatWindow.IsExposedOnDesktop(chat.Handle), "hidden chat");
                }
                var settings = new Library();
                settings.View.Glass = false; // This test steps the hover clock without pumping desktop capture callbacks.
                settings.View.DockTop = false;
                settings.View.HideFullscreen = false;
                settings.View.X = 120;
                settings.View.Y = 120;
                using (var island = new Island(settings, path))
                {
                    island.Show();
                    var bounds = island.Bounds;
                    var hover = new Point(bounds.Left + bounds.Width / 2, bounds.Top + bounds.Height / 2);
                    var outside = new Point(bounds.Right + 5, bounds.Top);
                    var buttons = island.Controls.OfType<Button>().OrderBy(b => b.Left).ToArray();
                    Check(buttons.Length == 3 && buttons[0].AccessibleName == "上一首" && buttons[2].AccessibleName == "下一首", "ordered previous, play and next controls");
                    var control = buttons[1];
                    var buttonPoint = island.PointToScreen(new Point(control.Left + control.Width / 2, control.Top + control.Height / 2));
                    var column = island.TextColumn;
                    Check(control.Left + control.Width / 2 < column.Left && column.Left == island.Width - column.Right,
                        "lyrics centered with separate playback mark and cover slots");
                    island.RefreshVisibility(outside, 500);
                    island.RefreshVisibility(outside, 800);
                    island.RefreshVisibility(hover, 900);
                    island.RefreshVisibility(hover, 1010);
                    Check(island.Visible && island.VisibilityInFixture > 0 && island.VisibilityInFixture < 1, "hover moves through intermediate frames");
                    Check(WindowFromPoint(hover) != island.Handle, "underlying window receives hit during slide");
                    double middle = island.VisibilityInFixture;
                    island.RefreshVisibility(outside, 1010);
                    Check(Math.Abs(island.VisibilityInFixture - middle) < 0.01, "reversal has no jump");
                    island.RefreshVisibility(outside, 1300);
                    Check(island.Opacity > 0.99, "quick leave restores full alpha");
                    island.RefreshVisibility(hover, 1350);
                    island.RefreshVisibility(hover, 1600);
                    Check(!island.Visible, "slide-out completes");
                    island.RefreshVisibility(hover, 1700);
                    Check(!island.Visible, "hover remains hidden");
                    island.HoldShiftInFixture();
                    island.RefreshVisibility(buttonPoint, 1800);
                    island.RefreshVisibility(buttonPoint, 1890);
                    Check(island.Visible && island.VisibilityInFixture > 0 && island.VisibilityInFixture < 1, "visible return");
                    island.RefreshVisibility(buttonPoint, 2000);
                    Check(island.Visible && island.Opacity > 0.99 && island.Bounds == bounds, "transport stays reachable with hover hiding enabled");
                    Check(island.ContextMenuStrip.RenderMode == ToolStripRenderMode.System, "system menu rendering");
                    var look = island.ContextMenuStrip.Items.OfType<ToolStripMenuItem>().Single(i => i.Text == "词岛外观");
                    var glass = look.DropDownItems.OfType<ToolStripMenuItem>().Single(i => i.Text == "毛玻璃 · 透出后方窗口");
                    glass.PerformClick();
                    Check(settings.View.Glass, "glass can be enabled from the appearance menu");
                    glass.PerformClick();
                    Check(!settings.View.Glass, "glass can be disabled without changing layout");
                    var startColor = island.BackColor;
                    island.SetCoverPalette(Color.WhiteSmoke);
                    if (island.PaletteAnimating)
                    {
                        Check(island.BackColor == startColor, "new cover begins at the previous palette");
                        island.AdvancePalette(175);
                        Check(island.BackColor != startColor && island.BackColor != Color.WhiteSmoke, "intermediate palette frame");
                        Check(island.Ink == CoverColors.Ink(island.BackColor), "ink follows the displayed color");
                        var intermediate = island.BackColor;
                        island.SetCoverPalette(Color.Navy);
                        Check(island.BackColor == intermediate, "rapid cover switch retains current frame");
                        island.AdvancePalette(350);
                        Check(island.BackColor == Color.Navy && !island.PaletteAnimating, "palette timer stops at destination");
                    }
                    else Check(island.BackColor == Color.WhiteSmoke, "reduced motion immediately applies cover color");
                    Check(island.Bounds == bounds, "palette changes preserve island geometry");
                    island.SetCoverPalette(null);
                    island.AdvancePalette(350);
                    foreach (var skip in new[] { buttons[0], buttons[2] })
                    {
                        var hot = island.PointToScreen(new Point(skip.Left + skip.Width / 2, skip.Top + skip.Height / 2));
                        island.RefreshVisibility(hot, 2010);
                        island.RefreshVisibility(hot, 2300);
                        Check(island.Visible && island.Opacity > 0.99, "skip controls stay reachable when hover hiding is on");
                    }
                    var art = look.DropDownItems.OfType<ToolStripMenuItem>().Single(i => i.Text == "右侧歌曲封面");
                    art.PerformClick();
                    Check(island.TextColumn.Left == island.Width - island.TextColumn.Right, "single control preserves optical center");
                    var display = island.ContextMenuStrip.Items.OfType<ToolStripMenuItem>().Single(i => i.Text == "歌词显示");
                    display.DropDownItems.OfType<ToolStripMenuItem>().Single(i => i.Text == "歌词居中显示").PerformClick();
                    Check(island.TextColumn.Left > island.Width - island.TextColumn.Right, "left aligned text reclaims empty cover slot");
                    var behavior = island.ContextMenuStrip.Items.OfType<ToolStripMenuItem>().Single(i => i.Text == "词岛行为");
                    behavior.DropDownItems.OfType<ToolStripMenuItem>().Single(i => i.Text == "恢复到主屏顶部").PerformClick();
                    var screen = Screen.PrimaryScreen;
                    Check(island.Top == screen.Bounds.Top, "reset docks at the top edge of the primary screen");
                    Check(!look.DropDownItems.OfType<ToolStripMenuItem>().Any(i => i.Text.StartsWith("紧凑灵动岛")),
                        "the retired layout switch is absent from the appearance menu");
                    var monitors = island.ContextMenuStrip.Items.OfType<ToolStripMenuItem>().Single(i => i.Text == "切换显示器");
                    foreach (var target in Screen.AllScreens)
                    {
                        island.ContextMenuStrip.Show(island, Point.Empty);
                        var items = monitors.DropDownItems.OfType<ToolStripMenuItem>().ToArray();
                        var screens = Screen.AllScreens.OrderBy(s => s.DeviceName).ToArray();
                        Check(items.Length == screens.Length && items.Count(i => i.Checked) == 1, "monitor menu reflects the desktop");
                        island.ContextMenuStrip.Close();
                        items[Array.FindIndex(screens, s => s.DeviceName == target.DeviceName)].PerformClick();
                        Check(target.Bounds.Contains(island.Bounds) && settings.View.DockTop, "monitor selection moves docked island");
                        Check(island.Width == Math.Min(target.WorkingArea.Width, (int)Math.Round(416 * Island.DisplayScale(target) * settings.View.Zoom / 100.0)),
                            "compact width follows the selected monitor DPI");
                        using (var reopened = new Island(Library.Load(path), path))
                            Check(target.Bounds.Contains(reopened.Bounds), "selected display restored from saved preferences");
                        Console.WriteLine("Monitor switch and restore: {0}, scale={1}", target.DeviceName, Island.DisplayScale(target));
                    }
                    behavior.DropDownItems.OfType<ToolStripMenuItem>().Single(i => i.Text == "恢复到主屏顶部").PerformClick();
                    var notch = island.Bounds;
                    Check(notch.Top == screen.Bounds.Top && notch.Width == Math.Min(screen.WorkingArea.Width,
                        (int)Math.Round(416 * Island.DisplayScale(screen) * settings.View.Zoom / 100.0)),
                        "compact notch docks at the screen edge over the top taskbar");
                    int shoulder = (int)Math.Ceiling(notch.Height * .24);
                    foreach (int edgeX in new[] { shoulder, notch.Width - shoulder - 1 })
                    {
                        Check(island.Region.IsVisible(edgeX, 0) && !island.Region.IsVisible(edgeX, notch.Height - 2),
                            "docked shoulders join the top edge and curve in at the bottom");
                    }
                    Check(!island.Region.IsVisible(2, notch.Height / 2) && !island.Region.IsVisible(notch.Width - 3, notch.Height / 2),
                        "space outside both shoulders passes through to the taskbar");
                    Check(island.Region.IsVisible(notch.Width / 2, 0), "notch center touches the screen edge");
                    island.RefreshVisibility(new Point(notch.Right + 5, notch.Bottom + 5));
                    island.SettleTransportInFixture();
                    Check(buttons.All(b => !b.Visible), "collapsed logo has no child window");
                    using (var face = new Bitmap(island.Width, island.Height))
                    {
                        island.DrawToBitmap(face, island.ClientRectangle);
                        var mark = face.GetPixel(control.Left + control.Width / 2, control.Height / 2);
                        Check(mark.G > mark.R + 20, "single green playback mark painted by the island");
                    }
                    settings.View.HoverHide = false;
                    island.RefreshVisibility(island.PointToScreen(new Point(control.Left + control.Width / 2, control.Height / 2)));
                    island.SettleTransportInFixture();
                    Check(buttons.All(b => b.Visible) && island.Bounds == notch && island.Opacity > .99, "logo hover opens controls without Shift when auto-hide is off");
                    settings.View.HoverHide = true;
                    Check(buttons[2].Right < island.TextColumn.Left, "expanded controls never overlap lyrics");
                    island.SetCoverPalette(Color.Orange);
                    island.AdvancePalette(350);
                    Check(island.BackColor == Color.Orange && island.Ink == Color.Black, "light cover with black compact lyrics");
                    island.SetCoverPalette(Color.MidnightBlue);
                    island.AdvancePalette(350);
                    Check(island.BackColor == Color.MidnightBlue && island.Ink == Color.White, "dark cover with white compact lyrics");
                    island.SetCoverPalette(null);
                    island.AdvancePalette(350);
                    Check(island.BackColor == Color.Black && island.Ink == Color.White, "compact fallback when artwork is unavailable");
                    settings.View.HidePaused = true;
                    island.RefreshVisibility(Point.Empty);
                    Check(!island.Visible, "idle hiding");
                    settings.View.HoverHide = false;
                    using (var editor = new Form())
                    using (var input = new TextBox())
                    {
                        editor.Controls.Add(input);
                        editor.Show();
                        editor.Activate();
                        input.Focus();
                        IntPtr foreground = GetForegroundWindow();
                        Check(input.Focused, "editor owns the test thread's input focus before notification");
                        island.PresentNotice("private sender", "private text", false, true);
                        Check(island.Visible, "notification reveals idle island");
                        Check(GetForegroundWindow() == foreground && input.Focused,
                            "notification preserves the editor input focus");
                    }
                    Check(island.AccessibleDescription == "微信 · 微信有新消息" && buttons.All(b => !b.Visible), "private notice replaces the island controls");
                    settings.View.WeChatPreview = true;
                    island.PresentNotice("Amy", "Latest", false, true);
                    Check(island.AccessibleDescription == "微信 · Amy · Latest", "burst updates existing island");
                    island.ClearNotice();
                    island.RefreshVisibility(Point.Empty);
                    Check(!island.Visible && island.AccessibleDescription == null, "dismissal restores idle hiding and clears private text");
                    island.CheckLyricsDuringWeChat();
                    island.Close();
                }
                using (var coverIsland = new Island(new Library(), path)) coverIsland.CheckCoverLink();
                using (var volume = new Island(new Library(), path)) volume.CheckVolume();
                var compactSettings = new Library();
                using (var progressIsland = new Island(new Library(), path))
                {
                    progressIsland.CheckProgressAndFont();
                    progressIsland.CheckScrubbing();
                    progressIsland.CheckLongLyrics();
                    progressIsland.Close();
                }
                compactSettings.View.HoverHide = compactSettings.View.HideFullscreen = false;
                using (var island = new Island(compactSettings, path))
                    island.MeasureLyricFrames(false);
                if (File.Exists(path)) File.Delete(path);
                if (File.Exists(path + ".bak")) File.Delete(path + ".bak");
                using (var picker = new VersionPicker(sample, true, true))
                {
                    Check(picker.ActiveControl is TextBox, "keyboard starts in the song search field");
                    Check(picker.AutoScaleMode == AutoScaleMode.Dpi && picker.CancelButton is Button &&
                        ((Button)picker.AcceptButton).Text == "查询歌词", "DPI-aware picker, Enter searches and Escape cancels");
                    var list = picker.Controls.OfType<TableLayoutPanel>().Single().Controls.OfType<ListBox>().Single();
                    Check(list.TabStop && list.HorizontalScrollbar && !string.IsNullOrEmpty(list.AccessibleName),
                        "keyboard-accessible version list with long names");
                }
            }

            if (args.Contains("--frost"))
            {
                CheckFrostedWindow(path);
                using (var island = new Island(new Library(), path)) island.CheckCompactGlass();
                if (File.Exists(path)) File.Delete(path);
                if (File.Exists(path + ".bak")) File.Delete(path + ".bak");
            }

            if (args.Contains("--online"))
            {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
                CommunityRegression.Online();
                var prague = new Playback { Title = "布拉格广场 (JOLIN Version)", Artist = "蔡依林", LeadArtist = "蔡依林", Duration = 192 };
                var pragueResult = Catalog.Find(prague, prague.Title, false, true, true, CancellationToken.None).GetAwaiter().GetResult();
                var ttml = pragueResult.Items.FirstOrDefault();
                Check(ttml != null && ttml.Id == "3352471160" && !string.IsNullOrEmpty(ttml.Ttml) &&
                    ttml.Decode().HasWords && ttml.Decode().HasTranslation, "Online TTML timing and translation: " +
                    pragueResult.NeteaseStatus + " / " + pragueResult.WordStatus);
                Line following;
                var firstVocal = ttml.Decode().CurrentAndNext(4.30, out following);
                Check(firstVocal != null && firstVocal.Highlight(4.30) > 0 &&
                    firstVocal.Highlight(4.60) > firstVocal.Highlight(4.30), "Online TTML advances within the first line");
                Console.WriteLine("TTML id={0} lines={1} words={2} translation={3} source={4}",
                    ttml.Id, ttml.Decode().Count, ttml.Decode().HasWords, ttml.Decode().HasTranslation, ttml.Source);
                var freedomResult = Catalog.Find(freedom, freedom.Title, false, true, true, CancellationToken.None).GetAwaiter().GetResult();
                var freedomMatch = freedomResult.Items.FirstOrDefault();
                Line afterFreedom = null;
                var atFreedom = freedomMatch == null ? null : freedomMatch.Decode().CurrentAndNext(133, out afterFreedom);
                Check(atFreedom != null && freedomMatch.Artist == freedom.Artist && atFreedom.Text.Length > 0 &&
                    atFreedom.At > 120 && afterFreedom != null && afterFreedom.At <= 140,
                    "reported 想自由 has a timed lyric at 2:13");
                Console.WriteLine("Freedom: {0} id={1} lines={2} duration={3}", freedomMatch.Source, freedomMatch.Id, freedomMatch.Decode().Count, freedomMatch.Duration);
                sample.Duration = 195;
                var found = Catalog.Find(sample, sample.Title, true, true, true, CancellationToken.None).GetAwaiter().GetResult();
                foreach (var name in new[]
                {
                    "LRCLIB",
                    "网易云"
                }

                )
                {
                    var e = found.Items.FirstOrDefault(x => x.Source == name);
                    Check(e != null && e.Decode().Count > 0, name + " live timed lyrics");
                    Console.WriteLine(name + " id=" + e.Id + " seconds=" + e.Duration + " lines=" + e.Decode().Count);
                }

                Check(found.Items.Any(x => x.Source.Contains("AMLL") && x.Decode().HasWords), "live authored word timing");
                var cancelResult = Catalog.Find(cancelSong, cancelSong.Title, false, true, true, CancellationToken.None).GetAwaiter().GetResult();
                var vocal = cancelResult.Items.FirstOrDefault();
                Check(vocal != null && vocal.Id == "2692390754" && vocal.Decode().At(112).Length > 0, "live original has a synced line at reported playback position");
                Console.WriteLine("第57次取消发送 id=" + vocal.Id + " lines=" + vocal.Decode().Count + " source=" + vocal.Source);
                var themeResult = Catalog.Find(theme, theme.Title, false, true, true, CancellationToken.None).GetAwaiter().GetResult();
                var filmResult = Catalog.Find(filmSong, filmSong.Title, false, true, true, CancellationToken.None).GetAwaiter().GetResult();
                var filmMatch = filmResult.Items.FirstOrDefault();
                Check(filmMatch != null && filmMatch.Id == "2116120347" && filmMatch.Decode().At(77).Length > 0, "reported film song resolves to timed lyrics");
                Console.WriteLine("Film song: {0}, id={1}, timed lines={2}", filmMatch.Source, filmMatch.Id, filmMatch.Decode().Count);
                var matched = themeResult.Items.FirstOrDefault(x => x.Id == "3455169579" && x.Decode().Count > 0);
                Check(matched != null, "live 心湖 soundtrack match");
                Console.WriteLine("心湖 timed lines=" + matched.Decode().Count + " source=" + matched.Source + " duration=" + matched.Duration);
                var duetResult = Catalog.Find(duet, duet.Title, false, true, true, CancellationToken.None).GetAwaiter().GetResult();
                var duetMatch = duetResult.Items.FirstOrDefault();
                Check(duetMatch != null && duetMatch.Decode().Count > 0 && duetMatch.Decode().At(60).Length > 0, "live Spotify duet lookup and timed line");
                Console.WriteLine("說好不哭 id=" + duetMatch.Id + " lines=" + duetMatch.Decode().Count + " source=" + duetMatch.Source + " seconds=" + duetMatch.Duration);
            }

            Console.WriteLine("All requested checks passed.");
        }

        private static void CheckWeChat()
        {
            var notice = new WeChatNotice();
            Check(new Preferences().WeChatAlerts && !new Preferences().WeChatPreview, "private defaults");
            Check(WeChatNotice.MatchesApp("微信", null) && WeChatNotice.MatchesApp("WEIXIN", null)
                && WeChatNotice.MatchesApp("", @"{folder}\Tencent\Weixin\Weixin.exe")
                && !WeChatNotice.MatchesApp("企业微信", null) && !WeChatNotice.MatchesApp("微信文件", null), "WeChat source filter");
            notice.Show(0, "private", "secret", false, false);
            Check(notice.Heading == "微信" && notice.Body == "微信有新消息", "preview off discards both fields");
            notice.Show(2000, "Sender", "One\nTwo", true, false);
            Check(notice.Heading == "微信 · Sender" && notice.Body == "One Two", "one-line preview");
            notice.Show(4000, "微信", "Newest", true, false);
            Check(notice.Heading == "微信" && notice.Body == "Newest" && !notice.ShouldDismiss(8999) && notice.ShouldDismiss(9000), "latest notification resets five-second deadline");
            notice.Show(9000, "", "", true, false);
            Check(notice.Body == "微信有新消息", "missing content falls back to private reminder");
            Check(!notice.Show(10000, null, null, true, true) && notice.Body == "微信有新消息"
                && notice.ShouldDismiss(14000), "late flash preserves system card and original deadline");
            notice.Show(14000, "private", "secret", true, true);
            Check(notice.Heading == "微信" && notice.Body == "微信请求关注", "flash never claims content");
            Check(notice.Show(14500, "Sender", "Detail", true, false) && notice.Body == "Detail"
                && !notice.Show(14600, null, null, false, true) && notice.Body == "Detail", "system notification upgrades flash in place");
            notice.Clear();
            Check(!notice.Active && notice.Heading == null && notice.Body == null, "clearing drops the card");
            notice.Show(20000, null, null, false, true);
            notice.Show(20600, null, null, false, true);
            Check(notice.StartedAt == 20000 && !notice.ShouldDismiss(25000), "repeated flashes extend the card without restarting motion");
            notice.Show(27000, null, null, false, true);
            Check(notice.StartedAt == 27000, "a new burst replays the entrance");
        }

        private static void CheckFrostedWindow(string path)
        {
            var lib = new Library();
            lib.View.WeChatAlerts = false;
            var area = Screen.PrimaryScreen.WorkingArea;
            lib.View.X = area.Left + 70;
            lib.View.Y = area.Top + area.Height / 2;
            lib.View.DockTop = lib.View.HideFullscreen = lib.View.HidePaused = lib.View.HoverHide = false;
            lib.View.CoverColors = lib.View.ShowCover = lib.View.ShowTransport = false;
            using (var island = new Island(lib, path))
            using (var backing = new Form { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual,
                ShowInTaskbar = false, TopMost = true, Bounds = island.Bounds, BackColor = Color.Black })
            using (var focus = new Form { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual,
                ShowInTaskbar = false, TopMost = true, Bounds = new Rectangle(area.Left + 50, island.Top, 5, 5) })
            {
                int mid = island.Width / 2;
                island.DisableLivePlaybackForGlassTest();
                var half = new Panel { Bounds = new Rectangle(mid, 0, mid, island.Height), BackColor = Color.White };
                backing.Controls.Add(half);
                backing.Show();
                island.Show(backing);
                focus.Show();
                focus.Activate();
                for (int pass = 0; pass < 2; pass++)
                {
                    half.Left = pass == 0 ? mid : 0;
                    backing.Refresh();
                    // Wait for the asynchronous material and slide to settle on screen.
                    var settle = Stopwatch.StartNew();
                    do { Application.DoEvents(); Thread.Sleep(10); }
                    while ((!island.GlassSettledInFixture || settle.ElapsedMilliseconds < 700) && settle.ElapsedMilliseconds < 1800);
                    Check(island.GlassSettledInFixture && island.Opacity >= .99, "glass reveal settled before measurement");
                    var pt = island.PointToScreen(new Point(mid, island.Height - 7));
                    Check(GetForegroundWindow() != island.Handle && WindowFromPoint(pt) == island.Handle, "unfocused glass is visible");
                    using (var strip = new Bitmap(121, 1))
                    using (var g = Graphics.FromImage(strip))
                    {
                        g.CopyFromScreen(pt.X - 60, pt.Y, 0, 0, strip.Size);
                        int[] samples = new[] { 0, 57, 63, 120 }.Select(i => (int)strip.GetPixel(i, 0).R).ToArray();
                        Console.WriteLine("Frost samples: " + string.Join(",", samples));
                        if (pass == 1) Array.Reverse(samples);
                        Check(samples[3] - samples[0] > 35 && samples[1] > samples[0] + 3 && samples[2] < samples[3] - 3 &&
                            samples[2] >= samples[1], "moving background is visible and its hard edge is blurred");
                    }
                }
                island.Close();
            }
        }

        private static void CheckGlassContrast()
        {
            var bounds = new Rectangle(0, 0, 64, 24);
            using (var path = new System.Drawing.Drawing2D.GraphicsPath())
            using (var blur = new Bitmap(2, 1))
            {
                path.AddRectangle(bounds);
                blur.SetPixel(0, 0, Color.Black);
                blur.SetPixel(1, 0, Color.White);
                using (var lens = new CompactGlass(path, bounds, bounds.Size, 0, bounds))
                {
                    lens.UpdateBlur(new byte[] { 0, 0, 0, 255, 255, 255, 255, 255 }, blur.Size);
                    var pixels = new int[bounds.Width * bounds.Height];
                    foreach (var cover in new[] { Color.MidnightBlue, Color.LightCyan })
                    foreach (int transmission in new[] { 0, 48, 64, 100 })
                    {
                        lens.Render(blur, cover, transmission);
                        lens.CopyMaterial(pixels);
                        Check(lens.Ink == CoverColors.Ink(cover), "stable ink on mixed glass");
                        foreach (var bg in pixels.Distinct().Select(c => Color.FromArgb(c)).Concat(new[] { lens.WorstTextBackground }))
                        {
                            double l = CoverColors.Luminance(bg) + .05;
                            Check((lens.Ink == Color.Black ? l / .05 : 1.05 / l) >= 4.5, "readable glass after transmission");
                        }
                        if (transmission == 0) Check(pixels.All(c => c == cover.ToArgb()), "opaque cover unchanged");
                        if (transmission == 100) Check(pixels.First() != pixels.Last(), "mixed glass remains translucent");
                    }
                }
            }
        }

        private static void CheckAppearance()
        {
            CheckGlassContrast();
            var a = new Line { At = 0, Text = "相同的一句", Translation = "first" };
            var b = new Line { At = 2, Text = "相同的一句", Translation = "second" };
            var c = new Line { At = 4, Text = "下一句" };
            var slide = new LineTransition();
            slide.Observe(a, b, 1.95, 1000, true, false, b.Text, 1);
            slide.Observe(b, c, 2.05, 1100, true, false, c.Text, 0);
            Check(slide.Outgoing == a && slide.PromotePreview && slide.OldHighlight == 1, "promote adjacent preview, including repeated text");
            Check(slide.Progress(1100) == 0 && slide.Progress(1220) == 0.5f && slide.Progress(1340) == 1, "slide start, midpoint and settlement");
            slide.Observe(a, b, 1.95, 1350, true, true, a.Translation, 0);
            Check(slide.Outgoing == null, "seek backwards snaps");
            slide.Observe(b, c, 2.05, 1450, true, true, b.Translation, 0);
            Check(slide.Outgoing == a && !slide.PromotePreview && slide.OldSecondary == a.Translation, "translate both rows together");
            slide.Observe(c, null, 4.5, 1510, true, false, "", 0);
            Check(slide.Outgoing == null, "seek forwards snaps");
            slide.Observe(a, b, 1.95, 1600, false, false, b.Text, 0);
            slide.Observe(b, c, 2.05, 1700, true, false, c.Text, 0);
            Check(slide.Outgoing == null, "no queued animation after pause or reduced motion");

            using (var sample = new Bitmap(48, 48))
            using (var g = Graphics.FromImage(sample))
            {
                g.Clear(Color.Transparent);
                Check(!CoverColors.Dominant(sample).HasValue, "transparent cover fallback");
                g.Clear(Color.Navy);
                g.FillRectangle(Brushes.Gold, 0, 0, 8, 48);
                Check(CoverColors.Dominant(sample).Value.ToArgb() == Color.Navy.ToArgb(), "dominant color ignores minority accent");
            }
            foreach (var bg in new[] { Color.Navy, Color.White, Color.Black, Color.Gold, Color.Gray, Color.FromArgb(117,117,117) })
            {
                double l = CoverColors.Luminance(bg) + 0.05;
                var ink = CoverColors.Ink(bg);
                double contrast = ink == Color.White ? 1.05 / l : l / 0.05;
                Check(contrast >= 4.5 && Math.Abs(contrast - Math.Max(1.05 / l, l / 0.05)) < 0.00001, "choose more legible black or white");
            }
        }
    }
}
