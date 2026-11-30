using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace StillLyrics
{
    internal sealed partial class Island
    {
        private IslandEdge edge;

        private Region BuildEdgeRegion(GraphicsPath path)
        {
            ReleaseEdge();
            edge = new IslandEdge(ClientSize);
            return edge.BuildRegion(path);
        }

        private void SyncEdge()
        {
            if (edge == null) return;
            if (closed || !Visible || !IsHandleCreated || Opacity <= 0 || WindowState == FormWindowState.Minimized)
            {
                edge.Hide();
                return;
            }
            if (ClientSize == edge.SurfaceSize) edge.Update(this);
        }

        private void DetachEdgeWindow()
        {
            if (edge != null) edge.Detach();
        }

        private void ReleaseEdge()
        {
            if (edge == null) return;
            edge.Dispose();
            edge = null;
        }

        // A window region is binary. The real controls live in its fully covered pixels;
        // this input-transparent owned window composites only the fractional boundary pixels.
        private sealed class IslandEdge : NativeWindow, IDisposable
        {
            internal readonly Size SurfaceSize;
            private readonly List<int> indices = new List<int>();
            private readonly List<byte> alphas = new List<byte>();
            private IntPtr dc, bitmap, original, pixels;
            private Bitmap noticeSurface;
            private int lastAge = int.MinValue, lastExit, lastHighlight, lastBackground;
            private byte lastOpacity;
            private CompactGlass lastLens;
            private int lastRevision;
            private Point lastOrigin;
            private bool shown, uploaded;

            internal IslandEdge(Size size) { SurfaceSize = size; }

            internal Region BuildRegion(GraphicsPath outline)
            {
                // Count 8 x 8 subpixels per destination pixel, using GDI+'s scan rectangles
                // to cover the large flat interior without allocating a supersized bitmap.
                const int samples = 8;
                int w = SurfaceSize.Width, h = SurfaceSize.Height;
                var coverage = new byte[w * h];
                using (var transform = new Matrix())
                using (var path = (GraphicsPath)outline.Clone())
                {
                    transform.Scale(samples, samples);
                    path.Transform(transform);
                    transform.Reset();
                    using (var region = new Region(path))
                    {
                        foreach (var scan in region.GetRegionScans(transform))
                        {
                            int x0 = Math.Max(0, (int)Math.Round(scan.Left)), x1 = Math.Min(w * samples, (int)Math.Round(scan.Right));
                            int y0 = Math.Max(0, (int)Math.Round(scan.Top)), y1 = Math.Min(h * samples, (int)Math.Round(scan.Bottom));
                            for (int y = y0 / samples; y * samples < y1; y++)
                            {
                                int rows = Math.Min((y + 1) * samples, y1) - Math.Max(y * samples, y0);
                                for (int x = x0 / samples; x * samples < x1; x++)
                                {
                                    int cols = Math.Min((x + 1) * samples, x1) - Math.Max(x * samples, x0);
                                    coverage[y * w + x] += (byte)(rows * cols);
                                }
                            }
                        }
                    }
                }
                var solid = new Region();
                solid.MakeEmpty();
                for (int y = 0; y < h; y++)
                {
                    int start = -1;
                    for (int x = 0; x <= w; x++)
                    {
                        int index = y * w + x;
                        int value = x < w ? coverage[index] : 0;
                        if (value == samples * samples)
                        {
                            if (start < 0) start = x;
                            continue;
                        }
                        if (start >= 0)
                        {
                            solid.Union(new Rectangle(start, y, x - start, 1));
                            start = -1;
                        }
                        if (value == 0) continue;
                        indices.Add(index);
                        alphas.Add((byte)((value * 255 + 32) / 64));
                    }
                }
                return solid;
            }

            internal void Update(Island owner)
            {
                if (indices.Count == 0) return;
                if (dc == IntPtr.Zero && !AllocateSurface()) return;
                if (Handle == IntPtr.Zero)
                {
                    try
                    {
                        CreateHandle(new CreateParams {
                            Parent = owner.Handle, Style = unchecked((int)0x80000000), // WS_POPUP, owned by the island
                            ExStyle = 0x080800A0 // NOACTIVATE | LAYERED | TOOLWINDOW | TRANSPARENT
                        });
                    }
                    catch (Win32Exception) { return; } // The solid interactive window can still operate.
                    uploaded = false;
                }
                bool active = owner.notice.Active;
                double? exitStart = owner.noticeExitStart;
                double age = active ? (exitStart.HasValue ? owner.exitCardAge : owner.NoticeAnimationAge()) : 0;
                int ageKey = active ? (int)(age / 16) : -1;
                int exit = exitStart.HasValue
                    ? (int)Math.Round(owner.NoticeExitEdge(owner.clock.Elapsed.TotalMilliseconds - exitStart.Value)) : -1;
                int highlight = active && SystemInformation.HighContrast ? SystemColors.Highlight.ToArgb() : 0;
                Color background = owner.BackColor;
                var lens = owner.ActiveLens;
                int revision = lens == null ? 0 : lens.Revision;
                bool recolor = background.ToArgb() != lastBackground || ageKey != lastAge || exit != lastExit || highlight != lastHighlight ||
                    lens != lastLens || revision != lastRevision;
                var origin = owner.Location;
                byte opacity = (byte)Math.Round(owner.Opacity * 255);
                if (recolor) PaintPixels(owner, active, age, background);
                if (!uploaded || recolor || opacity != lastOpacity || origin != lastOrigin)
                {
                    var size = SurfaceSize;
                    var zero = Point.Empty;
                    var blend = new Blend { Opacity = opacity, AlphaFormat = 1 };
                    if (!UpdateLayeredWindow(Handle, IntPtr.Zero, ref origin, ref size, dc, ref zero, 0, ref blend, 2))
                    {
                        Hide();
                        uploaded = false;
                        return;
                    }
                    uploaded = true;
                    lastAge = ageKey;
                    lastExit = exit;
                    lastHighlight = highlight;
                    lastBackground = background.ToArgb();
                    lastRevision = revision;
                    lastLens = lens;
                    lastOpacity = opacity;
                    lastOrigin = origin;
                }
                if (!shown) { ShowWindow(Handle, 8); shown = true; } // SW_SHOWNA
            }

            private void PaintPixels(Island owner, bool active, double age, Color background)
            {
                BitmapData data = null;
                if (active)
                {
                    if (noticeSurface == null) noticeSurface = new Bitmap(SurfaceSize.Width, SurfaceSize.Height, PixelFormat.Format32bppPArgb);
                    using (var g = Graphics.FromImage(noticeSurface))
                    {
                        g.Clear(background);
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        owner.PaintNotice(g, age);
                    }
                    data = noticeSurface.LockBits(new Rectangle(Point.Empty, SurfaceSize), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
                }
                try
                {
                    int baseColor = background.ToArgb();
                    var lens = owner.ActiveLens;
                    for (int i = 0; i < indices.Count; i++)
                    {
                        int index = indices[i], a = alphas[i];
                        int color = data == null ? (lens == null ? baseColor : lens.ColorAt(index)) :
                            Marshal.ReadInt32(data.Scan0, index / SurfaceSize.Width * data.Stride + index % SurfaceSize.Width * 4);
                        int r = ((color >> 16 & 255) * a + 127) / 255;
                        int g = ((color >> 8 & 255) * a + 127) / 255;
                        int b = ((color & 255) * a + 127) / 255;
                        Marshal.WriteInt32(pixels, index * 4, a << 24 | r << 16 | g << 8 | b);
                    }
                }
                finally { if (data != null) noticeSurface.UnlockBits(data); }
            }

            internal void Hide()
            {
                if (shown && Handle != IntPtr.Zero) ShowWindow(Handle, 0);
                shown = false;
            }

            internal void Detach()
            {
                if (Handle != IntPtr.Zero) DestroyHandle();
                shown = uploaded = false;
            }

            private bool AllocateSurface()
            {
                var info = new DibHeader {
                    Size = 40, Width = SurfaceSize.Width, Height = -SurfaceSize.Height, Planes = 1, BitCount = 32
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
                var clear = new int[SurfaceSize.Width * SurfaceSize.Height];
                Marshal.Copy(clear, 0, pixels, clear.Length);
                return true;
            }

            public void Dispose()
            {
                Detach();
                if (noticeSurface != null) noticeSurface.Dispose();
                if (dc != IntPtr.Zero)
                {
                    SelectObject(dc, original);
                    DeleteObject(bitmap);
                    DeleteDC(dc);
                    dc = IntPtr.Zero;
                }
            }

            [StructLayout(LayoutKind.Sequential)]
            private struct Blend { internal byte Operation, Flags, Opacity, AlphaFormat; }
            [StructLayout(LayoutKind.Sequential)]
            private struct DibHeader
            {
                internal int Size, Width, Height;
                internal ushort Planes, BitCount;
                internal int Compression, SizeImage, XPelsPerMeter, YPelsPerMeter, ClrUsed, ClrImportant;
            }
            [DllImport("user32.dll")] private static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr dst, ref Point origin,
                ref Size size, IntPtr src, ref Point srcOrigin, int key, ref Blend blend, int flags);
            [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
            [DllImport("gdi32.dll")] private static extern IntPtr CreateDIBSection(IntPtr dc, ref DibHeader info,
                uint usage, out IntPtr bits, IntPtr section, uint offset);
            [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
            [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
            [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
        }
    }
}
