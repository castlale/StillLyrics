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
        private readonly CatalogHttp requests;
        private readonly List<KeyValuePair<Playback, CatalogResult>> recent = new List<KeyValuePair<Playback, CatalogResult>>();
        private CancellationTokenSource active;

        internal bool Busy { get { return active != null; } }
        internal string Origin { get; private set; }

        internal LyricsCoordinator(string directory, CatalogHttp requests = null, bool readOnly = false)
        {
            disk = new LyricCache(directory, readOnly);
            this.requests = requests;
        }

        internal void Cancel()
        {
            if (active == null) return;
            var previous = active;
            active = null;
            previous.Cancel();
        }

        internal void Forget(Playback song)
        {
            recent.RemoveAll(x => song.SpotifyId == x.Key.SpotifyId && song.SameRecording(x.Key));
        }

        private static bool MemoryMatch(Playback song, Playback saved)
        {
            // When the album disappears, let disk check for ambiguous releases.
            return song.SameRecording(saved) && (string.IsNullOrWhiteSpace(song.Album) == string.IsNullOrWhiteSpace(saved.Album));
        }

        internal void Remember(Playback song, CatalogResult result)
        {
            Forget(song);
            if (result.Items.Count == 0) return;
            if (recent.Count >= 32) recent.RemoveAt(0);
            recent.Add(new KeyValuePair<Playback, CatalogResult>(song, result));
        }

        private static void CheckCachedId(Playback song, CatalogResult cached)
        {
            // A trusted ID can become available after the first text-only session.
            cached.CheckSpotify = Catalog.ValidSpotifyId(song.SpotifyId) && cached.Items.Count > 0 &&
                cached.Items[0].Source != Catalog.SpotifySource &&
                (cached.SpotifyLookupId != song.SpotifyId || cached.WordRetryAt <= DateTimeOffset.UtcNow);
        }

        internal async Task Load(Playback song, bool refresh, bool localOnly, bool words, bool translation,
            Action<Edition> preview, Action<CatalogResult> complete, Edition keep = null)
        {
            Cancel();
            // SameRecording tolerates missing IDs during playback. Cache identity must be stricter:
            // an unlabelled session cannot choose between two same-length releases.
            var cached = refresh ? null : recent.FirstOrDefault(x => song.SpotifyId == x.Key.SpotifyId &&
                MemoryMatch(song, x.Key) &&
                x.Value.Items.All(e => Catalog.Allowed(song, e))).Value;
            if (cached != null)
            {
                Origin = "内存缓存";
                CheckCachedId(song, cached);
                complete(cached);
                return;
            }

            var previousOrigin = Origin;
            using (var work = new CancellationTokenSource())
            {
                active = work;
                CatalogResult found = null;
                Edition shown = null;
                bool online = false;
                bool cancelled = false;
                try
                {
                    if (!refresh || localOnly)
                    {
                        Origin = "磁盘缓存";
                        found = await Task.Run(() => disk.ReadResult(song));
                        if (active != work) return;
                        if (found == null && !refresh && Catalog.ValidSpotifyId(song.SpotifyId))
                        {
                            var legacy = recent.FirstOrDefault(x => string.IsNullOrEmpty(x.Key.SpotifyId) &&
                                MemoryMatch(song, x.Key)).Value;
                            var saved = legacy == null ? null : legacy.Items.FirstOrDefault();
                            if (Catalog.Allowed(song, saved))
                            {
                                found = new CatalogResult();
                                found.Items.Add(saved);
                                Origin = "内存缓存";
                            }
                        }
                        if (found != null && !Catalog.Allowed(song, found.Items[0])) found = null;
                        if (found != null) CheckCachedId(song, found);
                        else if (localOnly) return;
                    }
                    if (found == null)
                    {
                        online = true;
                        Origin = "在线查询";
                        var progress = keep != null || preview == null ? null :
                            new Progress<Edition>(match => {
                                if (active != work || !Catalog.Allowed(song, match)) return;
                                shown = match;
                                preview(match);
                            });
                        // A forced refresh still contacts the server. Reuse the body only on HTTP 304.
                        var prior = refresh && keep == null ? await Task.Run(() => disk.Read(song)) : null;
                        if (active != work) return;
                        found = await Catalog.Find(song, song.Title, false, words, translation, work.Token, progress, requests,
                            fallback: keep == null, revalidate: prior);
                    }
                }
                catch (Exception)
                {
                    found = new CatalogResult { Failures = 1 };
                }
                finally
                {
                    cancelled = active != work;
                    if (!cancelled) active = null;
                }

                if (cancelled)
                {
                    // A trusted preview already contains the whole timed file. A slow second
                    // provider should not lose it on a skip, or overwrite a later selection.
                    if (shown != null && !refresh)
                        await Task.Run(() => disk.Write(song, shown, onlyIfMissing: true));
                    return;
                }
                if (keep != null)
                {
                    // Optional layers must not replace a working line with a failure or a downgrade.
                    var current = keep.Decode();
                    var next = found.Items.Count == 0 ? null : found.Items[0].Decode();
                    if (next == null || (keep.Source == Catalog.SpotifySource && found.Items[0].Source != Catalog.SpotifySource) ||
                        !ImprovesLayers(current, next, words, translation))
                    {
                        Origin = previousOrigin;
                        return;
                    }
                }
                Remember(song, found);
                complete(found);
                if (online && found.Items.Count > 0)
                    await Task.Run(() => disk.Write(song, found.Items[0], words && found.WordRetryAt == null));
            }
        }

        internal async Task UpgradeCachedWords(Playback song, CatalogResult cached, bool translation,
            Action<CatalogResult> complete)
        {
            if (Busy || !cached.NeedsWordLookup) return;
            var saved = cached.Items[0];
            if (!Catalog.Allowed(song, saved)) return;
            var spotify = cached.CheckSpotify ? song.SpotifyId : null;
            using (var work = new CancellationTokenSource())
            {
                active = work;
                Edition rich = null;
                try
                {
                    if (spotify != null)
                    {
                        rich = await Catalog.SpotifyWords(song, spotify, work.Token, requests);
                        if (active != work) return;
                    }
                    if (rich == null && (cached.WordStatus == null || cached.WordRetryAt <= DateTimeOffset.UtcNow))
                        rich = await Catalog.SupplementWords(saved, work.Token, requests);
                    if (active != work) return;
                }
                catch (Exception ex)
                {
                    if (active == work) cached.WordLookupFailed(ex);
                    return;
                }
                finally
                {
                    if (active == work)
                    {
                        active = null;
                        cached.CheckSpotify = false;
                        if (spotify != null) cached.SpotifyLookupId = spotify;
                    }
                }
                // Only completed lookups are durable. Timeouts and cancellations remain retryable.
                cached.WordRetryAt = null;
                if (!Catalog.Allowed(song, rich))
                {
                    cached.WordStatus = "无逐字版本";
                    if (rich == null && song.IsExcluded == null)
                        await Task.Run(() => disk.Write(song, saved, true));
                    return;
                }
                cached.WordStatus = "已匹配";
                if (rich.Source != Catalog.SpotifySource && !ImprovesLayers(saved.Decode(), rich.Decode(), true, translation)) return;
                var upgraded = new CatalogResult { SpotifyLookupId = cached.SpotifyLookupId,
                    WordStatus = rich.Ttml == null ? "已匹配 YRC" : "已匹配 TTML" };
                if (rich.Source == Catalog.HubWordSource) upgraded.HubStatus = "已按录音 ID 匹配";
                upgraded.Items.Add(rich);
                Origin = "在线查询";
                Remember(song, upgraded);
                complete(upgraded);
                await Task.Run(() => disk.Write(song, rich, true));
            }
        }

        internal static bool ImprovesLayers(Lyrics current, Lyrics next, bool words, bool translation)
        {
            if (words && current.HasWords && !next.HasWords) return false;
            if (translation && current.HasTranslation && !next.HasTranslation) return false;
            return (words && !current.HasWords && next.HasWords) ||
                (translation && !current.HasTranslation && next.HasTranslation);
        }
    }
}
