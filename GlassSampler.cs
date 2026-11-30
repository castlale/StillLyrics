using System;
using System.Threading;
using System.Windows.Forms;

namespace StillLyrics
{
    internal sealed class GlassSampler : IDisposable
    {
        private readonly AutoResetEvent wake = new AutoResetEvent(false);
        private readonly Thread thread;
        private readonly SynchronizationContext ui;
        private readonly Action<GlassFrameBuffer, GlassFrameBuffer> deliver;
        private volatile GlassFrameBuffer target;


        private volatile bool continuous, stopped;

        internal GlassSampler(Action<GlassFrameBuffer, GlassFrameBuffer> deliver)
        {
            this.deliver = deliver;
            ui = SynchronizationContext.Current;
            thread = new Thread(Run) { IsBackground = true, Name = "StillLyrics glass" };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
        }

        internal void Request(GlassFrameBuffer source, bool moving)
        {
            target = source;
            continuous = moving;
            wake.Set();
        }

        internal void Pulse()
        {
            lock (wake) { if (!stopped && continuous) wake.Set(); }
        }

        private void Run()
        {
            GlassFrameBuffer source = null, back = null, front = null;
            NativeGlassCapture capture = null;
            int pending = 0;

            try
            {
                while (!stopped)
                {
                    wake.WaitOne();
                    if (stopped) break;
                    var requested = target;
                    if (requested != source)
                    {
                        if (capture != null) { capture.Dispose(); capture = null; }
                        source = requested;
                        if (source != null)
                        {
                            back = new GlassFrameBuffer(source.Area, source.Owner, source.Edge);
                            capture = new NativeGlassCapture(source.Owner, source.Edge, source.Area.Size,
                                (pixels, stride) => back.Copy(pixels, stride));
                        }
                    }
                    if (capture == null) continue;
                    Application.DoEvents();
                    bool ok = capture.Capture(source.Area);
                    if (stopped || Interlocked.CompareExchange(ref pending, 1, 0) != 0) continue;
                    var ready = ok ? back : null;
                    if (ok)
                    {
                        back = front != null && front.Area == source.Area ? front :
                            new GlassFrameBuffer(source.Area, source.Owner, source.Edge);
                        front = ready;
                    }
                    ui.Post(_ =>
                    {
                        try { if (!stopped && target == requested) deliver(requested, ready); }
                        finally { Volatile.Write(ref pending, 0); }
                    }, null);
                }
            }
            finally
            {
                if (capture != null) capture.Dispose();
                lock (wake) wake.Dispose();
            }
        }

        public void Dispose()
        {
            lock (wake) { stopped = true; wake.Set(); }
            thread.Join(500);
        }
    }
}
