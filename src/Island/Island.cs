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
        private readonly ListeningHistory listening;
        private ListeningWindow listeningWindow;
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
        private bool WantsCover { get { return View.ShowCover || View.CoverColors || fullscreen != null; } }
        private long nextCoverRead;
        private bool HasCover { get { return View.CoverColors && coverColor.HasValue; } }
        internal Color Ink { get { var lens = ActiveLens; return lens != null ? lens.Ink :
            CoverColors.Ink(BackColor); } }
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

        internal Island(Library library, string path, bool readOnly = false)
        {
            this.library = library;
            settingsPath = readOnly ? null : path;
            coordinator = new LyricsCoordinator(Path.Combine(Path.GetDirectoryName(path), "LyricsCache"), readOnly: readOnly);
            listening = new ListeningHistory(Path.Combine(Path.GetDirectoryName(path), "ListeningHistory"));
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

        partial void OnSettingsFailure(Exception error);

        private void Save()
        {
            if (settingsPath == null) return;
            try
            {
                library.Save(settingsPath);
            }
            catch (Exception ex)
            {
                OnSettingsFailure(ex);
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
            if (View.RecordListening) listening.Observe(latest, lastReadAt, DateTime.UtcNow);
            ObserveSeek(latest);
            playbackClock.Observe(latest, clock.ElapsedMilliseconds);
            track = latest;
            // Windows may supply the album after a provisional disk hit from the visible bar.
            if (!latest.SameRecording(recording) || (string.IsNullOrEmpty(recording.SpotifyId) && !string.IsNullOrEmpty(latest.SpotifyId)) ||
                (string.IsNullOrWhiteSpace(recording.Album) && !string.IsNullOrWhiteSpace(latest.Album) &&
                    (edition == null || (lastResult != null && !latest.CompatibleAlbum(lastResult.CachedAlbum)))))
            {
                InvalidateSongMenu();
                recording = latest;
                choice = library.Choice(latest, false);
                UpdateExclusions();
                lastResult = null;
                spotifyState = "等待读取";
                ResetCover(View.CoverColors);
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
            listening.Stop();
            InvalidateSongMenu();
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
            if (pressedCover != null) Capture = false;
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
            bool large = fullscreen != null;
            var work = new CancellationTokenSource();
            coverLookup = work;
            try
            {
                var image = await Task.Run(() => BackgroundPlayback.ReadCover(item, work.Token, large));
                if (closed || work.IsCancellationRequested || recording != item || !WantsCover)
                {
                    if (image != null) image.Dispose();
                    return;
                }
                if (image == null && coverImage != null) return;
                if (coverImage != null) coverImage.Dispose();
                coverImage = image;
                SetCoverPalette(image == null ? (Color?)null : CoverColors.Dominant(image));
            }
            catch (Exception)
            {
                if (!closed && !work.IsCancellationRequested && recording == item && coverImage == null) SetCoverPalette(null);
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

        private bool PreferTimed { get { return View.Karaoke && View.PreferWords; } }
        private bool BackgroundTimed { get { return track != null && track.PlayerMinimized && lyrics != null; } }
        private bool UsingLive { get { return liveLine != null && !BackgroundTimed && !(PreferTimed && lyrics != null && lyrics.HasWords); } }

        // Keep damaged pins on disk for recovery, but never let them block other sources.
        private bool HasPinnedLyrics
        {
            get { return recording != null && choice != null && Catalog.Allowed(recording, choice.Pinned) && choice.Pinned.Decode().Count > 0; }
        }

        private void CheckLyricsSource()
        {
            if (HasPinnedLyrics) return;
            long now = clock.ElapsedMilliseconds;
            if (liveLine != null && now - lastLiveRead > 3500) liveLine = liveNext = null;
            if (BackgroundTimed)
            {
                // A hidden Spotify window can keep the same active line even across a track change.
                ClearLive();
                spotifyState = "后台使用同步歌词";
                nextProbe = 0;
            }
            else if (!probingSpotify && now >= nextProbe) ProbeSpotify(recording, track);
            // The live panel only exposes a verse. Finish collecting a timed copy even while it is visible.
            if (!coordinator.Busy && now >= fallbackAfter) LoadTrack(false);
        }

        private async void ProbeSpotify(Playback item, Playback latest)
        {
            probingSpotify = true;
            try
            {
                var verse = await Task.Run(() => spotifyLyrics.Read(latest));
                if (closed || recording != item || HasPinnedLyrics || BackgroundTimed) return;
                long now = clock.ElapsedMilliseconds;
                double position = playbackClock.Position(now);
                bool changed = verse != null && (liveVerse == null || liveVerse.Index != verse.Index || liveVerse.Text != verse.Text);
                if (changed) livePosition = position;
                if (verse != null && Math.Abs(position - livePosition) < 20)
                {
                    spotifyState = "实时同步中";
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
                if (!closed && recording == item && !HasPinnedLyrics)
                {
                    ClearLive();
                    spotifyState = "读取失败";
                    nextProbe = clock.ElapsedMilliseconds + 4000;
                }
            }
            finally { probingSpotify = false; if (!closed) UpdateText(); }
        }

        private async void LoadTrack(bool refresh, bool localOnly = false, bool supplement = false)
        {
            coordinator.Cancel();
            if (recording == null)
                return;
            if (HasPinnedLyrics)
            {
                Use(choice.Pinned);
                return;
            }
            if (refresh) retrySeconds = 0;

            // A disk hit from before TTML support must stay visible while checking its recording ID.
            if (!localOnly && !refresh && lastResult != null && lastResult.NeedsWordLookup && edition == lastResult.Items[0])
            {
                fallbackAfter = long.MaxValue;
                if (View.Karaoke) await coordinator.UpgradeCachedWords(recording, lastResult, View.Translation, ApplyResult);
                return;
            }
            var keep = supplement ? edition : null;
            if (!localOnly)
            {
                fallbackAfter = long.MaxValue;
                if (keep == null)
                {
                    lastResult = null;
                    message = "正在匹配歌词";
                    Use(null);
                }
            }
            await coordinator.Load(recording, refresh, localOnly, View.Karaoke, View.Translation, ApplyBest, ApplyResult, keep);
        }

        private void ApplyResult(CatalogResult found)
        {
            fallbackAfter = long.MaxValue;
            lastResult = found;
            retrySeconds = found.NextRetrySeconds(retrySeconds);
            if (retrySeconds > 0) fallbackAfter = clock.ElapsedMilliseconds + retrySeconds * 1000L;
            else if (View.Karaoke && found.NeedsWordLookup) fallbackAfter = clock.ElapsedMilliseconds + 900;
            message = found.Instrumental ? "纯音乐" : retrySeconds > 0 ? "词库暂不可用 · 将自动重试" : "已识别 · 未匹配同步歌词";
            ApplyBest(found.Items.FirstOrDefault());
        }

        private void ApplyBest(Edition best)
        {
            if (best != null && IsExcluded(best)) return;
            if (best != null && best != edition && !UsingLive && lyrics != null && track != null && track.Playing)
            {
                Line next;
                double now = LyricPosition();
                var current = lyrics.CurrentAndNext(now, out next);
                // Adding timing to the exact text already on screen is safe mid-phrase.
                // A different sentence waits for a nearby boundary to avoid a visible correction.
                bool sameWords = current != null && !lyrics.HasWords && best.Decode().HasWords &&
                    current.Text == best.Decode().At(now);
                if (!sameWords && current != null && next != null && next.At - now <= 8)
                {
                    pendingEdition = best;
                    upgradeAfter = current;
                    return;
                }
            }
            Use(best);
        }

        private double LyricPosition(double? preview = null)
        {
            return (preview ?? playbackClock.Position(clock.ElapsedMilliseconds)) +
                (choice == null ? 0 : choice.OffsetMs) / 1000.0;
        }

        internal string[] DiagnosticsSnapshot()
        {
            bool pinned = HasPinnedLyrics;
            string state = coordinator.Busy && coordinator.Origin == "在线查询" ? "查询中" : "未查询";
            if (coordinator.Origin == "内存缓存" && lastResult != null) state = "使用内存缓存";
            if (coordinator.Origin == "磁盘缓存" && lastResult != null) state = "使用磁盘缓存";
            var report = coordinator.Origin == "在线查询" ? lastResult : null;
            string active = UsingLive ? "Spotify 实时歌词" : edition == null ? message :
                edition.Source + " · " + (pinned ? "已记住" : coordinator.Origin);
            string retry = !pinned && retrySeconds > 0 && fallbackAfter != long.MaxValue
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
                lastResult != null && lastResult.WordStatus != null ? lastResult.WordStatus : state,
                retry, display, GlassStatus(),
                choice != null && choice.Pinned != null && !pinned && !IsExcluded(choice.Pinned) ? library.RecoveryStatus + " · 已跳过无效的固定歌词" : library.RecoveryStatus,
                report == null ? state : report.HubStatus ?? "无需补查",
                report == null ? state : report.UnisonStatus ?? "无需补查"
            };
        }

        private void UpdateText()
        {
            RefreshTransport();
            UpdateProgress();
            bool previewing = fullscreen != null && (scrubTrack != null || pendingSeek != null);
            string line = message, sub = "", info = "打开电脑版 Spotify，从手机或电脑播放";
            int highlight = 0;
            Line current = null, next = null;
            double position = 0;
            bool translation = false;
            displayedCredit = null;
            if (track != null)
            {
                // A live line can arrive between a catalog preview and the next timed phrase.
                // It must not keep a queued word upgrade waiting indefinitely.
                if (pendingEdition != null && lyrics != null &&
                    (!track.Playing || lyrics.CurrentAndNext(LyricPosition(), out next) != upgradeAfter))
                {
                    edition = pendingEdition;
                    lyrics = edition.Decode();
                    pendingEdition = null;
                    upgradeAfter = null;
                    next = null;
                }
                info = (track.Playing ? "" : "已暂停  ·  ") + track.Artist + "   /   " + track.Title;
                if (!UsingLive && edition != null && edition.Duration > 0 && Math.Abs(edition.Duration - track.Duration) > 2)
                    info += "   ·   近似版本";
                if (View.InfoOnly && fullscreen == null)
                {
                    info = track.Playing ? "正在播放" : "已暂停";
                    line = track.Title;
                    sub = track.Artist;
                }
                else if (UsingLive)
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
                    // Only the displayed lyric follows a drag. Keep the actual clock,
                    // listening history and edition matching anchored to the player.
                    position = previewing ? LyricPosition(seekSeconds) : LyricPosition();
                    current = lyrics.CurrentAndNext(position, out next);
#if COMPACT_PREVIEW
                    if (current == null) current = lyrics.SecondVoice(position);
#endif
                    line = current == null || current.Text.Length == 0 ? "♪" : current.Text;
                    if (edition != null && edition.Source == Catalog.UnisonSource && edition.Credit != null &&
                        ((current == null || current.Text.Length == 0)
                            ? position < lyrics.FirstVocal || position >= lyrics.LastVocal
                            : next == null && double.IsInfinity(current.Until) && position >= current.At + 7 && position >= track.Duration - 4))
                    {
                        displayedCredit = edition.Credit;
                        line = CreditLabel + " · " + displayedCredit.DisplayName;
                        current = null;
                    }
                    if (current != null && View.Karaoke)
                        highlight = current.Highlight(position);
                    translation = View.Translation && current != null && !string.IsNullOrWhiteSpace(current.Translation);
                    if (translation)
                        sub = current.Translation;
                    else if (View.TwoLines)
                        sub = next == null ? "" : next.Text;
                }
            }

            bool waiting = playbackClock.WaitingForTrack(clock.ElapsedMilliseconds);
            if (waiting)
            {
                displayedCredit = null;
                current = next = null;
                line = "等待 Spotify 更新曲目";
                sub = "";
                translation = false;
            }
            bool hadOutgoingLine = lineTransition.Outgoing != null;
#if COMPACT_PREVIEW
            bool secondaryChanged = UpdateSecondary(current, position);
            if (secondVoice != null)
            {
                translation = false;
                sub = secondVoice.Text;
            }
#endif
            lineTransition.Observe(current, next, position, clock.ElapsedMilliseconds,
                !previewing && (Visible || fullscreen != null) && track != null && track.Playing && View.AnimateLines && animationsAllowed &&
                (!View.InfoOnly || fullscreen != null), translation, sub, highlight);
            if (fullscreen != null)
                fullscreen.Synchronize(current, next, position, line, translation ? sub : null, highlight, waiting);
            bool pageChanged = UpdateLyricLayout(current, next, position);
            UpdateAnimationClock();
            bool timedWords = View.Karaoke && current != null && current.Words.Count > 0;
            bool modeChanged = previewTranslation != translation || compactWordTiming != timedWords;
#if COMPACT_PREVIEW
            modeChanged |= secondaryChanged;
#endif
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
            if (slidePixels != 0) g.TranslateTransform(0, -slidePixels);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            if (notice.Active && !noticeExitStart.HasValue)
            {
                PaintNotice(g, NoticeAnimationAge());
                return;
            }
            PaintCompact(g);
            PaintProgress(g);
            if (View.ShowTransport && !compactControlsOpen)
                PaintCollapsedTransport(g);
            PaintSpeaker(g);
            PaintFullscreenKey(g);
            if (noticeExitStart.HasValue) PaintNotice(g, exitCardAge);
            if (slidePixels != 0) g.TranslateTransform(0, slidePixels);
            PaintTopShade(g, ClientRectangle, excludeButtons: true);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            bool speaker = OverSpeaker(e.Location);
            if (volumeOpen && !speaker) CloseVolume();
            if (e.Button == MouseButtons.Left && OverFullscreen(e.Location))
            {
                pressedFullscreen = true;
                Capture = true;
                Invalidate();
                return;
            }
            if (speaker && e.Button == MouseButtons.Left)
            {
                pressedSpeaker = true;
                Capture = true;
                Invalidate();
                return;
            }
            if (e.Button == MouseButtons.Left)
            {
                if (notice.Active)
                {
                    if (openingWeChat || !OverNotice(e.Location)) return;
                    noticePressed = true;
                    Capture = true;
                    return;
                }
                if (OverCover(e.Location) && shiftHeld())
                {
                    pressedCover = coverImage;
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
                pressedCredit = CreditLink(e.Location);
                if (pressedCredit != null) { Capture = true; return; }
                dragging = true;
                dragOffset = e.Location;
                Capture = true;
            }
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (Capture) return;
            noticePressed = false;
            pressedSpeaker = false;
            pressedFullscreen = false;
            pressedCredit = null;
            pressedCover = null;
            CancelScrub();
            if (dragging)
            {
                // Alt+Tab and other capture transfers can swallow the eventual mouse-up.
                dragging = moving = false;
                if (!closed && !Disposing) ApplyAppearance(true);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (scrubTrack != null) { PreviewSeek(e.X); return; }
            if (!notice.Active) UpdatePlaybackCursor(e.Location);
            if (dragging)
                Location = new Point(Cursor.Position.X - dragOffset.X, Cursor.Position.Y - dragOffset.Y);
            else if (Visible && (View.HoverHide || (View.ShowTransport && transport.Bounds.Contains(e.Location))))
                RefreshVisibility(hoverPointer());
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (pressedCredit != null && e.Button == MouseButtons.Left)
            {
                string link = pressedCredit;
                pressedCredit = null;
                bool open = Capture && link == CreditLink(e.Location);
                Capture = false;
                if (open) OpenCredit(link);
                return;
            }
            if (pressedFullscreen && e.Button == MouseButtons.Left)
            {
                bool open = Capture && OverFullscreen(e.Location);
                pressedFullscreen = false;
                Capture = false;
                Invalidate();
                if (open) ToggleFullscreen();
                return;
            }
            if (pressedSpeaker && e.Button == MouseButtons.Left)
            {
                pressedSpeaker = false;
                bool valid = Capture && OverSpeaker(e.Location);
                Capture = false;
                Invalidate();
                if (valid) OpenVolume();
                return;
            }
            if (pressedCover != null && e.Button == MouseButtons.Left)
            {
                bool open = Capture && pressedCover == coverImage && shiftHeld() && OverCover(e.Location);
                pressedCover = null;
                Capture = false;
                if (open) OpenSpotify();
                return;
            }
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
            // Dispose can run without FormClosed when a window has not been shown.
            if (disposing && coordinator != null) coordinator.Cancel();
            if (disposing && fullscreen != null) fullscreen.Dispose();
            if (disposing && listening != null) listening.Dispose();
            if (disposing)
            {
                if (audio != null) audio.Dispose();
                if (strip != null) strip.Dispose();
            }
#if COMPACT_PREVIEW
            if (disposing) ReleasePreview();
#else
            if (disposing && stationaryRegion != null) { stationaryRegion.Dispose(); stationaryRegion = null; }
#endif
            if (disposing) ReleaseEdge();
            base.Dispose(disposing);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            closed = true;
            CloseVolume(true);
            CancelRehearsal();
            if (pendingSeek != null) EndSeek(null);
            if (diagnostics != null) diagnostics.Dispose();
            if (fullscreen != null) { fullscreen.Dispose(); fullscreen = null; }
            if (listeningWindow != null) listeningWindow.Dispose();
            listening.Dispose();
            animationGeneration++;
            if (glassSampler != null) { glassSampler.Dispose(); glassSampler = null; }
            ReleaseBackdrop();
            StopWeChat();
            if (coverLookup != null) coverLookup.Cancel();
            if (coverImage != null) { coverImage.Dispose(); coverImage = null; }
            transportTip.Dispose();
            compactLogoTimer.Dispose();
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
