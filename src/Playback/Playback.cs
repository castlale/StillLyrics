using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Windows.Automation;

namespace StillLyrics
{
    internal sealed class Playback
    {
        public string Title, Artist, LeadArtist, Album;
        internal string SpotifyId;
        internal Func<Edition, bool> IsExcluded;
        public double Position;
        public int Duration;
        public bool Playing;
        internal bool PlayerMinimized;
        internal DateTimeOffset TimelineUpdated;
        public string Key { get { return Title + "\n" + Artist; } }
        internal Playback WithAlbum(string album)
        {
            var copy = (Playback)MemberwiseClone();
            copy.Album = album;
            return copy;
        }

        public bool SameRecording(Playback other)
        {
            return other != null && Key == other.Key && Math.Abs(Duration - other.Duration) <= 2 &&
                (string.IsNullOrEmpty(SpotifyId) || string.IsNullOrEmpty(other.SpotifyId) || SpotifyId == other.SpotifyId) &&
                CompatibleAlbum(other.Album);
        }
        internal bool CompatibleAlbum(string other)
        {
            // The desktop bar may omit the album even when Windows knows it.
            return string.IsNullOrWhiteSpace(Album) || string.IsNullOrWhiteSpace(other) ||
                string.Equals(Album.Trim(), other.Trim(), StringComparison.OrdinalIgnoreCase);
        }
    }

    // The projected position advances locally even if Windows keeps returning an old timeline.
    internal sealed class SessionFallback
    {
        private Playback session, candidate, confirmed;
        private long nextCheck;

        internal void Reset()
        {
            session = candidate = confirmed = null;
        }

        internal Playback Resolve(Playback current, long now, Func<Playback> readBar)
        {
            if (!current.SameRecording(session) || current.Playing != session.Playing ||
                current.TimelineUpdated != session.TimelineUpdated)
            {
                session = current;
                candidate = confirmed = null;
                nextCheck = now + 6000;
                return current;
            }
            if (now < nextCheck) return confirmed ?? current;
            var bar = readBar();
            nextCheck = now + 3000;
            if (bar == null) return confirmed ?? current;
            if (bar.SameRecording(current) && bar.Playing == current.Playing &&
                Math.Abs(bar.Position - current.Position) <= 5)
            {
                candidate = confirmed = null;
                return current;
            }

            // Minimized windows can retain the previous title. Only trust a different
            // recording after its own progress has advanced across two observations.
            if (bar.SameRecording(confirmed) || (bar.SameRecording(candidate) && bar.Playing &&
                bar.Position > candidate.Position))
                confirmed = bar;
            candidate = bar;
            nextCheck = now + (confirmed == null ? 1000 : 0);
            return confirmed ?? current;
        }
    }

    // Connect can leave the desktop time label unchanged while audio continues on the phone.
    // Anchor to actual changes reported by the player and use a monotonic clock in between.
    internal sealed class PlaybackClock
    {
        private long anchor;
        private double anchorPosition, reportedPosition;
        private bool playing;
        private Playback last;
        public void Observe(Playback item, long now)
        {
            bool reset = !item.SameRecording(last) || !playing || !item.Playing;
            if (!reset && item.Position != reportedPosition)
            {
                // An advancing whole-second label represents [n, n + 1). Re-anchoring
                // inside that interval would replay up to a second of lyrics each poll.
                double ahead = Project(now) - item.Position;
                bool backward = item.Position < reportedPosition && item.Position != Math.Floor(reportedPosition);
                reset = backward || ahead < 0 || ahead >= 1;
            }
            if (reset)
            {
                anchor = now;
                anchorPosition = item.Position;
            }
            reportedPosition = item.Position;
            playing = item.Playing;
            last = item;
        }
        private double Project(long now)
        {
            return anchorPosition + (playing ? Math.Max(0, now - anchor) / 1000.0 : 0);
        }
        public double Position(long now)
        {
            return last == null ? 0 : Math.Min(last.Duration, Project(now));
        }
        public bool WaitingForTrack(long now)
        {
            return last != null && playing && Project(now) >= last.Duration + 4;
        }
        public void Clear() { last = null; }
    }

    // Only use Spotify's playback bar so other media sessions keep their own controls.
    internal sealed class SpotifyBar
    {
        private AutomationElement bar;
        private static readonly string[] Names = { "当前播放栏", "Now playing bar" };

        internal static Playback ReadFromWindow(AutomationElement window)
        {
            var element = window.FindFirst(TreeScope.Descendants, BarCondition());
            return element == null ? null : new SpotifyBar { bar = element }.Read();
        }

        internal static bool SetPlaying(bool play)
        {
            var root = FindBar();
            if (root == null) return false;
            foreach (AutomationElement button in root.FindAll(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button)))
            {
                var name = button.Current.Name;
                bool pause = name == "暂停" || name == "暫停" || name == "Pause";
                if (!pause && name != "播放" && name != "Play") continue;
                if (pause == play) return true; // The requested state is already visible.
                object pattern;
                if (!button.Current.IsEnabled || !button.TryGetCurrentPattern(InvokePattern.Pattern, out pattern)) return false;
                ((InvokePattern)pattern).Invoke();
                return true;
            }
            return false;
        }

        private static string TitleLinkId(AutomationElement link)
        {
            try
            {
                var value = link.GetCachedPropertyValue(ValuePattern.ValueProperty, true) as string;
                return SpotifyTrackId.ParseLink(value);
            }
            // Hyperlink providers may omit Value even when the title itself is available.
            catch (InvalidOperationException) { return null; }
            catch (System.Runtime.InteropServices.COMException) { return null; }
        }

        public Playback Read()
        {
            try
            {
                if (bar == null) bar = FindBar();
                if (bar == null) return null;
                var cache = new CacheRequest();
                cache.Add(AutomationElement.NameProperty);
                cache.Add(AutomationElement.ControlTypeProperty);
                cache.Add(ValuePattern.ValueProperty);
                cache.AutomationElementMode = AutomationElementMode.None;
                var links = new List<string>();
                string spotifyId = null;
                var times = new List<int>();
                bool? playing = null;
                using (cache.Activate())
                {
                    foreach (AutomationElement el in bar.FindAll(TreeScope.Descendants, Condition.TrueCondition))
                    {
                        var name = (el.Cached.Name ?? "").Trim();
                        var type = el.Cached.ControlType;
                        if (type == ControlType.Hyperlink && times.Count == 0 && name.Length > 0)
                        {
                            // Only the title link can identify this track. Artist links and labels cannot.
                            if (links.Count == 0) spotifyId = TitleLinkId(el);
                            links.Add(name);
                        }
                        if (type == ControlType.Button)
                        {
                            if (name == "暂停" || name == "暫停" || name == "Pause") playing = true;
                            if (name == "播放" || name == "Play") playing = false;
                        }
                        int seconds;
                        if (type == ControlType.Text && ParseTime(name, out seconds)) times.Add(seconds);
                    }
                }
                if (links.Count < 2 || times.Count < 2 || !playing.HasValue)
                {
                    bar = null;
                    return null;
                }
                int position = times[0], end = times[times.Count - 1];
                int duration = end < 0 ? position - end : end;
                if (position < 0 || duration <= 0 || position > duration + 1) return null;
                return new Playback { Title = links[0], LeadArtist = links[1], SpotifyId = spotifyId,
                    Artist = string.Join("、", links.Skip(1)), Duration = duration,
                    Position = position, Playing = playing.Value };
            }
            catch (ElementNotAvailableException) { bar = null; return null; }
            catch (System.Runtime.InteropServices.COMException) { bar = null; return null; }
        }

        internal static bool Seek(Playback expected, int seconds, CancellationToken token)
        {
            var root = FindBar();
            if (root == null || !expected.SameRecording(new SpotifyBar { bar = root }.Read())) return false;
            // The progress slider sits between the elapsed and duration labels. Exclude the volume slider.
            bool afterElapsed = false;
            RangeValuePattern range = null;
            foreach (AutomationElement el in root.FindAll(TreeScope.Descendants, Condition.TrueCondition))
            {
                var type = el.Current.ControlType;
                int time;
                if (type == ControlType.Text && ParseTime(el.Current.Name, out time))
                {
                    if (afterElapsed)
                    {
                        if (range == null || range.Current.IsReadOnly) return false;
                        var info = range.Current;
                        if (info.Maximum <= info.Minimum || !expected.SameRecording(new SpotifyBar { bar = root }.Read())) return false;
                        double value = info.Minimum + (info.Maximum - info.Minimum) * seconds / expected.Duration;
                        if (token.IsCancellationRequested) return false;
                        range.SetValue(value);
                        return true;
                    }
                    afterElapsed = true;
                }
                else if (afterElapsed && type == ControlType.Slider)
                {
                    object pattern;
                    if (range != null) return false;
                    if (el.TryGetCurrentPattern(RangeValuePattern.Pattern, out pattern)) range = (RangeValuePattern)pattern;
                }
            }
            return false;
        }

        private static bool ParseTime(string text, out int seconds)
        {
            seconds = 0;
            bool negative = text.StartsWith("-") || text.StartsWith("−");
            string[] parts = (negative ? text.Substring(1) : text).Split(':');
            if (parts.Length < 2 || parts.Length > 3) return false;
            foreach (string part in parts)
            {
                int value;
                if (part.Length == 0 || part.Length > 3 ||
                    !int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out value)) return false;
                seconds = seconds * 60 + value;
            }
            if (negative) seconds = -seconds;
            return true;
        }

        private static Condition BarCondition()
        {
            return new OrCondition(Names.Select(s => (Condition)new PropertyCondition(
                AutomationElement.NameProperty, s, PropertyConditionFlags.IgnoreCase)).ToArray());
        }

        private static AutomationElement FindBar()
        {
            var condition = BarCondition();
            foreach (var process in Process.GetProcessesByName("Spotify"))
            {
                using (process)
                {
                    IntPtr handle;
                    try { handle = process.MainWindowHandle; }
                    catch (InvalidOperationException) { continue; }
                    if (handle == IntPtr.Zero) continue;
                    var root = AutomationElement.FromHandle(handle);
                    var found = root.FindFirst(TreeScope.Descendants, condition);
                    if (found != null) return found;
                }
            }
            return null;
        }
    }
}
