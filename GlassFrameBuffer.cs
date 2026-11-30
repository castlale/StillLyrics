using System;
using System.Drawing;
using System.Runtime.InteropServices;

namespace StillLyrics
{
    // One producer and one pending UI callback. The producer cannot overwrite a frame being painted.
    internal sealed class GlassFrameBuffer
    {
        internal readonly Rectangle Area;
        internal readonly IntPtr Owner, Edge;
        private byte[] pixels;
        private int stride;

        internal GlassFrameBuffer(Rectangle area, IntPtr owner, IntPtr edge)
        {
            Area = area;
            Owner = owner;
            Edge = edge;
        }

        internal bool Copy(IntPtr source, int pitch)
        {
            int length = checked(pitch * Area.Height);
            if (pixels == null || stride != pitch) pixels = new byte[length];
            stride = pitch;
            Marshal.Copy(source, pixels, 0, length);
            return true;
        }

        internal bool Apply(FrostedBackdrop backdrop, out bool changed)
        {
            var pinned = GCHandle.Alloc(pixels, GCHandleType.Pinned);
            try
            {
                bool ok = backdrop.ProcessPixels(pinned.AddrOfPinnedObject(), stride);
                changed = ok && backdrop.Changed;
                return ok;
            }
            finally { pinned.Free(); }
        }
    }
}
