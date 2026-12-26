using System;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace StillLyrics
{
    internal sealed partial class ListeningWindow
    {
        private const string Origin = "https://listening.example/";
        private const string Page = Origin + "index.html";
        private WebView2 browser;
        private ListeningReport report;
        private bool connected;

        private async void OpenPanel(object sender, EventArgs e)
        {
            try
            {
                browser = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = BackColor, AllowExternalDrop = false };
                Controls.Add(browser);
                var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "StillLyrics", "ListeningView");
                var env = await CoreWebView2Environment.CreateAsync(null, folder);
                if (IsDisposed) return;
                await browser.EnsureCoreWebView2Async(env);
                if (IsDisposed) return;
                var core = browser.CoreWebView2;
                core.Settings.AreDevToolsEnabled = false;
                core.Settings.AreHostObjectsAllowed = false;
                core.Settings.AreDefaultContextMenusEnabled = false;
                core.Settings.AreDefaultScriptDialogsEnabled = false;
                core.Settings.AreBrowserAcceleratorKeysEnabled = false;
                core.Settings.IsStatusBarEnabled = false;
                core.Settings.IsZoomControlEnabled = false;
                core.NavigationStarting += (s,a) => a.Cancel = a.Uri != Page;
                core.FrameNavigationStarting += (s,a) => a.Cancel = true;
                core.NewWindowRequested += (s,a) => a.Handled = true;
                core.DownloadStarting += (s,a) => a.Cancel = true;
                core.PermissionRequested += (s,a) => a.State = CoreWebView2PermissionState.Deny;
                core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
                core.WebResourceRequested += (s,a) => a.Response = Asset(env,a.Request.Uri);
                core.WebMessageReceived += Request;
                core.ProcessFailed += (s,a) => {
                    if (a.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessExited ||
                        a.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited)
                        if (!IsDisposed && IsHandleCreated) BeginInvoke((Action)UseNativeWindow);
                };
                core.Navigate(Page);
                // An old runtime can load the document but fail to start its scripts.
                await Task.Delay(10000);
                if (!connected) UseNativeWindow();
            }
            catch (Exception) { UseNativeWindow(); }
        }

        // Only serve immutable resources from the executable. Never resolve a URL on disk or online.
        private static CoreWebView2WebResourceResponse Asset(CoreWebView2Environment env, string uri)
        {
            string type;
            switch (uri)
            {
                case Page: type = "text/html; charset=utf-8"; break;
                case Origin+"panel.js": case Origin+"art.js": type = "text/javascript; charset=utf-8"; break;
                case Origin+"panel.css": type = "text/css; charset=utf-8"; break;
                case Origin+"nightfall.png": type = "image/png"; break;
                default: return env.CreateWebResourceResponse(null,403,"Local only","");
            }
            var stream = typeof(ListeningWindow).Assembly.GetManifestResourceStream("StillLyrics.Panel."+uri.Substring(Origin.Length));
            return env.CreateWebResourceResponse(stream,200,"OK","Content-Type: "+type+"\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff");
        }

        private bool Trusted
        {
            get { return !IsDisposed && !Disposing && chart == null && !browser.IsDisposed &&
                         browser.CoreWebView2 != null && browser.CoreWebView2.Source == Page; }
        }

        private void Reply(object value)
        {
            if (Trusted) browser.CoreWebView2.PostWebMessageAsJson(new JavaScriptSerializer().Serialize(value));
        }

        private void CheckRevision(object sender, EventArgs e)
        {
            if (!busy && WindowState != FormWindowState.Minimized &&
                (revision != history.Revision || today != DateTime.Today))
                Reply(new { changed=true });
        }

        private async void Request(object sender, CoreWebView2WebMessageReceivedEventArgs args)
        {
            if (busy || args.Source != Page || !Trusted) return;
            busy = true;
            string action = "";
            try
            {
                string raw = args.TryGetWebMessageAsString();
                // Native dialogs must run outside the WebView callback.
                await Task.Yield();
                if (!Trusted) return;
                if (raw.StartsWith("save|",StringComparison.Ordinal))
                {
                    action = "save";
                    SaveCover(raw.Substring(5));
                    return;
                }
                string[] parts = raw.Split('|');
                int range, offset;
                if (parts.Length != 3 || !int.TryParse(parts[1],out range) || Array.IndexOf(Ranges,range)<0 ||
                    !int.TryParse(parts[2],out offset) || offset<0 || offset%ListeningReport.PageSize!=0)
                    throw new ArgumentException();
                action = parts[0];
                if (offset>0 && (action!="read" || report==null || Ranges[period]!=range))
                    throw new ArgumentException();
                if (!connected)
                {
                    connected = true;
                    refresh.Tick += CheckRevision;
                    refresh.Start();
                }
                string notice = null;
                switch (action)
                {
                    case "read": case "refresh": case "update": break;
                    case "reports":
                        OpenReports();
                        Reply(new { cancel=true });
                        return;
                    case "record":
                        toggle(recording = !recording);
                        break;
                    case "import":
                        var files = ChooseHistory();
                        if (files == null) { Reply(new {cancel=true}); return; }
                        modifying = true;
                        int count = await history.ImportAsync(files);
                        notice = ImportNotice(count);
                        range = -1;
                        break;
                    case "clear":
                        if (!ConfirmClear()) { Reply(new {cancel=true}); return; }
                        modifying = true;
                        if (recording) toggle(recording = false);
                        await history.ClearAsync();
                        if (!IsDisposed) CloseReports();
                        notice = "统计已清空，记录已关闭。";
                        range = -1;
                        break;
                    default: throw new ArgumentException();
                }
                if (!Trusted) return;
                if (offset == 0)
                {
                    var pending = history.ReadAsync();
                    int snapshot = history.Revision;
                    DateTime day = DateTime.Today;
                    var entries = await pending;
                    if (!Trusted) return;
                    report = await Task.Run(() => new ListeningReport(entries,range,day));
                    revision = snapshot;
                    today = day;
                    period = Array.IndexOf(Ranges,range);
                }
                string json = await Task.Run(() => report.Json(offset,recording,history.WriteError,notice));
                if (Trusted) browser.CoreWebView2.PostWebMessageAsJson(json);
            }
            catch (Exception ex)
            {
                string error = action == "save" ? "保存失败，请检查文件名和写入权限。" :
                    ex is InvalidDataException ? ex.Message : "操作未完成，请检查本机记录和目录权限。";
                if (Trusted) Reply(new { error, recording, writeError=history.WriteError });
            }
            finally { busy = modifying = false; }
        }

        private void SaveCover(string encoded)
        {
            if (encoded.Length > 16000000) throw new InvalidDataException();
            var bytes = Convert.FromBase64String(encoded);
            using (var stream = new MemoryStream(bytes))
            using (var picture = Image.FromStream(stream,false,true))
            using (var save = new SaveFileDialog {
                Title = "保存听歌回顾 · 不包含曲目和艺人名称", Filter="PNG 图片 (*.png)|*.png",
                FileName = "StillLyrics-Review-" + DateTime.Now.ToString("yyyyMMdd") + ".png",
                DefaultExt="png", RestoreDirectory=true, AddExtension=true, OverwritePrompt=true })
            {
                if (picture.RawFormat.Guid != System.Drawing.Imaging.ImageFormat.Png.Guid ||
                    picture.Width != 2160 || picture.Height != 864) throw new InvalidDataException();
                if (save.ShowDialog(this) != DialogResult.OK) { Reply(new {cancel=true}); return; }
                if (!String.Equals(Path.GetExtension(save.FileName),".png",StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException();
                File.WriteAllBytes(save.FileName,bytes);
            }
            Reply(new {notice="听歌回顾已保存"});
        }
    }
}
