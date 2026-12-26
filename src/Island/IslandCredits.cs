using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace StillLyrics
{
    internal sealed partial class Island
    {
        private const string CreditLabel = "Lyrics from Unison";
        private UnisonCredit displayedCredit, paintedCredit;
        private string pressedCredit;
        private RectangleF songLink, authorLink;

        // Use the same single line as the lyrics. Measure the two links after DPI scaling and alignment.
        private void DrawCredit(Graphics g, StringFormat format, RectangleF box, string text, float opacity)
        {
            paintedCredit = displayedCredit;
            DrawCompactLine(g, box, format, text, smallLyricFont, opacity, false, 0);
            int start = CreditLabel.Length + 3;
            format.SetMeasurableCharacterRanges(new[] {
                new CharacterRange(0, CreditLabel.Length), new CharacterRange(start, text.Length - start)
            });
            var regions = g.MeasureCharacterRanges(text, smallLyricFont, box, format);
            using (regions[0])
            using (regions[1])
            {
                songLink = regions[0].GetBounds(g);
                authorLink = regions[1].GetBounds(g);
            }
        }

        private string CreditLink(Point point)
        {
            if (displayedCredit == null || displayedCredit != paintedCredit || notice.Active || slidePixels != 0 ||
                !TextColumn.Contains(point)) return null;
            if (songLink.Contains(point)) return displayedCredit.Link(false);
            return authorLink.Contains(point) ? displayedCredit.Link(true) : null;
        }

        private void OpenCredit(string link)
        {
            if (link == null) return;
            try { Process.Start(new ProcessStartInfo(link) { UseShellExecute = true }); }
            catch (Win32Exception) { tray.ShowBalloonTip(3000, "定格词岛", "未能打开 Unison 链接。", ToolTipIcon.Info); }
        }
    }
}
