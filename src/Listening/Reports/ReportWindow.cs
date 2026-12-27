using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace StillLyrics
{
    internal sealed partial class ReportWindow : NativeFrame
    {
        private readonly ListeningHistory history;
        private ReportAnalysis snapshot;
        private ReportDescription description;
        private ArtworkRenderer renderer;
        private Dictionary<string, string[]> catalog;
        private readonly string[] previous = new string[3];
        private static readonly string[] Kinds = { "month", "quarter", "year" };
        private static readonly string[] Sheets = { "story", "review", "insights" };
        private readonly Timer frames = new Timer { Interval = 15 };
        private readonly Stopwatch elapsed = new Stopwatch();
        private Task frameTask = Task.FromResult(0), movieTask = Task.FromResult(0);
        private System.Threading.CancellationTokenSource cancellation;
        private int position, wanted, renderGeneration;
        private string key;
        private byte[] picture;
        private bool busy, encoding, seeking;
        private Control focusAfterUpdate;
        private readonly Control[] content;

        [DllImport("user32.dll")]
        private static extern bool SystemParametersInfo(uint action, uint param, out int value, uint flags);

        internal ReportWindow() : this(null) { }

        internal ReportWindow(ListeningHistory history)
        {
            this.history = history;
            Text = "听歌报告 · 定格词岛";
            ShowIcon = false;
            StartPosition = FormStartPosition.CenterScreen;
            SuspendLayout();
            Font = SystemFonts.MessageBoxFont;
            BuildLayout();
            content = new Control[] { sheet, hours, preview, play, seek, clock, reading, pick, choice, names, dates, save, video };
            ResumeLayout(true);
            SetBusy(true);
            reload.Click += (s, e) => LoadReport(true);
            hours.Click += (s, e) => OpenHours();
            kind.SelectedIndexChanged += (s, e) => LoadReport(false);
            period.SelectedIndexChanged += (s, e) => {
                if (busy || period.SelectedIndex < 0) return;
                previous[kind.SelectedIndex] = KeysForKind[period.SelectedIndex];
                LoadReport(false);
            };
            choice.SelectedIndexChanged += (s, e) => Redraw(true);
            sheet.SelectedIndexChanged += (s, e) => Redraw(true);
            names.CheckedChanged += (s, e) => Redraw(false);
            dates.CheckedChanged += (s, e) => Redraw(false);
            save.Click += (s, e) => Export(false);
            video.Click += (s, e) => Export(true);
            play.Click += (s, e) => {
                if (frames.Enabled) StopPlayback(false);
                else StartPlayback();
            };
            seek.Scroll += (s, e) => { StopPlayback(false); ShowPosition(seek.Value); };
            frames.Tick += (s, e) => {
                int t = (int)Math.Min(seek.Maximum, position + elapsed.ElapsedMilliseconds);
                if (t >= seek.Maximum) StopPlayback(true);
                else if (t - seek.Value >= 30) ShowPosition(t);
            };
            Resize += (s, e) => { if (WindowState == FormWindowState.Minimized) StopPlayback(true); };
#if CHECK
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Location = new Point(-6500, -5000);
            Shown += (s, e) => Inspect();
#endif
            Shown += (s, e) => { busy = false; LoadReport(true); };
        }

        private static string Local
        {
            get
            {
                string path = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                if (String.IsNullOrEmpty(path)) throw new DirectoryNotFoundException();
                return path;
            }
        }

        internal static string HistoryDirectory { get { return Path.Combine(Local, "StillLyrics", "ListeningHistory"); } }

        internal static ReportAnalysis ReadSnapshot(string path)
        {
            var store = new ListeningStore(path);
            return new ReportAnalysis(SpotifyHistory.Combine(store.ReadLocal(), store.ReadImported()), DateTime.Today);
        }

        private string[] KeysForKind { get { return catalog[Kinds[kind.SelectedIndex]]; } }
        private bool IsStory { get { return sheet.SelectedIndex == 0; } }

        private void OpenHours()
        {
            if (busy || description == null) return;
            StopPlayback(false);
            // Use the displayed period, including its import/deduplication rules. Never reread the history here.
            using (var window = new HourDialWindow(FormatPeriod(key), description.d.Hours))
            {
#if CHECK
                window.StartPosition = FormStartPosition.Manual;
                window.Location = Location;
                window.ShowInTaskbar = false;
#endif
                window.ShowDialog(this);
            }
            if (!IsDisposed && hours.CanFocus) hours.Focus();
        }

        private void SetBusy(bool value)
        {
            if (value && !busy && ContainsFocus && !reading.ContainsFocus) focusAfterUpdate = ActiveControl;
            busy = value;
            bool loaded = description != null;
            bool playable = loaded && picture != null && !busy;
            reload.Enabled = !busy;
            hours.Enabled = !busy && loaded;
            kind.Enabled = period.Enabled = !busy && catalog != null && KeysForKind.Length > 0;
            sheet.Enabled = choice.Enabled = names.Enabled = dates.Enabled = !busy && loaded;
            save.Enabled = playable;
            play.Enabled = seek.Enabled = playable && IsStory;
            video.Enabled = encoding || (playable && IsStory);
            video.Text = encoding ? "取消生成" : "导出短片";
            save.Text = new[] { "保存故事图", "保存回顾图", "保存分析图" }[sheet.SelectedIndex];
            foreach (var control in content) control.Visible = loaded;
            pick.Visible = choice.Visible = dates.Visible = play.Visible = seek.Visible =
                clock.Visible = video.Visible = loaded && IsStory;
            if (loaded) Arrange();
            else
            {
                status.SetBounds(Px(32),head,Math.Max(1,ClientSize.Width-Px(64)),Math.Max(1,ClientSize.Height-head));
                Invalidate();
            }
            if (!busy)
            {
                if (ContainsFocus && !reading.ContainsFocus && focusAfterUpdate != null && focusAfterUpdate.CanFocus)
                    focusAfterUpdate.Focus();
                focusAfterUpdate = null;
            }
        }

        private static string FormatPeriod(string id)
        {
            string year = id.Substring(0, 4) + " 年";
            if (id.Length == 4) return year;
            if (id[5] == 'Q') return year + " 第" + "一二三四"[id[6] - '1'] + "季度";
            return year + " " + id.Substring(5).TrimStart('0') + " 月";
        }

        private async Task<ReportAnalysis> ReadHistory()
        {
#if CHECK
            await Task.Yield();
            return Fixture();
#else
            if (history == null) return await Task.Run(() => ReadSnapshot(HistoryDirectory));
            var entries = await history.ReadAsync();
            return await Task.Run(() => new ReportAnalysis(entries, DateTime.Today));
#endif
        }

        private async void LoadReport(bool refresh)
        {
            if (busy || IsDisposed) return;
            SetBusy(true);
            StopPlayback(false);
            description = null;
            picture = null;
            ShowImage(null);
            choice.Items.Clear();
            status.Text = "正在读取本机记录…";
            try
            {
                if (refresh)
                {
                    catalog = null;
                    period.Items.Clear();
                    snapshot = await ReadHistory();
                    if (IsDisposed) return;
                    catalog = snapshot.Periods();
                }
                var keys = KeysForKind;
                if (keys.Length == 0)
                {
                    status.Text = "还没有听歌记录。请先在听歌统计里开始记录或导入历史，再点刷新。";
                    return;
                }
                int selected = Math.Max(0, Array.IndexOf(keys, previous[kind.SelectedIndex]));
                period.BeginUpdate();
                try
                {
                    period.Items.Clear();
                    period.Items.AddRange(keys.Select(FormatPeriod).ToArray());
                    period.SelectedIndex = selected;
                }
                finally { period.EndUpdate(); }
                key = previous[kind.SelectedIndex] = keys[selected];
                string json = await Task.Run(() => snapshot.Report(key));
                if (IsDisposed) return;
                description = new ReportDescription(json);
                choice.Items.AddRange(description.Choices);
                choice.SelectedIndex = 0;
                choice.DropDownWidth = Math.Min(Screen.FromControl(this).WorkingArea.Width / 2,
                    Math.Max(choice.Width, description.Choices.Max(s => TextRenderer.MeasureText(s, Font).Width) + 36));
            }
            catch (Exception)
            {
                if (IsDisposed) return;
                description = null;
                status.Text = "未能读取听歌报告，请检查本机记录后刷新。";
                return;
            }
            finally
            {
                busy = false;
                if (!IsDisposed && description == null) SetBusy(false);
            }
            Redraw(true);
        }

        private async void Redraw(bool animate)
        {
            if (busy || IsDisposed || description == null || choice.SelectedIndex < 0) return;
            StopPlayback(false);
            picture = null;
            ShowImage(null);
            string page = Sheets[sheet.SelectedIndex], selected = description.ChoiceKeys[choice.SelectedIndex];
            bool includeNames = names.Checked, includeDates = dates.Checked;
            status.Text = "正在生成预览…";
            SetBusy(true);
            try
            {
                reading.Display(description, page, selected, FormatPeriod(key) + " · 听歌" +
                    new[] { "月报", "季报", "年报" }[kind.SelectedIndex]);
                await frameTask;
                if (IsDisposed) return;
                if (renderer != null) { renderer.Dispose(); renderer = null; }
                var data = description;
                var next = await Task.Run(() => new ArtworkRenderer(data, page, selected, includeNames, includeDates));
                if (IsDisposed) { next.Dispose(); return; }
                renderer = next;
                picture = renderer.Picture;
                ShowImage(picture);
                seek.Value = wanted = seek.Maximum;
                clock.Text = "0:10";
                play.Text = "重播";
                status.Text = "PNG · 1200 × 1920" + (IsStory ? "    /    10 秒无声短片" : "") +
                    (includeNames ? "" : " · 隐藏名称");
                int enabled;
                if (animate && IsStory && Visible && WindowState != FormWindowState.Minimized &&
                    SystemParametersInfo(0x1042, 0, out enabled, 0) && enabled != 0) StartPlayback();
            }
            catch (Exception ex)
            {
                if (IsDisposed) return;
                picture = null;
                status.Text = "分享图未能生成，请刷新后重试。";
                Debug.WriteLine(ex);
            }
            finally { if (!IsDisposed) SetBusy(false); }
        }

        private void ShowImage(byte[] bytes)
        {
            var old = preview.Image;
            if (bytes == null) preview.Image = null;
            else
            {
                using (var stream = new MemoryStream(bytes))
                using (var image = Image.FromStream(stream)) preview.Image = new Bitmap(image);
            }
            if (old != null) old.Dispose();
        }

        private void StartPlayback()
        {
            position = seek.Value >= seek.Maximum ? 0 : seek.Value;
            elapsed.Restart();
            play.Text = "暂停";
            frames.Start();
            ShowPosition(position);
        }

        private void StopPlayback(bool finish)
        {
            frames.Stop();
            elapsed.Stop();
            renderGeneration++;
            if (finish && picture != null && seek.Value != seek.Maximum)
            {
                seek.Value = wanted = seek.Maximum;
                clock.Text = "0:10";
                ShowImage(picture);
            }
            play.Text = seek.Value >= seek.Maximum ? "重播" : "播放";
        }

        // Coalesce slider events and clock ticks. Only one frame is drawn at a
        // time on the worker thread. A late frame cannot replace a new report.
        private void ShowPosition(int t)
        {
            seek.Value = wanted = t;
            clock.Text = "0:" + (t / 1000).ToString("00");
            if (!seeking) frameTask = PumpFrames();
        }

        private async Task PumpFrames()
        {
            seeking = true;
            try
            {
                while (picture != null && !IsDisposed)
                {
                    int t = wanted, generation = renderGeneration;
                    if (t == seek.Maximum) { ShowImage(picture); break; }
                    var scene = renderer;
                    int width = Math.Max(320, Math.Min(800, (preview.Width + 9) / 10 * 10));
                    var frame = await Task.Run(() => scene.Frame(t / 1000.0, width));
                    if (IsDisposed || picture == null || generation != renderGeneration) frame.Dispose();
                    else
                    {
                        var old = preview.Image;
                        preview.Image = frame;
                        if (old != null) old.Dispose();
                    }
                    if (t == wanted) break;
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
                if (!IsDisposed && picture != null)
                {
                    StopPlayback(true);
                    status.Text = "动态预览中断，仍可保存分享图。";
                }
            }
            finally { seeking = false; }
        }

        private async void Export(bool clip)
        {
            if (clip && encoding)
            {
                video.Enabled = false;
                status.Text = "正在取消…";
                cancellation.Cancel();
                return;
            }
            if (busy || picture == null) return;
            StopPlayback(true);
            encoding = clip;
            if (clip) cancellation = new System.Threading.CancellationTokenSource();
            SetBusy(true);
            try
            {
                bool saved;
                if (clip)
                {
                    var source = cancellation;
                    var token = source.Token;
                    status.Text = "正在生成短片…";
                    await frameTask;
                    token.ThrowIfCancellationRequested();
                    IProgress<int> progress = new Progress<int>(p => {
                        if (!IsDisposed && encoding && source == cancellation && !token.IsCancellationRequested)
                            status.Text = "正在生成短片  " + p + "%";
                    });
                    var scene = renderer;
                    var encode = Task.Run(() => scene.Movie(progress.Report, token), token);
                    movieTask = encode;
                    var movie = await encode;
                    token.ThrowIfCancellationRequested();
                    if (IsDisposed) return;
                    saved = Save(movie, names.Checked, "mp4", true);
                }
                else saved = Save(picture, names.Checked, Sheets[sheet.SelectedIndex], false);
                if (!IsDisposed) status.Text = saved ? (clip ? "短片已保存到本机。" : "分享图已保存到本机。") : "已取消保存。";
            }
            catch (OperationCanceledException) { if (!IsDisposed) status.Text = "已取消生成。"; }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
                if (!IsDisposed) status.Text = clip ? "短片导出失败，请检查 Windows 媒体组件或写入权限。" :
                    "图片保存失败，请检查文件名和写入权限。";
            }
            finally
            {
                encoding = false;
                if (cancellation != null) { cancellation.Dispose(); cancellation = null; }
                movieTask = Task.FromResult(0);
                if (!IsDisposed) SetBusy(false);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !IsDisposed)
            {
                arranged = false;
                frames.Dispose();
                if (cancellation != null) cancellation.Cancel();
                if (normal != null) normal.Dispose();
                if (small != null) small.Dispose();
                var old = renderer;
                if (old != null)
                {
                    // Never dispose cached bitmap layers while the movie or preview worker is reading them.
                    if (frameTask.IsCompleted && movieTask.IsCompleted) old.Dispose();
                    else Task.WhenAll(frameTask, movieTask).ContinueWith(t => old.Dispose(), TaskScheduler.Default);
                }
                if (preview.Image != null) preview.Image.Dispose();
            }
            base.Dispose(disposing);
        }

        private bool Save(byte[] bytes, bool names, string page, bool video)
        {
#if CHECK
            RecordExport(bytes, names, page);
#else
            string ext = video ? page : "png";
            string kind = video ? "Motion" : page == "story" ? "Story" : page == "review" ? "Review" : "Insights";
            using (var save = new SaveFileDialog {
                Title = (video ? "保存动态报告" : "保存听歌报告") +
                    (names ? " · 包含歌曲和艺人名称" : " · 不包含歌曲和艺人名称"),
                Filter = ext == "mp4" ? "MP4 视频 (*.mp4)|*.mp4" :
                    "PNG 图片 (*.png)|*.png",
                FileName = "StillLyrics-" + kind + "-" + key + "." + ext,
                DefaultExt = ext, RestoreDirectory = true, AddExtension = true, OverwritePrompt = true })
            {
                if (save.ShowDialog(this) != DialogResult.OK || IsDisposed) return false;
                if (!String.Equals(Path.GetExtension(save.FileName), "." + ext, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException();
                File.WriteAllBytes(save.FileName, bytes);
            }
#endif
            return true;
        }
    }
}
