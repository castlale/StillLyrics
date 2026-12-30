using System;

namespace StillLyrics
{
    // One playhead drives both the spindle and the album light. Its speed, not its
    // position, is eased on pause, so a quick reversal never restarts either effect.
    internal sealed class FullscreenMotion
    {
        private const double CoastMs = 800, WithdrawMs = 360, RevealMs = 680;
        private double last, ramp, changeStart, from, withdraw;
        private bool enabled, playing, changing;
        internal double Travel { get; private set; }
        internal float Angle { get { return (float)(Travel % 18000 / 50); } }
        internal float Extension { get; private set; }
        internal bool Retracting { get; private set; }
        internal bool Moving { get { return enabled && (playing || ramp > 0 || changing); } }
        internal bool Cruising { get { return playing && !changing && ramp == 1; } }

        internal void Set(double now, bool hasSong, bool isPlaying, bool switched, bool allowed)
        {
            Advance(now);
            enabled = hasSong && allowed;
            playing = hasSong && isPlaying;
            if (!enabled || (switched && !playing))
            {
                changing = Retracting = false;
                ramp = playing ? 1 : 0;
                Extension = !hasSong ? 0 : playing ? .50f : .34f;
                if (switched) Travel = 0;
                return;
            }
            if (switched)
            {
                changeStart = now;
                from = Extension;
                withdraw = from > 0 ? WithdrawMs : 0;
                Retracting = withdraw > 0;
                changing = true;
            }
        }

        internal void Advance(double now)
        {
            double elapsed = Math.Max(0, now - last);
            last = now;
            if (!Moving) return;
            // Integral of smoothstep, including any time spent at full speed between ticks.
            double next = ramp + (playing ? elapsed : -elapsed) / CoastMs;
            double bounded = Math.Max(0, Math.Min(1, next));
            Travel += CoastMs * (Math.Abs(Area(bounded) - Area(ramp)) + Math.Max(0, next - 1));
            ramp = bounded;
            double extension = .34 + .16 * Smooth(ramp);
            if (changing)
            {
                double age = now - changeStart;
                Retracting = age < withdraw;
                if (Retracting) extension = from * (1 - Smooth(age / withdraw));
                else if (age < withdraw + RevealMs) extension *= Smooth((age - withdraw) / RevealMs);
                else changing = false;
            }
            Extension = (float)extension;
        }

        private static double Smooth(double t) { return t * t * (3 - 2 * t); }
        private static double Area(double t) { return t * t * t * (1 - .5 * t); }
    }
}
