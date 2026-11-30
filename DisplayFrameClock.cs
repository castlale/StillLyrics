using System;

using System.Runtime.InteropServices;
using System.Threading;

namespace StillLyrics
{
    // One adapter handle per active frame loop. All waits happen away from the UI thread.
    internal sealed class DisplayFrameClock : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct OpenAdapter
        {
            public IntPtr Dc;
            public uint Adapter, LuidLow;
            public int LuidHigh;
            public uint Source;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct VBlank { public uint Adapter, Device, Source; }

        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr CreateDC(string driver, string device, string port, IntPtr mode);
        [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] private static extern int GetDeviceCaps(IntPtr dc, int index);
        [DllImport("gdi32.dll")] private static extern int D3DKMTOpenAdapterFromHdc(ref OpenAdapter adapter);
        [DllImport("gdi32.dll")] private static extern int D3DKMTWaitForVerticalBlankEvent(ref VBlank wait);
        [DllImport("gdi32.dll")] private static extern int D3DKMTCloseAdapter(ref uint adapter);
        [DllImport("dcomp.dll")] private static extern uint DCompositionWaitForCompositorClock(uint count, IntPtr handles, uint timeoutMs);

        private VBlank output;
        private string device;
        private int configuration;

        private bool compositorAvailable = true;
        internal int RefreshHz { get; private set; }
        internal bool HasOutputClock { get { return output.Adapter != 0; } }

        internal void SelectOutput(string name, int version)
        {
            if (name == device && version == configuration) return;
            Dispose();
            device = name;
            configuration = version;
            RefreshHz = 0;


            var dc = CreateDC(name, name, null, IntPtr.Zero);
            if (dc == IntPtr.Zero) return;
            try
            {
                RefreshHz = GetDeviceCaps(dc, 116); // VREFRESH
                var adapter = new OpenAdapter { Dc = dc };
                if (D3DKMTOpenAdapterFromHdc(ref adapter) == 0)
                    output = new VBlank { Adapter = adapter.Adapter, Source = adapter.Source };
            }
            finally { DeleteDC(dc); }
        }

        internal void Wait(string name, int version)
        {
            SelectOutput(name, version);
            if (HasOutputClock)
            {
                if (D3DKMTWaitForVerticalBlankEvent(ref output) == 0) return;
                Dispose();
            }
            if (compositorAvailable)
            {
                try { if (DCompositionWaitForCompositorClock(0, IntPtr.Zero, 80) == 0) return; }
                catch (EntryPointNotFoundException) { compositorAvailable = false; }
                catch (DllNotFoundException) { compositorAvailable = false; }
            }
            Thread.Sleep(RefreshHz > 1 ? Math.Max(1, (int)Math.Round(1000.0 / RefreshHz)) : 16);
        }

        public void Dispose()
        {
            if (HasOutputClock) D3DKMTCloseAdapter(ref output.Adapter);
            output = new VBlank();
        }
    }
}
