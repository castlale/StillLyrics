using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace StillLyrics
{
    // Keep the session on one MTA worker. Never fall back to the output device's master volume.
    internal sealed class SpotifyVolume : IDisposable
    {
        private readonly object gate = new object();
        private readonly AutoResetEvent changed = new AutoResetEvent(false);
        private int pending = -1;
        private bool stopped;
        private readonly TaskCompletionSource<int> ready = new TaskCompletionSource<int>();
        internal Task<int> Ready { get { return ready.Task; } }
        internal readonly Task Completion;

        internal SpotifyVolume() { Completion = Task.Run((Action)Run); }

        internal void Set(int percent)
        {
            lock (gate)
            {
                if (stopped) return;
                pending = Math.Max(0, Math.Min(100, percent));
                changed.Set();
            }
        }

        public void Dispose()
        {
            lock (gate)
            {
                if (!stopped) { stopped = true; changed.Set(); }
            }
        }

        private void Run()
        {
            var sessions = new List<Session>();
            try
            {
                FindSessions(sessions);
                if (sessions.Count != 1)
                    throw new InvalidOperationException(sessions.Count == 0 ?
                        "请先在本机 Spotify 播放歌曲。" : "检测到多个 Spotify 播放会话，请只保留一个输出。");
                var session = sessions[0];
                var volume = (SimpleVolume)session;
                float level;
                volume.GetMasterVolume(out level);
                ready.TrySetResult((int)Math.Round(level * 100));
                for (;;)
                {
                    changed.WaitOne();
                    int value;
                    bool exit;
                    lock (gate) { value = pending; pending = -1; exit = stopped; }
                    if (value >= 0)
                    {
                        int state;
                        session.GetState(out state);
                        if (state == 2) throw new InvalidOperationException("Spotify 音频会话已结束。");
                        volume.SetMasterVolume(value / 100f, IntPtr.Zero);
                    }
                    if (exit) return;
                }
            }
            catch (Exception ex)
            {
                if (!ready.TrySetException(ex)) throw;
            }
            finally
            {
                lock (gate) { stopped = true; changed.Dispose(); }
                foreach (var item in sessions) Marshal.ReleaseComObject(item);
            }
        }

        private static void FindSessions(List<Session> result)
        {
            var ids = new HashSet<int>();
            foreach (var p in Process.GetProcessesByName("Spotify")) using (p) ids.Add(p.Id);
            if (ids.Count == 0) return;
            var devices = (Devices)new Enumerator();
            Collection outputs = null;
            bool hasActive = false;
            try
            {
                devices.EnumAudioEndpoints(0, 1, out outputs);
                int count;
                outputs.GetCount(out count);
                for (int i = 0; i < count; i++)
                {
                    Device device = null;
                    Manager mixer = null;
                    Sessions list = null;
                    try
                    {
                        outputs.Item(i, out device);
                        Guid iid = typeof(Manager).GUID;
                        device.Activate(ref iid, 23, IntPtr.Zero, out mixer);
                        mixer.GetSessionEnumerator(out list);
                        int n;
                        list.GetCount(out n);
                        for (int j = 0; j < n; j++)
                        {
                            object control;
                            list.GetSession(j, out control);
                            var session = (Session)control;
                            try
                            {
                                int pid, state;
                                session.GetState(out state);
                                // S_FALSE / AUDCLNT_S_NO_SINGLE_PROCESS can indicate a shared session.
                                if (state == 2 || (hasActive && state == 0) ||
                                    session.GetProcessId(out pid) != 0 || !ids.Contains(pid)) continue;
                                // Pausing leaves an inactive local session. Prefer a live output if present.
                                if (state == 1 && !hasActive)
                                {
                                    foreach (var inactive in result) Marshal.ReleaseComObject(inactive);
                                    result.Clear();
                                    hasActive = true;
                                }
                                result.Add(session);
                                session = null;
                            }
                            finally { if (session != null) Marshal.ReleaseComObject(session); }
                        }
                    }
                    catch (COMException) { /* The endpoint can disappear during enumeration. */ }
                    finally
                    {
                        if (list != null) Marshal.ReleaseComObject(list);
                        if (mixer != null) Marshal.ReleaseComObject(mixer);
                        if (device != null) Marshal.ReleaseComObject(device);
                    }
                }
            }
            finally
            {
                if (outputs != null) Marshal.ReleaseComObject(outputs);
                Marshal.ReleaseComObject(devices);
            }
        }

        // Core Audio vtable order from mmdeviceapi.h, audiopolicy.h and audioclient.h.
        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] private class Enumerator { }
        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface Devices { void EnumAudioEndpoints(int flow, int mask, out Collection devices); }
        [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface Collection { void GetCount(out int count); void Item(int index, out Device device); }
        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface Device { void Activate(ref Guid iid, int context, IntPtr parameters, out Manager manager); }
        [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface Manager
        {
            void GetAudioSessionControl(); void GetSimpleAudioVolume();
            void GetSessionEnumerator(out Sessions enumerator);
        }
        [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface Sessions
        {
            void GetCount(out int count);
            void GetSession(int index, [MarshalAs(UnmanagedType.IUnknown)] out object session);
        }
        [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface Session
        {
            void GetState(out int state);
            void GetDisplayName(); void SetDisplayName(); void GetIconPath(); void SetIconPath();
            void GetGroupingParam(); void SetGroupingParam(); void RegisterAudioSessionNotification();
            void UnregisterAudioSessionNotification(); void GetSessionIdentifier(); void GetSessionInstanceIdentifier();
            [PreserveSig] int GetProcessId(out int pid);
        }
        [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface SimpleVolume
        {
            void SetMasterVolume(float volume, IntPtr context);
            void GetMasterVolume(out float volume);
        }
    }
}
