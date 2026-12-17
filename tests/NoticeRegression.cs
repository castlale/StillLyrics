using System;
using System.IO;

namespace StillLyrics
{
    internal static class NoticeRegression
    {
        private static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        internal static void Run()
        {
            CheckBackupPrivacy();
            var card = new WeChatNotice();
            foreach (bool preview in new[] { false, true })
            {
                card.Clear();
                card.Show(0, "Demo", "Example", preview, false, demo: true);
                Check(card.IsDemo && !card.FromSystem, "demo must not claim a system notification");
                Check(card.Show(1000, null, null, preview, true) && !card.IsDemo &&
                    card.Body == "微信请求关注" && !card.ShouldDismiss(5999) && card.ShouldDismiss(6000),
                    "a real flash replaces a demo for five seconds");
                Check(!card.Show(2000, "Demo", "Example", preview, false, demo: true) && !card.IsDemo,
                    "a demo cannot cover a live reminder");
                card.Show(6000, "Demo", "Example", preview, false, demo: true);
                Check(card.Show(7000, "Sender", "Text", preview, false) && card.FromSystem && !card.IsDemo &&
                    !card.Show(8000, null, null, preview, true), "a system notification supersedes a demo and resists late flashes");
            }

            string emoji = char.ConvertFromUtf32(0x1F600);
            string prefix = new string('a', 239);
            card.Show(9000, prefix + emoji, prefix.Substring(1) + emoji + "!", true, false);
            Check(card.Sender == prefix && card.Body == prefix.Substring(1) + emoji, "clip both fields without splitting a surrogate pair");
            card.Show(10000, "A\u2028B", "C\u2029D\uD800", true, false);
            Check(card.Sender == "A B" && card.Body == "C D\uFFFD", "single-line, valid UTF-16 preview");
        }

        private static void CheckBackupPrivacy()
        {
            string folder = Path.Combine(Path.GetTempPath(), "StillLyrics-Notice-" + Guid.NewGuid().ToString("N"));
            string path = Path.Combine(folder, "settings.json");
            Directory.CreateDirectory(folder);
            try
            {
                var library = new Library();
                library.View.WeChatSystemNotifications = library.View.WeChatPreview = true;
                library.View.Zoom = 125;
                library.Songs.Add(new TrackChoice { Key = "Song", Duration = 180, OffsetMs = 250 });
                library.Save(path);
                Check(Library.Load(path).View.WeChatPreview, "honor preview preference in healthy settings");
                library.View.WeChatPreview = false;
                library.Save(path);
                File.WriteAllText(path, "{broken");
                var recovered = Library.Load(path);
                Check(!recovered.View.WeChatPreview && !Library.Load(path).View.WeChatPreview &&
                    recovered.RecoveryStatus.Contains("预览已关闭"), "backup cannot silently restore previews");
                Check(recovered.View.WeChatSystemNotifications && recovered.View.Zoom == 125 &&
                    recovered.Songs.Count == 1 && recovered.Songs[0].OffsetMs == 250, "preserve other backup preferences and songs");
                File.Delete(path);
                var missing = Library.Load(path);
                Check(!missing.View.WeChatPreview && missing.View.Zoom == 125 && File.Exists(path),
                    "A missing primary file must restore settings with previews off");
            }
            finally
            {
                foreach (var file in Directory.GetFiles(folder, "settings.json*")) File.Delete(file);
                Directory.Delete(folder);
            }
        }
    }
}
