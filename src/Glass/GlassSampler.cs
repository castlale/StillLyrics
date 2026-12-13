using System;
using System.Diagnostics;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace StillLyrics
{
    internal sealed class GlassSampler : IDisposable
    {
        private readonly AutoResetEvent wake = new AutoResetEvent(false);
        private readonly ManualResetEventSlim presented = new ManualResetEventSlim(true);
        private readonly Thread thread;
        private readonly SynchronizationContext ui;
        private readonly Func<GlassScene, GlassFrameBuffer, bool, double, bool, GlassFrameBuffer> deliver;
        private volatile GlassScene target;
        private volatile bool continuous, stopped;
        private GlassFrameBuffer spare;

        internal GlassSampler(Func<GlassScene, GlassFrameBuffer, bool, double, bool, GlassFrameBuffer> deliver)
        {
            this.deliver = deliver;
            ui = SynchronizationContext.Current;
            thread = new Thread(Run) { IsBackground = true, Name = "StillLyrics glass" };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
        }

        internal void Request(GlassScene source, bool moving)
        {
            // While moving, the display clock already wakes us once per refresh.
            if (moving && continuous && target == source) return;
            target = source;
            continuous = moving;
            wake.Set();
        }

        internal void Pulse(int refreshHz)
        {
            lock (wake)
            {
                var scene = target;
                if (stopped || !continuous || scene == null) return;
                scene.RefreshHz = refreshHz;
                wake.Set();
            }
        }

        private void Run()
        {
            GlassScene scene = null;
            NativeGlassCapture capture = null;
            WindowGlassCapture direct = null;
            FrostedBackdrop renderer = null;
            var watch = new Stopwatch();
            int overBudget = 0;
            bool previousFast = false;
            try
            {
                while (!stopped)
                {
                    wake.WaitOne();
                    if (stopped) break;
                    var requested = target;
                    if (scene != requested || (requested != null && capture == null))
                    {
                        if (direct != null) { direct.Dispose(); direct = null; }
                        if (renderer != null) { renderer.Dispose(); renderer = null; }
                        scene = requested;
                        if (scene == null) continue;
                        renderer = scene.CreateRenderer();
                        overBudget = 0;
                        previousFast = false;
                        direct = new WindowGlassCapture(scene);
                        if (capture == null || !capture.Configure(scene.Owner, scene.Edge, scene.Area.Size))
                        {
                            if (capture != null) capture.Dispose();
                            capture = new NativeGlassCapture(scene.Owner, scene.Edge, scene.Area.Size, (p, stride) =>
                                direct.Consume(renderer, p, stride));
                        }
                    }
                    if (scene == null) continue;
                    Application.DoEvents();
                    watch.Restart();
                    var lens = renderer.Lens;
                    int revision = lens == null ? 0 : lens.Revision;
                    if (lens != null) lens.SetRefraction(scene.Refraction);
                    bool ok = direct.Capture(capture, renderer, continuous);
                    if (!ok) { capture.Dispose(); capture = null; }
                    scene.UsingWindow = direct.UsingWindow;
                    if (ok && lens != null)
                        lens.Render(renderer.Surface, Color.FromArgb(scene.Cover), scene.Transmission);
                    bool changed = ok && (renderer.Changed || (lens != null && revision != lens.Revision));
                    double elapsed = watch.Elapsed.TotalMilliseconds;
                    // Capture and filter the next frame while the previous one is being presented.
                    // Only publishing needs exclusive ownership of the spare bitmap.
                    presented.Wait();
                    if (stopped) break;
                    if (target != requested) continue;
                    if (changed)
                    {
                        Size size = lens == null ? renderer.Surface.Size : lens.OutputSize;
                        if (spare == null || spare.Surface.Size != size || spare.Compact != (lens != null))
                        {
                            if (spare != null) spare.Dispose();
                            spare = new GlassFrameBuffer(size, lens != null);
                        }
                        spare.Publish(renderer);
                    }
                    bool qualityChanged = previousFast != renderer.FastSampling;
                    previousFast = renderer.FastSampling;
                    if (!continuous)
                    {
                        overBudget = 0;
                        renderer.FastSampling = false;
                    }
                    else if (changed && scene.RefreshHz > 1 && !renderer.FastSampling)
                    {
                        overBudget = elapsed * scene.RefreshHz > 850 ? overBudget + 1 : Math.Max(0, overBudget - 1);
                        if (overBudget >= 5) renderer.FastSampling = true;
                    }

                    // Exactly one in-flight callback. The UI swaps the presented frame for the spare.
                    presented.Reset();
                    ui.Post(_ =>
                    {
                        try
                        {
                            if (stopped || target != requested) return;
                            var retired = deliver(requested, changed ? spare : null, ok, elapsed, qualityChanged);
                            if (changed) spare = retired;
                        }
                        finally { if (!stopped) presented.Set(); }
                    }, null);
                }
            }
            finally
            {
                if (capture != null) capture.Dispose();
                if (direct != null) direct.Dispose();
                if (renderer != null) renderer.Dispose();
                if (spare != null) spare.Dispose();
                presented.Dispose();
                lock (wake) wake.Dispose();
            }
        }

        public void Dispose()
        {
            lock (wake) { stopped = true; presented.Set(); wake.Set(); }
            thread.Join(500);
        }
    }
}
