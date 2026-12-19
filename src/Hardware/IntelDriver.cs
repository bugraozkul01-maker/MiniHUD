using System;
using System.Globalization;
using System.Runtime.InteropServices;

static class IntelDriver {
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern int PdhOpenQueryW(string src, IntPtr user, out IntPtr query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern int PdhAddEnglishCounterW(IntPtr query, string path, IntPtr user, out IntPtr counter);
    [DllImport("pdh.dll")] static extern int PdhCollectQueryData(IntPtr query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern int PdhGetFormattedCounterArrayW(IntPtr counter, uint fmt, ref uint bufSize, ref uint count, IntPtr buf);
    [DllImport("pdh.dll")] static extern int PdhCloseQuery(IntPtr query);

    static IntPtr pdhQuery, pdhCounter, pdhDedMem, pdhShrMem;
    static bool pdhTried, pdhReady;
    static readonly object pdhLock = new object();

    static bool InitPdh() {
        if (pdhTried) return pdhReady;
        pdhTried = true;
        try {
            if (PdhOpenQueryW(null, IntPtr.Zero, out pdhQuery) != 0) return false;
            if (PdhAddEnglishCounterW(pdhQuery, @"\GPU Engine(*)\Utilization Percentage", IntPtr.Zero, out pdhCounter) != 0) {
                PdhCloseQuery(pdhQuery);
                pdhQuery = IntPtr.Zero;
                return false;
            }
            PdhAddEnglishCounterW(pdhQuery, @"\GPU Adapter Memory(*)\Dedicated Usage", IntPtr.Zero, out pdhDedMem);
            PdhAddEnglishCounterW(pdhQuery, @"\GPU Adapter Memory(*)\Shared Usage", IntPtr.Zero, out pdhShrMem);
            PdhCollectQueryData(pdhQuery);
            pdhReady = true;
        } catch {
            pdhReady = false;
        }
        return pdhReady;
    }

    static double ReadPdhByLuid(IntPtr counter, long luid, bool takeMax) {
        if (counter == IntPtr.Zero || luid == 0) return -1;
        uint size = 0, count = 0;
        const uint PDH_FMT_DOUBLE = 0x00000200;
        PdhGetFormattedCounterArrayW(counter, PDH_FMT_DOUBLE, ref size, ref count, IntPtr.Zero);
        if (size == 0 || count == 0 || size > 8 * 1024 * 1024) return -1;

        IntPtr buf = Marshal.AllocHGlobal((int)size);
        try {
            if (PdhGetFormattedCounterArrayW(counter, PDH_FMT_DOUBLE, ref size, ref count, buf) != 0) return -1;
            uint low = (uint)(luid & 0xFFFFFFFFL);
            uint high = (uint)((luid >> 32) & 0xFFFFFFFFL);
            string tag = string.Format(CultureInfo.InvariantCulture, "luid_0x{0:X8}_0x{1:X8}", high, low);
            double acc = 0;
            bool matched = false;
            int stride = IntPtr.Size == 8 ? 24 : 16;
            int statusOff = IntPtr.Size;
            int valOff = IntPtr.Size == 8 ? 16 : 8;

            for (uint i = 0; i < count; i++) {
                IntPtr item = IntPtr.Add(buf, (int)(i * stride));
                if (unchecked((uint)Marshal.ReadInt32(item, statusOff)) != 0) continue;
                IntPtr namePtr = Marshal.ReadIntPtr(item, 0);
                if (namePtr == IntPtr.Zero) continue;
                string inst = Marshal.PtrToStringUni(namePtr);
                if (inst == null || inst.IndexOf(tag, StringComparison.OrdinalIgnoreCase) < 0) continue;
                double v = BitConverter.Int64BitsToDouble(Marshal.ReadInt64(item, valOff));
                if (double.IsNaN(v) || double.IsInfinity(v) || v < 0) continue;
                matched = true;
                if (takeMax) {
                    if (v > acc) acc = v;
                } else {
                    acc += v;
                }
            }
            return matched ? acc : -1;
        } finally {
            Marshal.FreeHGlobal(buf);
        }
    }

    public static long PdhGpuVram(long luid, bool includeShared) {
        if (luid == 0) return -1;
        lock (pdhLock) {
            if (!InitPdh()) return -1;
            try {
                if (PdhCollectQueryData(pdhQuery) != 0) return -1;
                double d = ReadPdhByLuid(pdhDedMem, luid, false);
                double s = includeShared ? ReadPdhByLuid(pdhShrMem, luid, false) : -1;
                if (d < 0 && s < 0) return -1;
                return (long)Math.Max(0, (d > 0 ? d : 0) + (s > 0 ? s : 0));
            } catch {
                return -1;
            }
        }
    }

    public static double PdhGpuLoad(long luid) {
        if (luid == 0) return -1;
        lock (pdhLock) {
            if (!InitPdh()) return -1;
            try {
                if (PdhCollectQueryData(pdhQuery) != 0) return -1;
                double v = ReadPdhByLuid(pdhCounter, luid, true);
                return v >= 0 ? Math.Min(100.0, v) : -1;
            } catch {
                return -1;
            }
        }
    }

    public static void Close() {
        lock (pdhLock) {
            if (pdhQuery != IntPtr.Zero) {
                try { PdhCloseQuery(pdhQuery); } catch { }
                pdhQuery = IntPtr.Zero;
                pdhCounter = IntPtr.Zero;
                pdhDedMem = IntPtr.Zero;
                pdhShrMem = IntPtr.Zero;
                pdhReady = false;
            }
        }
    }

    public static volatile string lastBackend = "Intel PDH/DXGI";
    public static volatile string wmiLoad = "", wmiTemp = "", wmiPower = "", wmiClock = "";
    public static volatile string wmiMemClock = "", wmiMemTemp = "", wmiFanRpm = "", wmiFanPct = "", wmiVolt = "", wmiProvider = "";

    public static string Read(long luid, string name) {
        double pdh = PdhGpuLoad(luid);
        string load = wmiLoad != "" ? wmiLoad + "%" : (pdh >= 0 ? Math.Round(pdh) + "%" : "--");
        string temp = wmiTemp != "" ? wmiTemp + " °C" : "--";
        string power = wmiPower != "" ? wmiPower + " W" : "--";
        string clock = wmiClock != "" ? wmiClock + " MHz" : "--";
        bool hasWmi = wmiTemp != "" || wmiPower != "" || wmiClock != "";
        lastBackend = hasWmi ? ("Intel (" + wmiProvider + " + PDH)") : "Intel PDH/DXGI";
        if (load == "--" && !hasWmi) return "";
        return load + "  " + temp + "  " + power + "  " + clock;
    }

    public static string ReadWmi(int vendor, string name, long luid) {
        bool hasWmi = wmiTemp != "" || wmiPower != "" || wmiClock != "";
        if (!hasWmi) return "";
        double pdh = PdhGpuLoad(luid);
        string load = wmiLoad != "" ? wmiLoad + "%" : (pdh >= 0 ? Math.Round(pdh) + "%" : "--");
        string temp = wmiTemp != "" ? wmiTemp + " °C" : "--";
        string power = wmiPower != "" ? wmiPower + " W" : "--";
        string clock = wmiClock != "" ? wmiClock + " MHz" : "--";
        lastBackend = wmiProvider;
        return load + "  " + temp + "  " + power + "  " + clock;
    }

    public static string Extra(int id) {
        if (id == 0 && wmiMemClock != "") return wmiMemClock + " MHz";
        if (id == 1 && wmiMemTemp != "") return wmiMemTemp + " °C";
        if (id == 2 && wmiFanRpm != "") return wmiFanRpm + " RPM";
        if (id == 4 && wmiVolt != "") return wmiVolt + " mV";
        if (id == 6 && wmiFanPct != "") return wmiFanPct + "%";
        return "";
    }
}
