using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using System.Drawing;
using System.Windows.Forms;
using System.Linq;

namespace StillLyrics
{
    // Compile only with CHECK. This window never opens the user's history or a file dialog.
    internal sealed partial class ReportWindow
    {
        private static readonly string Evidence = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "native");
        private string exported;

        private static ReportAnalysis Fixture(bool rename = false)
        {
            var plays = new List<ListenEntry>();
            var start = new DateTime(2026, 9, 1);
            var today = new DateTime(2026, 12, 27);
            if (Environment.GetCommandLineArgs().Contains("--empty")) return new ReportAnalysis(plays, today);
            for (var day = start; day <= today; day = day.AddDays(1))
            {
                if (day.Day % 7 == 0) continue;
                for (int i = 0; i < day.Day % 11 + day.Month % 4; i++)
                {
                    plays.Add(new ListenEntry {
                        Id = Guid.NewGuid().ToString("N"),
                        EndUtc = day.AddHours((day.Day + i + 17) % 24).ToUniversalTime(),
                        Title = (rename ? "额外标记" : "") + (i == 0 ? "测试曲 <01> & 星光" : "合成曲目 " + (day.Month + i)),
                        Artist = (rename ? "另一个艺人 " : "示例艺人 ") + (i % 4),
                        Milliseconds = i == 5 ? 20000 : 180000 + i * 6500
                    });
                }
            }
            return new ReportAnalysis(plays, today);
        }

        private void RecordExport(byte[] bytes, bool names, string page)
        {
            bool video = page == "mp4";
            string name = key + "-" + (video ? "video" : page) + (names ? "-named" : "-anonymous");
            if (bytes.Length < 1024 || exported != null) throw new InvalidDataException();
            File.WriteAllBytes(Path.Combine(Evidence, name + "." + (video ? page : "png")), bytes);
            exported = name;
        }

        private async Task Until(Func<bool> condition, string step, int timeout = 15000)
        {
            var timer = System.Diagnostics.Stopwatch.StartNew();
            while (!condition())
            {
                if (timer.ElapsedMilliseconds > timeout)
                    throw new TimeoutException(step + " / " + status.Text);
                await Task.Delay(40);
            }
        }

        private void CaptureWindow(string name)
        {
            using (var bitmap = new Bitmap(Width, Height))
            {
                DrawToBitmap(bitmap, new Rectangle(0, 0, Width, Height));
                if (Size != ClientSize || PointToScreen(Point.Empty) != Location || FormBorderStyle != FormBorderStyle.None)
                    throw new InvalidOperationException("Not a full client window: " + ClientSize + " / " + Size);
                bitmap.Save(Path.Combine(Evidence, name + "-window.png"), System.Drawing.Imaging.ImageFormat.Png);
            }
            if (!hours.Visible || sheet.Right >= hours.Left || hours.Right > split || hours.Bottom > preview.Top)
                throw new InvalidOperationException("Hour dial entry clips or overlaps preview");
            foreach (Control field in new Control[] { reload, kind, period, sheet, hours, choice, names, dates, preview, save, video, play, seek })
            {
                if (!field.Visible) continue;
                var bounds = RectangleToClient(field.RectangleToScreen(field.ClientRectangle));
                if (!ClientRectangle.Contains(bounds) || bounds.Width <= 0 || bounds.Height <= 0)
                    throw new InvalidOperationException(name + ": clipped " + field.Name + " " + bounds);
            }
        }

        // Exercise the actual click, including the modal lifetime, without using personal history.
        private void CheckHours(string expectedKey)
        {
            if (key != expectedKey || !hours.Enabled || !hours.Visible)
                throw new InvalidOperationException("Unavailable hour dial: " + expectedKey);
            var expected = description.d.Hours.ToArray();
            var prior = picture;
            var page = sheet.SelectedIndex;
            Exception failure = null;
            bool shown = false;
            using (var timer = new Timer { Interval = 80 })
            {
                timer.Tick += (s,e) => {
                    var dial = OwnedForms.OfType<HourDialWindow>().FirstOrDefault();
                    if (dial == null || !dial.Visible) return;
                    timer.Stop();
                    try
                    {
                        shown = true;
                        if (!dial.Modal || dial.Size != dial.ClientSize || dial.FormBorderStyle != FormBorderStyle.None ||
                            expected.Length != 24 || expected.Sum() != description.d.TotalMs ||
                            dial.MaximumMilliseconds != expected.Max() ||
                            dial.SelectedHour != Array.IndexOf(expected, expected.Max()) ||
                            !Enumerable.Range(0,24).Select(i => dial.MillisecondsAt(i)).SequenceEqual(expected))
                            throw new InvalidOperationException("Dial does not match period " + key);
                        int selected = dial.SelectedHour;
                        var move = (Button)dial.Controls[dial.FirstVisibleHour > 0 ? "HourEarlier" : "HourLater"];
                        int first = dial.FirstVisibleHour;
                        move.PerformClick();
                        if (first == dial.FirstVisibleHour || selected != dial.SelectedHour || dial.MaximumMilliseconds != expected.Max())
                            throw new InvalidOperationException("Scroll changed the time or scale");
                        ((Button)dial.Controls["HourLocate"]).PerformClick();
                        using (var bmp = new Bitmap(dial.Width,dial.Height))
                        {
                            dial.DrawToBitmap(bmp,dial.ClientRectangle);
                            bmp.Save(Path.Combine(Evidence,key+"-dial-window.png"),System.Drawing.Imaging.ImageFormat.Png);
                        }
                    }
                    catch (Exception err) { failure = err; }
                    finally { dial.Close(); }
                };
                timer.Start();
                hours.PerformClick();
            }
            if (failure != null) throw failure;
            if (!shown || OwnedForms.OfType<HourDialWindow>().Any() || picture != prior ||
                sheet.SelectedIndex != page || key != expectedKey || frames.Enabled ||
                !description.d.Hours.SequenceEqual(expected))
                throw new InvalidOperationException("Hour dial return path");
        }

        private async Task CheckPage(int index, string expectedKey, bool named)
        {
            sheet.SelectedIndex = index;
            await Until(() => !busy && save.Enabled, "switch page");
            StopPlayback(true);
            await frameTask;
            string name = expectedKey + "-" + Sheets[index] + (named ? "-named" : "-anonymous");
            if (key != expectedKey || names.Checked != named || description == null || !reading.Visible ||
                description.Leaders.Length < 4 || description.Breakdown.Length == 0 || preview.Image == null ||
                preview.Image.Width != 1200 || preview.Image.Height != 1920 || play.Visible != (index == 0) ||
                video.Visible != (index == 0) || dates.Visible != (index == 0))
                throw new InvalidOperationException(name);
            if (named) CaptureWindow(name);
            else
            {
                var changed = new ReportDescription(Fixture(true).Report(key));
                using (var anonymous = new ArtworkRenderer(changed, Sheets[index], changed.ChoiceKeys[0], false, true))
                    if (!anonymous.Picture.SequenceEqual(picture))
                        throw new InvalidDataException("Names affect anonymous output " + name);
            }
            exported = null;
            save.PerformClick();
            if (exported != name) throw new InvalidDataException("Missing image " + name);
        }

        private async void Inspect()
        {
            Directory.CreateDirectory(Evidence);
            File.Delete(Path.Combine(Evidence, "failure.log"));
            try
            {
                if (Environment.GetCommandLineArgs().Contains("--empty"))
                {
                    await Until(() => !busy && reload.Enabled, "empty");
                    if (renderer != null || save.Enabled || kind.Enabled || hours.Enabled || hours.Visible || !status.Text.Contains("还没有听歌记录"))
                        throw new InvalidOperationException("empty report");
                    File.WriteAllText(Path.Combine(Evidence, "empty.log"), "PASS: empty native report, no renderer created.");
                    return;
                }
                var assembly = GetType().Assembly;
                if (assembly.GetReferencedAssemblies().Any(a => a.Name.Contains("WebView")) ||
                    assembly.GetManifestResourceNames().Any(n => n.EndsWith(".js") || n.EndsWith(".html")))
                    throw new InvalidOperationException("Web runtime dependency");
                await Until(() => save.Enabled && !busy, "initial story", 24000);
                StopPlayback(true);
                await frameTask;
                if (choice.Items.Count < 2 || choice.Items.Count > 52) throw new InvalidDataException("choice");
                var initial = picture;
                choice.SelectedIndex = 1;
                await Until(() => !busy && save.Enabled, "representative");
                dates.Checked = false;
                await Until(() => !busy && save.Enabled, "hide dates");
                if (initial.SequenceEqual(picture)) throw new InvalidDataException("representative + privacy");
                dates.Checked = true;
                await Until(() => !busy && save.Enabled, "show dates");
                choice.SelectedIndex = 0;
                await Until(() => !busy && save.Enabled, "automatic");
                StopPlayback(true);
                await frameTask;
                play.PerformClick();
                await Until(() => seek.Value > 100 && seek.Value < 9900 && preview.Image.Width != 1200, "playback");
                play.PerformClick();
                if (frames.Enabled) throw new InvalidOperationException("pause");
                ShowPosition(4000);
                await frameTask;
                if (clock.Text != "0:04") throw new InvalidOperationException("seek");
                CaptureWindow("story-four-seconds");
                StopPlayback(true);
                var original = Size;
                Size = MinimumSize;
                await Task.Delay(100);
                CaptureWindow("minimum");
                CheckFrame();
                CheckWindowButtons();
                reading.BreakdownOpen = true;
                reading.HelpOpen = true;
                reading.ScrollPosition = 100000;
                await Task.Delay(80);
                if (reading.ScrollPosition == 0) throw new InvalidOperationException("scroll");
                CaptureWindow("expanded");
                reading.BreakdownOpen = reading.HelpOpen = false;
                reading.ScrollPosition = 0;
                Size = original;
                await Task.Delay(100);
                var expected = new[] { "2026-12", "2026-Q4", "2026" };
                foreach (bool named in new[] { true, false })
                {
                    names.Checked = named;
                    await Until(() => !busy && save.Enabled, "sharing option");
                    for (int i = 2; i >= 0; i--)
                    {
                        kind.SelectedIndex = i;
                        await Until(() => !busy && save.Enabled, "period");
                        if (named) CheckHours(expected[i]);
                        for (int j = 0; j < 3; j++) await CheckPage(j, expected[i], named);
                    }
                }
                reload.PerformClick();
                await Until(() => !busy && save.Enabled, "reload");
                if (key != "2026-12" || names.Checked) throw new InvalidOperationException("privacy on refresh");
                period.SelectedIndex = 1;
                await Until(() => !busy && save.Enabled, "previous month");
                CheckHours("2026-11");
                await CheckPage(0, "2026-11", false);
                exported = null;
                video.PerformClick();
                await Until(() => encoding && status.Text.Contains("%"), "encoding");
                video.PerformClick();
                await Until(() => !busy && !encoding, "stop encoding");
                if (exported != null || !status.Text.Contains("取消")) throw new InvalidDataException("cancel");
                video.PerformClick();
                await Until(() => !busy && !encoding, "video", 64000);
                if (exported != "2026-11-video-anonymous") throw new InvalidDataException("video / " + status.Text);
                var stats = new ListeningStats(new List<ListenEntry> {
                    new ListenEntry { Id = "fixture", Title = "track", Artist = "artist",
                        EndUtc = DateTime.Today.AddDays(-1).ToUniversalTime(), Milliseconds = 95000 }
                }, 7, DateTime.Today);
                File.WriteAllBytes(Path.Combine(Evidence, "landscape.png"), ListeningChart.Landscape(stats));
                File.WriteAllText(Path.Combine(Evidence, "native.log"),
                    "PASS: native controls, hour dial across 4 periods, return, refresh, names, dates, representative, playback, seek, cancel, 19 portrait PNGs, native video and landscape.");
            }
            catch (Exception error)
            {
                Environment.ExitCode = 1;
                File.WriteAllText(Path.Combine(Evidence, "failure.log"), error.ToString());
            }
            finally { Close(); }
        }

        private void CheckFrame()
        {
            var actions = Controls.OfType<Button>().Where(c => c.Name.StartsWith("Frame")).ToArray();
            if (actions.Length != 3 || actions.Any(c => !c.Visible || !ClientRectangle.Contains(c.Bounds) ||
                c.Bounds.IntersectsWith(reload.Bounds))) throw new InvalidOperationException("Frame layout");
            foreach (var point in new[] { new Point(34,head/2), new Point(2,Height-2) })
            {
                var p = PointToScreen(point);
                var m = Message.Create(Handle,0x84,IntPtr.Zero,(IntPtr)((p.X & 65535) | (p.Y << 16)));
                WndProc(ref m);
                if (m.Result.ToInt32() != (point.X == 34 ? 2 : 16))
                    throw new InvalidOperationException("Frame hit test");
            }
        }

        private static void CheckWindowButtons()
        {
            using (var frame = new NativeFrame { ShowInTaskbar = false, Opacity = 0,
                StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(80,80,660,500) })
            {
                frame.FrameHeader(46, ReportStyle.Header, 1);
                frame.Show();
                var normal = frame.Bounds;
                var area = Screen.FromControl(frame).WorkingArea;
                var maximize = (Button)frame.Controls["FrameMaximize"];
                maximize.PerformClick();
                if (frame.WindowState != FormWindowState.Maximized || frame.Bounds != area ||
                    frame.ClientSize != area.Size || frame.Controls["FrameClose"].Right != area.Width)
                    throw new InvalidOperationException("Maximize: " + frame.Bounds + " area: " + area);
                maximize.PerformClick();
                if (frame.WindowState != FormWindowState.Normal || frame.Bounds != normal)
                    throw new InvalidOperationException("Restore: " + frame.Bounds + " expected: " + normal);
                ((Button)frame.Controls["FrameMinimize"]).PerformClick();
                if (frame.WindowState != FormWindowState.Minimized) throw new InvalidOperationException("Minimize");
                frame.WindowState = FormWindowState.Normal;
                if (frame.Bounds != normal) throw new InvalidOperationException("Restore after minimize");
                ((Button)frame.Controls["FrameClose"]).PerformClick();
                if (!frame.IsDisposed) throw new InvalidOperationException("Close");
            }
        }
    }
}
