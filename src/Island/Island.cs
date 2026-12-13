using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace StillLyrics
{
    internal sealed partial class Island : Form
    {
        private readonly BackgroundPlayback reader = new BackgroundPlayback();
        private DiagnosticsWindow diagnostics;
        private CatalogResult lastResult;
        private string spotifyState;
        private long lastReadAt;
        private double glassMilliseconds;
        private readonly SpotifyLiveLyrics spotifyLyrics = new SpotifyLiveLyrics();
        private SpotifyVerse liveVerse;
        private Line liveLine, liveNext;
        private bool probingSpotify;
        private int retrySeconds;
        private long nextProbe, fallbackAfter, lastLiveRead;
        private double livePosition;
        private readonly LyricsCoordinator coordinator;
        private Edition pendingEdition;
        private Line upgradeAfter;
        private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        private readonly NotifyIcon tray = new NotifyIcon();
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private readonly PlaybackClock playbackClock = new PlaybackClock();
        private readonly LineTransition lineTransition = new LineTransition();
        private readonly ContextMenuStrip menu = new ContextMenuStrip();
        private readonly Library library;
        private readonly string settingsPath;
        private Preferences View
        {
            get
            {
                return library.View;
            }
        }

        private Font captionFont, lyricFont;
        private CancellationTokenSource coverLookup;
        private Color? coverColor;
        private Bitmap coverImage;
        private bool WantsCover { get { return View.ShowCover || View.CoverColors; } }
        private long nextCoverRead;
        private bool HasCover { get { return View.CoverColors && coverColor.HasValue; } }
        internal Color Ink { get { var lens = ActiveLens; return lens != null ? lens.Ink :
            View.Compact || HasCover || PaletteAnimating ? CoverColors.Ink(BackColor) : Color.FromArgb(View.Foreground); } }
        private Playback track, recording;
        private Lyrics lyrics;
        private Edition edition;
        private TrackChoice choice;
        private bool reading, closed, dragging, moving, dialogOpen;
        private int misses;
        private long nextRead;
        private Point dragOffset;
        private string message = "等待 Spotify 同步曲目";
        private string lastLine, lastInfo, lastSecondary;
        private int lit;
        private bool previewTranslation;
        private bool animationsAllowed;
        private float dpiScale = 1;
        protected override bool ShowWithoutActivation
        {
            get
            {
                return true;
            }
        }

        internal Island() : this(Library.Load(Library.FilePath), Library.FilePath)
        {
        }

        internal Island(Library library, string path)
        {
            this.library = library;
            settingsPath = path;
            coordinator = new LyricsCoordinator(Path.Combine(Path.GetDirectoryName(path), "LyricsCache"));
            Text = "定格词岛";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            DoubleBuffered = true;
            AutoScaleMode = AutoScaleMode.None;
            ContextMenuStrip = menu;
            InitializeTransport();
            BuildMenu();
            tray.Icon = MakeTrayIcon();
            tray.Text = "定格词岛 · 右键设置";
            tray.ContextMenuStrip = menu;
            tray.Visible = true;
            tray.DoubleClick += (s, e) => menu.Show(Cursor.Position);
            ApplyAppearance(true);
            timer.Interval = 80;
            animationsAllowed = ClientAnimationsEnabled();
            timer.Tick += (s, e) => Tick();
            Shown += (s, e) =>
            {
                timer.Start();
                Tick();
            };
        }

        private void Save()
        {
            try
            {
                library.Save(settingsPath);
            }
            catch (Exception ex)
            {
                MessageBox.Show("设置本次已应用，保存失败。\n" + ex.Message, "定格词岛");
            }
        }

        private int Px(int n)
        {
            return (int)Math.Round(n * dpiScale * View.Zoom / 100.0);
        }

        private async void Tick()
        {
            TickWeChat();
            CheckSeekConfirmation();
            RefreshVisibility(hoverPointer());
            KeepAboveTopTaskbar(clock.ElapsedMilliseconds);
            // Also probe for new movement when the display-paced loop is asleep.
            UpdateBackdrop(clock.ElapsedMilliseconds);
            UpdateText();
            if (reading || clock.ElapsedMilliseconds < nextRead)
                return;
            reading = true;
            try
            {
                var latest = await Task.Run(() => reader.Read());
                if (closed)
                    return;
                if (latest == null)
                {
                    if (++misses >= 2)
                        SetIdle();
                }
                else ObservePlayback(latest);
            }
            catch (Exception)
            {
                if (!closed)
                    SetIdle();
            }
            finally
            {
                nextRead = clock.ElapsedMilliseconds + (track == null ? 1800 : 650);
                reading = false;
                if (!closed)
                    UpdateText();
            }
        }

        private void ObservePlayback(Playback latest)
        {
            lastReadAt = clock.ElapsedMilliseconds;
            misses = 0;
            ObserveSeek(latest);
            playbackClock.Observe(latest, clock.ElapsedMilliseconds);
            track = latest;
            if (!latest.SameRecording(recording))
            {
                recording = latest;
                choice = library.Choice(latest, false);
                lastResult = null;
                spotifyState = "等待读取";
                ResetCover((View.Compact || View.Glass) && View.CoverColors);
                coordinator.Cancel();
                ClearLive();
                nextProbe = 0;
                retrySeconds = 0;
                fallbackAfter = clock.ElapsedMilliseconds + 900;
                message = "正在读取 Spotify 歌词…";
                Use(null);
                LoadTrack(false, true);
            }
            CheckLyricsSource();
            if (WantsCover && coverImage == null && coverLookup == null &&
                clock.ElapsedMilliseconds >= nextCoverRead) FetchCover(recording);
        }

        private void SetIdle()
        {
            ObserveSeek(null);
            ClearLive();
            if (recording != null) ResetCover();
            coordinator.Cancel();
            track = recording = null;
            lastResult = null;
            spotifyState = null;
            choice = null;
            pendingEdition = null;
            upgradeAfter = null;
            lyrics = null;
            edition = null;
            playbackClock.Clear();
            message = "等待 Spotify 同步曲目";
        }

        private void ResetCover(bool holdPalette = false)
        {
            if (coverLookup != null) { coverLookup.Cancel(); coverLookup = null; }
            nextCoverRead = 0;
            if (coverImage != null) { coverImage.Dispose(); coverImage = null; }
            if (!holdPalette) SetCoverPalette(null);
            Invalidate();
        }

        internal void SetCoverPalette(Color? color)
        {
            coverColor = color;
            SetPalette(true);
        }

        private async void FetchCover(Playback item)
        {
            var work = new CancellationTokenSource();
            coverLookup = work;
            try
            {
                var image = await Task.Run(() => BackgroundPlayback.ReadCover(item, work.Token));
                if (closed || work.IsCancellationRequested || recording != item || !WantsCover)
                {
                    if (image != null) image.Dispose();
                    return;
                }
                coverImage = image;
                SetCoverPalette(image == null ? (Color?)null : CoverColors.Dominant(image));
            }
            catch (Exception)
            {
                if (!closed && !work.IsCancellationRequested && recording == item) SetCoverPalette(null);
            }
            finally
            {
                if (coverLookup == work) { coverLookup = null; nextCoverRead = clock.ElapsedMilliseconds + 12000; }
                work.Dispose();
            }
        }

        private void Use(Edition version)
        {
            pendingEdition = null;
            upgradeAfter = null;
            edition = version;
            lyrics = version == null ? null : version.Decode();
            UpdateText();
        }

        private void ClearLive()
        {
            liveVerse = null;
            liveLine = liveNext = null;
        }

        private void CheckLyricsSource()
        {
            if (choice != null && choice.Pinned != null) return;
            long now = clock.ElapsedMilliseconds;
            if (liveLine != null && now - lastLiveRead > 3500) liveLine = liveNext = null;
            if (!probingSpotify && now >= nextProbe) ProbeSpotify(recording, track);
            if (liveLine == null && now >= fallbackAfter) LoadTrack(false);
        }

        private async void ProbeSpotify(Playback item, Playback latest)
        {
            probingSpotify = true;
            try
            {
                var verse = await Task.Run(() => spotifyLyrics.Read(latest));
                if (closed || recording != item || (choice != null && choice.Pinned != null)) return;
                long now = clock.ElapsedMilliseconds;
                double position = playbackClock.Position(now);
                bool changed = verse != null && (liveVerse == null || liveVerse.Index != verse.Index || liveVerse.Text != verse.Text);
                if (changed) livePosition = position;
                if (verse != null && Math.Abs(position - livePosition) < 20)
                {
                    spotifyState = "实时同步中";
                    if (coordinator.Busy) { coordinator.Cancel(); fallbackAfter = now; }
                    if (changed || liveLine == null)
                    {
                        liveLine = liveNext != null && liveVerse.Index + 1 == verse.Index && liveNext.Text == verse.Text
                            ? liveNext : new Line { Text = verse.Text };
                        liveNext = string.IsNullOrWhiteSpace(verse.Next) ? null : new Line { Text = verse.Next };
                    }
                    liveVerse = verse;
                    lastLiveRead = now;
                    nextProbe = now + 250;
                }
                else
                {
                    // A minimized client can freeze its active marker while the phone keeps playing.
                    spotifyState = verse == null ? "未读取到当前句" : "当前行停滞";
                    liveLine = liveNext = null;
                    nextProbe = now + 4000;
                }
            }
            catch (Exception)
            {
                if (!closed && recording == item && (choice == null || choice.Pinned == null))
                {
                    ClearLive();
                    spotifyState = "读取失败";
                    nextProbe = clock.ElapsedMilliseconds + 4000;
                }
            }
            finally { probingSpotify = false; if (!closed) UpdateText(); }
        }

        private async void LoadTrack(bool refresh, bool localOnly = false)
        {
            coordinator.Cancel();
            if (recording == null)
                return;
            if (choice != null && choice.Pinned != null)
            {
                Use(choice.Pinned);
                return;
            }
            if (liveLine != null) return;
            if (refresh) retrySeconds = 0;

            if (!localOnly)
            {
                fallbackAfter = long.MaxValue;
                lastResult = null;
                message = "正在匹配歌词";
                Use(null);
            }
            await coordinator.Load(recording, refresh, localOnly, View.Karaoke, View.Translation, Use, ApplyResult);
        }

        private void ApplyResult(CatalogResult found)
        {
            fallbackAfter = long.MaxValue;
            lastResult = found;
            retrySeconds = found.NextRetrySeconds(retrySeconds);
            if (retrySeconds > 0) fallbackAfter = clock.ElapsedMilliseconds + retrySeconds * 1000;
            message = found.Instrumental ? "纯音乐" : retrySeconds > 0 ? "词库暂不可用 · 将自动重试" : "已识别 · 未匹配同步歌词";
            var best = found.Items.FirstOrDefault();
            if (best != null && best != edition && lyrics != null && track != null && track.Playing)
            {
                Line next;
                var current = lyrics.CurrentAndNext(LyricPosition(), out next);
                if (current != null && next != null && next.At - LyricPosition() <= 8)
                {
                    pendingEdition = best;
                    upgradeAfter = current;
                    return;
                }
            }
            Use(best);
        }

        private double LyricPosition()
        {
            return playbackClock.Position(clock.ElapsedMilliseconds) + (choice == null ? 0 : choice.OffsetMs) / 1000.0;
        }

        internal string[] DiagnosticsSnapshot()
        {
            bool pinned = choice != null && choice.Pinned != null;
            string state = coordinator.Busy && coordinator.Origin == "在线查询" ? "查询中" : "未查询";
            if (coordinator.Origin == "内存缓存" && lastResult != null) state = "使用内存缓存";
            if (coordinator.Origin == "磁盘缓存" && lastResult != null) state = "使用磁盘缓存";
            var report = coordinator.Origin == "在线查询" ? lastResult : null;
            string active = liveLine != null ? "Spotify 实时歌词" : edition == null ? message :
                edition.Source + " · " + (pinned ? "已记住" : coordinator.Origin);
            string retry = !pinned && liveLine == null && retrySeconds > 0 && fallbackAfter != long.MaxValue
                ? Math.Max(0, (fallbackAfter - clock.ElapsedMilliseconds + 999) / 1000) + " 秒后" : "无";
            var display = Screen.FromControl(this).DeviceName;
            using (var monitor = new DisplayFrameClock())
            {
                monitor.SelectOutput(display, displayConfiguration);
                if (monitor.RefreshHz > 1) display += " · " + monitor.RefreshHz + " Hz";
            }
            return new[] {
                track == null ? "等待曲目" : track.Title + " / " + track.Artist,
                reader.Source ?? "等待读取", reader.Expanded ? "已展开" : "最小化或不可见",
                track == null ? "—" : ((clock.ElapsedMilliseconds - lastReadAt) / 1000.0).ToString("F1") + " 秒前",
                active, pinned ? "使用已记住版本" : spotifyState ?? "等待读取",
                report == null ? state : report.NeteaseStatus ?? "未查询",
                report == null ? state : report.LrStatus ?? "未查询",
                report == null ? state : report.WordStatus ?? "未查询",
                retry, display, GlassStatus(),
                library.RecoveryStatus
            };
        }

        private void UpdateText()
        {
            RefreshTransport();
            UpdateProgress();
            string line = message, sub = "", info = "打开电脑版 Spotify，从手机或电脑播放";
            int highlight = 0;
            Line current = null, next = null;
            double position = 0;
            bool translation = false;
            if (track != null)
            {
                info = (track.Playing ? "" : "已暂停  ·  ") + track.Artist + "   /   " + track.Title;
                if (liveLine == null && edition != null && edition.Duration > 0 && Math.Abs(edition.Duration - track.Duration) > 2)
                    info += "   ·   近似版本";
                if (View.InfoOnly)
                {
                    info = track.Playing ? "正在播放" : "已暂停";
                    line = track.Title;
                    sub = track.Artist;
                }
                else if (liveLine != null)
                {
                    position = playbackClock.Position(clock.ElapsedMilliseconds);
                    current = liveLine;
                    next = liveNext;
                    line = current.Text;
                    translation = View.Translation && !string.IsNullOrWhiteSpace(liveVerse.Translation);
                    sub = translation ? liveVerse.Translation : View.TwoLines && next != null ? next.Text : "";
                }
                else if (lyrics != null)
                {
                    position = LyricPosition();
                    current = lyrics.CurrentAndNext(position, out next);
                    if (pendingEdition != null && (current != upgradeAfter || !track.Playing))
                    {
                        edition = pendingEdition;
                        lyrics = edition.Decode();
                        pendingEdition = null;
                        upgradeAfter = null;
                        current = lyrics.CurrentAndNext(position, out next);
                    }
                    line = current == null || current.Text.Length == 0 ? "♪" : current.Text;
                    if (current != null && View.Karaoke)
                        highlight = current.Highlight(position);
                    translation = View.Translation && current != null && !string.IsNullOrWhiteSpace(current.Translation);
                    if (translation)
                        sub = current.Translation;
                    else if (View.TwoLines)
                        sub = next == null ? "" : next.Text;
                }
            }

            if (playbackClock.WaitingForTrack(clock.ElapsedMilliseconds))
            {
                current = next = null;
                line = "等待 Spotify 更新曲目";
                sub = "";
                translation = false;
            }
            bool hadOutgoingLine = lineTransition.Outgoing != null;
            lineTransition.Observe(current, next, position, clock.ElapsedMilliseconds,
                Visible && track != null && track.Playing && View.AnimateLines && animationsAllowed &&
                !View.InfoOnly && (View.Compact || View.TwoLines || translation), translation, sub, highlight);
            bool pageChanged = UpdateLyricLayout(current, next, position);
            UpdateAnimationClock();
            bool timedWords = View.Karaoke && current != null && current.Words.Count > 0;
            bool modeChanged = previewTranslation != translation || compactWordTiming != timedWords;
            compactWordTiming = timedWords;
            previewTranslation = translation;
            if (!pageChanged && !modeChanged && hadOutgoingLine == (lineTransition.Outgoing != null) && line == lastLine && info == lastInfo && sub == lastSecondary && highlight == lit)
                return;
            bool newTitle = line != lastLine || info != lastInfo;
            lastLine = line;
            lastInfo = info;
            lastSecondary = sub;
            lit = highlight;
            if (newTitle)
            {
                AccessibleName = line + " · " + info;
                Text = "定格词岛 · " + AccessibleName;
            }

            Invalidate();
        }

        private const int TimelineHeight = 18;
        private Font timeFont;
        private int progressPixels = -1, elapsedSeconds = -1, totalSeconds;

        private Rectangle TimelineBounds
        {
            get
            {
                int inset = Math.Max(Px(25), (int)(Height * .35f));
                return new Rectangle(inset, Height - Px(TimelineHeight), Math.Max(0, Width - 2 * inset), Px(TimelineHeight - 3));
            }
        }

        private Rectangle ProgressBounds
        {
            get
            {
                var row = TimelineBounds;
                int label = Px(track != null && track.Duration >= 3600 ? 61 : 40);
                return new Rectangle(row.Left + label, row.Top, Math.Max(0, row.Width - 2 * label), row.Height);
            }
        }

        private void UpdateProgress()
        {
            var bar = ProgressBounds;
            int filled = -1, elapsed = -1;
            int duration = track == null ? 0 : track.Duration;
            if (duration > 0)
            {
                double position = scrubTrack != null || pendingSeek != null ? seekSeconds :
                    Math.Max(0, Math.Min(duration, playbackClock.Position(clock.ElapsedMilliseconds)));
                filled = (int)Math.Round(bar.Width * position / duration);
                elapsed = (int)position;
            }
            if (filled == progressPixels && elapsed == elapsedSeconds && duration == totalSeconds) return;
            progressPixels = filled;
            elapsedSeconds = elapsed;
            totalSeconds = duration;
            if (Visible && !notice.Active) Invalidate(TimelineBounds);
        }

        private static string TimeLabel(int seconds)
        {
            return seconds >= 3600 ? string.Format("{0}:{1:00}:{2:00}", seconds / 3600, seconds / 60 % 60, seconds % 60)
                : string.Format("{0}:{1:00}", seconds / 60, seconds % 60);
        }

        private void PaintProgress(Graphics g)
        {
            var bar = ProgressBounds;
            if (elapsedSeconds < 0 || totalSeconds <= 0 || bar.Width == 0 || !g.IsVisible(TimelineBounds)) return;
            var row = TimelineBounds;
            float y = row.Top + row.Height * .53f;
            float head = bar.Left + progressPixels;
            int step = 1;
            double minimum = (double)totalSeconds * Px(5) / bar.Width;
            foreach (int interval in TickIntervals)
                if (interval >= minimum) { step = interval; break; }
            if (minimum > TickIntervals[TickIntervals.Length - 1]) step = (int)Math.Ceiling(minimum);
            var accent = CompactColor(Ink.GetBrightness() > .5f ? Color.FromArgb(255, 191, 102) : Color.FromArgb(137, 52, 25), Ink, 3);
            using (var past = new Pen(Color.FromArgb(190, Ink), Math.Max(1, Px(1))))
            using (var future = new Pen(Color.FromArgb(90, Ink), past.Width))
            using (var needle = new SolidBrush(accent))
            using (var digits = new SolidBrush(Ink))
            using (var fmt = new StringFormat(StringFormatFlags.NoWrap))
            {
                fmt.LineAlignment = StringAlignment.Center;
                g.DrawString(TimeLabel(elapsedSeconds), timeFont, digits, new RectangleF(row.Left, row.Top, bar.Left-row.Left, row.Height), fmt);
                fmt.Alignment = StringAlignment.Far;
                g.DrawString("−" + TimeLabel(totalSeconds - elapsedSeconds), timeFont, digits,
                    new RectangleF(bar.Right, row.Top, row.Right-bar.Right, row.Height), fmt);
                for (long sec = 0; sec <= totalSeconds; sec += step)
                {
                    float x = bar.Left + bar.Width * (sec / (float)totalSeconds);
                    int tick = Px(sec % 60 == 0 ? 7 : sec % 15 == 0 ? 5 : 3);
                    g.DrawLine(x <= head ? past : future, x, y-tick/2f, x, y+tick/2f);
                }
                float tip = Px(3);
                g.FillPolygon(needle, new[] { new PointF(head-tip, y-Px(6)), new PointF(head+tip, y-Px(6)), new PointF(head, y-Px(2)) });
                g.FillRectangle(needle, head-past.Width/2, y-Px(3), past.Width, Px(8));
            }
        }

        private static readonly int[] TickIntervals = { 1, 2, 5, 10, 15, 30, 60, 120, 300, 600, 1800, 3600 };

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            SyncEdge();
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            if (notice.Active && !noticeExitStart.HasValue)
            {
                PaintNotice(g, NoticeAnimationAge());
                return;
            }
            if (View.Compact)
            {
                PaintCompact(g);
                PaintProgress(g);
                if (noticeExitStart.HasValue) PaintNotice(g, exitCardAge);
                return;
            }
            using (var accent = new SolidBrush(HasCover ? Ink : Color.FromArgb(View.Accent)))
            using (var fg = new SolidBrush(Ink))
            using (var format = (StringFormat)StringFormat.GenericDefault.Clone())
            {
                format.Trimming = StringTrimming.EllipsisCharacter;
                format.FormatFlags = StringFormatFlags.NoWrap;
                format.LineAlignment = StringAlignment.Center;
                var column = TextColumn;
                format.Alignment = View.CenterText ? StringAlignment.Center : StringAlignment.Near;
                var header = new RectangleF(column.Left, Px(4), column.Width, Px(25));
                if (!View.CenterText)
                {
                    g.FillEllipse(accent, column.Left + Px(2), Px(14), Px(6), Px(6));
                    header.X += Px(14);
                    header.Width -= Px(14);
                }
                g.DrawString(lastInfo ?? "定格词岛", captionFont, fg, header, format);
                if (View.ShowCover && coverImage != null)
                    g.DrawImage(coverImage, CoverBounds);
                bool two = View.InfoOnly || View.TwoLines || previewTranslation || (View.Translation && liveLine == null && lyrics != null && lyrics.HasTranslation);
                int secondaryHeight = Math.Max(Px(24), lyricFont.Height + Px(2));
                var box = new RectangleF(column.Left, Px(28), column.Width, column.Height - Px(28) - (two ? secondaryHeight : 0));
                string text = lastLine ?? message;
                if (!two && lyricLayout == null)
                    format.FormatFlags &= ~StringFormatFlags.NoWrap;
                var second = new RectangleF(column.Left, column.Bottom - secondaryHeight, column.Width, secondaryHeight);
                var clip = g.Save();
                g.SetClip(new RectangleF(column.Left, box.Top, column.Width, column.Height - box.Top), CombineMode.Intersect);
                PaintRows(g, format, box, second, text, two, clock.Elapsed.TotalMilliseconds);
                g.Restore(clip);
            }
            PaintProgress(g);
            if (noticeExitStart.HasValue) PaintNotice(g, exitCardAge);
        }

        private void PaintRows(Graphics g, StringFormat format, RectangleF main, RectangleF second, string text, bool two, double now)
        {
            float p = animationsAllowed && lineTransition.Outgoing != null ? lineTransition.Progress(now) : 1f;
            float step = second.Y + second.Height / 2 - main.Y - main.Height / 2;
            float secondaryAlpha = HasCover ? 1f : 0.76f;
            bool promote = lineTransition.PromotePreview;
            if (p < 1 && lineTransition.Outgoing != null)
            {
                var old = main;
                old.Y -= (promote ? step : Px(8)) * p;
                DrawLyricPage(g, format, old, outgoingLayout, outgoingRow, lineTransition.Outgoing.Text, 1 - p, false, lineTransition.OldHighlight);
                if (!promote)
                {
                    var oldSub = second;
                    oldSub.Y -= Px(8) * p;
                    DrawRow(g, format, oldSub, lineTransition.OldSecondary, captionFont, secondaryAlpha * (1 - p), 0);
                }
                main.Y += (promote ? step : Px(8)) * (1 - p);
                second.Y += (promote ? step : Px(8)) * (1 - p);
            }
            DrawCurrentPage(g, format, main, text, promote ? secondaryAlpha + (1f - secondaryAlpha) * p : p, false);
            if (two)
                DrawRow(g, format, second, lastSecondary, previewTranslation || View.InfoOnly ? captionFont : lyricFont, secondaryAlpha * p, 0);
        }

        private void DrawRow(Graphics g, StringFormat format, RectangleF box, string text, Font font, float alpha, int highlight)
        {
            if (string.IsNullOrEmpty(text) || alpha <= 0) return;
            int opacity = (int)Math.Round(255 * alpha);
            using (var brush = new SolidBrush(Color.FromArgb(opacity, Ink)))
                g.DrawString(text, font, brush, box, format);
            if (highlight <= 0) return;
            format.SetMeasurableCharacterRanges(new[] { new CharacterRange(0, Math.Min(highlight, text.Length)) });
            using (var range = g.MeasureCharacterRanges(text, font, box, format)[0])
            using (var brush = new SolidBrush(Color.FromArgb(opacity, HasCover ? Ink : Color.FromArgb(View.Accent))))
            {
                var state = g.Save();
                g.SetClip(range, CombineMode.Intersect);
                if (HasCover)
                {
                    using (var underlined = new Font(font, font.Style | FontStyle.Underline))
                        g.DrawString(text, underlined, brush, box, format);
                }
                else g.DrawString(text, font, brush, box, format);
                g.Restore(state);
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left)
            {
                if (notice.Active)
                {
                    if (openingWeChat || !OverNotice(e.Location)) return;
                    noticePressed = true;
                    Capture = true;
                    return;
                }
                if (OverScale(e.Location))
                {
                    if (!CanUsePlaybackControls || pendingSeek != null) return;
                    scrubTrack = track;
                    Capture = true;
                    PreviewSeek(e.X);
                    return;
                }
                dragging = true;
                dragOffset = e.Location;
                Capture = true;
            }
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!Capture) { noticePressed = false; CancelScrub(); }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (scrubTrack != null) { PreviewSeek(e.X); return; }
            if (!notice.Active) Cursor = OverScale(e.Location) && CanUsePlaybackControls ? Cursors.Hand : Cursors.Default;
            if (dragging)
                Location = new Point(Cursor.Position.X - dragOffset.X, Cursor.Position.Y - dragOffset.Y);
            else if (Visible && View.HoverHide)
                RefreshVisibility(hoverPointer());
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (scrubTrack != null && e.Button == MouseButtons.Left)
            {
                PreviewSeek(e.X);
                CommitSeek();
                return;
            }
            if (noticePressed && e.Button == MouseButtons.Left)
            {
                noticePressed = false;
                bool open = Capture && OverNotice(e.Location);
                Capture = false;
                if (open) OpenWeChat();
                return;
            }
            if (!dragging)
                return;
            dragging = false;
            moving = false;
            Capture = false;
            View.DisplayDevice = Screen.FromControl(this).DeviceName;
            View.X = Left;
            View.Y = Top;
            ApplyAppearance(false);
            Save();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) ReleaseEdge();
            base.Dispose(disposing);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            closed = true;
            if (diagnostics != null) diagnostics.Dispose();
            animationGeneration++;
            if (glassSampler != null) { glassSampler.Dispose(); glassSampler = null; }
            ReleaseBackdrop();
            StopWeChat();
            if (coverLookup != null) coverLookup.Cancel();
            if (coverImage != null) { coverImage.Dispose(); coverImage = null; }
            transportTip.Dispose();
            compactLogoTimer.Dispose();
            ClearGlass();
            if (glassOutline != null) { glassOutline.Dispose(); glassOutline = null; }
            timer.Stop();
            coordinator.Cancel();
            tray.Visible = false;
            var icon = tray.Icon;
            tray.Dispose();
            icon.Dispose();
            timer.Dispose();
            if (noticeFont != null) noticeFont.Dispose();
            if (timeFont != null) timeFont.Dispose();
            if (noticeSenderFont != null) noticeSenderFont.Dispose();
            lyricFont.Dispose();
            smallLyricFont.Dispose();
            captionFont.Dispose();
            menu.Dispose();
            base.OnFormClosed(e);
        }
    }
}
