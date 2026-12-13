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
        internal string Source { get; private set; }
        internal bool Expanded { get; private set; }
        private Task<Playback> pendingBarRead;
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
            if (pendingBarRead != null && !pendingBarRead.IsCompleted) return null;
            pendingBarRead = Task.Run(() =>
            {
                try { return desktop.Read(); }
                catch (InvalidOperationException) { return null; }
            });
            return pendingBarRead.Wait(550) ? pendingBarRead.Result : null;
        }

        internal async Task<Playback> Read()
        {
            bool expanded = HasExpandedPlayer();
            Expanded = expanded;
            Source = "等待播放数据";
            if (expanded)
            {
                lastDesktop = ReadBar();
                if (lastDesktop != null)
                {
                    fallback.Reset();
                    Source = "Spotify 播放栏";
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
                    system.Artist = lastDesktop.Artist;
                    system.LeadArtist = lastDesktop.LeadArtist;
                }
                var resolved = fallback.Resolve(system, clock.ElapsedMilliseconds, ReadBar);
                Source = resolved == system ? "Windows 媒体会话" : "播放栏交叉校正";
                return resolved;
            }
            fallback.Reset();
            var bar = expanded ? null : ReadBar();
            if (bar != null) Source = "Spotify 后台播放栏";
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

        internal static async Task<bool> SeekSession(Playback track, int seconds)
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
                            await WindowsOperation.Complete(session.TryChangePlaybackPositionAsync(TimeSpan.FromSeconds(seconds).Ticks), ct).ConfigureAwait(false))
                            return true;
                    }
                }
            }
            catch (Exception) { /* Connect may expose only the desktop player's seek slider. */ }
            return false;
        }

        private static bool MatchesMedia(Playback track, string title, string artist, double duration)
        {
            var artists = Regex.Split((artist ?? "").Trim(), @"\s*[;、，]\s*|,\s+");
            return string.Equals(track.Title.Trim(), (title ?? "").Trim(), StringComparison.OrdinalIgnoreCase) &&
                (artists.Contains(track.LeadArtist, StringComparer.OrdinalIgnoreCase) ||
                 string.Equals(artist, track.Artist, StringComparison.OrdinalIgnoreCase)) &&
                (duration <= 0 || Math.Abs(duration - track.Duration) <= 2);
        }

        internal static async Task<Bitmap> ReadCover(Playback track, CancellationToken token)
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
                            var thumbnail = new Bitmap(160, 160);
                            try
                            {
                                using (var g = Graphics.FromImage(thumbnail))
                                {
                                    int side = Math.Min(image.Width, image.Height);
                                    g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                                    g.DrawImage(image, new Rectangle(0, 0, 160, 160),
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

        internal async Task<Playback> ReadSession()
        {
            if (clock.ElapsedMilliseconds < retryAfter) return null;
            try
            {
                using (var deadline = new CancellationTokenSource(1800))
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
                        Position = (int)Math.Min(timeline.EndTime.TotalSeconds,Math.Max(0,position)), Playing = playing };
                }
            }
            catch (Exception)
            {
                manager = null;
                retryAfter = clock.ElapsedMilliseconds + 3000;
                return null;
            }
        }
    }
}
