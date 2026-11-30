using System;
using System.Drawing;
using System.Windows.Forms;

namespace StillLyrics
{
    internal sealed partial class Island
    {
        private void EditGlass()
        {
            if (dialogOpen || !View.Compact || !View.Glass) return;
            int initialTransmission = View.GlassTransmission, initialRefraction = View.GlassRefraction;
            using (var panel = new Form { Text = "紧凑版玻璃强度", FormBorderStyle = FormBorderStyle.FixedToolWindow,
                StartPosition = FormStartPosition.Manual, ClientSize = new Size(310, 150), ShowInTaskbar = false,
                AutoScaleMode = AutoScaleMode.Font, TopMost = true })
            {
                AddGlassSlider(panel, 10, "中央透景", initialTransmission, value => View.GlassTransmission = value);
                AddGlassSlider(panel, 77, "两侧折射", initialRefraction, value => View.GlassRefraction = value);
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
            var value = new Label { Text = initial + "%", Bounds = new Rectangle(233, top, 62, 21),
                TextAlign = ContentAlignment.TopRight };
            var slider = new TrackBar { AccessibleName = title, Minimum = 0, Maximum = 100, Value = initial,
                TickFrequency = 10, LargeChange = 10, Bounds = new Rectangle(8, top + 22, 294, 40) };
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
