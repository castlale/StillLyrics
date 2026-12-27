using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace StillLyrics
{
    // The Windows 11 snap bar can appear at the top even for a drag
    // towards a side edge. Look for the shell surface, not a cursor zone.
    internal static class SnapBar
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct Rect { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential)]
        private struct GuiThreadInfo
        {
            public int Size, Flags;
            public IntPtr Active, Focus, Capture, MenuOwner, MoveSize, Caret;
            public Rect CaretRect;
        }

        private const int MovingOrSizing = 2, Cloaked = 14;
        private static readonly int InfoSize = Marshal.SizeOf(typeof(GuiThreadInfo));
        [DllImport("user32.dll")] private static extern bool GetGUIThreadInfo(uint thread, ref GuiThreadInfo info);
        [DllImport("user32.dll")] private static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr previous, string className, string title);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out Rect rect);
        [DllImport("dwmapi.dll")]
        private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out int value, int size);

        internal static bool Overlaps(Rectangle island)
        {
            var info = new GuiThreadInfo { Size = InfoSize };
            if (!GetGUIThreadInfo(0, ref info) || (info.Flags & MovingOrSizing) == 0 || info.MoveSize == IntPtr.Zero)
                return false;

            uint shell;
            if (GetWindowThreadProcessId(GetShellWindow(), out shell) == 0) return false;
            var screen = Screen.FromRectangle(island);
            var window = IntPtr.Zero;
            while ((window = FindWindowEx(IntPtr.Zero, window, "XamlExplorerHostIslandWindow", null)) != IntPtr.Zero)
            {
                uint owner;
                Rect rect;
                int cloaked;
                if (!IsWindowVisible(window) || GetWindowThreadProcessId(window, out owner) == 0 || owner != shell ||
                    !GetWindowRect(window, out rect) ||
                    (DwmGetWindowAttribute(window, Cloaked, out cloaked, sizeof(int)) == 0 && cloaked != 0))
                    continue;
                var bar = Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);
                if (CoversIsland(island, screen.Bounds, screen.WorkingArea, bar)) return true;
            }
            return false;
        }

        internal static bool CoversIsland(Rectangle island, Rectangle monitor, Rectangle work, Rectangle bar)
        {
            // Explorer also hosts full-screen views and small flyouts in this
            // window class. A snap bar spans the top of one display's work area.
            return bar.Height > 0 && bar.Height < work.Height &&
                (bar.Top == work.Top || bar.Top == monitor.Top) &&
                bar.Left <= work.Left && bar.Right >= work.Right && bar.IntersectsWith(island);
        }
    }
}
