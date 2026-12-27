using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Threading;

namespace StillLyrics
{
    // The sink writer receives one silent video stream. The caller runs this on an MTA worker.
    internal static class NativeMovie
    {
        private const int Width = 750, Height = 1200, Rate = 24, Seconds = 10;
        private const int MaxBytes = 16 * 1024 * 1024;

        internal static byte[] Encode(Action<Graphics, double> draw, Action<int> progress, CancellationToken token)
        {
            if (draw == null) throw new ArgumentNullException("draw");
            token.ThrowIfCancellationRequested();
            CoInitializeEx(IntPtr.Zero, 0);
            try
            {
                MFStartup(0x20070, 0);
                try { return WriteMovie(draw, progress, token); }
                finally { MFShutdown(); }
            }
            finally { CoUninitialize(); }
        }

        private static byte[] WriteMovie(Action<Graphics, double> draw, Action<int> progress, CancellationToken token)
        {
            IStream memory = null;
            IntPtr bytes = IntPtr.Zero;
            IMFSinkWriter writer = null;
            IMFMediaType input = null, output = null;
            try
            {
                // With a non-null byte stream the name only selects the MP4 container.
                // No partial file survives cancellation or a failed encode.
                memory = SHCreateMemStream(IntPtr.Zero, 0);
                if (memory == null) throw new OutOfMemoryException();
                MFCreateMFByteStreamOnStream(memory, out bytes);
                MFCreateSinkWriterFromURL("StillLyrics.mp4", bytes, IntPtr.Zero, out writer);
                MFCreateMediaType(out output);
                Configure(output, true);
                int stream;
                writer.AddStream(output, out stream);
                MFCreateMediaType(out input);
                Configure(input, false);
                writer.SetInputMediaType(stream, input, IntPtr.Zero);
                writer.BeginWriting();

                const int frames = Rate * Seconds;
                int percent = -1;
                for (int i = 0; i < frames; ++i)
                {
                    token.ThrowIfCancellationRequested();
                    int next = i * 100 / frames;
                    if (progress != null && percent != next) progress(percent = next);
                    WriteFrame(writer, stream, i, draw, token);
                }
                token.ThrowIfCancellationRequested();
                writer.Finish();
                token.ThrowIfCancellationRequested();
                System.Runtime.InteropServices.ComTypes.STATSTG info;
                memory.Stat(out info, 1);
                if (info.cbSize < 48 || info.cbSize > MaxBytes) throw new InvalidDataException();
                var movie = new byte[(int)info.cbSize];
                memory.Seek(0, 0, IntPtr.Zero);
                IntPtr count = Marshal.AllocCoTaskMem(sizeof(int));
                try
                {
                    memory.Read(movie, movie.Length, count);
                    if (Marshal.ReadInt32(count) != movie.Length) throw new EndOfStreamException();
                }
                finally { Marshal.FreeCoTaskMem(count); }
                token.ThrowIfCancellationRequested();
                if (progress != null) progress(100);
                return movie;
            }
            finally
            {
                if (writer != null) Marshal.ReleaseComObject(writer);
                if (input != null) Marshal.ReleaseComObject(input);
                if (output != null) Marshal.ReleaseComObject(output);
                if (bytes != IntPtr.Zero) Marshal.Release(bytes);
                if (memory != null) Marshal.ReleaseComObject(memory);
            }
        }

        private static void Configure(IMFMediaType type, bool compressed)
        {
            // Media Foundation attributes from mfapi.h. The high DWORD of each pair
            // holds the width or numerator, the low DWORD the height or denominator.
            type.SetGUID(new Guid("48eba18e-f8c9-4687-bf11-0a74c9f96a8f"),
                new Guid("73646976-0000-0010-8000-00aa00389b71")); // Video
            type.SetGUID(new Guid("f7e34c9a-42e8-4714-b74b-cb29d72c35e5"),
                compressed ? new Guid("34363248-0000-0010-8000-00aa00389b71") : // H.264
                             new Guid("00000016-0000-0010-8000-00aa00389b71")); // RGB32
            type.SetUINT32(new Guid("e2724bb8-e676-4806-b4b2-a8d6efb44ccd"), 2); // Progressive
            type.SetUINT64(new Guid("1652c33d-d6b2-4012-b834-72030849a37d"), ((long)Width << 32) | Height);
            type.SetUINT64(new Guid("c459a2e8-3d2c-4e44-b132-fee5156c7bb0"), ((long)Rate << 32) | 1);
            type.SetUINT64(new Guid("c6376a1e-8d0a-4027-be45-6d9a0ad39bb6"), (1L << 32) | 1);
            if (compressed) type.SetUINT32(new Guid("20332624-fb0d-4d9e-bd0d-cbf6786c102e"), 4200000);
        }

        private static void WriteFrame(IMFSinkWriter writer, int stream, int index,
            Action<Graphics, double> draw, CancellationToken token)
        {
            const int stride = Width * 4, size = stride * Height;
            IMFMediaBuffer buffer = null;
            IMFSample sample = null;
            try
            {
                MFCreateMemoryBuffer(size, out buffer);
                IntPtr address;
                buffer.Lock(out address, IntPtr.Zero, IntPtr.Zero);
                try
                {
                    // RGB32 samples are bottom up. Draw directly into the locked sample
                    // with a negative stride so the painter keeps a top-left origin.
                    using (var frame = new Bitmap(Width, Height, -stride, PixelFormat.Format32bppRgb,
                        IntPtr.Add(address, size - stride)))
                    using (var g = Graphics.FromImage(frame))
                    {
                        g.Clear(Color.Black);
                        draw(g, index == Rate * Seconds - 1 ? Seconds : (double)index / Rate);
                    }
                }
                finally { buffer.Unlock(); }
                token.ThrowIfCancellationRequested();
                buffer.SetCurrentLength(size);
                MFCreateSample(out sample);
                sample.AddBuffer(buffer);
                // Compute both endpoints independently to avoid accumulating rounding error at 24 Hz.
                long start = index * TimeSpan.TicksPerSecond / Rate;
                sample.SetSampleTime(start);
                sample.SetSampleDuration((index + 1) * TimeSpan.TicksPerSecond / Rate - start);
                writer.WriteSample(stream, sample);
            }
            finally
            {
                if (sample != null) Marshal.ReleaseComObject(sample);
                if (buffer != null) Marshal.ReleaseComObject(buffer);
            }
        }

        // Only the methods used here are projected. _VtblGap skips the remaining COM
        // slots in mfobjects.h and mfreadwrite.h. HRESULT failures become exceptions.
        [ComImport, Guid("44ae0fa8-ea31-4109-8d2e-4cae4997c555"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMFMediaType
        {
            void _VtblGap1_18();
            void SetUINT32([MarshalAs(UnmanagedType.LPStruct)] Guid key, int value);
            void SetUINT64([MarshalAs(UnmanagedType.LPStruct)] Guid key, long value);
            void _VtblGap2_1();
            void SetGUID([MarshalAs(UnmanagedType.LPStruct)] Guid key, [MarshalAs(UnmanagedType.LPStruct)] Guid value);
        }

        [ComImport, Guid("045fa593-8799-42b8-bc8d-8968c6453507"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMFMediaBuffer
        {
            void Lock(out IntPtr address, IntPtr capacity, IntPtr length);
            void Unlock();
            void _VtblGap1_1();
            void SetCurrentLength(int length);
        }

        [ComImport, Guid("c40a00f2-b93a-4d80-ae8c-5a1c634f58e4"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMFSample
        {
            void _VtblGap1_33(); // IMFAttributes and three sample methods
            void SetSampleTime(long time);
            void _VtblGap2_1();
            void SetSampleDuration(long duration);
            void _VtblGap3_3();
            void AddBuffer(IMFMediaBuffer buffer);
        }

        [ComImport, Guid("3137f1cd-fe5e-4805-a5d8-fb477448cb3d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMFSinkWriter
        {
            void AddStream(IMFMediaType output, out int stream);
            void SetInputMediaType(int stream, IMFMediaType input, IntPtr attributes);
            void BeginWriting();
            void WriteSample(int stream, IMFSample sample);
            void _VtblGap1_4();
            void Finish(); // IMFSinkWriter::Finalize
        }

        [DllImport("ole32.dll", PreserveSig = false)]
        private static extern void CoInitializeEx(IntPtr reserved, int flags);
        [DllImport("ole32.dll")]
        private static extern void CoUninitialize();
        [DllImport("shlwapi.dll")]
        private static extern IStream SHCreateMemStream(IntPtr start, int size);
        [DllImport("mfplat.dll", PreserveSig = false)]
        private static extern void MFStartup(int version, int flags);
        [DllImport("mfplat.dll", PreserveSig = false)]
        private static extern void MFShutdown();
        [DllImport("mfplat.dll", PreserveSig = false)]
        private static extern void MFCreateMFByteStreamOnStream(IStream stream, out IntPtr bytes);
        [DllImport("mfreadwrite.dll", ExactSpelling = true, CharSet = CharSet.Unicode, PreserveSig = false)]
        private static extern void MFCreateSinkWriterFromURL(string name, IntPtr bytes, IntPtr attributes, out IMFSinkWriter writer);
        [DllImport("mfplat.dll", PreserveSig = false)]
        private static extern void MFCreateMediaType(out IMFMediaType type);
        [DllImport("mfplat.dll", PreserveSig = false)]
        private static extern void MFCreateSample(out IMFSample sample);
        [DllImport("mfplat.dll", PreserveSig = false)]
        private static extern void MFCreateMemoryBuffer(int length, out IMFMediaBuffer buffer);
    }
}
