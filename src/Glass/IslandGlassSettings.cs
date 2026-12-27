using System;
using System.Drawing;
using System.Windows.Forms;

namespace StillLyrics
{
    internal sealed partial class Island
    {
        private void EditGlass()
        {
            if (dialogOpen || !View.Glass) return;
            int initialTransmission = View.GlassTransmission, initialRefraction = View.GlassRefraction;
            using (var panel = new NativeFrame { Text = "玻璃强度", CanResize = false,
                StartPosition = FormStartPosition.Manual, ShowInTaskbar = false, ShowIcon = false,
                MinimizeBox = false, MaximizeBox = false, TopMost = true, KeyPreview = true })
            {
                panel.SuspendLayout();
                panel.Font = SystemFonts.MessageBoxFont;
                panel.AutoScaleDimensions = new SizeF(96, 96);
                panel.AutoScaleMode = AutoScaleMode.Dpi;
                panel.Size = new Size(328, 200);
                panel.PaddingChanged += (s, e) => panel.FrameHeader(panel.Padding.Top, panel.BackColor, panel.Padding.Top / 36.0, panel.Text);
                panel.Padding = new Padding(0, 36, 0, 0);
                AddGlassSlider(panel, panel.Padding.Top + 12, "中央透景", initialTransmission, value => View.GlassTransmission = value);
                AddGlassSlider(panel, panel.Padding.Top + 88, "两侧折射", initialRefraction, value => View.GlassRefraction = value);
                panel.ResumeLayout();
                panel.KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) panel.Close(); };
                panel.Load += (s, e) =>
                {
                    var area = Screen.FromControl(this).WorkingArea;
                    int left = Left + (Width - panel.Width) / 2;
                    int top = Bottom + 6;
                    if (top + panel.Height > area.Bottom) top = Top - panel.Height - 6;
                    panel.Location = new Point(Math.Max(area.Left, Math.Min(left, area.Right - panel.Width)),
                        Math.Max(area.Top, Math.Min(top, area.Bottom - panel.Height)));
                };
                glassEditorOpen = dialogOpen = true;
                try
                {
                    RefreshVisibility(Cursor.Position);
                    panel.ShowDialog(this);
                }
                finally
                {
                    glassEditorOpen = dialogOpen = false;
                    if (View.GlassTransmission != initialTransmission || View.GlassRefraction != initialRefraction) Save();
                    RefreshVisibility(Cursor.Position);
                }
            }
        }

        private void AddGlassSlider(Form panel, int top, string title, int initial, Action<int> change)
        {
            var label = new Label { Text = title, AutoSize = true, Location = new Point(14, top) };
            var value = new Label { Text = initial + "%", Bounds = new Rectangle(panel.ClientSize.Width - 78, top, 64, 22),
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                TextAlign = ContentAlignment.TopRight };
            var slider = new TrackBar { AccessibleName = title, Minimum = 0, Maximum = 100, Value = initial,
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                TickFrequency = 10, LargeChange = 10, Bounds = new Rectangle(8, top + 23, panel.ClientSize.Width - 16, 45) };
            slider.ValueChanged += (s, e) =>
            {
                change(slider.Value);
                value.Text = slider.Value + "%";
                nextCapture = 0;
                UpdateBackdrop(clock.ElapsedMilliseconds);
                Invalidate(true);
            };
            panel.Controls.AddRange(new Control[] { label, value, slider });
        }
    }
}
