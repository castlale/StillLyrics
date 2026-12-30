using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace StillLyrics
{
    internal sealed class BackgroundPlayback
    {
        private readonly SpotifyBar desktop = new SpotifyBar();
        private GlobalSystemMediaTransportControlsSessionManager manager;
        private long retryAfter;
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private Playback lastDesktop;
        private long nextAlbumRead;
        internal string Source { get; private set; }
        internal bool Expanded { get; private set; }
        private Task<Playback> pendingBarRead;
        private long barReadStarted;
        private readonly SessionFallback fallback = new SessionFallback();

        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hwnd);

        private static bool HasExpandedPlayer()
        {
            bool expanded = false;
            foreach (var process in Process.GetProcessesByName("Spotify"))
            {
                using (process)
                {
                    try
                    {
                        var handle = process.MainWindowHandle;
                        if (handle != IntPtr.Zero && !IsIconic(handle)) expanded = true;
                    }
                    catch (InvalidOperationException) { }
                }
            }
            return expanded;
        }

        // A blocked UI Automation call must not stall subsequent media-session reads.
        // Read() is serialized by the island. Keep at most one outstanding UI query.
        private Playback ReadBar()
        {
            return PollBar(() => Task.Run(() => desktop.Read()), clock.ElapsedMilliseconds, 550);
        }

        internal Playback PollBar(Func<Task<Playback>> start, long now, int waitMilliseconds)
        {
            try
            {
                if (pendingBarRead != null)
                {
                    var previous = pendingBarRead;
                    if (!previous.IsCompleted) return null;
                    pendingBarRead = null;
                    // Allow a delayed reply through the next background cross-check.
                    // Bound age from dispatch so a long UIA stall can't resurrect an old song.
                    var reply = previous.Result;
                    if (reply != null && now - barReadStarted <= 4000) return reply;
                }
                barReadStarted = now;
                var query = start();
                if (query.Wait(waitMilliseconds)) return query.Result;
                pendingBarRead = query;
                return null;
            }
            catch (AggregateException) { return null; }
        }

        internal static string MatchingAlbum(Playback bar, Playback session)
        {
            // The session can lag behind a skip or describe a different Connect device.
            if (session == null || string.IsNullOrWhiteSpace(session.Album) ||
                session.Playing != bar.Playing || Math.Abs(session.Position - bar.Position) > 4 ||
                !MatchesMedia(bar, session.Title, session.Artist, session.Duration)) return null;
            return session.Album;
        }

        internal async Task<Playback> Read()
        {
            bool expanded = HasExpandedPlayer();
            bool wasExpanded = Expanded;
            Expanded = expanded;
            Source = "等待播放数据";
            if (expanded)
            {
                var previous = lastDesktop;
                lastDesktop = ReadBar();
                if (lastDesktop != null)
                {
                    fallback.Reset();
                    Source = "Spotify 播放栏";
                    // Keep the bar's ID, full credits and clock. Only borrow missing release metadata.
                    if (wasExpanded && lastDesktop.SameRecording(previous) && lastDesktop.Position >= previous.Position - 2)
                        lastDesktop.Album = previous.Album;
                    else nextAlbumRead = 0;
                    if (lastDesktop.Album == null && clock.ElapsedMilliseconds >= nextAlbumRead)
                    {
                        lastDesktop.Album = MatchingAlbum(lastDesktop, await ReadSession(albumOnly: true).ConfigureAwait(false));
                        nextAlbumRead = clock.ElapsedMilliseconds + 3000;
                    }
                    return lastDesktop;
                }
            }
            var system = await ReadSession().ConfigureAwait(false);
            if (system != null)
            {
                if (lastDesktop != null && lastDesktop.Title == system.Title &&
                    Math.Abs(lastDesktop.Duration - system.Duration) <= 2 &&
                    (lastDesktop.LeadArtist == system.Artist || lastDesktop.Artist == system.Artist))
                {
                    // The media session has no track ID. Never infer one from an older title match.
                    system.Artist = lastDesktop.Artist;
                    system.LeadArtist = lastDesktop.LeadArtist;
                }
                var resolved = fallback.Resolve(system, clock.ElapsedMilliseconds, ReadBar);
                resolved.PlayerMinimized = !expanded;
                Source = resolved == system ? "Windows 媒体会话" : "播放栏交叉校正";
                return resolved;
            }
            fallback.Reset();
            var bar = expanded ? null : ReadBar();
            if (bar != null)
            {
                bar.PlayerMinimized = true;
                Source = "Spotify 后台播放栏";
            }
            return bar;
        }

        private static GlobalSystemMediaTransportControlsSession SpotifySession(GlobalSystemMediaTransportControlsSessionManager sessions)
        {
            return sessions.GetSessions().FirstOrDefault(s =>
                s.SourceAppUserModelId.IndexOf("Spotify", StringComparison.OrdinalIgnoreCase) >= 0);
        }

        internal static async Task<bool> SetPlaying(bool play)
        {
            try
            {
                using (var timeout = new CancellationTokenSource(2500))
                {
                    var sessions = await WindowsOperation.Complete(GlobalSystemMediaTransportControlsSessionManager.RequestAsync(), timeout.Token).ConfigureAwait(false);
                    var session = SpotifySession(sessions);
                    if (session != null && await WindowsOperation.Complete(play ? session.TryPlayAsync() : session.TryPauseAsync(), timeout.Token).ConfigureAwait(false))
                        return true;
                }
            }
            catch (Exception) { /* Some Connect sessions expose controls only in Spotify's playback bar. */ }
            return SpotifyBar.SetPlaying(play);
        }

        // A delayed automatic pause must never fall through to an unverified desktop button.
        internal static async Task<bool> PauseIfCurrent(Playback expected, double end, DateTimeOffset requested,
            CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var manager = await WindowsOperation.Complete(GlobalSystemMediaTransportControlsSessionManager.RequestAsync(), token).ConfigureAwait(false);
            var session = SpotifySession(manager);
            if (session == null) return false;
            var media = await WindowsOperation.Complete(session.TryGetMediaPropertiesAsync(), token).ConfigureAwait(false);
            var timeline = session.GetTimelineProperties();
            if (timeline == null || media == null || session.GetPlaybackInfo().PlaybackStatus !=
                GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing ||
                !MatchesMedia(expected, media.Title, media.Artist, timeline.EndTime.TotalSeconds) ||
                !expected.CompatibleAlbum(media.AlbumTitle)) return false;
            if (!CanPauseAtEnd(end, timeline.EndTime.TotalSeconds, timeline.Position.TotalSeconds,
                timeline.LastUpdatedTime, requested, DateTimeOffset.UtcNow)) return false;
            token.ThrowIfCancellationRequested();
            return await WindowsOperation.Complete(session.TryPauseAsync(), token).ConfigureAwait(false);
        }

        internal static bool CanPauseAtEnd(double end, double duration, double position,
            DateTimeOffset updated, DateTimeOffset requested, DateTimeOffset now)
        {
            if (updated < requested || updated > now || end >= duration - .5) return false;
            double projected = position + (now - updated).TotalSeconds;
            return projected >= end - .15 && projected <= end + .75;
        }

        internal static async Task<bool> Skip(bool forward)
        {
            using (var timeout = new CancellationTokenSource(2500))
            {
                var sessions = await WindowsOperation.Complete(GlobalSystemMediaTransportControlsSessionManager.RequestAsync(), timeout.Token).ConfigureAwait(false);
                var session = SpotifySession(sessions);
                if (session == null) return false;
                return await WindowsOperation.Complete(forward ? session.TrySkipNextAsync() : session.TrySkipPreviousAsync(), timeout.Token).ConfigureAwait(false);
            }
        }

        internal static async Task<bool> SeekSession(Playback track, int seconds, CancellationToken token)
        {
            try
            {
                using (var deadline = new CancellationTokenSource(2500))
                {
                    var ct = deadline.Token;
                    var manager = await WindowsOperation.Complete(GlobalSystemMediaTransportControlsSessionManager.RequestAsync(), ct).ConfigureAwait(false);
                    var session = SpotifySession(manager);
                    if (session != null && session.GetPlaybackInfo().Controls.IsPlaybackPositionEnabled)
                    {
                        var media = await WindowsOperation.Complete(session.TryGetMediaPropertiesAsync(), ct).ConfigureAwait(false);
                        var timeline = session.GetTimelineProperties();
                        if (MatchesMedia(track, media.Title, media.Artist, timeline.EndTime.TotalSeconds) &&
                            !token.IsCancellationRequested &&
                            await WindowsOperation.Complete(session.TryChangePlaybackPositionAsync(TimeSpan.FromSeconds(seconds).Ticks), ct).ConfigureAwait(false))
                            return true;
                    }
                }
            }
            catch (Exception) { /* Connect may expose only the desktop player's seek slider. */ }
            return false;
        }

        internal static bool MatchesMedia(Playback track, string title, string artist, double duration)
        {
            const string separators = @"\s*[;、，]\s*|,\s+";
            var artists = Regex.Split((artist ?? "").Trim(), separators);
            var expected = Regex.Split((track.Artist ?? "").Trim(), separators);
            // A shared guest is insufficient proof that this is the session we can seek.
            bool leadOnly = artists.Length == 1 || expected.Length == 1;
            return string.Equals(track.Title.Trim(), (title ?? "").Trim(), StringComparison.OrdinalIgnoreCase) &&
                (artists.SequenceEqual(expected, StringComparer.OrdinalIgnoreCase) ||
                 (leadOnly && string.Equals(artists[0], track.LeadArtist, StringComparison.OrdinalIgnoreCase))) &&
                (duration <= 0 || Math.Abs(duration - track.Duration) <= 2);
        }

        internal static async Task<Bitmap> ReadCover(Playback track, CancellationToken token, bool large = false)
        {
            using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                deadline.CancelAfter(3000);
                var ct = deadline.Token;
                var sessions = await WindowsOperation.Complete(GlobalSystemMediaTransportControlsSessionManager.RequestAsync(), ct).ConfigureAwait(false);
                var session = SpotifySession(sessions);
                if (session == null) return null;
                var media = await WindowsOperation.Complete(session.TryGetMediaPropertiesAsync(), ct).ConfigureAwait(false);
                var timeline = session.GetTimelineProperties();
                if (media.Thumbnail == null || !MatchesMedia(track, media.Title, media.Artist,
                    timeline == null ? 0 : timeline.EndTime.TotalSeconds)) return null;
                using (var stream = await WindowsOperation.Complete(media.Thumbnail.OpenReadAsync(), ct).ConfigureAwait(false))
                {
                    if (stream.Size == 0 || stream.Size > 8 * 1024 * 1024) return null;
                    using (var input = stream.GetInputStreamAt(0))
                    using (var data = new DataReader(input))
                    {
                        uint size = (uint)stream.Size;
                        uint loaded = await WindowsOperation.Complete<uint>(data.LoadAsync(size), ct).ConfigureAwait(false);
                        if (loaded != size) return null;
                        var bytes = new byte[size];
                        data.ReadBytes(bytes);
                        using (var memory = new MemoryStream(bytes, false))
                        using (var image = Image.FromStream(memory))
                        {
                            int side = Math.Min(image.Width, image.Height);
                            int pixels = large ? Math.Min(1024, side) : 160;
                            var thumbnail = new Bitmap(pixels, pixels);
                            try
                            {
                                using (var g = Graphics.FromImage(thumbnail))
                                {
                                    g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                                    g.DrawImage(image, new Rectangle(0, 0, pixels, pixels),
                                        (image.Width - side) / 2, (image.Height - side) / 2, side, side, GraphicsUnit.Pixel);
                                }
                                return thumbnail;
                            }
                            catch { thumbnail.Dispose(); throw; }
                        }
                    }
                }
            }
        }

        internal async Task<Playback> ReadSession(bool albumOnly = false)
        {
            if (clock.ElapsedMilliseconds < retryAfter) return null;
            try
            {
                using (var deadline = new CancellationTokenSource(albumOnly ? 300 : 1800))
                {
                    if (manager == null) manager = await WindowsOperation.Complete(GlobalSystemMediaTransportControlsSessionManager
                        .RequestAsync(), deadline.Token).ConfigureAwait(false);
                    var session = SpotifySession(manager);
                    if (session == null) return null;
                    var media = await WindowsOperation.Complete(session.TryGetMediaPropertiesAsync(), deadline.Token).ConfigureAwait(false);
                    var timeline = session.GetTimelineProperties();
                    var status = session.GetPlaybackInfo().PlaybackStatus;
                    if (string.IsNullOrWhiteSpace(media.Title) || string.IsNullOrWhiteSpace(media.Artist) ||
                        timeline == null || timeline.EndTime.TotalSeconds <= 0 ||
                        (status != GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing &&
                         status != GlobalSystemMediaTransportControlsSessionPlaybackStatus.Paused)) return null;
                    bool playing = status == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
                    double position = timeline.Position.TotalSeconds;
                    if (playing)
                    {
                        double age = (DateTimeOffset.UtcNow - timeline.LastUpdatedTime).TotalSeconds;
                        if (timeline.LastUpdatedTime > DateTimeOffset.FromUnixTimeSeconds(0) && age >= 0)
                            position = Math.Min(timeline.EndTime.TotalSeconds, position + age);
                    }
                    var artists = Regex.Split(media.Artist.Trim(), @"\s*[;、，]\s*|,\s+");
                    return new Playback { Title = media.Title.Trim(), Artist = string.Join("、",artists), Album = media.AlbumTitle,
                        TimelineUpdated = timeline.LastUpdatedTime,
                        LeadArtist = artists[0], Duration = (int)Math.Round(timeline.EndTime.TotalSeconds),
                        Position = Math.Min(timeline.EndTime.TotalSeconds,Math.Max(0,position)), Playing = playing };
                }
            }
            catch (Exception)
            {
                manager = null;
                if (!albumOnly) retryAfter = clock.ElapsedMilliseconds + 3000;
                return null;
            }
        }
    }
}
