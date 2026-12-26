using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace StillLyrics
{
    internal sealed partial class Island
    {
        partial void OnSettingsFailure(Exception error)
        {
            throw new InvalidOperationException("Temporary settings write failed (" + error.HResult + ")", error);
        }

        private sealed class OfflineCatalog : HttpMessageHandler
        {
            internal int Requests;
            internal bool SupplyLiveSong;
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                Requests++;
                if (SupplyLiveSong && request.RequestUri.Host == "lrclib.net")
                    return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) {
                        Content = new StringContent(("[{'id':'9','trackName':'LiveSong','artistName':'Singer'," +
                            "'duration':120,'syncedLyrics':'[00:01]Saved'}]").Replace('\'', '"'))
                    });
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
            }
        }

        private Island(string path, CatalogHttp http) : this(new Library(), path)
        {
            coordinator = new LyricsCoordinator(Path.Combine(Path.GetDirectoryName(path), "LyricsCache"), http);
            nextRead = long.MaxValue;
            probingSpotify = true;
            View.HoverHide = View.HideFullscreen = View.ShowCover = View.CoverColors = View.Glass = View.WeChatAlerts = false;
            ApplyAppearance(true);
        }

        internal static void CheckSongActions()
        {
            string dir = Path.Combine(Path.GetTempPath(), "StillLyrics-Menu-" + Guid.NewGuid().ToString("N"));
            var handler = new OfflineCatalog();
            try
            {
                using (var client = new HttpClient(handler))
                using (var island = new Island(Path.Combine(dir, "settings.json"), new CatalogHttp(client)))
                {
                    // Async disk reads must resume on the form thread, just as in Program.Main.
                    Exception failure = null;
                    island.Shown += (sender, args) => {
                        island.timer.Stop();
                        try { island.TestActions(handler); }
                        catch (Exception ex) { failure = ex; }
                        finally { island.Close(); }
                    };
                    Application.Run(island);
                    if (failure != null) throw new InvalidOperationException(failure.Message, failure);
                }
                Console.WriteLine("Song menu, offline layers, TTML upgrade and seek, invalid pin and capture loss passed.");
            }
            finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        }

        private void TestActions(OfflineCatalog http)
        {
            var a = new Playback { Title = "A", Artist = "Singer", LeadArtist = "Singer", Duration = 120, Position = 5 };
            var b = new Playback { Title = "B", Artist = "Singer", LeadArtist = "Singer", Duration = 120, Position = 5 };
            var first = new Edition { Source = "Cached", Title = a.Title, Artist = a.Artist, Duration = a.Duration, Lrc = "[00:01]First" };
            var second = new Edition { Source = "Local", Lrc = "[00:01]Second" };
            var cached = new CatalogResult();
            cached.Items.Add(first);
            coordinator.Remember(a, cached);
            library.Choice(b, true).Pinned = second;
            library.Save(settingsPath);
            ObservePlayback(a);
            var display = menu.Items.OfType<ToolStripMenuItem>().Single(i => i.Text == "歌词显示");
            var words = display.DropDownItems.Cast<ToolStripItem>().Single(i => i.Text.StartsWith("按词源时间"));
            var translation = display.DropDownItems.Cast<ToolStripItem>().Single(i => i.Text.StartsWith("优先在第二行"));
            words.PerformClick();
            translation.PerformClick();
            if (http.Requests != 0 || lastLine != "First" || View.Karaoke || View.Translation)
                throw new InvalidOperationException("Disabling layers must not fetch or discard lyrics");
            words.PerformClick();
            if (http.Requests != 2 || lastLine != "First" || coordinator.Busy || retrySeconds != 0)
                throw new InvalidOperationException("A failed optional lookup must retain the active line");

            var pin = songMenu.DropDownItems.Cast<ToolStripItem>().Single(i => i.Text == "记住当前版本");
            var reset = songMenu.DropDownItems.Cast<ToolStripItem>().Single(i => i.Text == "恢复自动匹配");
            menu.Show(this, new Point(0, Height));
            songMenu.ShowDropDown();
            ObservePlayback(b);
            if (songMenu.Enabled || songMenu.DropDown.Visible) throw new InvalidOperationException("Stale song menu");
            reset.PerformClick();
            offsetMenu.DropDownItems.Cast<ToolStripItem>().Single(i => i.Text.StartsWith("歌词提前")).PerformClick();
            menu.Close();
            var persisted = Library.Load(settingsPath).Choice(b, false);
            if (choice.Pinned != second || persisted.Pinned == null || persisted.OffsetMs != 0)
                throw new InvalidOperationException("The old menu must never modify B");
            ObservePlayback(a);
            pin.PerformClick();
            if (choice != null || lastLine != "First" || coordinator.Origin != "内存缓存")
                throw new InvalidOperationException("A-B-A must not reactivate a stale pin or lose the cached result");
            menu.Show(this, new Point(0, Height));
            pin.PerformClick();
            menu.Close();
            if (Library.Load(settingsPath).Choice(a, false).Pinned.Lrc != first.Lrc)
                throw new InvalidOperationException("A freshly opened song menu must still work");
            choice.Pinned = new Edition { Lrc = "[00:0１]Invalid" };
            LoadTrack(false, true);
            if (HasPinnedLyrics || lastLine != "First" || edition != first)
                throw new InvalidOperationException("Bad pinned lyrics should fall back to cache");

            var duet = new Playback { Title = "C", Artist = "Lead、Guest", LeadArtist = "Lead", Duration = 120 };
            var solo = new Playback { Title = "C", Artist = "Lead", LeadArtist = "Lead", Duration = 120 };
            library.Choice(duet, true).Pinned = second;
            ObservePlayback(solo);
            if (edition != second) throw new InvalidOperationException("The single matching duet should be readable");
            menu.Show(this, new Point(0, Height));
            offsetMenu.DropDownItems.Cast<ToolStripItem>().Single(i => i.Text.StartsWith("歌词提前")).PerformClick();
            menu.Close();
            var saved = Library.Load(settingsPath);
            if (saved.Choice(duet, false).OffsetMs != 0 || saved.Choice(solo, false).OffsetMs != 250 ||
                saved.Choice(solo, false).Pinned == null)
                throw new InvalidOperationException("Changing a borrowed offset must not change the original duet");

            OnMouseDown(new MouseEventArgs(MouseButtons.Left, 1, Width / 2, 10, 0));
            if (!dragging || !Capture) throw new InvalidOperationException("Drag did not start");
            OnMouseUp(new MouseEventArgs(MouseButtons.Left, 1, Width / 2, 10, 0));
            var settled = Library.Load(settingsPath).View;
            if (Capture || dragging || settled.X != Left || settled.Y != Top)
                throw new InvalidOperationException("Releasing a normal drag must persist the window position");
            OnMouseDown(new MouseEventArgs(MouseButtons.Left, 1, Width / 2, 10, 0));
            Capture = false;
            var old = Location;
            OnMouseMove(new MouseEventArgs(MouseButtons.None, 0, 10, 10, 0));
            if (dragging || moving || Location != old) throw new InvalidOperationException("Drag survived capture loss");
            CheckTtmlUpgrade(http);
            CheckLiveLibrary(http);
            CheckCommunityCredit();
            CheckVersionRules();
            CheckCompactMotion();
            View.HidePaused = true;
            SetIdle();
            RefreshVisibility(Point.Empty);
            if (Visible) throw new InvalidOperationException("Capture loss must restore idle hiding");
        }

        private void CheckCommunityCredit()
        {
            var previous = edition;
            var credit = new UnisonCredit { VideoId = "ABCDEFGHIJK", KeyId = new string('a', 64), DisplayName = "Tester" };
            Use(new Edition { Source = Catalog.UnisonSource, Credit = credit, Lrc = "[00:40]Test" });
            Refresh();
            Func<RectangleF, Point> center = r => Point.Round(new PointF(r.Left + r.Width / 2, r.Top + r.Height / 2));
            if (displayedCredit != credit || CreditLink(center(songLink)) != credit.Link(false) ||
                CreditLink(center(authorLink)) != credit.Link(true))
                throw new InvalidOperationException("Unison song and contributor links must be separately clickable");
            Use(previous);
            if (CreditLink(center(songLink)) != null) throw new InvalidOperationException("Stale credit link");
            Console.WriteLine("Unison credit placement, link targets and dismissal passed.");
        }

        private void CheckLiveLibrary(OfflineCatalog http)
        {
            if (!(SynchronizationContext.Current is WindowsFormsSynchronizationContext))
                throw new InvalidOperationException("Library test needs a Windows Forms message loop");
            int requests = http.Requests;
            var song = new Playback { Title = "LiveSong", Artist = "Singer", LeadArtist = "Singer", Duration = 120, Position = 5 };
            var disk = new LyricCache(Path.Combine(Path.GetDirectoryName(settingsPath), "LyricsCache"));
            Action<Func<bool>> wait = pending => {
                long deadline = clock.ElapsedMilliseconds + 3000;
                while (pending() && clock.ElapsedMilliseconds < deadline) { Application.DoEvents(); Thread.Sleep(5); }
                if (pending()) throw new InvalidOperationException("Timed out waiting for library");
            };
            View.PreferWords = false;
            http.SupplyLiveSong = true;
            ObservePlayback(song);
            liveVerse = new SpotifyVerse { Text = "Live" };
            liveLine = new Line { Text = liveVerse.Text };
            lastLiveRead = clock.ElapsedMilliseconds;
            wait(() => coordinator.Busy);
            fallbackAfter = 0;
            CheckLyricsSource();
            wait(() => coordinator.Busy || disk.Read(song) == null);
            if (!UsingLive || lastLine != "Live" || http.Requests != requests + 2)
                throw new InvalidOperationException("Live lyrics must not interrupt background collection");
            var background = new Playback { Title = song.Title, Artist = song.Artist, LeadArtist = song.LeadArtist,
                Album = "First", Duration = 120, Position = 10, PlayerMinimized = true };
            ObservePlayback(background);
            UpdateText();
            if (UsingLive || liveLine != null || lastLine != "Saved" || http.Requests != requests + 2)
                throw new InvalidOperationException("A frozen Spotify panel must yield to timed lyrics immediately");
            http.SupplyLiveSong = false;
            SetIdle();
            coordinator.Forget(song);
            ObservePlayback(song);
            wait(() => coordinator.Busy);
            CheckLyricsSource();
            if (lastLine != "Saved" || fallbackAfter != long.MaxValue || http.Requests != requests + 2)
                throw new InvalidOperationException("Replay must restore the timed copy without HTTP");
            SetIdle();
            song.Title = background.Title = "Short playback";
            ObservePlayback(song);
            wait(() => coordinator.Busy);
            ApplyResult(new CatalogResult());
            disk.Write(background, new Edition { Source = "LRCLIB", Title = song.Title, Artist = song.Artist,
                Album = background.Album, Duration = 129, Lrc = "[00:01]Recovered\n[00:11]Next" });
            ObservePlayback(background);
            wait(() => coordinator.Busy);
            if (lastLine != "Recovered" || http.Requests != requests + 2)
                throw new InvalidOperationException("New album metadata must retry an unresolved song from disk");
            background.Position = 12;
            ObservePlayback(background);
            UpdateText();
            if (lastLine != "Next" || http.Requests != requests + 2)
                throw new InvalidOperationException("Minimized lyrics follow the player clock without rescaling");
            Console.WriteLine("Live display, background collection, disk replay without HTTP passed.");
        }

        private void CheckTtmlUpgrade(OfflineCatalog http)
        {
            int requests = http.Requests;
            View.Karaoke = View.Translation = true;
            ApplyAppearance(false);
            Func<double, bool, Playback> sample = (position, playing) => new Playback {
                Title = "TTML", Artist = "Singer", LeadArtist = "Singer", Duration = 10,
                Position = position, Playing = playing
            };
            var song = sample(.5, true);
            var preview = new Edition { Lrc = "[00:00]Intro\n[00:04]Plain" };
            var cached = new CatalogResult();
            cached.Items.Add(preview);
            coordinator.Remember(song, cached);
            ObservePlayback(song);

            var timed = new Edition {
                Ttml = "<tt xmlns='http://www.w3.org/ns/ttml' xmlns:ttm='http://www.w3.org/ns/ttml#metadata'>" +
                    "<body><div><p begin='4s' end='6s'><span begin='4s' end='5s'>Hel</span>" +
                    "<span begin='5s' end='6s'>lo</span><span ttm:role='x-translation' xml:lang='zh-CN'>你好</span>" +
                    "</p></div></body></tt>"
            };
            var upgraded = new CatalogResult();
            upgraded.Items.Add(timed);
            ApplyResult(upgraded);
            UpdateText();
            if (pendingEdition != timed || edition != preview || lastLine != "Intro" || lit != 0)
                throw new InvalidOperationException("TTML must not interrupt the preview mid-line");
            ObservePlayback(sample(4, true));
            UpdateText();
            if (pendingEdition != null || edition != timed || lastLine != "Hello" || lit != 3 ||
                !previewTranslation || lastSecondary != "你好")
                throw new InvalidOperationException("Start TTML highlighting and translation at the next line");

            ObservePlayback(sample(5.25, false));
            UpdateText();
            if (lit != 5 || track.Playing) throw new InvalidOperationException("Pause at the second TTML word");
            int sent = -1;
            seekPlayer = (item, seconds, token) => { sent = seconds; return Task.FromResult(true); };
            seekSlider = (item, seconds, token) => false;
            var bar = ProgressBounds;
            Func<int, MouseEventArgs> mouse = seconds => new MouseEventArgs(MouseButtons.Left, 1,
                bar.Left + bar.Width * seconds / song.Duration, bar.Top + bar.Height / 2, 0);
            OnMouseDown(mouse(5));
            OnMouseMove(mouse(4));
            OnMouseUp(mouse(4));
            WaitForSeekReply();
            nextRead = long.MaxValue;
            ObservePlayback(sample(4, false));
            UpdateText();
            if (sent != 4 || pendingSeek != null || track.Playing || lit != 3 || lastLine != "Hello" || lastSecondary != "你好")
                throw new InvalidOperationException("Seeking back while paused must restore the first TTML word");

            choice = library.Choice(recording, true);
            choice.Pinned = new Edition { Ttml = "<tt><body>" };
            LoadTrack(false, true);
            if (HasPinnedLyrics || edition != preview || lastLine != "Plain" || lit != 0 || previewTranslation ||
                http.Requests != requests)
                throw new InvalidOperationException("A broken TTML pin must fall back to cached LRC without a request");

            var old = new Playback { Title = "Old", Artist = "Singer", LeadArtist = "Singer", Duration = 120, Position = 4 };
            var legacy = new CatalogResult();
            legacy.Items.Add(new Edition { Source = "网易云", Id = "123", Lrc = "[00:01]Saved" });
            coordinator.Remember(old, legacy);
            ObservePlayback(old);
            if (lastLine != "Saved" || fallbackAfter == long.MaxValue || http.Requests != requests)
                throw new InvalidOperationException("Old lyrics must appear before a deferred TTML upgrade");
            fallbackAfter = 0;
            CheckLyricsSource();
            long deadline = clock.ElapsedMilliseconds + 2000;
            while (coordinator.Busy && clock.ElapsedMilliseconds < deadline)
            {
                if (lastLine != "Saved") throw new InvalidOperationException("Lost cached lyrics during 503 retry");
                Application.DoEvents();
                Thread.Sleep(5);
            }
            if (lastLine != "Saved" || http.Requests != requests + 2 || coordinator.Busy || legacy.NeedsWordLookup)
                throw new InvalidOperationException("Offline TTML update should check the mirror once and keep the line");
        }
    }
}
