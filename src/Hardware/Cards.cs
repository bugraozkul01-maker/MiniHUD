using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;

class Cards {
    [DllImport("dxgi.dll")] static extern int CreateDXGIFactory1(ref Guid guid, out IntPtr factory);
    [StructLayout(LayoutKind.Sequential)] struct Open { public long luid; public int handle; }
    [StructLayout(LayoutKind.Sequential)] struct Query { public int handle, kind; public IntPtr ptr; public uint size; }
    [DllImport("gdi32.dll")] static extern int D3DKMTOpenAdapterFromLuid(ref Open o);
    [DllImport("gdi32.dll")] static extern int D3DKMTCloseAdapter(ref int h);
    [DllImport("gdi32.dll")] static extern int D3DKMTQueryAdapterInfo(ref Query q);
    [DllImport("gdi32.dll")] static extern int D3DKMTQueryStatistics([In, Out] byte[] b);

    delegate int Enum1(IntPtr self, uint index, out IntPtr adapter);
    delegate int Desc(IntPtr self, IntPtr data);
    static T Method<T>(IntPtr obj, int slot) where T : class {
        return Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(Marshal.ReadIntPtr(obj), slot * IntPtr.Size), typeof(T)) as T;
    }

    public string name = "";
    public string pci = "";
    public string vendorName = "GPU";
    public string backend = "Windows";
    public int vendor;
    public long luid, bytes, sharedBytes;
    public static List<Cards> list = new List<Cards>();
    public static int selected;
    public static Cards current {
        get { return list.Count > 0 ? list[Math.Max(0, Math.Min(selected, list.Count - 1))] : new Cards { name = L.T("gpu_not_found") }; }
    }

    public static string VendorLabel(int id) {
        if (id == 0x1002) return "AMD";
        if (id == 0x10de) return "NVIDIA";
        if (id == 0x8086) return "Intel";
        return "GPU";
    }

    public static string PciAddress(long luid) {
        if (luid == 0) return "";
        var o = new Open { luid = luid };
        if (D3DKMTOpenAdapterFromLuid(ref o) != 0) return "";
        IntPtr ptr = Marshal.AllocHGlobal(12);
        var q = new Query { handle = o.handle, kind = 6, size = 12, ptr = ptr };
        try {
            if (D3DKMTQueryAdapterInfo(ref q) != 0) return "";
            int bus = Marshal.ReadInt32(ptr), d = Marshal.ReadInt32(ptr, 4), f = Marshal.ReadInt32(ptr, 8);
            return bus < 0 || bus > 255 || d < 0 || d > 31 || f < 0 || f > 7 ? "" : string.Format("0000:{0:X2}:{1:X2}.{2}", bus, d, f);
        } finally {
            Marshal.FreeHGlobal(ptr);
            D3DKMTCloseAdapter(ref o.handle);
        }
    }

    public static void Find() {
        var found = new List<Cards>();
        var id = new Guid("770aae78-f26f-4dba-a829-253c83d1b387");
        IntPtr factory = IntPtr.Zero, buf = Marshal.AllocHGlobal(512);
        try {
            if (CreateDXGIFactory1(ref id, out factory) == 0 && factory != IntPtr.Zero) {
                for (uint i = 0; i < 64; i++) {
                    IntPtr a;
                    if (Method<Enum1>(factory, 12)(factory, i, out a) != 0) break;
                    try {
                        if (Method<Desc>(a, 10)(a, buf) != 0 || (Marshal.ReadInt32(buf, 304) & 2) != 0) continue;
                        int v = Marshal.ReadInt32(buf, 256);
                        long l = Marshal.ReadInt64(buf, 296);
                        found.Add(new Cards {
                            name = Marshal.PtrToStringUni(buf, 128).TrimEnd('\0'),
                            vendor = v,
                            vendorName = VendorLabel(v),
                            bytes = Marshal.ReadInt64(buf, 272),
                            sharedBytes = Marshal.ReadInt64(buf, 288),
                            luid = l,
                            pci = PciAddress(l)
                        });
                    } finally {
                        Marshal.Release(a);
                    }
                }
            }
        } catch { } finally {
            if (factory != IntPtr.Zero) Marshal.Release(factory);
            Marshal.FreeHGlobal(buf);
        }
        if (found.Count == 0) found.Add(new Cards { name = L.T("gpu_not_found") });
        list = found.OrderByDescending(g => g.bytes).ToList();
        selected = 0;
    }

    long stamp, last;
    public string Load() {
        double pdh = IntelDriver.PdhGpuLoad(luid);
        if (pdh >= 0) return Math.Min(100, Math.Round(pdh)).ToString();
        byte[] b = new byte[8192];
        b[0] = 5;
        BitConverter.GetBytes(luid).CopyTo(b, 4);
        if (luid == 0 || D3DKMTQueryStatistics(b) != 0) return "";
        long n = BitConverter.ToInt64(b, 24), now = Stopwatch.GetTimestamp(), elapsed = now - stamp, diff = n - last;
        bool valid = stamp > 0 && elapsed > 0 && diff >= 0;
        stamp = now;
        last = n;
        return valid ? Math.Min(100, Math.Round((double)diff * Stopwatch.Frequency / elapsed / 100000)).ToString() : "";
    }

    public string Read() {
        string s = "";
        try {
            if (vendor == 0x1002) {
                s = AmdDriver.Read();
                if (s.Contains("  ") && s.Any(char.IsDigit)) { backend = "AMD ADL"; return s; }
            } else if (vendor == 0x10de) {
                s = NvidiaDriver.Read(luid, pci);
                if (s.Contains("  ") && s.Any(char.IsDigit)) { backend = "NVIDIA NVML"; return s; }
            } else if (vendor == 0x8086) {
                s = IntelDriver.Read(luid, name);
                if (s.Contains("  ") && s.Any(char.IsDigit)) { backend = IntelDriver.lastBackend; return s; }
            }
        } catch { }

        string wmi = IntelDriver.ReadWmi(vendor, name, luid);
        if (wmi.Contains("  ") && wmi.Any(char.IsDigit)) { backend = vendorName + " • " + IntelDriver.lastBackend; return wmi; }
        backend = vendorName + " • Windows PDH/DXGI";
        string ld = Load();
        return (ld != "" ? ld + "%" : "--") + "  --  --  --";
    }

    public string ReadVram() {
        if (luid == 0) return "";
        if (vendor == 0x10de) {
            long nv = NvidiaDriver.VramUsed(luid, pci);
            if (nv >= 0) return (nv / 1073741824.0).ToString("0.0") + " GB";
        }
        string seg = Sensors.Video();
        if (!string.IsNullOrEmpty(seg)) return seg;
        long pdh = IntelDriver.PdhGpuVram(luid, bytes < 536870912L);
        if (pdh >= 0) return (pdh / 1073741824.0).ToString("0.0") + " GB";
        return "";
    }

    public string Extra(int id) {
        if (backend == "AMD ADL") {
            string v = id == 0 ? AmdDriver.Val(2, " MHz") : id == 1 ? AmdDriver.Val(9, " °C") : id == 2 ? AmdDriver.Val(14, " RPM") : id == 4 ? AmdDriver.Val(21, " mV") : id == 6 ? AmdDriver.Val(15, "%") : "--";
            return v == "--" ? "" : v;
        }
        if (backend == "NVIDIA NVML") return NvidiaDriver.Extra(id);
        return IntelDriver.Extra(id);
    }

    public string Summary() {
        string p = string.IsNullOrEmpty(pci) ? "" : " • " + pci;
        return vendorName + " (" + backend + p + ")";
    }
}
