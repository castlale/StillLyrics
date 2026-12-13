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
            if (PaletteAnimating || (fadeDuration > 0 && !dragging && !dialogOpen && !menu.Visible)) return true;
            if (!Visible) return false;
            if (notice.Active) return noticeExitStart.HasValue || NoticeAnimationAge() < NoticeMotionMs;
            if (View.Compact && CompactControlsMoving) return true;
            if (fadingRow >= 0 && clock.ElapsedMilliseconds - phraseStarted < PhraseFadeMs) return true;
            return lineTransition.Outgoing != null && lineTransition.Progress(clock.Elapsed.TotalMilliseconds) < 1;
        }

        private void UpdateAnimationClock()
        {
            if (!closed)
                compactLogoTimer.Enabled = Visible && View.Compact && View.ShowTransport && animationsAllowed &&
                    !notice.Active && !compactControlsOpen && !CompactControlsMoving && fadeTarget > 0;
            if (!animationsAllowed && !closed)
            {
                AdvanceCompactControls();
                if (PaletteAnimating) AdvancePalette(clock.Elapsed.TotalMilliseconds - paletteStarted);
                if (fadeDuration > 0) RefreshVisibility(hoverPointer(), clock.Elapsed.TotalMilliseconds, false);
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
                    previous.Visible = (!View.Compact || compactControlsOpen) && edge <= previous.Left;
                    transport.Visible = edge <= transport.Left;
                    nextSong.Visible = (!View.Compact || compactControlsOpen) && edge <= nextSong.Left;
                }
            }
            if (fadeDuration > 0) RefreshVisibility(hoverPointer(), clock.Elapsed.TotalMilliseconds, false);
            if (View.Compact && !notice.Active) AdvanceCompactControls();

            if (PaletteAnimating) AdvancePalette(clock.Elapsed.TotalMilliseconds - paletteStarted);
            else if (notice.Active) Invalidate();
            else if (lineTransition.Outgoing != null || fadingRow >= 0)
            {
                var column = TextColumn;
                Invalidate(Rectangle.FromLTRB(column.Left, View.Compact ? 0 : Px(28), column.Right, Height));
            }
        }
    }
}
