using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

static class DisplayInfo {
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettingsW(string name, int index, byte[] mode);
    [DllImport("user32.dll")] static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
    [DllImport("user32.dll")] static extern int QueryDisplayConfig(uint flags, ref uint paths, [Out] byte[] path, ref uint modes, [Out] byte[] mode, IntPtr top);
    [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo([In, Out] byte[] info);

    class CachedRate {
        public double Hz;
        public bool Estimated;
        public long Stamp;
    }

    static readonly object sync = new object();
    static readonly Dictionary<string, CachedRate> cache = new Dictionary<string, CachedRate>(StringComparer.OrdinalIgnoreCase);
    static readonly long ttl = Stopwatch.Frequency * 3;

    public static void Invalidate() {
        lock (sync) cache.Clear();
    }

    public static double QueryRate(string device, out bool estimated) {
        estimated = false;
        if (string.IsNullOrEmpty(device)) { estimated = true; return 60.0; }

        long now = Stopwatch.GetTimestamp();
        lock (sync) {
            CachedRate entry;
            if (cache.TryGetValue(device, out entry) && (now - entry.Stamp) < ttl) {
                estimated = entry.Estimated;
                return entry.Hz;
            }
        }

        double hz = 0;
        try {
            uint p, m;
            if (GetDisplayConfigBufferSizes(2, out p, out m) == 0 && p > 0 && p < 512 && m < 2048) {
                var paths = new byte[p * 72];
                var modes = new byte[m * 64];
                if (QueryDisplayConfig(2, ref p, paths, ref m, modes, IntPtr.Zero) == 0) {
                    for (int i = 0; i < p; i++) {
                        int off = i * 72;
                        byte[] info = new byte[84];
                        info[0] = 1;
                        info[4] = 84;
                        Buffer.BlockCopy(paths, off, info, 8, 12);
                        if (DisplayConfigGetDeviceInfo(info) != 0) continue;
                        string devName = Encoding.Unicode.GetString(info, 20, 64).TrimEnd('\0');
                        if (!string.Equals(devName, device, StringComparison.OrdinalIgnoreCase)) continue;
                        double n = BitConverter.ToUInt32(paths, off + 48);
                        double d = BitConverter.ToUInt32(paths, off + 52);
                        if (d > 0 && n / d >= 10 && n / d <= 1500) {
                            hz = n / d;
                            break;
                        }
                    }
                }
            }
            if (hz < 10 || hz > 1500) {
                byte[] dm = new byte[220];
                dm[68] = 220;
                if (EnumDisplaySettingsW(device, -1, dm)) hz = BitConverter.ToUInt32(dm, 184);
            }
        } catch { }

        estimated = hz < 10 || hz > 1500;
        if (estimated) hz = 60.0;

        lock (sync) {
            cache[device] = new CachedRate { Hz = hz, Estimated = estimated, Stamp = now };
        }
        return hz;
    }

    public static double RefreshRateForWindow(IntPtr hwnd, out bool estimated) {
        try {
            Screen scr = hwnd != IntPtr.Zero ? Screen.FromHandle(hwnd) : Screen.PrimaryScreen;
            return QueryRate(scr.DeviceName, out estimated);
        } catch {
            estimated = true;
            return 60.0;
        }
    }

}
