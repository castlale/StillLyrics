using System;
using System.Drawing;
using System.Windows.Forms;

namespace StillLyrics
{
    internal sealed partial class Island
    {
        internal void CheckVolume()
        {
            View.Glass=View.WeChatAlerts=View.HideFullscreen=View.HidePaused=false;
            View.Zoom=150;
            View.ShowTransport=View.CenterText=View.ShowCover=View.HoverHide=true;
            animationsAllowed=false;
            nextRead=long.MaxValue;
            shiftHeld=()=>true;
            ApplyAppearance(true);
            Show();
            Application.DoEvents();
            timer.Stop();
            Point speaker=new Point(SpeakerX,transport.Height/2);
            hoverPointer=()=>PointToScreen(speaker);
            RefreshVisibility(PointToScreen(speaker));
            if (!OverSpeaker(speaker) || OverSpeaker(new Point(CoverBounds.Left+1,speaker.Y)) ||
                OverSpeaker(new Point(speaker.X-Px(23),speaker.Y)) || TextColumn.Right>speaker.X-Px(10))
                throw new Exception("speaker layout");
            View.CenterText=false;
            foreach (bool cover in new[]{true,false})
            {
                View.ShowCover=cover;
                if (TextColumn.Right>SpeakerX-Px(11) || !OverSpeaker(new Point(SpeakerX,speaker.Y)))
                    throw new Exception("speaker and lyric overlap");
            }
            View.ShowCover=View.CenterText=true;
            strip=new VolumeStrip(this);
            volumeOpen=true;
            localLevel=64;
            AdvanceVolume(clock.Elapsed.TotalMilliseconds);
            if (!strip.Visible || strip.Top!=Bottom || !volumeOpen)
                throw new Exception("strip state "+strip.Visible+" "+strip.Bounds+" island "+Bounds+" open "+volumeOpen);
            if (!KeepVolume(PointToScreen(speaker))) throw new Exception("speaker "+speaker+" reached "+reachedStrip);
            if (!KeepVolume(PointToScreen(new Point(Px(247),Height-1)))) throw new Exception("diagonal move");
            if (!KeepVolume(PointToScreen(new Point(Px(249),Height+Px(18))))) throw new Exception("enter slider");
            var param = new IntPtr((Px(18)<<16)|Px(249));
            SendVolumeTest(strip.Handle,0x201,new IntPtr(1),param);
            if (!strip.Adjusting || !KeepVolume(Point.Empty)) throw new Exception("capture");
            SendVolumeTest(strip.Handle,0x202,IntPtr.Zero,param);
            if (volumeOpen || strip.Visible || strip.Adjusting) throw new Exception("release");
            volumeOpen=true;
            AdvanceVolume(clock.Elapsed.TotalMilliseconds);
            KeepVolume(new Point(Right+50,Top));
            if (volumeOpen || strip.Visible) throw new Exception("leave");
            Close();
            Console.WriteLine("Speaker hit area, lyric spacing, popup, capture, auto release and pointer exit passed.");
        }

        [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="SendMessageW")]
        private static extern IntPtr SendVolumeTest(IntPtr hwnd,int msg,IntPtr w,IntPtr l);
    }
}
