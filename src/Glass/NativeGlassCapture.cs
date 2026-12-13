using System;
using System.Drawing;
using System.Runtime.InteropServices;

namespace StillLyrics
{
    // The magnifier, its callback and window all live on the thread that captures.
    internal sealed class NativeGlassCapture : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct Rect { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)]
        private struct Header
        {
            public uint Width, Height;
            public Guid Format;
            public uint Stride, Offset;
            public UIntPtr Size;
        }
        private delegate bool FrameCallback(IntPtr hwnd, IntPtr source, Header input, IntPtr destination,
            Header output, Rect unclipped, Rect clipped, IntPtr region);
        [DllImport("Magnification.dll")] private static extern bool MagInitialize();
        [DllImport("Magnification.dll")] private static extern bool MagUninitialize();
        [DllImport("Magnification.dll")] private static extern bool MagSetImageScalingCallback(IntPtr hwnd, FrameCallback callback);
        [DllImport("Magnification.dll")] private static extern bool MagSetWindowSource(IntPtr hwnd, Rect rect);
        [DllImport("Magnification.dll", SetLastError = true)] private static extern bool MagSetWindowFilterList(IntPtr hwnd, int mode, int count, IntPtr[] windows);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr CreateWindowEx(int styleEx,
            string cls, string title, int style, int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);
        [DllImport("user32.dll")] private static extern bool DestroyWindow(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after,
            int x, int y, int width, int height, uint flags);

        private static readonly Guid BgraFormat = new Guid("f5c7ad2d-6a8d-43dd-a7a8-a29935261ae9");
        private readonly FrameCallback callback;
        private bool initialized, receiving, received;
        private IntPtr magnifier;
        private Size size;
        private readonly Func<IntPtr, int, bool> consume;
        private IntPtr host;

        internal NativeGlassCapture(IntPtr owner, IntPtr edge, Size size, Func<IntPtr, int, bool> consume)
        {
            this.consume = consume;
            callback = Receive;
            try
            {
                initialized = MagInitialize();
                if (!initialized) return;
                host = CreateWindowEx(0x08000080, "Static", null, unchecked((int)0x80000000), 0, 0, size.Width, size.Height,
                    IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
                if (host == IntPtr.Zero) { Dispose(); return; }
                magnifier = CreateWindowEx(0, "Magnifier", null, 0x40000000, 0, 0, size.Width, size.Height,
                    host, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
                bool filtered = Configure(owner, edge, size);
                bool registered = filtered && MagSetImageScalingCallback(magnifier, callback);
                if (registered) return;
                Dispose();
            }
            catch (DllNotFoundException) { Dispose(); }
            catch (EntryPointNotFoundException) { Dispose(); }
        }

        // Keep one native capture session per worker, including across hide/show
        // and layout changes. Replace the exclusions whenever the edge HWND changes.
        internal bool Configure(IntPtr owner, IntPtr edge, Size next)
        {
            if (magnifier == IntPtr.Zero) return false;
            const uint noMoveOrActivation = 0x0016;
            if (!size.IsEmpty && size != next &&
                (!SetWindowPos(host, IntPtr.Zero, 0, 0, next.Width, next.Height, noMoveOrActivation) ||
                 !SetWindowPos(magnifier, IntPtr.Zero, 0, 0, next.Width, next.Height, noMoveOrActivation))) return false;
            var excluded = edge == IntPtr.Zero ? new[] { owner } : new[] { owner, edge };
            if (!MagSetWindowFilterList(magnifier, 0, excluded.Length, excluded)) return false;
            size = next;
            return true;
        }

        internal bool Capture(Rectangle area)
        {
            if (magnifier == IntPtr.Zero || area.Size != size) return false;
            received = false;
            receiving = true;
            try
            {
                var rect = new Rect { Left = area.Left, Top = area.Top, Right = area.Right, Bottom = area.Bottom };
                return MagSetWindowSource(magnifier, rect) && received;
            }
            finally { receiving = false; }
        }

        private bool Receive(IntPtr hwnd, IntPtr source, Header input, IntPtr destination, Header output, Rect unclipped, Rect clipped, IntPtr region)
        {
            if (!receiving || source == IntPtr.Zero || input.Format != BgraFormat || input.Width != size.Width ||
                input.Height != size.Height || input.Stride < input.Width * 4 ||
                input.Offset + (ulong)input.Stride * input.Height > input.Size.ToUInt64()) return false;
            received = consume(IntPtr.Add(source, (int)input.Offset), (int)input.Stride);
            return received;
        }

        public void Dispose()
        {
            if (magnifier != IntPtr.Zero) { DestroyWindow(magnifier); magnifier = IntPtr.Zero; }
            if (host != IntPtr.Zero) { DestroyWindow(host); host = IntPtr.Zero; }
            if (initialized) { MagUninitialize(); initialized = false; }
        }
    }
}
