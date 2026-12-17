using System;

namespace StillLyrics
{
    internal struct SpringPose
    {
        internal readonly double Depth, Span, Content;

        internal SpringPose(double depth, double span, double content)
        {
            Depth = depth;
            Span = span;
            Content = content;
        }
    }

    internal sealed class IslandSpring
    {
        private static readonly SpringPose Shown = new SpringPose(1, 1, 1);
        private static readonly SpringPose Hidden = new SpringPose(0, 1, 0);
        private SpringPose before;
        private double distance;

        internal SpringPose Pose { get; private set; }
        internal bool Hiding { get; private set; }
        internal bool Moving { get { return Duration > 0; } }
        internal double Started { get; private set; }
        internal double Duration { get; private set; }

        internal IslandSpring() { Pose = Shown; }

        internal void Update(double now, bool hide, bool animate)
        {
            if (Moving) Advance(now);
            if (hide != Hiding || (!animate && Moving)) Start(now, hide, animate);
        }

        internal void Reveal(double now)
        {
            Pose = Hidden;
            Start(now, false, true);
        }

        private void Start(double now, bool hide, bool animate)
        {
            Hiding = hide;
            Started = now;
            before = Pose;
            double target = hide ? 0 : 1;
            distance = Clamp(Math.Max(Math.Abs(before.Depth - target), Math.Abs(before.Content - target)));
            Duration = animate ? (hide ? 180 : 340) * Math.Sqrt(distance) : 0;
            if (!Moving) Finish();
        }

        private void Finish()
        {
            Duration = 0;
            Pose = Hiding ? Hidden : Shown;
        }

        private void Advance(double now)
        {
            if (now >= Started + Duration) { Finish(); return; }
            if (now <= Started) { Pose = before; return; }
            double t = (now - Started) / Duration;
            var sample = Sample(Hiding, t);
            double remaining = 1 - Smooth(t);
            double entry = Hiding ? 1 : 0;
            double linear = Hiding ? 0 : 1 - remaining;
            double depth = linear + before.Depth * remaining + distance * (sample.Depth - linear - entry * remaining);
            double content = linear + before.Content * remaining + distance * (sample.Content - linear - entry * remaining);

            // The opening width starts at .926 offscreen. Ease into it only when reversing in view.
            double widthWeight = !Hiding && before.Depth > 0 ? Smooth(t / .20) : 1;
            double span = 1 + (before.Span - 1) * remaining + (sample.Span - 1) * distance * widthWeight;
            // Repeated reversals during the windup must not stack the same overshoot indefinitely.
            Pose = new SpringPose(Math.Max(0, Math.Min(1.16, depth)), Math.Max(.86, Math.Min(1.025, span)),
                Math.Max(0, Math.Min(1.08, content)));
        }

        private static double Clamp(double x) { return Math.Min(1, Math.Max(0, x)); }
        private static double Smooth(double x) { x = Clamp(x); return x * x * (3 - 2 * x); }
        private static double Bell(double x) { return Math.Exp(-x * x); }

        private static double Spring(double t, double loss, double period)
        {
            double k = Math.PI / period;
            return 1 - (Math.Cos(k * t) + loss / k * Math.Sin(k * t)) * Math.Exp(-loss * t) *
                (1 - Smooth((t - .74) / .26));
        }

        private static SpringPose Sample(bool hide, double t)
        {
            if (hide)
            {
                double rise = Smooth(t / .20);
                double u = Clamp((t - .20) / .80);
                double level = (1 + .054 * rise) * (1 - u * u * (1.7 - .7 * u));
                return new SpringPose(level, 1 - .024 * rise - .041 * Smooth(u), level - .037 * rise * (1 - u));
            }
            double span = 1 - .074 * (1 - Smooth(t / .43)) + .019 * Bell((t - .48) / .106) - .006 * Bell((t - .75) / .1);
            return new SpringPose(Spring(t, 4.95, .45), span, Spring(t, 5.45, .49));
        }
    }
}
