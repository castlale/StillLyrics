using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace StillLyrics
{
    // Keep the native input frame inside the synchronous callback.
    internal sealed class FrostedBackdrop : IDisposable
    {
        private bool changed;
        private readonly Size size;
        private readonly Bitmap small;
        private readonly ImageAttributes edges = new ImageAttributes();
        private readonly byte[] pixels, previous;
        internal Bitmap Surface { get; private set; }
        internal readonly CompactGlass Lens;
        internal bool FastSampling;
        internal void CopyBlur(int[] output) { Buffer.BlockCopy(pixels, 0, output, 0, pixels.Length); }

        internal FrostedBackdrop(Size size, int cell, CompactGlass lens)
        {
            this.size = size;
            Lens = lens;

            int width = Math.Max(1, (size.Width + cell - 1) / cell);
            int height = Math.Max(1, (size.Height + cell - 1) / cell);
            small = new Bitmap(width, height, PixelFormat.Format32bppRgb);
            pixels = new byte[width * height * 4];
            previous = new byte[pixels.Length];
            edges.SetWrapMode(WrapMode.TileFlipXY);


        }

        internal bool ProcessPixels(IntPtr source, int strideBytes)
        {
            changed = false;
            try
            {
                using (var frame = new Bitmap(size.Width, size.Height, strideBytes, PixelFormat.Format32bppRgb, source))
                using (var g = Graphics.FromImage(small))
                {
                    g.InterpolationMode = FastSampling ? InterpolationMode.Bilinear : InterpolationMode.HighQualityBilinear;
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    g.DrawImage(frame, new Rectangle(Point.Empty, small.Size), 0, 0, size.Width, size.Height, GraphicsUnit.Pixel, edges);
                }
                var rect = new Rectangle(Point.Empty, small.Size);
                var data = small.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
                try { Marshal.Copy(data.Scan0, pixels, 0, pixels.Length); }
                finally { small.UnlockBits(data); }

                if (Surface == null) { Surface = new Bitmap(small.Width, small.Height, PixelFormat.Format32bppRgb); changed = true; }
                // Format32bppRgb reserves the fourth byte. Only visible channels count as motion.
                for (int i = 0; !changed && i < pixels.Length; i += 4)
                    changed = previous[i] != pixels[i] || previous[i + 1] != pixels[i + 1] || previous[i + 2] != pixels[i + 2];
                if (Lens != null && Lens.Sample(source, strideBytes)) changed = true;
                if (!changed) return true;
                Buffer.BlockCopy(pixels, 0, previous, 0, pixels.Length);
                // A [1 2 1] kernel on both axes softens the edge before interpolation back to display size.
                int stride = small.Width * 4;
                for (int y = 0; y < small.Height; y++)
                for (int x = 0; x < small.Width; x++)
                {
                    int i = y * stride + x * 4;
                    int left = x == 0 ? 0 : -4, right = x == small.Width - 1 ? 0 : 4;
                    int up = y == 0 ? 0 : -stride, down = y == small.Height - 1 ? 0 : stride;
                    for (int c = i; c < i + 3; c++)
                        pixels[c] = (byte)((Row(c + up, left, right) + 2 * Row(c, left, right) + Row(c + down, left, right) + 8) / 16);
                }
                if (Lens != null) Lens.UpdateBlur(pixels, small.Size);
                data = Surface.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
                try { Marshal.Copy(pixels, 0, data.Scan0, pixels.Length); }
                finally { Surface.UnlockBits(data); }
                return true;
            }
            catch (ArgumentException) { return false; }
            catch (ExternalException) { return false; }
        }

        private int Row(int i, int left, int right)
        {
            return previous[i + left] + 2 * previous[i] + previous[i + right];
        }

        internal bool Changed { get { return changed; } }

        public void Dispose()
        {
            small.Dispose();
            edges.Dispose();
            if (Surface != null) { Surface.Dispose(); Surface = null; }
            if (Lens != null) Lens.Dispose();
        }
    }
}
