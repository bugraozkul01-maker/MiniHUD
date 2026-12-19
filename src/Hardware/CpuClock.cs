using System;
using System.Runtime.InteropServices;

static class CpuClock {
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern int PdhOpenQueryW(string src, IntPtr user, out IntPtr query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern int PdhAddEnglishCounterW(IntPtr query, string path, IntPtr user, out IntPtr counter);
    [DllImport("pdh.dll")] static extern int PdhCollectQueryData(IntPtr query);
    [DllImport("pdh.dll")] static extern int PdhGetFormattedCounterValue(IntPtr counter, uint fmt, out uint type, out PdhFmtVal value);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern int PdhGetFormattedCounterArrayW(IntPtr counter, uint fmt, ref uint bufSize, ref uint count, IntPtr buf);
    [DllImport("pdh.dll")] static extern int PdhCloseQuery(IntPtr query);

    [StructLayout(LayoutKind.Sequential)]
    struct PdhFmtVal {
        public uint CStatus;
        public uint Pad;
        public double DoubleValue;
    }

    const uint PDH_FMT_DOUBLE = 0x00000200;
    const uint PDH_FMT_NOCAP100 = 0x00008000;
    const uint FMT_UNCAPPED = PDH_FMT_DOUBLE | PDH_FMT_NOCAP100;

    static readonly object sync = new object();
    static IntPtr query, totalPerfCounter, allPerfCounter;
    static bool tried, ready, primed;

    static bool Init() {
        if (tried) return ready;
        tried = true;
        try {
            if (PdhOpenQueryW(null, IntPtr.Zero, out query) != 0 || query == IntPtr.Zero) return false;
            if (PdhAddEnglishCounterW(query, @"\Processor Information(_Total)\% Processor Performance", IntPtr.Zero, out totalPerfCounter) != 0) {
                PdhCloseQuery(query);
                query = IntPtr.Zero;
                return false;
            }
            PdhAddEnglishCounterW(query, @"\Processor Information(*)\% Processor Performance", IntPtr.Zero, out allPerfCounter);
            PdhCollectQueryData(query);
            ready = true;
        } catch {
            ready = false;
        }
        return ready;
    }

    public static bool Read(double avgBaseMhz, double maxBaseMhz, out int avgMhz, out int peakMhz) {
        avgMhz = 0;
        peakMhz = 0;
        if (avgBaseMhz <= 100) return false;

        lock (sync) {
            if (!Init()) return false;
            try {
                if (PdhCollectQueryData(query) != 0) return false;
                if (!primed) {
                    primed = true;
                    // First delta sample after priming is now ready
                }

                uint ctype;
                PdhFmtVal val;
                if (PdhGetFormattedCounterValue(totalPerfCounter, FMT_UNCAPPED, out ctype, out val) == 0 && val.CStatus == 0) {
                    double pct = val.DoubleValue;
                    if (!double.IsNaN(pct) && !double.IsInfinity(pct) && pct > 5.0 && pct < 400.0) {
                        int mhz = (int)Math.Round(avgBaseMhz * (pct / 100.0));
                        if (mhz > 200 && mhz < 10000) avgMhz = mhz;
                    }
                }

                if (allPerfCounter != IntPtr.Zero) {
                    uint size = 0, count = 0;
                    PdhGetFormattedCounterArrayW(allPerfCounter, FMT_UNCAPPED, ref size, ref count, IntPtr.Zero);
                    if (size > 0 && count > 0 && size < 4 * 1024 * 1024) {
                        IntPtr buf = Marshal.AllocHGlobal((int)size);
                        try {
                            if (PdhGetFormattedCounterArrayW(allPerfCounter, FMT_UNCAPPED, ref size, ref count, buf) == 0) {
                                int stride = IntPtr.Size == 8 ? 24 : 16;
                                int statusOff = IntPtr.Size;
                                int valOff = IntPtr.Size == 8 ? 16 : 8;
                                double bestPct = 0;
                                for (uint i = 0; i < count; i++) {
                                    IntPtr item = IntPtr.Add(buf, (int)(i * stride));
                                    if (unchecked((uint)Marshal.ReadInt32(item, statusOff)) != 0) continue;
                                    IntPtr namePtr = Marshal.ReadIntPtr(item, 0);
                                    if (namePtr == IntPtr.Zero) continue;
                                    string inst = Marshal.PtrToStringUni(namePtr);
                                    if (inst == null || inst.IndexOf("_Total", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                                    double pct = BitConverter.Int64BitsToDouble(Marshal.ReadInt64(item, valOff));
                                    if (!double.IsNaN(pct) && !double.IsInfinity(pct) && pct > bestPct && pct < 400.0) bestPct = pct;
                                }
                                if (bestPct > 5.0) {
                                    double baseForPeak = maxBaseMhz > 100 ? maxBaseMhz : avgBaseMhz;
                                    int mhz = (int)Math.Round(baseForPeak * (bestPct / 100.0));
                                    if (mhz > 200 && mhz < 10000) peakMhz = mhz;
                                }
                            }
                        } finally {
                            Marshal.FreeHGlobal(buf);
                        }
                    }
                }

                if (peakMhz == 0) peakMhz = avgMhz;
                return avgMhz > 0;
            } catch {
                return false;
            }
        }
    }

    public static void Close() {
        lock (sync) {
            if (query != IntPtr.Zero) {
                try { PdhCloseQuery(query); } catch { }
                query = IntPtr.Zero;
                totalPerfCounter = IntPtr.Zero;
                allPerfCounter = IntPtr.Zero;
                ready = false;
                primed = false;
            }
        }
    }
}
