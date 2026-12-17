using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace StillLyrics
{
    internal sealed partial class Island
    {
        private void CheckVersionRules()
        {
            var timed = new Edition { Source = "网易云 / AMLL", Id = "12",
                WordTiming = "[1000,4000](1000,2000,0)One(3000,2000,0)Two" };
            var plain = new Edition { Source = "网易云", Id = "12", Lrc = "[00:00]First\n[00:03]Next" };
            Func<double, Playback> sample = at => new Playback { Title = "Choice", Artist = "Singer",
                Duration = 180, Playing = true, Position = at };
            var cached = new CatalogResult();
            cached.Items.Add(plain);
            coordinator.Remember(sample(2), cached);
            ObservePlayback(sample(2));
            View.PreferWords = View.Karaoke = true;
            var aligned = new Edition { WordTiming = "[1000,2000](1000,2000,0)First" };
            ApplyBest(aligned);
            if (edition != aligned || lit != 5) throw new InvalidOperationException("Matching text must gain timing immediately");
            Use(plain);
            ApplyBest(timed);
            if (pendingEdition != timed) throw new InvalidOperationException("Missing word upgrade");
            liveVerse = new SpotifyVerse { Text = "Live" };
            liveLine = new Line { Text = liveVerse.Text };
            lastLiveRead = clock.ElapsedMilliseconds;
            UpdateText();
            if (!UsingLive || lastLine != "Live") throw new InvalidOperationException("Live line until words arrive");
            ObservePlayback(sample(3.5));
            UpdateText();
            if (UsingLive || edition != timed || lit != 6) throw new InvalidOperationException("Live blocked queued timed lyrics");
            var preference = menu.Items.OfType<ToolStripMenuItem>().Single(i => i.Text == "歌词显示")
                .DropDownItems.Cast<ToolStripItem>().Single(i => i.Text == "逐字歌词优先");
            preference.PerformClick();
            if (!UsingLive || lastLine != "Live") throw new InvalidOperationException("Default live priority");
            preference.PerformClick();
            if (UsingLive || !Library.Load(settingsPath).View.PreferWords) throw new InvalidOperationException("Word preference");
            Pin(recording, timed);
            ExcludeVersion(timed);
            var saved = Library.Load(settingsPath).Choice(recording, false);
            if (HasPinnedLyrics || !IsExcluded(plain) || !saved.ExclusionFilter()(plain) ||
                IsExcluded(new Edition { Source = "LRCLIB", Id = "12" }) || IsExcluded(new Edition { Source = "本地", Id = "12" }))
                throw new InvalidOperationException("Provider-scoped exclusion across old and new recording formats");
            UndoExclusion();
            if (!HasPinnedLyrics || edition != timed || IsExcluded(plain)) throw new InvalidOperationException("Undo pinned exclusion offline");
            var isolated = new Library();
            var a = sample(0);
            var b = sample(0);
            a.SpotifyId = new string('A', 22);
            b.SpotifyId = new string('B', 22);
            isolated.Choice(sample(0), true).Pinned = new Edition { Source = Catalog.SpotifySource, Id = a.SpotifyId };
            if (isolated.Choice(b, false) != null) throw new InvalidOperationException("Manual pin conflicts with detected ID");
            isolated.Choice(a, true).OffsetMs = 250;
            isolated.Choice(b, true).OffsetMs = -250;
            if (isolated.Choice(sample(0), false) != null || isolated.Choice(a, false).OffsetMs != 250)
                throw new InvalidOperationException("Ambiguous recording preferences");
            var indexed = new Edition { Source = Catalog.SpotifySource, Id = a.SpotifyId, Ttml = "<tt/>" };
            var other = new Edition { Source = "网易云 / AMLL TTML", Id = "456", Ttml = indexed.Ttml };
            var exclusions = new TrackChoice { Excluded = new System.Collections.Generic.List<RejectedVersion> {
                new RejectedVersion { Key = TrackChoice.VersionKey(indexed), TtmlDigest = indexed.TtmlDigest } } };
            if (!exclusions.ExclusionFilter()(other)) throw new InvalidOperationException("Duplicate across AMLL indexes");
            EnsureOwnChoice(a.SpotifyId);
            choice.OffsetMs = 350;
            EnsureOwnChoice(b.SpotifyId);
            if (choice.OffsetMs != 0 || library.Choice(a, false).OffsetMs != 350) throw new InvalidOperationException("Manual ID overwrite");
            // Simulate a short-lived, non-delete-sharing reader during consecutive menu actions.
            using (var held = System.IO.File.Open(settingsPath, System.IO.FileMode.Open, System.IO.FileAccess.Read, System.IO.FileShare.Read))
            {
                var release = new System.Threading.Thread(() => { System.Threading.Thread.Sleep(22); held.Close(); });
                release.Start();
                try { library.Save(settingsPath); }
                finally { release.Join(); }
            }
            if (Library.Load(settingsPath).Choice(a, false).OffsetMs != 350) throw new InvalidOperationException("Transient settings lock");
            Console.WriteLine("Word priority, queued upgrades, rejection, undo and ID-scoped settings passed.");
        }

        private void CheckCompactMotion()
        {
#if COMPACT_PREVIEW
            var chorus = new Edition { Source = "本地", Ttml =
                "<tt xmlns:m='http://www.w3.org/ns/ttml#metadata'><body><p begin='2s' end='5s'>" +
                "<span begin='2s' end='5s'>Lead</span><span m:role='x-translation' xml:lang='zh'>主唱</span>" +
                "<span m:role='x-bg'><span begin='1s' end='3s'>One</span><span begin='3s' end='4s'>Two</span></span>" +
                "</p></body></tt>" };
            var fixture = new Playback { Title = "Harmony", Artist = "Test", Duration = 15 };
            library.Choice(fixture, true).Pinned = chorus;
            foreach (int zoom in new[] {75, 100, 150})
            {
                View.Zoom = zoom;
                ApplyAppearance(true);
                var fixedSize = Size;
                foreach (double at in new[] {1.5, 2.1, 3.1, 4.1, 1.5})
                {
                    fixture.Position = at;
                    ObservePlayback(fixture);
                    UpdateText();
                    if (Size != fixedSize || (at < 2 && (lastLine != "OneTwo" || secondVoice != null)) ||
                        (at >= 2 && at < 4 && (lastLine != "Lead" || lastSecondary != "OneTwo" ||
                            secondHighlight != (at < 3 ? 3 : 6) || previewTranslation)) ||
                        (at >= 4 && (lastSecondary != "主唱" || secondVoice != null)))
                        throw new InvalidOperationException("Compact backing, independent highlights and subtitle restoration");
                    using (var image = new Bitmap(Width, Height)) DrawToBitmap(image, ClientRectangle);
                }
            }
            Console.WriteLine("Compact duet rendering, seek-back and translation fallback passed at 75%, 100%, 150%.");
#endif
            View.Zoom = 100;
            View.DockTop = View.HoverHide = true;
            View.Alpha = 80;
            animationsAllowed = true;
            ApplyAppearance(true);
            shiftHeld = () => false;
#if !COMPACT_PREVIEW
            CheckSpringWindow();
#endif
            var home = Bounds;
            var inside = new Point(Left + Width / 2, Bottom - 3);
            var outside = new Point(Right + 10, Bottom);
            for (int i = 0; i < 24; i++)
            {
                double start = 20000 + 750 * i;
                RefreshVisibility(inside, start, false);
                RefreshVisibility(inside, start + 80, false);
                int middle = slidePixels;
                if (middle <= 0 || middle >= Height || !passMouse || Math.Abs(Opacity - .8) > .01 ||
                    Region.IsVisible(Width / 2, Height - 2) || !Region.IsVisible(Width / 2, 1) ||
                    transport.Top != -middle || home != Bounds) throw new InvalidOperationException("Slide geometry");
                if (i % 2 == 0)
                {
                    RefreshVisibility(outside, start + 80, false);
                    if (middle != slidePixels) throw new InvalidOperationException("Slide reversal jumped");
                }
                else
                {
                    RefreshVisibility(inside, start + 180, false);
                    RefreshVisibility(inside, start + 290, false);
                    if (Visible || slidePixels != Height) throw new InvalidOperationException("Lost stationary hover");
                }
                RefreshVisibility(outside, start + 300, false);
                RefreshVisibility(outside, start + 640, false);
                if (slidePixels != 0 || stationaryRegion != null || passMouse || !Visible || Bounds != home)
                    throw new InvalidOperationException("Slide did not settle");
            }
            animationsAllowed = false;
            RefreshVisibility(inside);
            if (Visible || SlideMoving) throw new InvalidOperationException("Reduced motion");
            View.HoverHide = false;
            RefreshVisibility(outside);
            Console.WriteLine("24 hover cycles, stationary trigger, clipping, click-through and reduced motion passed.");
        }
    }
}
