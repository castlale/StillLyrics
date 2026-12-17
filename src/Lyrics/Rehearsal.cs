using System;

namespace StillLyrics
{
    internal static class Rehearsal
    {
        private static bool HasStart(Line line)
        {
            return line != null && !string.IsNullOrWhiteSpace(line.Text) &&
                !double.IsNaN(line.At) && !double.IsInfinity(line.At);
        }

        // LyricPosition adds the user's offset to the player's clock. Seeking reverses it.
        internal static bool TryRange(Line line, Line next, int offsetMs, int durationSeconds,
            out double start, out double end)
        {
            start = end = 0;
            if (!HasStart(line) || durationSeconds <= 0) return false;
            double offset = offsetMs / 1000.0;
            double until = line.Until;
            if (double.IsPositiveInfinity(until) && next != null) until = next.At;
            double from = Math.Max(0, line.At - offset);
            double to = Math.Min(durationSeconds, until - offset);
            if (!(from < to)) return false;
            start = from;
            end = to;
            return true;
        }

        // The tap marks the audible start of this line. Replace the old correction, never add it twice.
        internal static bool TryCalibrate(Line line, double playbackSeconds, out int offsetMs)
        {
            offsetMs = 0;
            if (!HasStart(line) || playbackSeconds < 0 || double.IsNaN(playbackSeconds) ||
                double.IsInfinity(playbackSeconds)) return false;
            double correction = Math.Max(-30000, Math.Min(30000, (line.At - playbackSeconds) * 1000));
            offsetMs = (int)Math.Round(correction, MidpointRounding.AwayFromZero);
            return true;
        }
    }
}
