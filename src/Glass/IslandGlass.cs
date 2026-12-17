using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace StillLyrics
{
    internal sealed partial class Island
    {
        private GraphicsPath glassOutline;
        private GlassFrameBuffer backdrop;
        private Rectangle sampledArea;
        private Rectangle sampledClient;
        private GlassFrameBuffer ActiveLens
        {
            get { return View.Glass && !SystemInformation.HighContrast && backdrop != null &&
                sampledClient == Bounds ? backdrop : null; }
        }
        private double nextCapture;
        private long lastBackdropChange = -1000;
        private bool glassEditorOpen;
        private long revealDeadline;
        private GlassScene motionSource;
        private volatile GlassSampler glassSampler;
        private long paintWindowStarted;
        private int glassPaintCount, glassFps;
        private bool freshBackdrop;
        private string GlassStatus()
        {
            if (backdrop == null || motionSource == null) return "未采样";
            string mode = motionSource.UsingWindow ? "窗口" : "合成";
            int fps = clock.ElapsedMilliseconds - paintWindowStarted > 1500 ? 0 : glassFps;
            return mode + " · " + fps + " 新帧/秒 · " + glassMilliseconds.ToString("F2") + " ms/次";
        }
        partial void OnGlassSample(bool changed);
        private bool FollowGlassMotion
        {
            get { return Visible && View.Glass && !notice.Active && !SlideMoving &&
                !menu.Visible && (!dialogOpen || glassEditorOpen) && !SystemInformation.HighContrast &&
                clock.ElapsedMilliseconds - lastBackdropChange < 650; }
        }

        private void ReleaseBackdrop()
        {
            if (backdrop != null)
            {
                var old = backdrop;
                backdrop = null;
                old.Dispose();
            }
            sampledArea = Rectangle.Empty;
            glassPaintCount = glassFps = 0;
            freshBackdrop = false;
            paintWindowStarted = clock.ElapsedMilliseconds;
            sampledClient = Rectangle.Empty;
            nextCapture = 0;
            motionSource = null;
            if (glassSampler != null) glassSampler.Request(null, false);
            lastBackdropChange = -1000;
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            DetachEdgeWindow();
            UnregisterWeChatShell();
            ReleaseBackdrop();
            if (glassSampler != null) { glassSampler.Dispose(); glassSampler = null; }
            base.OnHandleDestroyed(e);
        }

        internal void UpdateBackdrop(long now)
        {
            if (closed || !Visible || !View.Glass || SystemInformation.HighContrast || !IsHandleCreated || glassOutline == null)
            {
                if (motionSource != null || backdrop != null) { ReleaseBackdrop(); Invalidate(true); }
                return;
            }
            var client = RectangleToScreen(ClientRectangle);
            int band = Math.Max(5, Px(11));
            var area = Rectangle.Intersect(SystemInformation.VirtualScreen, Rectangle.Inflate(client, band, band));
            if (menu.Visible || notice.Active || SlideHiding || (dialogOpen && !glassEditorOpen))
            {
                if (glassSampler != null) glassSampler.Request(null, false);
                lastBackdropChange = -1000;
                return;
            }
#if !COMPACT_PREVIEW
            // Animate a single sheet of glass. Filtering a window while Windows is changing
            // its region and layer style can capture the island itself and darken every frame.
            if (SlideMoving && revealDeadline == 0 && ActiveLens != null) return;
#endif
            if (area.Width < 2 || area.Height < 2) return; // Bilinear samples need two source pixels on each axis.
            if (now < nextCapture && ((sampledArea == area && sampledClient == client) || sampledArea.IsEmpty)) return;
            nextCapture = FollowGlassMotion || PaletteAnimating || glassEditorOpen ? 0 : clock.ElapsedMilliseconds + 140;
            // The very first sample runs while the owner is fully transparent and the edge is
            // hidden. Rebind both capture exclusions after Windows restores the owner's style.
            IntPtr edgeWindow = revealDeadline == 0 && edge != null ? edge.Handle : IntPtr.Zero;
            if (motionSource == null || motionSource.Area != area || sampledClient != client || motionSource.Edge != edgeWindow)
            {
                motionSource = new GlassScene(area, Handle, edgeWindow, client, Math.Max(3, Px(5)),
                    band, glassOutline, TextColumnAt(0));
            }
            motionSource.Cover = BackColor.ToArgb();
            motionSource.Refraction = View.GlassRefraction;
            motionSource.Transmission = View.GlassTransmission;
            sampledArea = area;
            sampledClient = client;
            if (glassSampler == null) glassSampler = new GlassSampler(ReceiveGlassFrame);
            glassSampler.Request(motionSource, FollowGlassMotion);
        }

        private GlassFrameBuffer ReceiveGlassFrame(GlassScene source, GlassFrameBuffer frame, bool ok, double elapsed, bool qualityChanged)
        {
            if (source != motionSource || closed || !Visible || !View.Glass || sampledClient != Bounds) return frame;
            if (!ok)
            {
                ReleaseBackdrop();
                nextCapture = clock.ElapsedMilliseconds + 5000;
                FinishGlassWait();
                ApplyVisibility();
                UpdateAnimationClock();
                Invalidate(true);
                return frame;
            }
            glassMilliseconds = elapsed;
            OnGlassSample(frame != null);
            if (frame == null) return null;
            var retired = backdrop;
            backdrop = frame;
            freshBackdrop = true;
            if (!qualityChanged) lastBackdropChange = clock.ElapsedMilliseconds;
            if (revealDeadline != 0)
            {
                // Paint the material into the transparent window before exposing any of its pixels.
                Refresh();
                FinishGlassWait();
                ApplyVisibility();
                UpdateAnimationClock();
            }
#if !COMPACT_PREVIEW
            else if (SpringActive) SyncEdge(true);
#endif
            Invalidate(true);
            return retired;
        }

        private void FinishGlassWait()
        {
            if (revealDeadline == 0) return;
#if COMPACT_PREVIEW
            long remaining = revealDeadline - clock.ElapsedMilliseconds;
#endif
            revealDeadline = 0;
#if !COMPACT_PREVIEW
            if (glassSampler != null && backdrop != null) glassSampler.Request(null, false);
#endif
            if (!animationsAllowed || SystemInformation.HighContrast || notice.Active || SlideHiding) return;
#if COMPACT_PREVIEW
            fadeLevel = fadeStart = 0;
            fadeStarted = clock.Elapsed.TotalMilliseconds;
            fadeDuration = (int)Math.Max(60, Math.Min(SlideDuration(0, 1), remaining - 50));
#else
            // The capture budget is independent of the return motion, even after a capture timeout.
            spring.Reveal(clock.Elapsed.TotalMilliseconds);
#endif
        }

        private Color paletteFrom, paletteTo;
        private double paletteStarted;
        internal bool PaletteAnimating { get; private set; }

        private void SetPalette(bool animate)
        {
            Color target = HasCover ? coverColor.Value : Color.Black;
            if (animate && animationsAllowed && Visible && !SystemInformation.HighContrast &&
                BackColor.ToArgb() != target.ToArgb())
            {
                if (PaletteAnimating && paletteTo == target) return;
                paletteFrom = BackColor;
                paletteTo = target;
                paletteStarted = clock.Elapsed.TotalMilliseconds;
                PaletteAnimating = true;
            }
            else
            {
                PaletteAnimating = false;
                BackColor = target;
            }
            UpdateAnimationClock();
            Invalidate(true);
        }

        internal void AdvancePalette(double elapsed)
        {
            if (!PaletteAnimating) return;
            double t = Math.Max(0, Math.Min(1, elapsed / 350.0));
            if (t >= 1 || !Visible || !animationsAllowed || SystemInformation.HighContrast)
            {
                PaletteAnimating = false;
                BackColor = paletteTo;
            }
            else
            {
                t = t * t * (3 - 2 * t);
                BackColor = Color.FromArgb(
                    (int)Math.Round(paletteFrom.R + (paletteTo.R - paletteFrom.R) * t),
                    (int)Math.Round(paletteFrom.G + (paletteTo.G - paletteFrom.G) * t),
                    (int)Math.Round(paletteFrom.B + (paletteTo.B - paletteFrom.B) * t));
            }
            if (motionSource != null) motionSource.Cover = BackColor.ToArgb();
            Invalidate(true);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            if (notice.Active && !noticeExitStart.HasValue && NoticeAnimationAge() >= 340) return;
            base.OnPaintBackground(e);
            if (library == null || !View.Glass || glassOutline == null || SystemInformation.HighContrast) return;
            if (freshBackdrop && e.ClipRectangle.Contains(Width / 2, Height / 2))
            {
                freshBackdrop = false;
                long now = clock.ElapsedMilliseconds;
                glassPaintCount++;
                if (now - paintWindowStarted >= 1000)
                {
                    glassFps = (int)Math.Round(glassPaintCount * 1000.0 / (now - paintWindowStarted));
                    glassPaintCount = 0;
                    paintWindowStarted = now;
                }
            }
            var lens = ActiveLens;
#if COMPACT_PREVIEW
            if (lens != null) e.Graphics.DrawImageUnscaled(lens.Surface, 0, -slidePixels);
#else
            if (lens != null) PaintSpringGlass(e.Graphics, lens);
#endif
        }
    }
}
