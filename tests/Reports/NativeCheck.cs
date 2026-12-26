using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Web.WebView2.Core;

namespace StillLyrics
{
    // Compile only with CHECK. This window never opens the user's history or a file dialog.
    internal sealed partial class ReportWindow
    {
        private static readonly string Evidence = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "native");
        private string exported;

        private static ReportAnalysis Fixture()
        {
            var plays = new List<ListenEntry>();
            var start = new DateTime(2026, 9, 1);
            var today = new DateTime(2026, 12, 27);
            for (var day = start; day <= today; day = day.AddDays(1))
            {
                if (day.Day % 7 == 0) continue;
                for (int i = 0; i < day.Day % 11 + day.Month % 4; i++)
                {
                    plays.Add(new ListenEntry {
                        Id = Guid.NewGuid().ToString("N"),
                        EndUtc = day.AddHours((day.Day + i + 17) % 24).ToUniversalTime(),
                        Title = i == 0 ? "测试曲 <01> & 星光" : "合成曲目 " + (day.Month + i),
                        Artist = "示例艺人 " + (i % 4),
                        Milliseconds = i == 5 ? 20000 : 180000 + i * 6500
                    });
                }
            }
            return new ReportAnalysis(plays, today);
        }

        private void RecordExport(byte[] bytes, bool names, string page)
        {
            bool video = page == "mp4" || page == "webm";
            string name = key + "-" + (video ? "video" : page) + (names ? "-named" : "-anonymous");
            if (bytes.Length < 1024 || exported != null) throw new InvalidDataException();
            File.WriteAllBytes(Path.Combine(Evidence, name + "." + (video ? page : "png")), bytes);
            exported = name;
        }

        private async Task Until(CoreWebView2 core, string expression, string step)
        {
            for (int i = 0; i < 80; i++)
            {
                await Task.Delay(100);
                if (await core.ExecuteScriptAsync("(()=>{const q=s=>document.querySelector(s);return !!(" + expression + ")})()") == "true") return;
            }
            string state = await core.ExecuteScriptAsync("document.getElementById('status')?.textContent");
            throw new TimeoutException("Native report check failed at " + step + " / " + state);
        }

        private async Task ExportAndCheck(CoreWebView2 core, string name, bool video)
        {
            string button = video ? "#video" : "#save";
            exported = null;
            await Until(core, "q('" + button + ":not(:disabled)')", name + " ready");
            await core.ExecuteScriptAsync("document.querySelector('" + button + "').click()");
            for (int i = 0; i < (video ? 400 : 80) && exported == null; ++i)
            {
                await Task.Delay(100);
                if (video && i > 10 && i % 10 == 0 && exported == null &&
                    await core.ExecuteScriptAsync("!document.querySelector('#save').disabled") == "true")
                    break;
            }
            if (exported != name)
            {
                var status = await core.ExecuteScriptAsync("document.getElementById('status')?.textContent");
                throw new InvalidDataException("Expected " + name + ", got " + exported + " / " + status);
            }
            await Until(core, "q('#save:not(:disabled)')", name + " save response");
        }

        private async Task CheckPage(CoreWebView2 core, string kind, string period, string page, bool names)
        {
            var name = period + "-" + page + (names ? "-named" : "-anonymous");
            var button = page == "story" ? "storyCard" : page;
            await Until(core, "q('[data-kind=" + kind + "][aria-pressed=true]') && q('#period').value==='" + period +
                "' && q('#names').checked===" + (names ? "true" : "false") +
                " && q('#save:not(:disabled)') && q('#poster').width===1200 && q('#poster').height===1920", name + " preview");
            await core.ExecuteScriptAsync("document.querySelector('#" + button + "').click()");
            await Until(core, "q('#" + button + "[aria-pressed=true]') && q('#save:not(:disabled)')", name + " selected");
            if (names)
            {
                await Task.Delay(150);
                using (var image = File.Create(Path.Combine(Evidence, kind + "-" + page + "-window.png")))
                    await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, image);
            }
            await ExportAndCheck(core, name, false);
        }

        private async Task Inspect(CoreWebView2 core)
        {
            using (var deadline = new System.Windows.Forms.Timer { Interval = 100000 })
            {
                deadline.Tick += (s, a) => Fail("Native check timeout");
                deadline.Start();
                Directory.CreateDirectory(Evidence);
                string[] kinds = { "year", "quarter", "month" };
                string[] periods = { "2026", "2026-Q4", "2026-12" };
                await Until(core, "q('#storyCard[aria-pressed=true]') && q('#save:not(:disabled)')", "initial story");
                foreach (bool names in new[] { true, false })
                {
                    if (!names)
                    {
                        await core.ExecuteScriptAsync("document.querySelector('#names').click()");
                        await Until(core, "!q('#names').checked && q('#save:not(:disabled)')", "hide titles");
                    }
                    for (int i = 0; i < kinds.Length; ++i)
                    {
                        if (i != 0 || !names)
                            await core.ExecuteScriptAsync("document.querySelector('[data-kind=" + kinds[i] + "]').click()");
                        foreach (string page in new[] { "story", "review", "insights" })
                            await CheckPage(core, kinds[i], periods[i], page, names);
                    }
                }
                await core.ExecuteScriptAsync("document.querySelector('#reload').click()");
                await Until(core, "!q('#names').checked && q('#save:not(:disabled)') && q('#period').value==='2026-12'", "refresh hidden");
                await core.ExecuteScriptAsync("(()=>{const p=document.querySelector('#period');p.value='2026-11';p.dispatchEvent(new Event('change'))})()");
                await CheckPage(core, "month", "2026-11", "story", false);
                await ExportAndCheck(core, "2026-11-video-anonymous", true);
                File.WriteAllText(Path.Combine(Evidence, "native.log"),
                    "PASS: year, quarter, month, prior month; story, review, insights; 19 PNGs and one video; hidden across changes and refresh.");
            }
            Close();
        }
    }
}
