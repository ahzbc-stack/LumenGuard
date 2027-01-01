// 显示器枚举、每台显示器独立的 HDC 与伽马表读写（集成自 GammaPal）
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace PaviseApp
{
    internal static class ScreenNative
    {
        public const int WM_HOTKEY = 0x0312;
        public const int WM_DISPLAYCHANGE = 0x007E;
        public const uint MOD_ALT = 0x0001;
        public const uint MOD_CONTROL = 0x0002;
        public const uint MOD_SHIFT = 0x0004;
        public const uint MOD_WIN = 0x0008;
        public const uint MOD_NOREPEAT = 0x4000;
        public const int MONITORINFOF_PRIMARY = 1;

        public delegate bool MonitorEnumProc(IntPtr hMonitor, IntPtr hdcMonitor, ref RECT lprcMonitor, IntPtr dwData);

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct MONITORINFOEX
        {
            public int cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public uint dwFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szDevice;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct DISPLAY_DEVICE
        {
            public int cb;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
            public int StateFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr lprcClip, MonitorEnumProc lpfnEnum, IntPtr dwData);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetMonitorInfoW", SetLastError = true)]
        public static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFOEX lpmi);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "EnumDisplayDevicesW", SetLastError = true)]
        public static extern bool EnumDisplayDevices(string lpDevice, uint iDevNum, ref DISPLAY_DEVICE lpDisplayDevice, uint dwFlags);

        [DllImport("gdi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr CreateDC(string lpszDriver, string lpszDevice, string lpszOutput, IntPtr lpInitData);

        [DllImport("gdi32.dll", SetLastError = true)]
        public static extern bool DeleteDC(IntPtr hdc);

        [DllImport("gdi32.dll", SetLastError = true)]
        public static extern bool GetDeviceGammaRamp(IntPtr hdc, [Out] ushort[] lpRamp);

        [DllImport("gdi32.dll", SetLastError = true)]
        public static extern bool SetDeviceGammaRamp(IntPtr hdc, [In] ushort[] lpRamp);

        [DllImport("user32.dll")]
        public static extern short GetAsyncKeyState(int vKey);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool PostMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
    }

    public sealed class ScreenDisplayInfo
    {
        public string DeviceName { get; set; }
        public string FriendlyName { get; set; }
        public bool IsPrimary { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
        public int X { get; set; }
        public int Y { get; set; }

        public ScreenDisplayInfo() { DeviceName = ""; FriendlyName = ""; }
    }

    internal sealed class ScreenDisplayManager : IDisposable
    {
        private sealed class Entry
        {
            public ScreenDisplayInfo Info;
            public IntPtr Hdc;
            public ushort[] Original;
        }

        private readonly List<Entry> entries = new List<Entry>();
        private readonly Dictionary<string, ushort[]> originalCache =
            new Dictionary<string, ushort[]>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, ushort[]> substituteOriginals =
            new Dictionary<string, ushort[]>(StringComparer.OrdinalIgnoreCase);

        public int Count { get { return entries.Count; } }

        public List<ScreenDisplayInfo> Displays
        {
            get
            {
                var list = new List<ScreenDisplayInfo>();
                for (int i = 0; i < entries.Count; i++) list.Add(entries[i].Info);
                return list;
            }
        }

        public bool HasOriginal(string device) { Entry e = Find(device); return e != null && e.Original != null; }

        public void Refresh()
        {
            for (int i = 0; i < entries.Count; i++)
                if (entries[i].Hdc != IntPtr.Zero) ScreenNative.DeleteDC(entries[i].Hdc);
            entries.Clear();

            var infos = new List<ScreenDisplayInfo>();
            int deviceIndex = 0;
            ScreenNative.MonitorEnumProc callback = delegate(IntPtr hMonitor, IntPtr hdcMonitor, ref ScreenNative.RECT rect, IntPtr data)
            {
                var mi = new ScreenNative.MONITORINFOEX();
                mi.cbSize = Marshal.SizeOf(typeof(ScreenNative.MONITORINFOEX));
                if (!ScreenNative.GetMonitorInfo(hMonitor, ref mi)) return true;
                string device = mi.szDevice ?? "";
                string friendly = "";
                try
                {
                    var dd = new ScreenNative.DISPLAY_DEVICE();
                    dd.cb = Marshal.SizeOf(typeof(ScreenNative.DISPLAY_DEVICE));
                    if (ScreenNative.EnumDisplayDevices(device, 0, ref dd, 0)) friendly = dd.DeviceString ?? "";
                }
                catch { }
                deviceIndex++;
                var info = new ScreenDisplayInfo();
                info.DeviceName = device;
                info.FriendlyName = string.IsNullOrEmpty(friendly) ? "显示器 " + deviceIndex : friendly;
                info.IsPrimary = (mi.dwFlags & ScreenNative.MONITORINFOF_PRIMARY) != 0;
                info.Width = mi.rcMonitor.Right - mi.rcMonitor.Left;
                info.Height = mi.rcMonitor.Bottom - mi.rcMonitor.Top;
                info.X = mi.rcMonitor.Left; info.Y = mi.rcMonitor.Top;
                infos.Add(info);
                return true;
            };
            ScreenNative.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, callback, IntPtr.Zero);
            GC.KeepAlive(callback);

            infos.Sort(delegate(ScreenDisplayInfo a, ScreenDisplayInfo b)
            {
                int c = b.IsPrimary.CompareTo(a.IsPrimary);
                return c != 0 ? c : string.CompareOrdinal(a.DeviceName, b.DeviceName);
            });

            for (int i = 0; i < infos.Count; i++)
            {
                ScreenDisplayInfo info = infos[i];
                IntPtr hdc = ScreenNative.CreateDC("DISPLAY", info.DeviceName, null, IntPtr.Zero);
                ushort[] original = null;
                if (hdc != IntPtr.Zero)
                {
                    ushort[] cached;
                    if (originalCache.TryGetValue(info.DeviceName, out cached))
                    {
                        original = (ushort[])cached.Clone();
                    }
                    else
                    {
                        var buf = new ushort[ScreenCurve.RampLength];
                        if (ScreenNative.GetDeviceGammaRamp(hdc, buf))
                        {
                            original = (ushort[])buf.Clone();
                            originalCache[info.DeviceName] = original;
                        }
                        else
                        {
                            ScreenNative.DeleteDC(hdc);
                            hdc = IntPtr.Zero;
                        }
                    }
                }
                var entry = new Entry();
                entry.Info = info; entry.Hdc = hdc; entry.Original = original;
                entries.Add(entry);
            }
        }

        private Entry Find(string device)
        {
            for (int i = 0; i < entries.Count; i++)
                if (string.Equals(entries[i].Info.DeviceName, device, StringComparison.OrdinalIgnoreCase)) return entries[i];
            return null;
        }

        public bool GetCurrentRamp(string device, ushort[] buffer, out int error)
        {
            error = 0; Entry e = Find(device);
            if (e == null || e.Hdc == IntPtr.Zero) { error = 6; return false; }
            if (!ScreenNative.GetDeviceGammaRamp(e.Hdc, buffer)) { error = Marshal.GetLastWin32Error(); return false; }
            return true;
        }

        public bool SetRamp(string device, ushort[] ramp, out int error)
        {
            error = 0; Entry e = Find(device);
            if (e == null || e.Hdc == IntPtr.Zero) { error = 6; return false; }
            if (ramp == null || ramp.Length != ScreenCurve.RampLength)
                throw new ArgumentException("Gamma ramp must contain 3 x 256 entries.", "ramp");
            if (!ScreenNative.SetDeviceGammaRamp(e.Hdc, ramp)) { error = Marshal.GetLastWin32Error(); return false; }
            return true;
        }

        public bool RestoreOriginal(string device, out int error)
        {
            error = 0; Entry e = Find(device);
            if (e == null) { error = 10; return false; }
            if (e.Original != null) return SetRamp(device, e.Original, out error);
            ushort[] sub;
            if (!substituteOriginals.TryGetValue(device, out sub))
            { sub = ScreenCurve.Identity(); substituteOriginals[device] = sub; }
            return SetRamp(device, sub, out error);
        }

        public void Dispose()
        {
            for (int i = 0; i < entries.Count; i++)
                if (entries[i].Hdc != IntPtr.Zero) ScreenNative.DeleteDC(entries[i].Hdc);
            entries.Clear();
        }
    }
}
