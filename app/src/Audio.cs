using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace Deimos
{
    public sealed class AudioDevice { public string Id, Title; public string Name { get { return Title; } } public override string ToString() { return Title; } }

    /// <summary>Windows audio: lists devices and captures the PC's sound (loopback) or a microphone as 16 kHz mono float.</summary>
    public static class Audio
    {
        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumerator { }

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceEnumerator
        {
            [PreserveSig] int EnumAudioEndpoints(int flow, int mask, out IMMDeviceCollection devices);
            [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);
            [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
        }

        [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceCollection { [PreserveSig] int GetCount(out uint n); [PreserveSig] int Item(uint i, out IMMDevice device); }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDevice
        {
            [PreserveSig] int Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o);
            [PreserveSig] int OpenPropertyStore(int access, out IPropertyStore store);
            [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        }

        [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPropertyStore
        {
            [PreserveSig] int GetCount(out uint n);
            [PreserveSig] int GetAt(uint i, out PropertyKey key);
            [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant value);
        }

        [StructLayout(LayoutKind.Sequential, Pack = 4)] struct PropertyKey { public Guid Format; public int Id; }
        [StructLayout(LayoutKind.Sequential)] struct PropVariant { public ushort Type, R1, R2, R3; public IntPtr Value, Value2; }
        [DllImport("ole32")] static extern int PropVariantClear(ref PropVariant v);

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

        public static List<AudioDevice> List(bool microphones)
        {
            var list = new List<AudioDevice>();
            try
            {
                var en = (IMMDeviceEnumerator)new MMDeviceEnumerator(); IMMDeviceCollection all; uint n;
                Check(en.EnumAudioEndpoints(microphones ? 1 : 0, 1, out all)); Check(all.GetCount(out n));
                for (uint i = 0; i < n; i++)
                {
                    IMMDevice d; IPropertyStore s; string id; PropVariant v;
                    Check(all.Item(i, out d)); Check(d.GetId(out id)); Check(d.OpenPropertyStore(0, out s));
                    var key = new PropertyKey { Format = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), Id = 14 };
                    Check(s.GetValue(ref key, out v));
                    list.Add(new AudioDevice { Id = id, Title = Marshal.PtrToStringUni(v.Value) ?? "Unknown device" });
                    PropVariantClear(ref v);
                }
            }
            catch (COMException) { }
            return list;
        }

        static string DefaultId(IMMDeviceEnumerator en, bool mic)
        {
            IMMDevice d; string id; return en.GetDefaultAudioEndpoint(mic ? 1 : 0, 0, out d) < 0 || d.GetId(out id) < 0 ? null : id;
        }

        /// <summary>Captures until stop() is true, following the Windows default device and reconnecting when devices change.</summary>
        public static void Capture(string deviceId, bool mic, Action<float[]> onAudio, Action<string> onProblem, Func<bool> stop)
        {
            while (!stop())
            {
                try { CaptureOnce(deviceId, mic, onAudio, onProblem, stop); }
                catch (Exception e)
                {
                    bool denied = e is UnauthorizedAccessException;
                    onProblem(denied ? "Windows is blocking the microphone. Allow it in Settings > Privacy > Microphone."
                        : mic ? "Microphone not available. Trying again..." : "Sound device not available. Trying again...");
                    for (int i = 0; i < 20 && !stop(); i++) Thread.Sleep(50);
                }
            }
        }

        static void CaptureOnce(string deviceId, bool mic, Action<float[]> onAudio, Action<string> onProblem, Func<bool> stop)
        {
            var en = (IMMDeviceEnumerator)new MMDeviceEnumerator(); IMMDevice dev;
            if (deviceId == null || en.GetDevice(deviceId, out dev) < 0) { deviceId = null; Check(en.GetDefaultAudioEndpoint(mic ? 1 : 0, 0, out dev)); }
            string current = DefaultId(en, mic);
            var iid = typeof(IAudioClient).GUID; object o; Check(dev.Activate(ref iid, 23, IntPtr.Zero, out o));
            var client = (IAudioClient)o;
            var f = new WaveFormat { Tag = 3, Channels = 1, Rate = 16000, BytesPerSec = 64000, Align = 4, Bits = 32 };
            // AUTOCONVERTPCM | SRC_DEFAULT_QUALITY: Windows resamples to 16 kHz for us. 0x20000 = loopback.
            Check(client.Initialize(0, (mic ? 0u : 0x00020000u) | 0x80000000u | 0x08000000u, 2000000, 0, ref f, IntPtr.Zero));
            iid = typeof(IAudioCaptureClient).GUID; Check(client.GetService(ref iid, out o));
            var cap = (IAudioCaptureClient)o; Check(client.Start()); onProblem(null);
            try
            {
                var clock = Stopwatch.StartNew(); long sent = 0, nextCheck = 2000;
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
                        Check(cap.ReleaseBuffer(frames)); onAudio(s); sent += frames;
                        Check(cap.GetNextPacketSize(out n));
                    }
                    // Loopback delivers nothing while the PC is silent; fill the gap so phrases end.
                    long missing = clock.ElapsedMilliseconds * 16 - sent - 3200;
                    if (missing > 0) { if (missing > 16000) { sent += missing - 16000; missing = 16000; } onAudio(new float[missing]); sent += missing; }
                    if (deviceId == null && clock.ElapsedMilliseconds > nextCheck)
                    {
                        nextCheck = clock.ElapsedMilliseconds + 2000;
                        if (DefaultId(en, mic) != current) return; // the user switched devices: start over on the new one
                    }
                }
            }
            finally { client.Stop(); Marshal.ReleaseComObject(client); }
        }
    }
}
