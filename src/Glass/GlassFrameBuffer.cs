using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace StillLyrics
{
    // Immutable geometry for a single capture location. Only scalar controls change between frames.
    internal sealed class GlassScene
    {
        internal readonly Rectangle Area;
        internal readonly IntPtr Owner, Edge;
        private readonly Rectangle source, column;
        private readonly int cell, band;
        private readonly PathData outline;
        internal volatile int Cover, Transmission, Refraction, RefreshHz;
        internal volatile bool UsingWindow;

        internal GlassScene(Rectangle area, IntPtr owner, IntPtr edge, Rectangle client,
            int cell, int band, GraphicsPath path, Rectangle column)
        {
            Area = area;
            Owner = owner;
            Edge = edge;
            source = new Rectangle(client.X - area.X, client.Y - area.Y, client.Width, client.Height);
            this.cell = cell;
            this.band = band;
            this.column = column;
            outline = path == null ? null : path.PathData;
        }

        internal FrostedBackdrop CreateRenderer()
        {
            CompactGlass lens = null;
            if (outline != null)
            {
                using (var path = new GraphicsPath(outline.Points, outline.Types))
                    lens = new CompactGlass(path, source, Area.Size, band, column);
            }
            return new FrostedBackdrop(Area.Size, cell, lens);
        }
    }

    // Ownership alternates between sampler and UI. A displayed bitmap is never written by the sampler.
    internal sealed class GlassFrameBuffer : IDisposable
    {
        internal readonly Bitmap Surface;
        internal readonly bool Compact;
        internal Color Ink, WorstTextBackground;
        internal bool OutlineInk;
        internal int Revision;
        private readonly int[] pixels;
        private GCHandle pinned;

        internal GlassFrameBuffer(Size size, bool compact)
        {
            Compact = compact;
            pixels = new int[checked(size.Width * size.Height)];
            pinned = GCHandle.Alloc(pixels, GCHandleType.Pinned);
            try { Surface = new Bitmap(size.Width, size.Height, size.Width * 4, PixelFormat.Format32bppRgb, pinned.AddrOfPinnedObject()); }
            catch { pinned.Free(); throw; }
        }

        internal void Publish(FrostedBackdrop renderer)
        {
            var lens = renderer.Lens;
            if (lens == null) renderer.CopyBlur(pixels);
            else
            {
                lens.CopyMaterial(pixels);
                Ink = lens.Ink;
                WorstTextBackground = lens.WorstTextBackground;
                OutlineInk = lens.OutlineInk;
            }
            Revision++;
        }

        internal int ColorAt(int index) { return pixels[index]; }

        public void Dispose()
        {
            Surface.Dispose();
            if (pinned.IsAllocated) pinned.Free();
        }
    }

    // Top-down, reusable 32-bit DIB. The creating thread owns both the DC and pixel storage.
    internal sealed class GlassDib : IDisposable
    {
        private IntPtr bitmap, original;
        internal IntPtr dc, pixels;

        internal bool Allocate(Size size)
        {
            var info = new DibHeader {
                Size = 40, Width = size.Width, Height = -size.Height, Planes = 1, BitCount = 32
            };
            dc = CreateCompatibleDC(IntPtr.Zero);
            if (dc == IntPtr.Zero) return false;
            bitmap = CreateDIBSection(dc, ref info, 0, out pixels, IntPtr.Zero, 0);
            if (bitmap == IntPtr.Zero) { DeleteDC(dc); dc = IntPtr.Zero; return false; }
            original = SelectObject(dc, bitmap);
            if (original == IntPtr.Zero)
            {
                DeleteObject(bitmap);
                DeleteDC(dc);
                dc = IntPtr.Zero;
                return false;
            }
            return true;
        }

        public void Dispose()
        {
            if (dc != IntPtr.Zero)
            {
                SelectObject(dc, original);
                DeleteObject(bitmap);
                DeleteDC(dc);
                dc = IntPtr.Zero;
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct DibHeader
        {
            internal int Size, Width, Height;
            internal ushort Planes, BitCount;
            internal int Compression, SizeImage, XPelsPerMeter, YPelsPerMeter, ClrUsed, ClrImportant;
        }
        [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateDIBSection(IntPtr dc, ref DibHeader info,
            uint usage, out IntPtr bits, IntPtr section, uint offset);
        [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
    }
}
