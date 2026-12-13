using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace StillLyrics
{
    // All selection and cancellation decisions run on the caller's UI context.
    internal sealed class LyricsCoordinator
    {
        private readonly LyricCache disk;
        private readonly List<KeyValuePair<Playback, CatalogResult>> recent = new List<KeyValuePair<Playback, CatalogResult>>();
        private CancellationTokenSource active;

        internal bool Busy { get { return active != null; } }
        internal string Origin { get; private set; }

        internal LyricsCoordinator(string directory)
        {
            disk = new LyricCache(directory);
        }

        internal void Cancel()
        {
            if (active == null) return;
            var previous = active;
            active = null;
            previous.Cancel();
        }

        internal void Remember(Playback song, CatalogResult result)
        {
            recent.RemoveAll(x => song.SameRecording(x.Key));
            if (!result.Instrumental && result.Items.Count == 0) return;
            if (recent.Count >= 32) recent.RemoveAt(0);
            recent.Add(new KeyValuePair<Playback, CatalogResult>(song, result));
        }

        internal async Task Load(Playback song, bool refresh, bool localOnly, bool words, bool translation,
            Action<Edition> preview, Action<CatalogResult> complete)
        {
            Cancel();
            var cached = refresh ? null : recent.FirstOrDefault(x => song.SameRecording(x.Key)).Value;
            if (cached != null)
            {
                Origin = "内存缓存";
                complete(cached);
                return;
            }

            using (var work = new CancellationTokenSource())
            {
                active = work;
                CatalogResult found;
                try
                {
                    if (localOnly)
                    {
                        Origin = "磁盘缓存";
                        var saved = await Task.Run(() => disk.Read(song));
                        if (saved == null || active != work) return;
                        found = new CatalogResult();
                        found.Items.Add(saved);
                    }
                    else
                    {
                        Origin = "在线查询";
                        var progress = new Progress<Edition>(match => { if (active == work) preview(match); });
                        found = await Catalog.Find(song, song.Title, false, words, translation, work.Token, progress);
                        if (active != work) return;
                    }
                }
                catch (Exception)
                {
                    if (active != work) return;
                    found = new CatalogResult { Failures = 1 };
                }
                finally
                {
                    if (active == work) active = null;
                }

                Remember(song, found);
                complete(found);
                if (!localOnly && found.Items.Count > 0)
                    await Task.Run(() => disk.Write(song, found.Items[0]));
            }
        }
    }
}
