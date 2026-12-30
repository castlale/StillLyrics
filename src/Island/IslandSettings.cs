using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace StillLyrics
{
    internal sealed partial class Island
    {
        private readonly List<Action> refreshChecks = new List<Action>();
        private ToolStripMenuItem songMenu, offsetMenu;
        private Playback menuRecording;
        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromPoint(Point point, uint flags);
        [DllImport("shcore.dll")]
        private static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint x, out uint y);

        internal static float DisplayScale(Screen screen)
        {
            uint x, y;
            var monitor = MonitorFromPoint(screen.Bounds.Location, 2);
            return GetDpiForMonitor(monitor, 0, out x, out y) == 0 && x > 0 ? x / 96f : 1f;
        }
        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]
        private static extern bool SystemParametersInfo(uint action, uint param, out int value, uint flags);
        private static bool ClientAnimationsEnabled()
        {
            int enabled;
            return !SystemParametersInfo(0x1042, 0, out enabled, 0) || enabled != 0;
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x001C && m.WParam == IntPtr.Zero && volumeOpen) CloseVolume();
            if (shellMessage != 0 && m.Msg == shellMessage && m.WParam.ToInt64() == 0x8006)
                OnWindowFlash(m.LParam);
            if (m.Msg == 0x001A) animationsAllowed = ClientAnimationsEnabled();
            if (m.Msg == 0x007E) displayConfiguration++;
            base.WndProc(ref m);
            if (m.Msg == 0x02E0 && lyricFont != null && !closed && !dragging)
                BeginInvoke((Action)(() =>
                {
                    if (!closed && !dragging && DisplayScale(Screen.FromControl(this)) != dpiScale)
                        ApplyAppearance(false);
                }));
            if ((m.Msg == 0x001A || m.Msg == 0x007E) && lyricFont != null && !closed && !dragging)
                ApplyAppearance(false);
        }
        [DllImport("user32.dll")]
        private static extern bool DestroyIcon(IntPtr icon);
        private static Icon MakeTrayIcon()
        {
            using (var bitmap = new Bitmap(32, 32))
            using (var g = Graphics.FromImage(bitmap))
            using (var brush = new SolidBrush(Color.FromArgb(116, 221, 174)))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.FillEllipse(brush, 1, 6, 20, 20);
                g.FillEllipse(brush, 11, 6, 20, 20);
                g.FillRectangle(brush, 10, 6, 12, 20);
                using (var pen = new Pen(Color.FromArgb(26, 43, 39), 3f))
                {
                    g.DrawLine(pen, 10, 13, 10, 19);
                    g.DrawLine(pen, 16, 10, 16, 22);
                    g.DrawLine(pen, 22, 13, 22, 19);
                }

                var handle = bitmap.GetHicon();
                try
                {
                    using (var wrapper = Icon.FromHandle(handle))
                        return (Icon)wrapper.Clone();
                }
                finally
                {
                    DestroyIcon(handle);
                }
            }
        }

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hwnd, out NativeRect rect);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int size);
        [DllImport("user32.dll")]
        private static extern IntPtr WindowFromPoint(Point point);
        [DllImport("user32.dll")]
        private static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);
        private long nextTaskbarCheck;

        private void KeepAboveTopTaskbar(long now)
        {
            if (!View.DockTop || !Visible || passMouse || SlideHiding ||
                dragging || dialogOpen || menu.Visible || now < nextTaskbarCheck) return;
            nextTaskbarCheck = now + 500;
            var root = GetAncestor(WindowFromPoint(new Point(Left + Width / 2, Top + 2)), 2);
            if (root == Handle || root == IntPtr.Zero) return;
            var name = new StringBuilder(64);
            GetClassName(root, name, name.Capacity);
            string cls = name.ToString();
            if (cls == "Shell_TrayWnd" || cls == "Shell_SecondaryTrayWnd")
                SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x13); // TOPMOST, no move, resize or activation
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect
        {
            public int Left, Top, Right, Bottom;
        }

        private bool FullScreenWindow()
        {
            var hwnd = GetForegroundWindow();
            NativeRect rc;
            if (hwnd == IntPtr.Zero || hwnd == Handle || !GetWindowRect(hwnd, out rc))
                return false;
            var screen = Screen.FromControl(this).Bounds;
            if (rc.Left > screen.Left || rc.Top > screen.Top || rc.Right < screen.Right || rc.Bottom < screen.Bottom)
                return false;
            var cls = new StringBuilder(128);
            GetClassName(hwnd, cls, cls.Capacity);
            string name = cls.ToString();
            return name != "Progman" && name != "WorkerW" && !name.StartsWith("Shell_", StringComparison.Ordinal);
        }

#if COMPACT_PREVIEW
        // The archived first-round renderer sets fadeLevel directly.
        private double fadeLevel = 1, fadeStart = 1, fadeTarget = 1;
        private double fadeStarted;
        private int fadeDuration;
        private bool SlideMoving { get { return fadeDuration > 0; } }
        private bool SlideHiding { get { return fadeTarget == 0; } }
#else
        private readonly IslandSpring spring = new IslandSpring();
        private bool SlideMoving { get { return spring.Moving; } }
        private bool SlideHiding { get { return spring.Hiding; } }
#endif
        private bool passMouse;
        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int key);
        // Poll even while hidden so a stationary pointer can regain the controls.
        private Func<bool> shiftHeld = () => GetAsyncKeyState((int)Keys.ShiftKey) < 0;
        private Func<Point> hoverPointer = () => Cursor.Position;
        private Func<Rectangle, bool> snapBarOverlaps = SnapBar.Overlaps;
        private bool CanUsePlaybackControls { get { return !View.HoverHide || shiftHeld(); } }

        private void UpdatePlaybackCursor(Point local)
        {
            bool clickable = OverSpeaker(local) || OverFullscreen(local) || CreditLink(local) != null ||
                (OverScale(local) && CanUsePlaybackControls) || (OverCover(local) && shiftHeld());
            Cursor = clickable ? Cursors.Hand : Cursors.Default;
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var p = base.CreateParams;
                if (notice != null && notice.Active) p.ExStyle |= 0x08000000; // WS_EX_NOACTIVATE
                // Layered + transparent lets Windows route clicks to the window underneath while retracting.
                if (passMouse) p.ExStyle |= 0x80000 | 0x20;
                return p;
            }
        }

        internal void RefreshVisibility(Point cursor)
        {
            RefreshVisibility(cursor, clock.Elapsed.TotalMilliseconds);
        }

        internal void RefreshVisibility(Point cursor, double now, bool schedule = true)
        {
            if (closed) return;
            if (fullscreen != null)
            {
                if (Visible) Hide();
                return;
            }
            bool snap = !dragging && !moving && !Capture && !menu.Visible && !dialogOpen && snapBarOverlaps(Bounds);
            if (snap && (volumeOpen || volumeSpring.Moving)) CloseVolume(true);
            if (volumeOpen && KeepVolume(cursor))
            {
                ShowFullscreenKey(View.ShowTransport && shiftHeld() && Bounds.Contains(cursor));
                return;
            }
            // Mouse capture owns the gesture, but must not freeze a return already in flight.
            if (dragging || scrubTrack != null || pressedCover != null)
            {
                if (SlideMoving)
                {
                    UpdateSlide(now, false, false);
                    ApplyVisibility();
                    if (schedule) UpdateAnimationClock();
                }
                return;
            }
            if (menu.Visible || (dialogOpen && !glassEditorOpen)) return;
            var local = new Point(cursor.X - Left, cursor.Y - Top);
            var hitRegion = stationaryRegion ?? Region;
            bool inside = ClientRectangle.Contains(local) && (hitRegion == null || hitRegion.IsVisible(local));
            bool collapsedLogo = !View.HoverHide && !compactControlsOpen && compactReveal == 0;
            bool onIsland = !snap && inside && !notice.Active && !glassEditorOpen;
            bool shiftOnIsland = onIsland && shiftHeld();
            ShowFullscreenKey(View.ShowTransport && shiftOnIsland);
            bool overControl = onIsland && View.ShowTransport && (!collapsedLogo || transport.Bounds.Contains(local) ||
                (Math.Abs(local.X-SpeakerX) <= Px(11) && local.Y < transport.Height));
            bool hover = onIsland && View.HoverHide && !shiftOnIsland;
            SetCompactControlsOpen(View.ShowTransport && (shiftOnIsland || (overControl && !hover)));
            if (onIsland) UpdatePlaybackCursor(local);
            bool immediate = !glassEditorOpen && !moving && ((!notice.Active && View.HidePaused && (track == null || !track.Playing)) ||
                (View.HideFullscreen && FullScreenWindow()));
            // Let the drag reach Windows immediately while the island springs out.
            bool transparent = !moving && (hover || snap);
            bool hide = transparent || immediate;
            UpdateSlide(now, hide, immediate);
            if (passMouse != transparent) { passMouse = transparent; UpdateStyles(); }
            ApplyVisibility();
            if (hide && !SlideMoving) { if (Visible) Hide(); }
            else if (!Visible)
            {
                if (notice.Active) ShowWindow(Handle, 4); // SW_SHOWNOACTIVATE
                if (!Visible) Show();
            }
            if (schedule) UpdateAnimationClock();
        }

        private void UpdateSlide(double now, bool hide, bool immediate)
        {
            bool animate = !immediate && animationsAllowed && !SystemInformation.HighContrast;
#if COMPACT_PREVIEW
            AdvancePreview(now, hide ? 0 : 1, animate);
#else
            // A notification must be immediately interactive. A pending first glass frame is still hidden.
            spring.Update(now, hide, animate && !notice.Active && !(hide && revealDeadline != 0));
#endif
        }

#if COMPACT_PREVIEW
        private void AdvancePreview(double now, double target, bool animate)
        {
            if (fadeDuration > 0)
            {
                double t = Math.Max(0, Math.Min(1, (now - fadeStarted) / fadeDuration));
                fadeLevel = fadeStart + (fadeTarget - fadeStart) * SlideEase(t, fadeTarget);
                if (t >= 1) { fadeLevel = fadeTarget; fadeDuration = 0; }
            }
            if (target == fadeTarget && (animate || fadeDuration == 0)) return;
            fadeStart = fadeLevel;
            fadeTarget = target;
            fadeStarted = now;
            fadeDuration = animate ? SlideDuration(fadeStart, target) : 0;
            if (fadeDuration == 0) fadeLevel = target;
        }
#endif

        partial void OnFadeSample();

        private void ApplyVisibility()
        {
            if (revealDeadline != 0 && (clock.ElapsedMilliseconds >= revealDeadline || notice.Active ||
                !View.Glass || SystemInformation.HighContrast)) FinishGlassWait();
            ApplySlide();
            double value = notice.Active ? 1 : View.Alpha / 100.0;
            if (revealDeadline != 0) value = 0;
            if (Math.Abs(Opacity - value) > 0.0001)
            {
                Opacity = value;
                OnFadeSample();
                SyncEdge(true);
            }
        }

        protected override void SetVisibleCore(bool value)
        {
            if (value && !Visible && library != null && View.Glass && !notice.Active &&
                !SystemInformation.HighContrast && nextCapture <= clock.ElapsedMilliseconds)
            {
                revealDeadline = clock.ElapsedMilliseconds + 450;
                ApplyVisibility();
            }
            if (!value) revealDeadline = 0;
            base.SetVisibleCore(value);
        }

        protected override void OnLocationChanged(EventArgs e)
        {
            base.OnLocationChanged(e);
            if (topLight != null)
            {
                screenTop = Screen.FromControl(this).Bounds.Top;
                Invalidate(true);
            }
            if (animationClockRunning) animationDisplay = Screen.FromControl(this).DeviceName;

            SyncEdge(true);
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            SyncEdge();
            if (!Visible && motionSource != null) ReleaseBackdrop();
            if (Visible && revealDeadline != 0) UpdateBackdrop(clock.ElapsedMilliseconds);
        }

        private FontStyle LyricStyle { get { return (View.Bold ? FontStyle.Bold : FontStyle.Regular) |
            (View.Italic ? FontStyle.Italic : FontStyle.Regular); } }

        private void ApplyAppearance(bool restore)
        {
            CloseVolume(true);
            ResetSlide();
            var center = View.X.HasValue && View.Y.HasValue ? new Point(View.X.Value + Px(224), View.Y.Value + Px(42)) : Screen.PrimaryScreen.WorkingArea.Location;
            var screen = string.IsNullOrEmpty(View.DisplayDevice)
                ? (restore ? Screen.FromPoint(center) : Screen.FromControl(this))
                : Screen.AllScreens.FirstOrDefault(s => s.DeviceName == View.DisplayDevice) ?? Screen.PrimaryScreen;
            dpiScale = DisplayScale(screen);
            ReleaseBackdrop();
            nextCapture = 0;
            if (lyricFont != null)
                lyricFont.Dispose();
            if (captionFont != null)
                captionFont.Dispose();
            float pixelsPerPoint = dpiScale * View.Zoom / 100f * 96f / 72f;
            lyricFont = new Font(View.Family, View.FontSize * pixelsPerPoint, LyricStyle, GraphicsUnit.Pixel);
            if (smallLyricFont != null) smallLyricFont.Dispose();
            smallLyricFont = new Font(lyricFont.FontFamily, lyricFont.Size * .94f, LyricStyle, GraphicsUnit.Pixel);
            lyricLayout = outgoingLayout = null;
            fadingRow = -1;
            if (timeFont != null) timeFont.Dispose();
            timeFont = new Font("Consolas", Px(10), FontStyle.Regular, GraphicsUnit.Pixel);
            if (noticeFont != null) noticeFont.Dispose();
            if (noticeSenderFont != null) noticeSenderFont.Dispose();
            noticeFont = new Font("Microsoft YaHei UI", Px(15), FontStyle.Regular, GraphicsUnit.Pixel);
            noticeSenderFont = new Font("Microsoft YaHei UI", Px(15), FontStyle.Bold, GraphicsUnit.Pixel);
            captionFont = new Font(View.Family, 8f * pixelsPerPoint, FontStyle.Regular, GraphicsUnit.Pixel);
            SetPalette(false);
            var area = screen.WorkingArea;
            int height = Math.Max(Px(32), lyricFont.Height + Px(3)) + Px(TimelineHeight);
            Size = new Size(Math.Min(area.Width, Px(416)), height);
            screenTop = screen.Bounds.Top;
#if !COMPACT_PREVIEW
            topLight = View.DockTop ? TopLightProfile(Height) : null;
#endif
            previous.Bounds = new Rectangle(Px(8), 0, Px(23), Height - Px(TimelineHeight));
            transport.Bounds = new Rectangle(Px(31), 0, Px(24), Height - Px(TimelineHeight));
            nextSong.Bounds = new Rectangle(transport.Right, 0, Px(27), Height - Px(TimelineHeight));
            if (!View.ShowTransport) { compactControlsOpen = false; compactReveal = 0; }
            ShowTransportButtons();
            int top = View.DockTop ? screen.Bounds.Top : area.Top;
            int x = restore ? View.X ?? (area.Left + (area.Width - Width) / 2) : Left;
            int y = restore ? View.Y ?? (area.Top + Px(12)) : Top;
            if (View.DockTop)
            {
                x = area.Left + (area.Width - Width) / 2;
                y = top;
            }

            Location = new Point(Math.Max(area.Left, Math.Min(x, area.Right - Width)), Math.Max(top, Math.Min(y, area.Bottom - Height)));
            if (fullscreen != null) fullscreen.FillScreen(screen);
            int d = Height;
            using (var path = new GraphicsPath())
            {
                if (View.DockTop)
                {
                    AddDockedOutline(path);
                }
                else
                {
                    path.AddArc(0, 0, d, d, 180, 90);
                    path.AddArc(Width - d, 0, d, d, 270, 90);
                    path.AddArc(Width - d, Height - d, d, d, 0, 90);
                    path.AddArc(0, Height - d, d, d, 90, 90);
                }
                path.CloseFigure();
                var old = Region;
                Region = BuildEdgeRegion(path);
                if (glassOutline != null) glassOutline.Dispose();
                glassOutline = (GraphicsPath)path.Clone();
                if (old != null)
                    old.Dispose();
            }

            UpdateText();
            ApplyVisibility();
            SyncEdge();
            Invalidate();
        }

        private ToolStripMenuItem Group(ToolStripItemCollection items, string title)
        {
            var group = new ToolStripMenuItem(title);
            items.Add(group);
            return group;
        }

        private void Option(ToolStripItemCollection items, string title, Func<bool> selected, Action change)
        {
            var item = new ToolStripMenuItem(title);
            items.Add(item);
            refreshChecks.Add(() => item.Checked = selected());
            item.Click += (s, e) =>
            {
                change();
                Save();
                UpdateText();
                Invalidate();
            };
        }

        private void RefreshDisplayMenu(ToolStripMenuItem monitors)
        {
            while (monitors.DropDownItems.Count > 0) monitors.DropDownItems[0].Dispose();
            var current = Screen.FromControl(this);
            foreach (var screen in Screen.AllScreens.OrderBy(s => s.DeviceName))
            {
                string device = screen.DeviceName;
                string label = device.StartsWith(@"\\.\DISPLAY", StringComparison.OrdinalIgnoreCase)
                    ? "显示器 " + device.Substring(@"\\.\DISPLAY".Length) : device;
                var item = new ToolStripMenuItem(label + (screen.Primary ? "（主屏）" : ""));
                item.Checked = device == current.DeviceName;
                item.Click += (s, e) =>
                {
                    var target = Screen.AllScreens.FirstOrDefault(display => display.DeviceName == device);
                    if (target == null) return;
                    var from = Screen.FromControl(this).WorkingArea;
                    float ratio = DisplayScale(target) / dpiScale;
                    View.X = target.WorkingArea.Left + (int)Math.Round((Left - from.Left) * ratio);
                    View.Y = target.WorkingArea.Top + (int)Math.Round((Top - from.Top) * ratio);
                    View.DisplayDevice = device;
                    moving = false;
                    ApplyAppearance(true);
                    View.X = Left;
                    View.Y = Top;
                    Save();
                };
                monitors.DropDownItems.Add(item);
            }
        }

        private void BuildMenu()
        {
            menu.RenderMode = ToolStripRenderMode.System;
            menu.Font = SystemFonts.MenuFont;
            transportMenu = new ToolStripMenuItem("播放 Spotify", null, (s, e) => ChangePlayback());
            menu.Items.Add(transportMenu);
            RefreshTransport();
            var expand = menu.Items.Add("全屏歌词", null, (s, e) => ToggleFullscreen());
            refreshChecks.Add(() => expand.Text = fullscreen == null ? "全屏歌词" : "退出全屏歌词");
            BuildWeChatMenu();
            var monitors = Group(menu.Items, "切换显示器");
            refreshChecks.Add(() => RefreshDisplayMenu(monitors));
            var behavior = Group(menu.Items, "词岛行为").DropDownItems;
            Option(behavior, "鼠标移入时隐藏（岛内任意位置按住 Shift 显示控件）", () => View.HoverHide, () => View.HoverHide = !View.HoverHide);
            Option(behavior, "灵动大陆 · 顶部居中贴边", () => View.DockTop, () =>
            {
                View.DockTop = !View.DockTop;
                ApplyAppearance(true);
            });
            Option(behavior, "暂停或停止时隐藏", () => View.HidePaused, () => View.HidePaused = !View.HidePaused);
            Option(behavior, "当前屏幕全屏时隐藏", () => View.HideFullscreen, () => View.HideFullscreen = !View.HideFullscreen);
            behavior.Add("移动词岛…", null, (s, e) =>
            {
                if (fullscreen != null) fullscreen.Close();
                moving = true;
                View.DockTop = false;
                ApplyAppearance(false);
                Show();
                tray.ShowBalloonTip(2500, "移动词岛", "拖动歌词条并松手，即可保存位置。", ToolTipIcon.Info);
            });
            behavior.Add("恢复到主屏顶部", null, (s, e) =>
            {
                moving = false;
                View.DisplayDevice = null;
                View.X = null;
                View.Y = null;
                View.DockTop = true;
                ApplyAppearance(true);
                Save();
            });
            var display = Group(menu.Items, "歌词显示").DropDownItems;
            Option(display, "歌词居中显示", () => View.CenterText, () =>
            {
                View.CenterText = !View.CenterText;
                ApplyAppearance(false);
            });
            Option(display, "双行 · 当前句与下一句", () => View.TwoLines, () => View.TwoLines = !View.TwoLines);
            Option(display, "歌词换句动效", () => View.AnimateLines, () => View.AnimateLines = !View.AnimateLines);
            Option(display, "优先在第二行显示译文", () => View.Translation, () =>
            {
                View.Translation = !View.Translation;
                if (View.Translation && (lyrics == null || !lyrics.HasTranslation)) RefreshLayers();
            });
            Option(display, "按词源时间逐字高亮", () => View.Karaoke, () =>
            {
                View.Karaoke = !View.Karaoke;
                if (View.Karaoke && (lyrics == null || !lyrics.HasWords)) RefreshLayers();
            });
            Option(display, "逐字歌词优先", () => PreferTimed, () =>
            {
                View.PreferWords = !PreferTimed;
                if (View.PreferWords)
                {
                    View.Karaoke = true;
                    if (lyrics == null || !lyrics.HasWords) RefreshLayers();
                }
            });
            Option(display, "仅显示歌曲信息", () => View.InfoOnly, () => View.InfoOnly = !View.InfoOnly);
            var look = Group(menu.Items, "词岛外观").DropDownItems;
            Option(look, "毛玻璃 · 透出后方窗口", () => View.Glass, () =>
            {
                View.Glass = !View.Glass;
                ReleaseBackdrop();
                nextCapture = 0;
                SetPalette(false);
                Invalidate(true);
            });
            var strength = look.Add("玻璃强度…", null, (s, e) => EditGlass());
            refreshChecks.Add(() => strength.Enabled = View.Glass && !SystemInformation.HighContrast);
            Option(look, "左侧播放与切歌按钮", () => View.ShowTransport, () =>
            {
                View.ShowTransport = !View.ShowTransport;
                ApplyAppearance(false);
            });
            Option(look, "右侧歌曲封面", () => View.ShowCover, () =>
            {
                View.ShowCover = !View.ShowCover;
                RefreshCoverOptions();
            });
            Option(look, "跟随 Spotify 封面主色 · 自动黑白字", () => View.CoverColors, () =>
            {
                View.CoverColors = !View.CoverColors;
                RefreshCoverOptions();
            });
            Option(look, "粗体歌词", () => View.Bold, () =>
            {
                View.Bold = !View.Bold;
                ApplyAppearance(false);
            });
            look.Add("字体和字号…", null, (s, e) =>
            {
                dialogOpen = true;
                try
                {
                    using (var initial = new Font(View.Family, View.FontSize, LyricStyle))
                    using (var f = new FontDialog
                    {
                        Font = initial,
                        ShowEffects = false,
                        MinSize = 8,
                        MaxSize = 22
                    }

                    )
                    {
                        if (f.ShowDialog(this) == DialogResult.OK)
                        {
                            View.Family = f.Font.FontFamily.Name;
                            View.Bold = f.Font.Bold;
                            View.Italic = f.Font.Italic;
                            View.FontSize = f.Font.SizeInPoints;
                            ApplyAppearance(false);
                            Save();
                        }
                    }
                }
                finally
                {
                    dialogOpen = false;
                }
            });
            var zoom = Group(look, "词岛缩放").DropDownItems;
            foreach (int v in new[]
            {
                75,
                90,
                100,
                115,
                130,
                150
            }

            )
                Option(zoom, v + "%", () => View.Zoom == v, () =>
                {
                    View.Zoom = v;
                    ApplyAppearance(false);
                });
            var opacity = Group(look, "整体不透明度").DropDownItems;
            foreach (int v in new[]
            {
                40,
                60,
                80,
                90,
                100
            }

            )
                Option(opacity, v + "%", () => View.Alpha == v, () =>
                {
                    View.Alpha = v;
                    ApplyVisibility();
                });
            menu.Items.Add(new ToolStripSeparator());
            songMenu = Group(menu.Items, "这首歌");
            var sourceNote = songMenu.DropDownItems.Add("当前歌词");
            sourceNote.Enabled = false;
            Edition menuEdition = null;
            var creditSong = songMenu.DropDownItems.Add(CreditLabel, null, (s, e) => {
                if (CurrentSongMenu && menuEdition == edition && !UsingLive && edition != null && edition.Credit != null)
                    OpenCredit(edition.Credit.Link(false));
            });
            var creditAuthor = songMenu.DropDownItems.Add("投稿者", null, (s, e) => {
                if (CurrentSongMenu && menuEdition == edition && !UsingLive && edition != null && edition.Credit != null)
                    OpenCredit(edition.Credit.Link(true));
            });
            var pinCurrent = songMenu.DropDownItems.Add("记住当前版本", null, (s, e) =>
            {
                if (CurrentSongMenu && menuEdition != null && !UsingLive)
                    Pin(menuRecording, menuEdition);
            });
            songMenu.DropDownItems.Add("选择并记住歌词版本…", null, (s, e) => { if (CurrentSongMenu) ChooseVersion(); });
            var exclude = songMenu.DropDownItems.Add("排除此版本", null, (s, e) =>
            {
                if (CurrentSongMenu && !UsingLive && menuEdition == edition) ExcludeVersion(menuEdition);
            });
            var undo = songMenu.DropDownItems.Add("撤销上次排除", null, (s, e) => { if (CurrentSongMenu) UndoExclusion(); });
            songMenu.DropDownItems.Add("导入并记住 LRC、YRC 或 TTML 歌词…", null, (s, e) => { if (CurrentSongMenu) ImportFile(); });
            songMenu.DropDownItems.Add("恢复自动匹配", null, (s, e) =>
            {
                if (!CurrentSongMenu)
                    return;
                if (choice != null)
                {
                    EnsureOwnChoice();
                    choice.Pinned = null;
                    Save();
                }

                LoadTrack(true);
            });
            var replay = songMenu.DropDownItems.Add("回听这一句", null, (s, e) => ReplayLine());
            offsetMenu = Group(songMenu.DropDownItems, "歌词时间");
            var calibrate = offsetMenu.DropDownItems.Add("用此刻校准句首", null, (s, e) => CalibrateLine());
            offsetMenu.DropDownItems.Add("歌词提前 0.25 秒", null, (s, e) => Offset(250));
            offsetMenu.DropDownItems.Add("歌词延后 0.25 秒", null, (s, e) => Offset(-250));
            offsetMenu.DropDownItems.Add("恢复原时间", null, (s, e) => Offset(0));
            menu.Items.Add("听歌统计…", null, (s, e) =>
            {
                if (listeningWindow == null || listeningWindow.IsDisposed)
                    listeningWindow = new ListeningWindow(listening, View.RecordListening, enabled =>
                    {
                        if (!enabled) listening.Stop();
                        View.RecordListening = enabled;
                        Save();
                    });
                if (!listeningWindow.Visible) listeningWindow.Show();
                if (listeningWindow.WindowState == FormWindowState.Minimized)
                    listeningWindow.WindowState = FormWindowState.Normal;
                listeningWindow.Activate();
            });
            menu.Items.Add("歌词诊断…", null, (s, e) =>
            {
                if (diagnostics == null || diagnostics.IsDisposed)
                    diagnostics = new DiagnosticsWindow(DiagnosticsSnapshot);
                if (!diagnostics.Visible) diagnostics.Show();
                if (diagnostics.WindowState == FormWindowState.Minimized)
                    diagnostics.WindowState = FormWindowState.Normal;
                diagnostics.Activate();
            });
            menu.Items.Add("退出定格词岛", null, (s, e) => Close());
            menu.Opening += (s, e) =>
            {
                foreach (var refresh in refreshChecks)
                    refresh();
                menuRecording = recording;
                menuEdition = edition;
                CaptureRehearsalLine();
                replay.Enabled = CanReplayLine;
                calibrate.Enabled = CanCalibrateLine;
                exclude.Enabled = !UsingLive && TrackChoice.VersionKey(edition) != null;
                undo.Enabled = HasExclusions;
                songMenu.Enabled = CurrentSongMenu;
                bool credited = !UsingLive && edition != null && edition.Source == Catalog.UnisonSource && edition.Credit != null;
                creditSong.Visible = creditAuthor.Visible = credited;
                if (credited) creditAuthor.Text = "投稿者 · " + edition.Credit.DisplayName.Replace("&", "&&");
                sourceNote.Text = UsingLive ? "Spotify 桌面歌词 · 实时" : edition == null ? "当前没有同步歌词" : edition.Source + (lyrics.HasWords ? " · 逐字" : " · 逐行") + (HasPinnedLyrics ? " · 已记住" : "");
                offsetMenu.Enabled = !UsingLive;
                pinCurrent.Enabled = !UsingLive && edition != null;
                offsetMenu.Text = "歌词时间  " + ((choice == null ? 0 : choice.OffsetMs) / 1000.0).ToString("+0.00;-0.00;0.00") + " 秒";
            };
        }

        private bool CurrentSongMenu { get { return menuRecording != null && menuRecording == recording; } }

        private void InvalidateSongMenu()
        {
            if (menuRecording == null) return;
            menuRecording = null;
            songMenu.HideDropDown();
            songMenu.Enabled = false;
        }

        private void RefreshLayers()
        {
            if (recording != null && (liveLine == null || PreferTimed) && !HasPinnedLyrics)
                LoadTrack(true, false, true);
        }

        private void EnsureOwnChoice(string selectedId = null)
        {
            // The session may expose only the lead artist. Never write through a borrowed duet pin.
            var previous = choice;
            var song = recording;
            if (selectedId == null && previous != null) selectedId = previous.SpotifyId;
            if (!string.IsNullOrEmpty(selectedId) && string.IsNullOrEmpty(song.SpotifyId))
            {
                song = new Playback { Title = song.Title, Artist = song.Artist, Duration = song.Duration, SpotifyId = selectedId };
                if (previous != null && !string.IsNullOrEmpty(previous.SpotifyId) && previous.SpotifyId != selectedId)
                    previous = null;
            }
            choice = library.Choice(song, true);
            if (previous != null && previous != choice)
            {
                choice.OffsetMs = previous.OffsetMs;
                choice.Pinned = previous.Pinned;
                if (previous.Excluded != null) choice.Excluded = new List<RejectedVersion>(previous.Excluded);
            }
        }

        private void Offset(int delta)
        {
            if (!CurrentSongMenu || UsingLive)
                return;
            EnsureOwnChoice();
            choice.OffsetMs = delta == 0 ? 0 : Math.Max(-30000, Math.Min(30000, choice.OffsetMs + delta));
            Save();
            UpdateText();
        }

        private void Pin(Playback item, Edition version)
        {
            if (item != recording)
            {
                MessageBox.Show(this, "播放曲目已改变，请为当前歌曲重新选择。", "定格词岛");
                return;
            }

            coordinator.Cancel();
            EnsureOwnChoice(version.Source == Catalog.SpotifySource ? version.Id : null);
            choice.Pinned = version;
            UpdateExclusions();
            ClearLive();
            Save();
            Use(version);
        }

        private void ChooseVersion()
        {
            var item = recording;
            if (item == null)
                return;
            dialogOpen = true;
            try
            {
                using (var picker = new VersionPicker(item, View.Karaoke, View.Translation))
                {
                    if (picker.ShowDialog(this) == DialogResult.OK && picker.Selection != null)
                        Pin(item, picker.Selection);
                }
            }
            finally
            {
                dialogOpen = false;
            }
        }

        internal static Edition ReadLocalLyrics(Playback item, string path)
        {
            var file = new System.IO.FileInfo(path);
            if (file.Length > 1024 * 1024)
                throw new System.IO.InvalidDataException("歌词文件超过 1 MB。");
            string raw = Lyrics.ReadFile(path);
            var version = new Edition
            {
                Source = "本地",
                Id = file.Name,
                Title = item.Title,
                Artist = item.Artist,
                Duration = item.Duration
            };
            if (file.Extension.Equals(".ttml", StringComparison.OrdinalIgnoreCase))
                version.Ttml = raw;
            else if (file.Extension.Equals(".yrc", StringComparison.OrdinalIgnoreCase))
                version.WordTiming = raw;
            else
                version.Lrc = raw;
            if (version.Decode().Count == 0)
                throw new System.IO.InvalidDataException("没有识别到有效时间标签。");
            return version;
        }

        private void ImportFile()
        {
            var item = recording;
            if (item == null)
                return;
            dialogOpen = true;
            try
            {
                using (var d = new OpenFileDialog
                {
                    Filter = "同步歌词 (*.lrc;*.yrc;*.ttml)|*.lrc;*.yrc;*.ttml",
                    Title = "为「" + item.Title + "」选择歌词"
                }

                )
                {
                    if (d.ShowDialog(this) != DialogResult.OK)
                        return;
                    Pin(item, ReadLocalLyrics(item, d.FileName));
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "导入歌词");
            }
            finally
            {
                dialogOpen = false;
            }
        }
    }
}
