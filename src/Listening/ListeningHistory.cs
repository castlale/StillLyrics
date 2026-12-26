using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace StillLyrics
{
    internal sealed class ListenEntry
    {
        public string Id, Title, Artist;
        public DateTime EndUtc;
        public long Milliseconds;
    }

    // The UI thread schedules operations in order. File access never blocks playback polling.
    internal sealed class ListeningHistory : IDisposable
    {
        private readonly ListeningStore store;
        private readonly ListeningTracker tracker;
        private Task tail = Task.FromResult(0);
        private bool stopped;
        private volatile string writeError;
        internal string WriteError { get { return writeError; } }
        internal int Revision { get; private set; }

        internal ListeningHistory(string directory)
        {
            store = new ListeningStore(directory);
            tracker = new ListeningTracker(Save);
        }

        private Task<T> Schedule<T>(Func<T> work)
        {
            if (stopped) throw new ObjectDisposedException("ListeningHistory");
            var next = tail.ContinueWith(previous => work(), TaskScheduler.Default);
            tail = next;
            return next;
        }

        private void Save(ListenEntry entry)
        {
            Schedule(() =>
            {
                try
                {
                    // A scanner may briefly hold the previous snapshot during atomic replacement.
                    for (int attempt = 0; ; attempt++)
                    {
                        try { store.Save(entry); break; }
                        catch (IOException ex)
                        {
                            int code = ex.HResult & 0xffff;
                            if (attempt >= 3 || (code != 32 && code != 33 && code != 1175)) throw;
                            Thread.Sleep(25 << attempt);
                        }
                    }
                }
                catch (Exception) { writeError = "部分听歌记录未能保存，请检查磁盘空间和写入权限。"; }
                return 0;
            });
            Revision++;
        }

        internal void Observe(Playback item, long tick, DateTime now)
        {
            if (!stopped) tracker.Observe(item, tick, now);
        }

        internal void Stop()
        {
            if (!stopped) tracker.Stop();
        }

        internal Task<List<ListenEntry>> ReadAsync()
        {
            tracker.Flush();
            return Schedule(() => SpotifyHistory.Combine(store.ReadLocal(), store.ReadImported()));
        }

        internal async Task<int> ImportAsync(string[] paths)
        {
            // Parsing large exports must not delay checkpoints in the write queue.
            var records = await Task.Run(() => SpotifyHistory.Read(paths));
            int count = await Schedule(() => store.Import(records));
            Revision++;
            return count;
        }

        internal async Task ClearAsync()
        {
            Stop();
            await Schedule(() => { store.Clear(); writeError = null; return 0; });
            Revision++;
        }

        public void Dispose()
        {
            if (stopped) return;
            Stop();
            stopped = true;
            try { tail.Wait(2000); }
            catch (AggregateException) { } // Explicit reads and imports report failures to the window.
        }
    }
}
