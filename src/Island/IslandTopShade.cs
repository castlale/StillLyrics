using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace StillLyrics
{
    internal sealed partial class Island
    {
        private int screenTop;
        private int[] topLight = null;

        private static int[] TopLightProfile(int height)
        {
            // design/rim-v2: soften the first step, then reach full colour on row 13 at 75 px.
            int rows = Math.Max(2, (int)Math.Round(height * 13.0 / 75));
            var light = new int[rows];
            for (int y = 0; y < rows; y++)
            {
                double t = y / (double)(rows - 1);
                light[y] = (int)Math.Round(255 * (1 - Math.Pow(1 - t, 2.1) - t * Math.Pow(1 - t, 5)));
            }
            return light;
        }

        private int[] ActiveTopLight
        {
            get
            {
                return topLight != null && View.DockTop && Top == screenTop && !notice.Active &&
                    !SystemInformation.HighContrast ? topLight : null;
            }
        }

        // Called in stationary client coordinates, after the moving content. Transparent buttons
        // replay the parent paint underneath themselves, so only their own final pass shades them.
        private void PaintTopShade(Graphics g, Rectangle area, bool excludeButtons = false, bool local = false)
        {
            var light = ActiveTopLight;
            if (light == null || area.Top >= light.Length - 1 || area.Bottom <= 0) return;
            var state = g.Save();
            if (local) g.TranslateTransform(-area.Left, -area.Top);
            if (excludeButtons)
            {
                if (transport.Visible) g.ExcludeClip(transport.Bounds);
                if (previous.Visible) g.ExcludeClip(previous.Bounds);
                if (nextSong.Visible) g.ExcludeClip(nextSong.Bounds);
            }
            g.SmoothingMode = SmoothingMode.None;
            using (var black = new SolidBrush(Color.Black))
            {
                for (int y = Math.Max(0, area.Top); y < Math.Min(area.Bottom, light.Length - 1); y++)
                {
                    black.Color = Color.FromArgb(255 - light[y], Color.Black);
                    g.FillRectangle(black, area.Left, y, area.Width, 1);
                }
            }
            g.Restore(state);
        }
    }
}
