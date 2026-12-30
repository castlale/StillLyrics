using System;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace StillLyrics
{
    internal sealed partial class Island
    {
        private bool animationClockRunning;
        private volatile int animationGeneration;


        private volatile int displayConfiguration;
        private volatile string animationDisplay;
        private volatile bool animateUi;

        private bool NeedsAnimationFrame()
        {
            if (closed) return false;

            if (!animationsAllowed) return false;
            if (PaletteAnimating || (SlideMoving && (!dialogOpen || glassEditorOpen) && !menu.Visible)) return true;
            if (fullscreen != null) return fullscreen.Animating;
            if (!Visible) return false;
            if (notice.Active) return noticeExitStart.HasValue || NoticeAnimationAge() < NoticeMotionMs;
            if (CompactControlsMoving || volumeSpring.Moving) return true;
            if (fadingRow >= 0 && clock.ElapsedMilliseconds - phraseStarted < PhraseFadeMs) return true;
            return lineTransition.Outgoing != null && lineTransition.Progress(clock.Elapsed.TotalMilliseconds) < 1;
        }

        private void UpdateAnimationClock()
        {
            if (!closed)
                compactLogoTimer.Enabled = Visible && View.ShowTransport && animationsAllowed &&
                    !notice.Active && !compactControlsOpen && !CompactControlsMoving && !SlideHiding;
            if (!animationsAllowed && !closed)
            {
                AdvanceCompactControls();
                if (PaletteAnimating) AdvancePalette(clock.Elapsed.TotalMilliseconds - paletteStarted);
                if (SlideMoving) RefreshVisibility(hoverPointer(), clock.Elapsed.TotalMilliseconds, false);
            }

            animateUi = NeedsAnimationFrame();
            bool needed = animateUi || FollowGlassMotion;
            if (needed == animationClockRunning) return;
            animationClockRunning = needed;
            int generation = ++animationGeneration;
            if (needed) RunAnimationFrames(generation);
        }

        private void RunAnimationFrames(int generation)
        {
            var ui = SynchronizationContext.Current;
            animationDisplay = Screen.FromControl(this).DeviceName;
            int pending = 0;
            SendOrPostCallback draw = delegate
            {
                try
                {
                    if (generation != animationGeneration || closed || IsDisposed) return;
                    DrawAnimationFrame(generation);
                    UpdateAnimationClock();
                }
                finally { Volatile.Write(ref pending, 0); }
            };
            Task.Run(() =>
            {
                using (var clock = new DisplayFrameClock())
                {
                    while (generation == animationGeneration)
                    {
                        clock.Wait(animationDisplay, displayConfiguration);
                        if (generation != animationGeneration) break;
                        var sampler = glassSampler;
                        if (sampler != null) sampler.Pulse(clock.RefreshHz);
                        if (animateUi && Interlocked.CompareExchange(ref pending, 1, 0) == 0)
                            ui.Post(draw, null);
                    }
                }
            });
        }

        private void DrawAnimationFrame(int generation)
        {
            if (fullscreen != null) fullscreen.Advance();
            if (volumeSpring.Moving) AdvanceVolume(clock.Elapsed.TotalMilliseconds);
            if (noticeExitStart.HasValue)
            {
                if (NoticeExitFinished())
                {
                    ClearNotice();
                    if (generation != animationGeneration) return;
                }
                else if (View.ShowTransport)
                {
                    float edge = NoticeExitEdge(clock.Elapsed.TotalMilliseconds - noticeExitStart.Value);
                    previous.Visible = compactControlsOpen && edge <= previous.Left;
                    transport.Visible = compactControlsOpen && edge <= transport.Left;
                    nextSong.Visible = compactControlsOpen && edge <= nextSong.Left;
                }
            }
            if (SlideMoving) RefreshVisibility(hoverPointer(), clock.Elapsed.TotalMilliseconds, false);
            if (!notice.Active) AdvanceCompactControls();

            if (PaletteAnimating) AdvancePalette(clock.Elapsed.TotalMilliseconds - paletteStarted);
            else if (notice.Active) Invalidate();
            else if (lineTransition.Outgoing != null || fadingRow >= 0)
            {
                var column = TextColumn;
                Invalidate(Rectangle.FromLTRB(column.Left, 0, column.Right, Height));
            }
        }
    }
}
