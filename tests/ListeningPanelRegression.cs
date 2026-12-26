using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.WinForms;

namespace StillLyrics
{
    internal static class ListeningPanelRegression
    {
        // Run on the STA thread, which also dispatches WebView and history continuations.
        private static void Until(Func<bool> done, string step, int timeout = 10000)
        {
            var clock = Stopwatch.StartNew();
            while (!done())
            {
                if (clock.ElapsedMilliseconds >= timeout)
                    throw new TimeoutException("Listening panel: " + step);
                Application.DoEvents();
                Thread.Sleep(12);
            }
        }

        private static T Complete<T>(Task<T> task, string step)
        {
            Until(() => task.IsCompleted, step);
            return task.GetAwaiter().GetResult();
        }

        internal static void Seed(ListeningHistory history, string root)
        {
            Directory.CreateDirectory(root);
            string path = Path.Combine(root, "history.json");
            var today = DateTime.Today;
            Func<int, string> item = days =>
                "{\"artistName\":\"Artist " + days + "\",\"trackName\":\"Song " + days +
                "\",\"msPlayed\":60000,\"endTime\":\"" +
                today.AddDays(-days).AddHours(12).ToUniversalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + "\"}";
            File.WriteAllText(path, "[" + item(1) + "," + item(10) + "]");
            if (Complete(history.ImportAsync(new[] { path }), "seed history") != 2)
                throw new InvalidOperationException("Listening panel fixture import");
        }

        private static bool Eval(WebView2 browser, string expression)
        {
            var script = "(() => {const q = s => document.querySelector(s); return !!(" + expression + ");})()";
            return Complete(browser.CoreWebView2.ExecuteScriptAsync(script), "execute " + expression) == "true";
        }

        internal static void Exercise(Form window, bool enable)
        {
            string action = enable ? "开始记录" : "暂停记录";
            WebView2 browser = null;
            Button fallback = null;
            Until(() =>
            {
                browser = window.Controls.OfType<WebView2>().SingleOrDefault();
                fallback = window.Controls.OfType<Button>().SingleOrDefault(b => b.Visible && b.Text == action);
                return fallback != null || (browser != null && browser.CoreWebView2 != null &&
                    !string.IsNullOrEmpty(browser.CoreWebView2.Source) && browser.CoreWebView2.Source != "about:blank" &&
                    Eval(browser, "q('tbody')?.rows.length === 2 && !q('#save').disabled"));
            }, "wait for data and embedded art", 20000);
            if (fallback != null)
            {
                fallback.PerformClick();
                Console.WriteLine("Listening native fallback: " + action + " (WebView checks skipped).");
                return;
            }

            if (enable)
            {
                if (!Eval(browser, "art.keepsake(report).startsWith('iVBORw0KGgo')"))
                    throw new InvalidOperationException("Listening cover should encode a local PNG");
                Eval(browser, "q('[data-period=\"7\"]').click()");
                Until(() => Eval(browser, "q('tbody').rows.length === 1 && q('tbody td:nth-child(2)').textContent === 'Song 1' && " +
                    "q('#graph').getAttribute('aria-valuemax') === '7'"), "seven-day filter");
                Eval(browser, "['Home','ArrowRight'].forEach(key => q('#graph').dispatchEvent(new KeyboardEvent('keydown',{key})))");
                if (!Eval(browser, "q('#graph').getAttribute('aria-valuenow') === '2'"))
                    throw new InvalidOperationException("Keyboard navigation on listening timeline");
                foreach (string tab in new[] { "artists", "plays", "songs" })
                {
                    Eval(browser, "q('#" + tab + "').click()");
                    string item = tab == "artists" ? "Artist 1" : "Song 1";
                    Until(() => Eval(browser, "q('#" + tab + "').getAttribute('aria-selected') === 'true' && " +
                        "q('tbody td:nth-child(2)').textContent === '" + item + "'"), "tab " + tab);
                }
            }

            if (enable)
            {
                Eval(browser, "q('#reports').click()");
                Until(() => window.OwnedForms.OfType<ReportWindow>().Any(), "open report window");
                var reports = window.OwnedForms.OfType<ReportWindow>().Single();
                var view = reports.Controls.OfType<WebView2>().Single();
                Until(() => view.CoreWebView2 != null && Eval(view,
                    "q('#storyCard')?.getAttribute('aria-pressed')==='true' && !q('#save').disabled && q('#choice').options.length>=2"),
                    "story preview from listening panel", 22000);
                Eval(browser, "q('#reports').click()");
                Until(() => Eval(browser, "q('main').getAttribute('aria-busy') !== 'true'"), "return from reports");
                if (window.OwnedForms.OfType<ReportWindow>().Single() != reports)
                    throw new InvalidOperationException("Duplicate report window");
                reports.Close();
                Console.WriteLine("Listening reports: launch, history, story and single-window reuse passed.");
            }
            Eval(browser, "q('#more').click()");
            if (!Eval(browser, "q('#record').getClientRects().length && q('#record').textContent.includes('" + action + "')"))
                throw new InvalidOperationException("Missing listening command: " + action);
            Eval(browser, "q('#record').click()");
            string next = enable ? "暂停记录" : "开始记录";
            string status = enable ? "正在记录" : "记录已暂停";
            Until(() => Eval(browser, "q('#record').textContent.includes('" + next + "') && " +
                "q('#status').textContent.includes('" + status + "') && " +
                "q('main').getAttribute('aria-busy') !== 'true'"), "complete " + action);
            Console.WriteLine("Listening WebView2: " + action + (enable ? ", period, timeline keyboard and three tables passed." : " passed."));
        }
    }
}
