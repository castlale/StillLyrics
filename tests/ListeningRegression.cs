using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace StillLyrics
{
    internal sealed partial class Island
    {
        internal static void CheckListeningMenu()
        {
            var root = Path.Combine(Path.GetTempPath(), "StillLyrics-ListeningMenu-" + Guid.NewGuid().ToString("N"));
            string path = Path.Combine(root, "settings.json");
            var library = new Library();
            try
            {
                using (var island = new Island(library, path))
                {
                    var command = island.menu.Items.Cast<ToolStripItem>().Single(i => i.Text == "听歌统计…");
                    if (island.tray.ContextMenuStrip != island.menu || island.ContextMenuStrip != island.menu)
                        throw new InvalidOperationException("Listening menu must be shared with the tray");
                    ListeningPanelRegression.Seed(island.listening, root);
                    try
                    {
                        command.PerformClick();
                        var view = island.listeningWindow;
                        command.PerformClick();
                        if (view == null || !view.Visible || island.listeningWindow != view)
                            throw new InvalidOperationException("Statistics must reuse an independent window");
                        ListeningPanelRegression.Exercise(view, true);
                        if (!Library.Load(path).View.RecordListening) throw new InvalidOperationException("Enable recording");
                        view.Close();
                        command.PerformClick();
                        if (view == island.listeningWindow) throw new InvalidOperationException("Reopen closed statistics");
                        ListeningPanelRegression.Exercise(island.listeningWindow, false);
                        if (Library.Load(path).View.RecordListening) throw new InvalidOperationException("Disable recording");
                    }
                    finally
                    {
                        if (island.listeningWindow != null) island.listeningWindow.Dispose();
                    }
                }
                Console.WriteLine("Listening menu, single window, reopen and recording preference passed.");
            }
            finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
        }
    }

    internal static class ListeningRegression
    {
        private static void Check(bool pass, string name)
        {
            if (!pass) throw new InvalidOperationException("Listening history: " + name);
        }

        internal static void Run()
        {
            ListeningReportRegression.Run();
            // The offline runner may already have a Windows Forms synchronization context.
            Task.Run((Func<Task>)Exercise).GetAwaiter().GetResult();
            Console.WriteLine("Listening history: recording, checkpoints, restart, import, overlap, ranges, reset passed.");
        }

        private static async Task Exercise()
        {
            string dir = Path.Combine(Path.GetTempPath(), "StillLyrics-Local-" + Guid.NewGuid().ToString("N"));
            string settings = Path.Combine(dir, "settings.json");
            string folder = Path.Combine(dir, "ListeningHistory");
            string json = Path.Combine(dir, "music.json");
            var day = new DateTime(2025, 3, 6);
            var now = new DateTime(2025, 3, 6, 12, 0, 0, DateTimeKind.Local).ToUniversalTime();
            var song = new Playback { Title = "Sample", Artist = "Artist", Playing = true, Duration = 120 };
            try
            {
                var library = new Library();
                Check(!library.View.RecordListening, "recording requires user choice");
                library.View.RecordListening = true;
                library.Save(settings);
                Check(Library.Load(settings).View.RecordListening, "setting survives restart");
                library.View.RecordListening = false;
                library.Save(settings);
                File.WriteAllText(settings, "{");
                Check(!Library.Load(settings).View.RecordListening, "settings recovery may not resume tracking");

                using (var log = new ListeningHistory(folder))
                {
                    Check((await log.ReadAsync()).Count == 0 && !Directory.Exists(folder), "read empty without writes");
                    for (int i = 0; i <= 19; i++)
                    {
                        song.Position = i;
                        log.Observe(song, i * 1000, now.AddSeconds(i));
                    }
                    Check((await log.ReadAsync()).Single().Milliseconds == 19000, "read flushes the partial play");
                    song.Position = 20;
                    log.Observe(song, 20000, now.AddSeconds(20));
                    log.Stop();
                    song.Title = "Other";
                    song.Position = 0;
                    log.Observe(song, 30000, now.AddMinutes(2));
                    song.Position = 1;
                    log.Observe(song, 31000, now.AddMinutes(2).AddSeconds(1));
                }

                using (var log = new ListeningHistory(folder))
                {
                    var local = await log.ReadAsync();
                    Check(local.Count == 2 && local.Sum(x => x.Milliseconds) == 21000, "shutdown flush");
                    string row = "{\"artistName\":\"Artist\",\"trackName\":\"Sample\",\"msPlayed\":20001,\"endTime\":\"" +
                        now.ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture) + "\"}";
                    File.WriteAllText(json, "[" + row + "," + row + "]");
                    Check(await log.ImportAsync(new[] { json }) == 2 && await log.ImportAsync(new[] { json }) == 0,
                        "reimport is idempotent");
                    var merged = await log.ReadAsync();
                    var stats = new ListeningStats(merged, -1, day);
                    Check(stats.Total == 41002 && stats.Plays.Count == 3 && stats.Artists.Count == 1 &&
                        stats.Songs.Count == 2 && stats.Songs[0].Count == 2 && stats.Songs[0].Milliseconds == 40002 &&
                        stats.Values.Length == 24 && stats.Values[12] == 41002 && stats.Days == 1,
                        "official time replaces one observed play and preserves the second play");
                    var first = merged.First();
                    first.EndUtc = DateTime.SpecifyKind(day, DateTimeKind.Local).ToUniversalTime().AddMilliseconds(-1);
                    long prior = first.Milliseconds;
                    var today = new ListeningStats(merged, 1, day);
                    var week = new ListeningStats(merged, 7, day);
                    Check(today.Total == 41002 - prior && week.Values.Length == 7 && week.Values[5] == prior &&
                        week.Values.Sum() == 41002 && week.Days == 2, "local midnight and calendar bins");
                    Check(new ListeningStats(merged, 30, day.AddDays(32)).Total == 0 &&
                        new ListeningStats(merged, 0, day.AddYears(1)).Total == 0, "past year and rolling window");
                    await log.ClearAsync();
                    Check((await log.ReadAsync()).Count == 0 && File.Exists(json), "clear keeps the source");
                }
            }
            finally
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
        }
    }
}
