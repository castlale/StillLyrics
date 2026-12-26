using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace StillLyrics
{
    internal static class ListeningStoreRegression
    {
        private static void Check(bool ok, string reason)
        {
            if (!ok) throw new InvalidOperationException("Listening store: " + reason);
        }

        private static ListenEntry Sample(string prefix)
        {
            return new ListenEntry { Id = prefix + Guid.NewGuid().ToString("N"), Title = "测试\t曲目\r\n♪",
                Artist = "演唱者\\\"\t", Milliseconds = 15678,
                EndUtc = new DateTime(2026, 10, 12, 0, 0, 0, DateTimeKind.Utc).AddTicks(1234567) };
        }

        internal static void Run()
        {
            string root = Path.Combine(Path.GetTempPath(), "StillLyrics-Listening-" + Guid.NewGuid().ToString("N"));
            try
            {
                var store = new ListeningStore(root);
                Check(!Directory.Exists(root), "construct without creating files");
                store.Clear();
                Check(!store.ReadLocal().Any() && !store.ReadImported().Any(), "empty store");
                var first = Sample("");
                store.Save(first);
                first.Milliseconds += 1714;
                store.Save(first);
                var saved = new ListeningStore(root).ReadLocal().Single();
                Check(saved.EndUtc.Kind == DateTimeKind.Utc && saved.EndUtc.Ticks == first.EndUtc.Ticks &&
                    saved.Milliseconds == first.Milliseconds && saved.Title == first.Title && saved.Artist == first.Artist,
                    "last snapshot, exact UTC and escaped fields");

                string journal = Path.Combine(root, "plays.tsv");
                File.Copy(Path.Combine(root, "current.tsv"), journal);
                File.AppendAllText(journal, "12\t34\t!\t!\tbad\n100\t500\tAA");
                store.Save(Sample(""));
                store.Save(Sample(""));
                Check(store.ReadLocal().Count == 3 && store.ReadLocal().Single(x => x.Id == first.Id).Milliseconds ==
                    first.Milliseconds, "interrupted rollover, damaged line and independent repeat");

                var one = Sample("SM");
                var two = Sample("SE");
                Check(store.Import(new List<ListenEntry> { one, one }) == 1 &&
                    store.Import(new List<ListenEntry> { one, two }) == 1 &&
                    store.Import(new List<ListenEntry> { two, one }) == 0, "idempotent overlapping imports");
                Check(store.ReadImported().Count == 2 && store.ReadLocal().Count == 3, "separate histories");
                string spotify = Path.Combine(root, "spotify.tsv");
                string before = File.ReadAllText(spotify);
                bool rejected = false;
                try { store.Import(new List<ListenEntry> { Sample("SM"), first }); }
                catch (InvalidDataException) { rejected = true; }
                Check(rejected && File.ReadAllText(spotify) == before, "invalid batch does not overwrite");
                // Fail the actual atomic replacement, not just input validation.
                using (File.Open(spotify, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    rejected = false;
                    try { store.Import(new List<ListenEntry> { Sample("SM") }); }
                    catch (IOException) { rejected = true; }
                    catch (UnauthorizedAccessException) { rejected = true; }
                }
                Check(rejected && File.ReadAllText(spotify) == before && !File.Exists(spotify + ".tmp"),
                    "failed replacement retains original");
                File.AppendAllText(spotify, "incomplete");
                rejected = false;
                try { store.Import(new List<ListenEntry> { Sample("SM") }); }
                catch (InvalidDataException) { rejected = true; }
                Check(rejected && File.ReadAllText(spotify) == before + "incomplete", "preserve damaged import");

                string other = Path.Combine(root, "keep.tsv");
                File.WriteAllText(other, "unrelated");
                File.WriteAllText(spotify + ".tmp", "pending");
                store.Clear();
                Check(Directory.GetFiles(root).Single() == other && !store.ReadLocal().Any() &&
                    !store.ReadImported().Any(), "clear owned files only");
            }
            finally
            {
                if (Directory.Exists(root))
                {
                    foreach (string path in Directory.GetFiles(root)) File.Delete(path);
                    Directory.Delete(root);
                }
            }
        }
    }
}
