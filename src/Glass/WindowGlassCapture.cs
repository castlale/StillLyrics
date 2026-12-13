using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;

namespace StillLyrics
{
    // A single opaque background window can provide fresh client pixels between
    // compositor snapshots. Always keep the filtered compositor as the reference.
    internal sealed class WindowGlassCapture : IDisposable
    {
        private delegate bool Visit(IntPtr hwnd, IntPtr state);
        [StructLayout(LayoutKind.Sequential)]
        private struct Rect { public int Left, Top, Right, Bottom; }
        [DllImport("user32.dll")] private static extern bool EnumWindows(Visit callback, IntPtr state);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);
        [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr hwnd, out Rect rect);
        [DllImport("user32.dll")] private static extern bool ClientToScreen(IntPtr hwnd, ref Point point);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] private static extern int GetStyle(IntPtr hwnd, int index);
        [DllImport("user32.dll")] private static extern bool GetWindowDisplayAffinity(IntPtr hwnd, out uint affinity);
        [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int key, out int value, int size);
        [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
        [DllImport("gdi32.dll")] private static extern bool GdiFlush();
        [DllImport("gdi32.dll")] private static extern bool BitBlt(IntPtr dst, int x, int y, int width, int height,
            IntPtr src, int sx, int sy, uint op);

        private readonly GlassScene scene;
        private readonly Visit visit;
        private readonly Stopwatch time = Stopwatch.StartNew();
        private readonly GlassDib buffer = new GlassDib();
        private IntPtr candidate, verified;
        private Point offset;
        private long verifyAt, retryAt;
        private bool checking;
        internal bool UsingWindow { get; private set; }

        internal WindowGlassCapture(GlassScene scene)
        {
            this.scene = scene;
            visit = FindWindow;
        }

        private bool FindWindow(IntPtr hwnd, IntPtr unused)
        {
            if (hwnd == scene.Owner || hwnd == scene.Edge || !IsWindowVisible(hwnd) || IsIconic(hwnd)) return true;
            Rect rect;
            int cloaked;
            var area = scene.Area;
            if (!GetWindowRect(hwnd, out rect)) return false;
            if (rect.Right <= area.Left || rect.Left >= area.Right || rect.Top >= area.Bottom || rect.Bottom <= area.Top ||
                (DwmGetWindowAttribute(hwnd, 14, out cloaked, 4) == 0 && cloaked != 0)) return true;

            // Never look past an intersecting window. Layered, redirected GPU-only,
            // protected, or partially covered areas require the compositor.
            uint affinity;
            var origin = Point.Empty;
            if ((GetStyle(hwnd, -20) & (0x80000 | 0x200000 | 0x20)) != 0 ||
                !GetWindowDisplayAffinity(hwnd, out affinity) || affinity != 0 ||
                !GetClientRect(hwnd, out rect) || !ClientToScreen(hwnd, ref origin) ||
                !new Rectangle(origin.X, origin.Y, rect.Right, rect.Bottom).Contains(area)) return false;
            candidate = hwnd;
            offset = new Point(area.X - origin.X, area.Y - origin.Y);
            return false;
        }

        private bool CopyClient()
        {
            if (buffer.dc == IntPtr.Zero && !buffer.Allocate(scene.Area.Size)) return false;
            var source = GetDC(candidate);
            if (source == IntPtr.Zero) return false;
            try
            {
                return BitBlt(buffer.dc, 0, 0, scene.Area.Width, scene.Area.Height,
                    source, offset.X, offset.Y, 0x00CC0020) && GdiFlush();
            }
            finally { ReleaseDC(candidate, source); }
        }

        // Compare sparse RGB samples, tolerating small displacements between the two reads.
        internal bool Consume(FrostedBackdrop renderer, IntPtr reference, int stride)
        {
            if (!checking) return renderer.ProcessPixels(reference, stride);
            int errors = 0;
            for (int y = 0; y < 8; y++)
            for (int x = 0; x < 32; x++)
            {
                int row = (2 * y + 1) * scene.Area.Height / 16;
                int column = (2 * x + 1) * scene.Area.Width / 64 * 4;
                int a = Marshal.ReadInt32(buffer.pixels, row * scene.Area.Width * 4 + column);
                int b = Marshal.ReadInt32(reference, row * stride + column);
                if (Math.Abs((a & 255) - (b & 255)) + Math.Abs(((a >> 8) & 255) - ((b >> 8) & 255)) +
                    Math.Abs(((a >> 16) & 255) - ((b >> 16) & 255)) > 36) errors++;
            }
            verified = errors <= 20 ? candidate : IntPtr.Zero;
            // Avoid inserting an older compositor image into a verified moving sequence.
            UsingWindow = verified != IntPtr.Zero;
            return UsingWindow ? renderer.ProcessPixels(buffer.pixels, scene.Area.Width * 4) :
                renderer.ProcessPixels(reference, stride);
        }

        internal bool Capture(NativeGlassCapture compositor, FrostedBackdrop renderer, bool moving)
        {
            long now = time.ElapsedMilliseconds;
            UsingWindow = false;
            if (!moving || scene.RefreshHz <= 60 || now < retryAt)
                return compositor.Capture(scene.Area);
            candidate = IntPtr.Zero;
            EnumWindows(visit, IntPtr.Zero);
            if (candidate != IntPtr.Zero && CopyClient())
            {
                if (verified == candidate && now < verifyAt)
                {
                    UsingWindow = true;
                    return renderer.ProcessPixels(buffer.pixels, scene.Area.Width * 4);
                }
                checking = true;
                verified = IntPtr.Zero;
                try { return compositor.Capture(scene.Area); }
                finally
                {
                    checking = false;
                    verifyAt = now + 180;
                    if (verified == IntPtr.Zero) retryAt = now + 600;
                }
            }
            verified = IntPtr.Zero;
            retryAt = now + 250;
            return compositor.Capture(scene.Area);
        }

        public void Dispose() { buffer.Dispose(); }
    }
}
