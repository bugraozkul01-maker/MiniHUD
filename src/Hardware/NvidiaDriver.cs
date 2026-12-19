using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

static class NvidiaDriver {
    [StructLayout(LayoutKind.Sequential)] struct NvmlMemory { public ulong total, free, used; }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr LoadLibraryExW(string file, IntPtr reserved, uint flags);
    [DllImport("kernel32.dll", CharSet = CharSet.Ansi, ExactSpelling = true)] static extern IntPtr GetProcAddress(IntPtr lib, string name);

    delegate int Init();
    delegate int ByBus([MarshalAs(UnmanagedType.LPStr)] string pci, out IntPtr d);
    delegate int ByIndex(uint i, out IntPtr d);
    delegate int Count(out uint n);
    delegate int ReadOne(IntPtr d, out uint v);
    delegate int ReadTwo(IntPtr d, int index, out uint v);
    delegate int Util(IntPtr d, out ulong u);
    delegate int MemInfo(IntPtr d, out NvmlMemory m);

    static IntPtr lib;
    static T Proc<T>(string n) where T : class {
        var p = GetProcAddress(lib, n);
        return p == IntPtr.Zero ? null : Marshal.GetDelegateForFunctionPointer(p, typeof(T)) as T;
    }

    static bool tried, ready;
    static long key;
    static IntPtr dev;
    static Init stop;
    static ByBus bus;
    static ByIndex idx;
    static Count count;
    static ReadOne watt, fanPct;
    static ReadTwo temp, mhz;
    static Util usage;
    static MemInfo mem;
    static uint lastMemClock, lastFanPct;
    static bool hasMemClock, hasFanPct;

    static bool Connect() {
        if (tried) return ready;
        tried = true;
        string[] paths = new[] {
            Path.Combine(Environment.SystemDirectory, "nvml.dll"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"NVIDIA Corporation\NVSMI\nvml.dll")
        };
        foreach (string path in paths) {
            if (!File.Exists(path)) continue;
            lib = LoadLibraryExW(path, IntPtr.Zero, 0x900);
            if (lib != IntPtr.Zero) break;
        }
        if (lib == IntPtr.Zero) lib = LoadLibraryExW("nvml.dll", IntPtr.Zero, 0);
        if (lib == IntPtr.Zero) return false;

        var init = Proc<Init>("nvmlInit_v2");
        if (init == null || init() != 0) return false;

        stop = Proc<Init>("nvmlShutdown");
        bus = Proc<ByBus>("nvmlDeviceGetHandleByPciBusId_v2");
        idx = Proc<ByIndex>("nvmlDeviceGetHandleByIndex_v2");
        count = Proc<Count>("nvmlDeviceGetCount_v2");
        temp = Proc<ReadTwo>("nvmlDeviceGetTemperature");
        mhz = Proc<ReadTwo>("nvmlDeviceGetClockInfo");
        watt = Proc<ReadOne>("nvmlDeviceGetPowerUsage");
        fanPct = Proc<ReadOne>("nvmlDeviceGetFanSpeed");
        usage = Proc<Util>("nvmlDeviceGetUtilizationRates");
        mem = Proc<MemInfo>("nvmlDeviceGetMemoryInfo");
        return ready = true;
    }

    static bool Resolve(long luid, string pci) {
        if (!Connect()) return false;
        if (dev != IntPtr.Zero && key == luid) return true;
        dev = IntPtr.Zero;
        string addr = string.IsNullOrEmpty(pci) ? Cards.PciAddress(luid) : pci;
        uint n;
        if (bus == null || addr == "" || bus(addr, out dev) != 0) {
            dev = IntPtr.Zero;
            if (count == null || idx == null || count(out n) != 0 || n != 1 || Cards.list.Count(c => c.vendor == 0x10de) != 1 || idx(0, out dev) != 0) return false;
        }
        key = luid;
        return true;
    }

    public static void Close() {
        if (ready && stop != null) {
            try { stop(); } catch { }
        }
        ready = false;
        dev = IntPtr.Zero;
    }

    public static string Format(long load, long heat, long mw, long clock) {
        return string.Join("  ",
            load >= 0 && load <= 100 ? load + "%" : "--",
            heat > 0 && heat < 150 ? heat + " °C" : "--",
            mw > 0 && mw < 3000000 ? Math.Round(mw / 1000.0) + " W" : "--",
            clock > 0 && clock < 20000 ? clock + " MHz" : "--");
    }

    public static string Read(long luid, string pci) {
        if (!Resolve(luid, pci)) return "";
        uint t = 0, w = 0, f = 0, mc = 0, fp = 0;
        ulong u = 0;
        hasMemClock = mhz != null && mhz(dev, 2, out mc) == 0 && mc > 0 && mc < 30000;
        if (hasMemClock) lastMemClock = mc;
        hasFanPct = fanPct != null && fanPct(dev, out fp) == 0 && fp <= 100;
        if (hasFanPct) lastFanPct = fp;
        return Format(
            usage != null && usage(dev, out u) == 0 ? (long)(uint)u : -1,
            temp != null && temp(dev, 0, out t) == 0 ? (long)t : -1,
            watt != null && watt(dev, out w) == 0 ? (long)w : -1,
            mhz != null && mhz(dev, 0, out f) == 0 ? (long)f : -1);
    }

    public static long VramUsed(long luid, string pci) {
        if (!Resolve(luid, pci) || mem == null) return -1;
        NvmlMemory m;
        return mem(dev, out m) == 0 ? (long)m.used : -1;
    }

    public static string Extra(int id) {
        if (id == 0 && hasMemClock) return lastMemClock + " MHz";
        if (id == 6 && hasFanPct) return lastFanPct + "%";
        return "";
    }
}
