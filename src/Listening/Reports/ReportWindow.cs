using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace StillLyrics
{
    internal sealed partial class ReportWindow : Form
    {
        private const string Origin = "https://reports.example/";
        private const string Page = Origin + "index.html";
        private readonly WebView2 view = new WebView2();
        private readonly ListeningHistory history;
        private ReportAnalysis snapshot;
        private string key;
        private Task requests = Task.FromResult(0);
        private bool connected, failed;

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int key, ref int value, int size);

        internal ReportWindow() : this(null) { }

        internal ReportWindow(ListeningHistory history)
        {
            this.history = history;
            Text = "听歌报告 · 定格词岛";
            ShowIcon = false;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Color.FromArgb(11, 24, 42);
            StartPosition = FormStartPosition.CenterScreen;
            using (var g = CreateGraphics())
            {
                double scale = g.DpiX / 96d;
                var screen = Screen.FromControl(this).WorkingArea;
                var border = SizeFromClientSize(Size.Empty);
                int w = screen.Width - border.Width, h = screen.Height - border.Height;
                MinimumSize = SizeFromClientSize(new Size(Math.Min((int)(620 * scale), w), Math.Min((int)(520 * scale), h)));
                ClientSize = new Size(Math.Min((int)(1020 * scale), w), Math.Min((int)(810 * scale), h));
            }
            int dark = 1, navy = 0x29170a;
            DwmSetWindowAttribute(Handle, 20, ref dark, 4);
            DwmSetWindowAttribute(Handle, 35, ref navy, 4);
#if CHECK
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Location = new Point(-6500, -5000);
#endif
            view.Dock = DockStyle.Fill;
            view.DefaultBackgroundColor = BackColor;
            view.AllowExternalDrop = false;
            Controls.Add(view);
            Shown += Open;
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

        private async void Open(object sender, EventArgs args)
        {
            try
            {
#if CHECK
                string folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "View");
                var options = new CoreWebView2EnvironmentOptions(
                    "--disable-background-timer-throttling --disable-backgrounding-occluded-windows --disable-renderer-backgrounding");
                var env = await CoreWebView2Environment.CreateAsync(null, folder, options);
#else
                string folder = Path.Combine(Local, "StillLyrics", "ReportsView");
                var env = await CoreWebView2Environment.CreateAsync(null, folder);
#endif
                if (IsDisposed) return;
                await view.EnsureCoreWebView2Async(env);
                if (IsDisposed) return;
                var core = view.CoreWebView2;
                core.Settings.AreDevToolsEnabled = false;
                core.Settings.AreHostObjectsAllowed = false;
                core.Settings.AreDefaultContextMenusEnabled = false;
                core.Settings.AreDefaultScriptDialogsEnabled = false;
                core.Settings.AreBrowserAcceleratorKeysEnabled = false;
                core.Settings.IsStatusBarEnabled = false;
                core.Settings.IsZoomControlEnabled = false;
                core.NavigationStarting += (s, a) => a.Cancel = a.Uri != Page || connected;
                core.FrameNavigationStarting += (s, a) => a.Cancel = true;
                core.NewWindowRequested += (s, a) => a.Handled = true;
                core.DownloadStarting += (s, a) => a.Cancel = true;
                core.PermissionRequested += (s, a) => a.State = CoreWebView2PermissionState.Deny;
                core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
                core.WebResourceRequested += (s, a) => a.Response = Asset(env, a.Request.Uri);
                core.WebMessageReceived += Receive;
                core.ProcessFailed += (s, a) => {
                    if (!IsDisposed && IsHandleCreated && (a.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessExited ||
                        a.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited))
                        BeginInvoke((Action)(() => Fail("报告窗口已断开，请重新打开。")));
                };
                core.Navigate(Page);
#if CHECK
                await Inspect(core);
#else
                await Task.Delay(15000);
                if (!connected) Fail("本地报告页面加载超时，请重新打开。");
#endif
            }
            catch (Exception ex)
            {
                Fail("报告窗口启动失败，请检查 Edge WebView2 运行时。", ex);
            }
        }

        private void Fail(string message, Exception ex = null)
        {
            if (failed || IsDisposed || Disposing) return;
            failed = true;
#if CHECK
            Environment.ExitCode = 1;
            File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "native-error.log"), ex == null ? message : ex.ToString());
#else
            MessageBox.Show(this, message, Text);
#endif
            Close();
        }

        private static CoreWebView2WebResourceResponse Asset(CoreWebView2Environment env, string uri)
        {
            string type;
            switch (uri)
            {
                case Page: type = "text/html; charset=utf-8"; break;
                case Origin + "encode.js": case Origin + "motion.js": case Origin + "story.js":
                case Origin + "art.js": case Origin + "reports.js": case Origin + "poster.js": case Origin + "insights.js":
                    type = "text/javascript; charset=utf-8"; break;
                case Origin + "reports.css": type = "text/css; charset=utf-8"; break;
                case Origin + "nightfall.png": type = "image/png"; break;
                default: return env.CreateWebResourceResponse(null, 403, "Local only", "");
            }
            string filename = uri.Substring(Origin.Length);
            string prefix = filename == "art.js" || filename == "nightfall.png" ? "StillLyrics.Panel." : "StillLyrics.Reports.";
            var stream = typeof(ReportWindow).Assembly.GetManifestResourceStream(prefix + filename);
            if (stream == null) return env.CreateWebResourceResponse(null, 404, "Resource missing", "");
            return env.CreateWebResourceResponse(stream, 200, "OK",
                "Content-Type: " + type + "\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff");
        }

        private bool Trusted
        {
            get { return !failed && !IsDisposed && !Disposing && !view.IsDisposed &&
                         view.CoreWebView2 != null && view.CoreWebView2.Source == Page; }
        }

        private void Receive(object sender, CoreWebView2WebMessageReceivedEventArgs args)
        {
            if (args.Source != Page || !Trusted) return;
            connected = true;
            string raw;
            try { raw = args.TryGetWebMessageAsString(); }
            catch (ArgumentException) { raw = ""; }
            // Serialize native operations, including dialogs, without dropping a queued refresh.
            requests = Request(requests, raw);
        }

        private async Task Request(Task previous, string raw)
        {
            await Task.Yield(); // Leave the WebView callback before showing any modal dialog.
            await previous;
            if (!Trusted) return;
            string json;
            bool video = raw.StartsWith("video|", StringComparison.Ordinal);
            bool save = video || raw.StartsWith("save|", StringComparison.Ordinal);
            try
            {
                if (raw == "catalog")
                {
                    key = null;
                    snapshot = null;
#if CHECK
                    snapshot = Fixture();
#else
                    if (history == null) snapshot = await Task.Run(() => ReadSnapshot(HistoryDirectory));
                    else
                    {
                        var entries = await history.ReadAsync();
                        snapshot = await Task.Run(() => new ReportAnalysis(entries, DateTime.Today));
                    }
#endif
                    json = snapshot.Catalog();
                }
                else if (snapshot != null && raw.StartsWith("report|", StringComparison.Ordinal))
                {
                    string requested = raw.Substring(7);
                    key = null;
                    json = await Task.Run(() => snapshot.Report(requested));
                    key = requested;
                }
                else if (save && key != null)
                {
                    if (raw.Length > MaxEncodedLength + 32) throw new InvalidDataException();
                    var parts = raw.Split(new[] { '|' }, 4);
                    if (parts.Length != 4 || (parts[1] != "0" && parts[1] != "1")) throw new ArgumentException();
                    string page = parts[2];
                    if (video ? (page != "mp4" && page != "webm") :
                        (page != "story" && page != "review" && page != "insights")) throw new ArgumentException();
                    var bytes = await Task.Run(() => Decode(parts[3], video ? page : "png"));
                    if (!Trusted) return;
                    json = Save(bytes, parts[1] == "1", page, video) ? "{\"saved\":true}" : "{\"cancel\":true}";
                }
                else throw new ArgumentException();
            }
            catch (Exception)
            {
                var error = video ? "视频保存失败，请检查格式、文件大小（最大 16 MiB）和写入权限。" :
                    save ? "图片保存失败，请检查文件名和写入权限。" :
                    raw == "catalog" ? "未能读取本机记录，请稍后再试。" : "未能生成报告，请刷新后重试。";
                json = new JavaScriptSerializer().Serialize(new { error });
            }
            try { if (Trusted) view.CoreWebView2.PostWebMessageAsJson(json); }
            catch (Exception ex) { Fail("报告窗口已断开，请重新打开。", ex); }
        }

        private const int MaxBytes = 16 * 1024 * 1024;
        private const int MaxEncodedLength = ((MaxBytes + 2) / 3) * 4;

        private static int ReadInt(byte[] bytes, int offset)
        {
            return (bytes[offset] << 24) | (bytes[offset + 1] << 16) | (bytes[offset + 2] << 8) | bytes[offset + 3];
        }

        // Accept the two containers produced by the local encoder, never a MIME type or a path from JS.
        private static bool VideoSignature(byte[] bytes, string extension)
        {
            if (bytes.Length < 48) return false;
            if (extension == "webm")
            {
                if (ReadInt(bytes, 0) != 0x1a45dfa3) return false; // EBML
                int segment = 0;
                for (int i = 5; i < Math.Min(256, bytes.Length - 4); i++)
                {
                    if (bytes[i - 3] == 0x42 && bytes[i - 2] == 0x82 && bytes[i - 1] == 0x84 &&
                        ReadInt(bytes, i) == 0x7765626d) segment = i + 4; // DocType "webm"
                    if (segment > 0 && i >= segment && ReadInt(bytes, i) == 0x18538067) return true;
                }
                return false;
            }
            if (extension != "mp4" || ReadInt(bytes, 4) != 0x66747970 || ReadInt(bytes, 0) < 16) return false;
            bool movie = false, data = false;
            for (int offset = 0; offset < bytes.Length;)
            {
                if (bytes.Length - offset < 8) return false;
                int size = ReadInt(bytes, offset);
                if (size == 0) size = bytes.Length - offset;
                if (size < 8 || size > bytes.Length - offset) return false;
                int type = ReadInt(bytes, offset + 4);
                if (type == 0x6d6f6f76 && size > 8) movie = true; // moov
                if (type == 0x6d646174 && size > 8) data = true;  // mdat
                offset += size;
            }
            return movie && data;
        }

        private static byte[] Decode(string encoded, string extension)
        {
            if (encoded.Length > MaxEncodedLength) throw new InvalidDataException();
            var bytes = Convert.FromBase64String(encoded);
            if (bytes.Length == 0 || bytes.Length > MaxBytes) throw new InvalidDataException();
            if (extension != "png")
            {
                if (!VideoSignature(bytes, extension)) throw new InvalidDataException();
                return bytes;
            }
            using (var stream = new MemoryStream(bytes))
            using (var image = Image.FromStream(stream, false, true))
                if (image.RawFormat.Guid != System.Drawing.Imaging.ImageFormat.Png.Guid ||
                    image.Width != 1200 || image.Height != 1920) throw new InvalidDataException();
            return bytes;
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
                    ext == "webm" ? "WebM 视频 (*.webm)|*.webm" : "PNG 图片 (*.png)|*.png",
                FileName = "StillLyrics-" + kind + "-" + key + "." + ext,
                DefaultExt = ext, RestoreDirectory = true, AddExtension = true, OverwritePrompt = true })
            {
                if (save.ShowDialog(this) != DialogResult.OK || !Trusted) return false;
                if (!String.Equals(Path.GetExtension(save.FileName), "." + ext, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException();
                File.WriteAllBytes(save.FileName, bytes);
            }
#endif
            return true;
        }
    }
}
