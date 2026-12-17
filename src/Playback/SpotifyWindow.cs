using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace StillLyrics
{
    internal static class SpotifyWindow
    {
        private delegate bool WindowCallback(IntPtr hwnd, IntPtr state);
        [DllImport("user32.dll")] private static extern bool EnumWindows(WindowCallback callback, IntPtr state);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, StringBuilder value, int size);
        [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hwnd, uint command);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool ShowWindowAsync(IntPtr hwnd, int command);
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();

        // MainWindowHandle is zero while Spotify is hidden in the notification area.
        internal static List<IntPtr> FindAll()
        {
            var ids = new HashSet<int>();
            foreach (var p in Process.GetProcessesByName("Spotify")) using (p) ids.Add(p.Id);
            var windows = new List<IntPtr>();
            if (ids.Count == 0) return windows;
            EnumWindows(delegate(IntPtr hwnd, IntPtr unused)
            {
                int pid;
                GetWindowThreadProcessId(hwnd, out pid);
                if (ids.Contains(pid))
                {
                    var cls = new StringBuilder(64);
                    GetClassName(hwnd, cls, cls.Capacity);
                    if (cls.ToString() == "Chrome_WidgetWin_1") windows.Add(hwnd);
                }
                return true;
            }, IntPtr.Zero);
            return windows;
        }

        internal static bool Activate()
        {
            try
            {
                var window = FindAll().Find(h => GetWindow(h, 4) == IntPtr.Zero); // GW_OWNER
                if (window == IntPtr.Zero)
                {
                    // A bare registered app URI contains no track, play action or external input.
                    using (Process.Start(new ProcessStartInfo("spotify:") { UseShellExecute = true })) { }
                    return true;
                }
                return Restore(window);
            }
            catch (Win32Exception) { return false; }
            catch (InvalidOperationException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        internal static bool Restore(IntPtr window)
        {
            bool minimized = IsIconic(window);
            if (minimized || !IsWindowVisible(window))
            {
                if (!ShowWindowAsync(window, minimized ? 9 : 5)) return false; // SW_RESTORE / SW_SHOW
                for (int i = 0; i < 25 && (IsIconic(window) || !IsWindowVisible(window)); i++)
                    Thread.Sleep(20);
                if (IsIconic(window) || !IsWindowVisible(window)) return false;
            }
            if (GetForegroundWindow() != window) SetForegroundWindow(window);
            for (int i = 0; i < 10 && GetForegroundWindow() != window; i++) Thread.Sleep(20);
            return GetForegroundWindow() == window;
        }
    }
}
