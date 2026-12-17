using System;

namespace StillLyrics
{
    internal static class SpringRegression
    {
        private static void Check(bool ok, string reason)
        {
            if (!ok) throw new InvalidOperationException(reason);
        }

        private static void Expect(IslandSpring spring, double depth, double span, double content)
        {
            var pose = spring.Pose;
            Check(Math.Abs(pose.Depth - depth) < 1e-9 && Math.Abs(pose.Span - span) < 1e-9 &&
                Math.Abs(pose.Content - content) < 1e-9, "Unexpected spring pose at start " + spring.Started);
        }

        internal static void Run()
        {
            var spring = new IslandSpring();
            Expect(spring, 1, 1, 1);
            Check(!spring.Hiding && !spring.Moving, "Start at rest");

            // Fixed samples of the approved 180 ms windup and 340 ms return.
            spring.Update(20, true, true);
            spring.Update(56, true, true);
            Check(spring.Hiding && spring.Started == 20 && spring.Duration == 180, "Keep the original hide clock");
            Expect(spring, 1.054, .976, 1.017);
            spring.Update(110, true, true);
            Expect(spring, .840935546875, .96302734375, .817810546875);
            spring.Update(200, true, true);
            Expect(spring, 0, 1, 0);
            Check(spring.Hiding && !spring.Moving, "Settle exactly at the upper edge");
            spring.Update(200, false, true);
            Check(!spring.Hiding && spring.Duration == 340, "Return from hidden");
            spring.Update(234, false, true);
            Expect(spring, .255224113404, .936145068497, .240502696817);
            spring.Update(353, false, true);
            Expect(spring, 1.107797587518, 1.017536721908, 1.064702915125);
            spring.Update(366.6, false, true);
            Expect(spring, 1.102291331725, 1.018824695563, 1.069217607852);
            spring.Update(506, false, true);
            Expect(spring, .996165347333, .999367607540, .998889477906);
            spring.Update(540, false, true);
            Expect(spring, 1, 1, 1);
            Check(!spring.Moving, "No residual motion after landing");

            // Reverse without an intervening sample. The text is farther from rest than the glass.
            spring.Update(600, true, true);
            spring.Update(690, false, true);
            Expect(spring, .840935546875, .96302734375, .817810546875);
            Check(spring.Started == 690 && Math.Abs(spring.Duration - 145.124432061766) < 1e-9,
                "Scale the return by the square root of the remaining distance");
            spring.Update(690.0001, false, true);
            Expect(spring, .840935546875, .96302734375, .817810546875);
            double turn = spring.Started + spring.Duration / 2;
            spring.Update(turn, true, true);
            Expect(spring, 1.029689846236, .984852096510, 1.012567674832);
            Check(spring.Duration == 180, "Do not lengthen a hide from overshoot");
            spring.Update(turn + 90, true, true);
            Expect(spring, .855780469993, .955453392005, .824094384291);

            spring.Reveal(900);
            Expect(spring, 0, 1, 0);
            Check(!spring.Hiding && spring.Started == 900 && spring.Duration == 340, "Force a fresh return");
            spring.Update(910, false, false);
            Expect(spring, 1, 1, 1);
            Check(!spring.Moving, "Disabling animations finishes the current gesture");
            spring.Update(920, true, false);
            Expect(spring, 0, 1, 0);
            Check(!spring.Moving && spring.Hiding, "Immediate hide");
            spring.Update(930, false, false);

            for (int i = 0; i < 1000; i++)
            {
                double now = 1000 + 13 * i;
                spring.Update(now, spring.Hiding, true);
                var p = spring.Pose;
                Check(p.Depth >= 0 && p.Depth <= 1.16 && p.Span >= .86 && p.Span <= 1.025 &&
                    p.Content >= 0 && p.Content <= 1.08, "Rapid reversals must stay within the rendering bounds");
                spring.Update(now, !spring.Hiding, true);
                Expect(spring, p.Depth, p.Span, p.Content);
                spring.Update(now + .0001, spring.Hiding, true);
                Expect(spring, p.Depth, p.Span, p.Content);
            }
            spring.Update(14400, false, true);
            Expect(spring, 1, 1, 1);
            Check(!spring.Moving, "Settle after repeated reversals");
        }
    }
}
