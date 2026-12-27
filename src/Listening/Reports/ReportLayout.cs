using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace StillLyrics
{
    internal sealed partial class ReportWindow
    {
        private readonly ReportTabs kind = new ReportTabs("Kind",new[] { "月报", "季报", "年报" },false),
            sheet = new ReportTabs("Sheet",new[] { "音乐故事", "听歌回顾", "深入分析" },true);
        private readonly ReportList period = new ReportList("Period","统计时段",false),
            choice = new ReportList("Choice","代表曲",true);
        private readonly ReportButton reload = new ReportButton("Reload","",ReportButton.Look.Refresh),
            save = new ReportButton("Save","保存故事图",ReportButton.Look.Save),
            video = new ReportButton("Video","导出短片",ReportButton.Look.Video),
            play = new ReportButton("Play","重播",ReportButton.Look.Play),
            hours = new ReportButton("Hours","一天的轮廓",ReportButton.Look.Hours)
                { AccessibleName = "一天的轮廓，查看所选周期的每小时收听时长" };
        private readonly ReportToggle names = new ReportToggle("Names","分享歌名和艺人"),
            dates = new ReportToggle("Dates","显示具体日期");
        private readonly PictureBox preview = new PictureBox { Name = "Preview", AccessibleName = "分享图预览",
            SizeMode = PictureBoxSizeMode.StretchImage, TabStop = false, BackColor = ReportStyle.Navy };
        private readonly ReportSeek seek = new ReportSeek();
        private readonly ReportReading reading = new ReportReading();
        private readonly Label clock = Caption("0:10"), status = Caption("正在读取本机记录…"), pick = Caption("代表曲");
        private Font normal, small;
        private float scale;
        private int head, split, railX, railWidth, edge, exportY;
        private bool arranged;

        private static Label Caption(string text)
        {
            return new Label { Text = text, UseMnemonic = false, AutoEllipsis = true, ForeColor = ReportStyle.Dim,
                BackColor = Color.Transparent, TextAlign = ContentAlignment.MiddleCenter };
        }

        private int Px(double value) { return (int)Math.Round(scale * value); }

        private void BuildLayout()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            BackColor = ReportStyle.Navy;
            ForeColor = ReportStyle.Ink;
            AutoScaleMode = AutoScaleMode.None;
            kind.SelectedIndex = 2;
            status.Name = "Status";
            Controls.AddRange(new Control[] { kind,period,reload,sheet,hours,preview,play,seek,clock,reading,
                pick,choice,names,dates,save,video,status });
            pick.TextAlign = ContentAlignment.MiddleLeft;
            SetScale();
            var work = Screen.FromControl(this).WorkingArea.Size;
            MinimumSize = new Size(Math.Min(work.Width,Px(620)),Math.Min(work.Height,Px(520)));
            Size = new Size(Math.Min(work.Width,Px(1020)),Math.Min(work.Height,Px(810)));
            arranged = true;
            SizeChanged += (s,e) => Arrange();
            Arrange();
        }

        private void SetScale()
        {
            using (var g = CreateGraphics()) scale = g.DpiX / 96f;
            var old = normal;
            var prior = small;
            normal = ReportInk.Face("sans",Px(14),400,false);
            small = ReportInk.Face("sans",Px(13),400,false);
            pick.Font = choice.Font = clock.Font = period.Font = normal;
            status.Font = small;
            period.ItemHeight = choice.ItemHeight = Px(24);
            if (old != null) old.Dispose();
            if (prior != null) prior.Dispose();
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == 0x02e0 && arranged && !IsDisposed) { SetScale(); Arrange(); }
            if (m.Msg == 0x001a && arranged && !IsDisposed && frames.Enabled)
            {
                int enabled;
                if (SystemParametersInfo(0x1042, 0, out enabled, 0) && enabled == 0) StopPlayback(true);
            }
        }

        private void Arrange()
        {
            if (!arranged || IsDisposed || WindowState == FormWindowState.Minimized || ClientSize.Width < 1) return;
            int w = ClientSize.Width, h = ClientSize.Height;
            bool narrow = w <= Px(800), tiny = w <= Px(700), shortWindow = h <= Px(865);
            head = Math.Max(Px(52),Math.Min(Px(68),(int)Math.Round(h*.08)));
            FrameHeader(head, ReportStyle.Header, scale);
            edge = narrow ? Px(18) : Math.Max(Px(18), Math.Min(Px(48),(int)Math.Round(w*.034)));
            split = narrow ? w/2 : (int)Math.Round(w*1.15/2.15);
            railWidth = Math.Min(w-split,Px(630));
            railX = split + (w - split - railWidth)/2;
            int gap = narrow ? Px(12) : Math.Min(Px(44),(int)(w*.035));
            int menuW = 3*Px(38)+2*gap;
            int selectWidth = kind.SelectedIndex == 1 ? Px(148) : kind.SelectedIndex == 0 ? Px(128) : Px(88);
            int reloadX = w-Px(narrow ? 148 : 158);
            int actionLeft = reloadX-Px(narrow?4:10)-selectWidth;
            int menuX = (edge+Px(narrow?100:108)+actionLeft-menuW)/2;
            kind.SetBounds(menuX,0,menuW,head);
            kind.Arrange(gap);
            period.SetBounds(actionLeft,(head-period.Height)/2,selectWidth,period.Height);
            reload.SetBounds(reloadX,(head-Px(32))/2,Px(31),Px(32));
            bool compact = w <= Px(680);
            int hourWidth = Px(compact ? 74 : narrow ? 92 : 104);
            int tabWidth = Px(compact ? 56 : narrow ? 68 : 74);
            int pageGap = Math.Max(Px(3), Math.Min(Px(narrow ? 12 : 24), (split - hourWidth - tabWidth*3 - Px(14))/3));
            int pageWidth = 3 * tabWidth + 2*pageGap;
            int tabStart = (split-pageWidth-pageGap-hourWidth)/2;
            sheet.SetBounds(tabStart,head+Px(6),pageWidth,Px(36));
            sheet.Arrange(pageGap);
            hours.SetBounds(sheet.Right+pageGap, sheet.Top, hourWidth, sheet.Height);
            int pw = Math.Max(1,Math.Min((int)(split*.88),(int)((h-head-Px(IsStory?120:72))*.625)));
            int ph = (int)Math.Round(pw*1.6);
            preview.SetBounds((split-pw)/2,head+Px(48)+(h-head-Px(IsStory?104:62)-ph)/2,pw,ph);
            int row = Math.Min(Px(430),(int)(split*.87)), left = (split-row)/2, top = h-Px(44);
            play.SetBounds(left,top,Px(36),Px(30));
            seek.SetBounds(left+Px(50),top,Math.Max(1,row-Px(100)),Px(30));
            clock.SetBounds(left+row-Px(37),top,Px(37),Px(30));

            int inner = railWidth - edge*2, x = railX + edge;
            int bh = Px(shortWindow?40:44), by = h - Px(shortWindow?34:43) - bh;
            int buttonWidth = IsStory ? (inner-Px(10))/2 : inner;
            save.SetBounds(x,by,buttonWidth,bh);
            video.SetBounds(x+buttonWidth+Px(10),by,buttonWidth,bh);
            status.SetBounds(railX+Px(5),by+bh+Px(4),railWidth-Px(10),h-by-bh-Px(shortWindow?8:15));
            int cy = by - Px(shortWindow?32:36);
            names.SetBounds(x,cy,Px(tiny?117:128),Px(23));
            dates.SetBounds(x+Px(tiny?127:142),cy,Px(tiny?104:118),Px(23));
            int trackTop = cy - Px(38);
            pick.SetBounds(x,trackTop,Px(49),Px(28));
            choice.SetBounds(x+Px(51),trackTop,inner-Px(51),choice.Height);
            exportY = (IsStory ? trackTop : cy) - Px(shortWindow?11:17);
            reading.SetBounds(railX,head,railWidth,Math.Max(1,exportY-head));
            Invalidate();
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            if (!arranged || ClientSize.Width <= 0 || ClientSize.Height <= 0) { base.OnPaintBackground(e); return; }
            var g = e.Graphics;
            using (var b = new SolidBrush(ReportStyle.Navy)) g.FillRectangle(b,e.ClipRectangle);
            using (var b = new SolidBrush(ReportStyle.Header)) g.FillRectangle(b,0,0,ClientSize.Width,head);
            if (description == null || ClientSize.Height <= head) return;
            int height = ClientSize.Height-head;
            var area = new Rectangle(0,head,split,height);
            if (!e.ClipRectangle.IntersectsWith(area)) return;
            using (var backdrop = new SolidBrush(Color.FromArgb(8,19,34))) g.FillRectangle(backdrop,area);
            using (var path = new GraphicsPath())
            {
                path.AddEllipse(-split*.18f,head-height*.38f,split*1.4f,height*1.56f);
                using (var fill = new PathGradientBrush(path))
                {
                    fill.CenterPoint = new PointF(split*.52f,head+height*.4f);
                    fill.CenterColor = Color.FromArgb(36,56,81);
                    fill.SurroundColors = new[] { Color.FromArgb(8,19,34) };
                    g.FillRectangle(fill,area);
                }
            }
            var rect = preview.Bounds;
            for (int i=Px(27);i>0;i-=Math.Max(1,Px(3)))
            {
                using (var shadow = new SolidBrush(Color.FromArgb(9,2,9,18)))
                    g.FillRectangle(shadow,rect.X-i,rect.Y-i+Px(9),rect.Width+i*2,rect.Height+i*2);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (!arranged) return;
            var g=e.Graphics;
            ReportInk.Setup(g);
            using (var line = new Pen(ReportStyle.Line))
            {
                g.DrawLine(line,0,head-1,ClientSize.Width,head-1);
                g.DrawLine(line,ClientSize.Width-Px(112),head/2-Px(8),ClientSize.Width-Px(112),head/2+Px(8));
                if (description!=null)
                {
                    g.DrawLine(line,split-1,head,split-1,ClientSize.Height);
                    g.DrawLine(line,railX,exportY,railX+railWidth,exportY);
                }
            }
            using (var p=new Pen(ReportStyle.Gold,2.25f*scale){StartCap=LineCap.Round,EndCap=LineCap.Round})
            {
                int[] lengths={2,10,18,13,7,2};
                for(int i=0;i<lengths.Length;i++)
                {
                    float x=edge+(2+i*4)*scale, dy=lengths[i]*scale/2;
                    g.DrawLine(p,x,head/2-dy,x,head/2+dy);
                }
            }
            float size = Px(ClientSize.Width<=Px(800)?15:17);
            ReportInk.Text(g,"听歌报告",edge+Px(35),head/2+size*.35f,size,ReportStyle.Ink,"sans",700);
        }
    }
}
