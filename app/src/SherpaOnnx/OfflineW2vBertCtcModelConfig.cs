/// Copyright (c)  2026  graehl

using System.Runtime.InteropServices;

namespace SherpaOnnx
{

    [StructLayout(LayoutKind.Sequential)]
    public struct OfflineW2vBertCtcModelConfig
    {
        [MarshalAs(UnmanagedType.LPStr)]
        public string Model;
    }
}
