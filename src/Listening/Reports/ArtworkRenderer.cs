using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace StillLyrics
{
    // Created on a worker thread for a single immutable selection. A still, the
    // interactive timeline and the MP4 all use the same scene and print coordinates.
    internal sealed class ArtworkRenderer : IDisposable
    {
        private readonly StoryScene story;
        internal readonly byte[] Picture;

        internal ArtworkRenderer(ReportDescription data, string sheet, string choice, bool names, bool dates)
        {
            if (sheet == "story") story = new StoryScene(data, choice, names, dates);
            try
            {
                using (var image = new Bitmap(1200, 1920, PixelFormat.Format32bppPArgb))
                using (var stream = new MemoryStream())
                {
                    using (var g = Graphics.FromImage(image))
                    {
                        ReportInk.Setup(g);
                        if (story == null) ReportPoster.Draw(g, data, names, sheet);
                        else story.Draw(g, 10);
                    }
                    image.Save(stream, ImageFormat.Png);
                    Picture = stream.ToArray();
                }
            }
            catch { Dispose(); throw; }
        }

        private void DrawFrame(Graphics g, int width, double time)
        {
            ReportInk.Setup(g);
            g.ScaleTransform(width / 1200f, width / 1200f);
            story.Draw(g, time);
        }

        internal Bitmap Frame(double time, int width)
        {
            var frame = new Bitmap(width, width * 8 / 5, PixelFormat.Format32bppPArgb);
            try
            {
                using (var g = Graphics.FromImage(frame)) DrawFrame(g, width, time);
                return frame;
            }
            catch { frame.Dispose(); throw; }
        }

        internal byte[] Movie(Action<int> progress, CancellationToken token)
        {
            return NativeMovie.Encode((g, t) => DrawFrame(g, 750, t), progress, token);
        }

        internal static async Task<bool> SaveLandscapeAsync(Form owner, ListeningStats stats)
        {
            var bytes = await Task.Run(() => ListeningChart.Landscape(stats));
            if (owner.IsDisposed) return false;
            using (var save = new SaveFileDialog {
                Title = "保存听歌回顾 · 不包含曲目和艺人名称", Filter = "PNG 图片 (*.png)|*.png",
                FileName = "StillLyrics-Review-" + DateTime.Now.ToString("yyyyMMdd") + ".png",
                DefaultExt = "png", RestoreDirectory = true, AddExtension = true, OverwritePrompt = true })
            {
                if (save.ShowDialog(owner) != DialogResult.OK || owner.IsDisposed) return false;
                if (!String.Equals(Path.GetExtension(save.FileName), ".png", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException();
                File.WriteAllBytes(save.FileName, bytes);
            }
            return true;
        }

        public void Dispose()
        {
            if (story != null) story.Dispose();
        }
    }
}
