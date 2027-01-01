using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace Deimos
{
    /// <summary>Captures what the default playback device is playing (WASAPI loopback), as 16 kHz mono float.</summary>
    public sealed class LoopbackCapture
    {
        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumerator { }

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceEnumerator
        {
            [PreserveSig] int EnumAudioEndpoints(int flow, int mask, out IntPtr devices);
            [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDevice
        {
            [PreserveSig] int Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o);
        }

        [ComImport, Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioClient
        {
            [PreserveSig] int Initialize(int mode, uint flags, long duration, long period, ref WaveFormat f, IntPtr session);
            [PreserveSig] int GetBufferSize(out uint frames);
            [PreserveSig] int GetStreamLatency(out long latency);
            [PreserveSig] int GetCurrentPadding(out uint frames);
            [PreserveSig] int IsFormatSupported(int mode, IntPtr f, out IntPtr closest);
            [PreserveSig] int GetMixFormat(out IntPtr f);
            [PreserveSig] int GetDevicePeriod(out long def, out long min);
            [PreserveSig] int Start();
            [PreserveSig] int Stop();
            [PreserveSig] int Reset();
            [PreserveSig] int SetEventHandle(IntPtr h);
            [PreserveSig] int GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object o);
        }

        [ComImport, Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioCaptureClient
        {
            [PreserveSig] int GetBuffer(out IntPtr data, out uint frames, out uint flags, out ulong devPos, out ulong qpc);
            [PreserveSig] int ReleaseBuffer(uint frames);
            [PreserveSig] int GetNextPacketSize(out uint frames);
        }

        [StructLayout(LayoutKind.Sequential, Pack = 2)]
        struct WaveFormat { public ushort Tag, Channels; public uint Rate, BytesPerSec; public ushort Align, Bits, Extra; }

        static void Check(int hr) { if (hr < 0) Marshal.ThrowExceptionForHR(hr); }

        /// <summary>Calls onAudio(samples) until stop() is true. Blocks the calling thread.</summary>
        public static void Run(Action<float[]> onAudio, Func<bool> stop)
        {
            var en = (IMMDeviceEnumerator)new MMDeviceEnumerator();
            IMMDevice dev; Check(en.GetDefaultAudioEndpoint(0, 0, out dev));
            var iid = typeof(IAudioClient).GUID; object o;
            Check(dev.Activate(ref iid, 23, IntPtr.Zero, out o));
            var client = (IAudioClient)o;
            var f = new WaveFormat { Tag = 3, Channels = 1, Rate = 16000, BytesPerSec = 64000, Align = 4, Bits = 32 };
            // LOOPBACK | AUTOCONVERTPCM | SRC_DEFAULT_QUALITY: Windows resamples to 16 kHz for us.
            Check(client.Initialize(0, 0x00020000u | 0x80000000u | 0x08000000u, 2000000, 0, ref f, IntPtr.Zero));
            iid = typeof(IAudioCaptureClient).GUID;
            Check(client.GetService(ref iid, out o));
            var cap = (IAudioCaptureClient)o;
            Check(client.Start());
            try
            {
                var clock = System.Diagnostics.Stopwatch.StartNew(); long sent = 0;
                while (!stop())
                {
                    Thread.Sleep(20);
                    uint n; Check(cap.GetNextPacketSize(out n));
                    while (n > 0)
                    {
                        IntPtr p; uint frames, flags; ulong a, b;
                        Check(cap.GetBuffer(out p, out frames, out flags, out a, out b));
                        var s = new float[frames];
                        if ((flags & 2) == 0) Marshal.Copy(p, s, 0, (int)frames);
                        Check(cap.ReleaseBuffer(frames));
                        onAudio(s); sent += frames;
                        Check(cap.GetNextPacketSize(out n));
                    }
                    // Loopback delivers nothing while the PC is silent; fill the gap so pauses are noticed.
                    long missing = clock.ElapsedMilliseconds * 16 - sent - 3200;
                    if (missing > 0) { onAudio(new float[missing]); sent += missing; }
                }
            }
            finally { client.Stop(); }
        }
    }
}
