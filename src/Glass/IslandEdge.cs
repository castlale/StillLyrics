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

        private void SyncEdge(bool springFrame = false)
        {
            if (edge == null) return;
#if COMPACT_PREVIEW
            if (slidePixels > 0) { edge.Hide(); return; }
#endif
            if (closed || !Visible || !IsHandleCreated || Opacity <= 0 || WindowState == FormWindowState.Minimized ||
                ClientSize != edge.SurfaceSize)
            {
                edge.Hide();
                return;
            }
#if !COMPACT_PREVIEW
            if (SpringActive) { edge.UpdateSpring(this, springFrame); return; }
#endif
            edge.Update(this);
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
        // this input-transparent owned window composites fractional edges or the spring overflow.
        private sealed class IslandEdge : NativeWindow, IDisposable
        {
            internal readonly Size SurfaceSize;
            private readonly List<int> indices = new List<int>();
            private readonly List<byte> alphas = new List<byte>();
            private readonly GlassDib dib = new GlassDib();
#if !COMPACT_PREVIEW
            private readonly GlassDib springDib = new GlassDib();
            private Bitmap springSurface;
#endif
            private Bitmap noticeSurface;
            private int lastAge = int.MinValue, lastExit, lastHighlight, lastBackground;
            private byte lastOpacity;
            private GlassFrameBuffer lastLens;
            private int[] lastLight;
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

            private bool EnsureWindow(Island owner)
            {
                if (Handle == IntPtr.Zero)
                {
                    try
                    {
                        CreateHandle(new CreateParams {
                            Parent = owner.Handle, Style = unchecked((int)0x80000000), // WS_POPUP, owned by the island
                            ExStyle = 0x080800A0 // NOACTIVATE | LAYERED | TOOLWINDOW | TRANSPARENT
                        });
                    }
                    catch (Win32Exception) { return false; } // The solid interactive window can still operate.
                    uploaded = false;
                }
                return true;
            }

            private bool Upload(GlassDib source, Point origin, Size size, byte opacity)
            {
                var zero = Point.Empty;
                var blend = new Blend { Opacity = opacity, AlphaFormat = 1 };
                if (UpdateLayeredWindow(Handle, IntPtr.Zero, ref origin, ref size, source.dc, ref zero, 0, ref blend, 2))
                    return true;
                Hide();
                uploaded = false;
                return false;
            }

            private void Reveal()
            {
                if (!shown) { ShowWindow(Handle, 8); shown = true; } // SW_SHOWNA
            }

#if !COMPACT_PREVIEW
            private bool EnsureSpringSurface(Size size)
            {
                if (springSurface != null)
                {
                    if (springSurface.Width >= size.Width && springSurface.Height >= size.Height) return true;
                    springSurface.Dispose();
                    springSurface = null;
                    springDib.Dispose();
                }
                // Reserve the full rebound on the first frame, including integer rounding at both edges.
                size.Width = Math.Max(size.Width, (int)Math.Ceiling(SurfaceSize.Width * 1.025) + 2);
                size.Height = Math.Max(size.Height, (int)Math.Ceiling(SurfaceSize.Height * 1.16) + 2);
                if (!springDib.Allocate(size)) return false;
                springSurface = new Bitmap(size.Width, size.Height, size.Width * 4, PixelFormat.Format32bppPArgb, springDib.pixels);
                return true;
            }

            internal void UpdateSpring(Island owner, bool paint)
            {
                Rectangle visible = owner.SpringBounds;
                // A floating pill can also cross its resting corners as it travels upwards.
                if (visible.Width <= 0 || visible.Height <= 0 ||
                    (owner.View.DockTop && owner.ClientRectangle.Contains(visible))) { Hide(); return; }
                // Ordinary WM_PAINT and opacity updates can run again after the animation tick.
                if (!paint)
                {
                    if (uploaded || lastOrigin != owner.Location) Hide();
                    return;
                }
                var origin = owner.PointToScreen(Point.Empty);
                var screen = Screen.FromControl(owner).Bounds;
                screen.Offset(-origin.X, -origin.Y);
                visible.Intersect(screen);
                if (visible.Width <= 0 || visible.Height <= 0 || !EnsureWindow(owner) || !EnsureSpringSurface(visible.Size))
                {
                    Hide();
                    return;
                }
                using (var g = Graphics.FromImage(springSurface))
                {
                    g.Clear(Color.Transparent);
                    g.TranslateTransform(-visible.Left, -visible.Top);
                    g.SetClip(visible, CombineMode.Intersect);
                    g.ExcludeClip(owner.stationaryRegion);
                    owner.PaintSpringOverflow(g);
                }
                visible.Offset(origin);
                // The ordinary edge pixels remain cached in dib, but no longer on the window.
                uploaded = false;
                lastOrigin = owner.Location;
                if (Upload(springDib, visible.Location, visible.Size, (byte)Math.Round(owner.Opacity * 255))) Reveal();
            }
#endif

            internal void Update(Island owner)
            {
                if (indices.Count == 0) { Hide(); return; }
                if (dib.dc == IntPtr.Zero)
                {
                    if (!dib.Allocate(SurfaceSize)) { Hide(); return; }
                    var clear = new int[SurfaceSize.Width * SurfaceSize.Height];
                    Marshal.Copy(clear, 0, dib.pixels, clear.Length);
                }
                if (!EnsureWindow(owner)) return;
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
                var light = owner.ActiveTopLight;
                bool recolor = light != lastLight || background.ToArgb() != lastBackground || ageKey != lastAge || exit != lastExit || highlight != lastHighlight ||
                    lens != lastLens || revision != lastRevision;
                var origin = owner.Location;
                byte opacity = (byte)Math.Round(owner.Opacity * 255);
                if (recolor) PaintPixels(owner, active, age, background, light);
                if (!uploaded || recolor || opacity != lastOpacity || origin != lastOrigin)
                {
                    if (!Upload(dib, origin, SurfaceSize, opacity)) return;
                    uploaded = true;
                    lastAge = ageKey;
                    lastExit = exit;
                    lastHighlight = highlight;
                    lastBackground = background.ToArgb();
                    lastRevision = revision;
                    lastLens = lens;
                    lastLight = light;
                    lastOpacity = opacity;
                    lastOrigin = origin;
                }
                Reveal();
            }

            private void PaintPixels(Island owner, bool active, double age, Color background, int[] light)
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
                        // Multiply RGB only. The 8x8 coverage still determines the shoulder alpha.
                        int y = index / SurfaceSize.Width;
                        int k = a * (light != null && y < light.Length ? light[y] : 255);
                        int r = ((color >> 16 & 255) * k + 32512) / 65025;
                        int g = ((color >> 8 & 255) * k + 32512) / 65025;
                        int b = ((color & 255) * k + 32512) / 65025;
                        Marshal.WriteInt32(dib.pixels, index * 4, a << 24 | r << 16 | g << 8 | b);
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

            public void Dispose()
            {
                Detach();
                if (noticeSurface != null) noticeSurface.Dispose();
#if !COMPACT_PREVIEW
                if (springSurface != null) springSurface.Dispose();
                springDib.Dispose();
#endif
                dib.Dispose();
            }

            [StructLayout(LayoutKind.Sequential)]
            private struct Blend { internal byte Operation, Flags, Opacity, AlphaFormat; }
            [DllImport("user32.dll")] private static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr dst, ref Point origin,
                ref Size size, IntPtr src, ref Point srcOrigin, int key, ref Blend blend, int flags);
        }
    }
}
