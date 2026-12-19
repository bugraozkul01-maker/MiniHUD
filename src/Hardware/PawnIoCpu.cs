using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

static class PawnIoCpu {
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr LoadLibraryExW(string file, IntPtr reserved, uint flags);
    [DllImport("kernel32.dll", CharSet = CharSet.Ansi, ExactSpelling = true)] static extern IntPtr GetProcAddress(IntPtr lib, string name);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FnOpen(out IntPtr handle);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FnLoad(IntPtr handle, byte[] blob, UIntPtr size);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FnExecute(IntPtr handle, [MarshalAs(UnmanagedType.LPStr)] string name, ulong[] inBuf, UIntPtr inCount, ulong[] outBuf, UIntPtr outCount, out UIntPtr returnCount);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FnClose(IntPtr handle);

    static readonly object sync = new object();
    static bool tried, ready, isAmd, isIntel;
    static IntPtr lib, handle;
    static FnOpen fnOpen;
    static FnLoad fnLoad;
    static FnExecute fnExec;
    static FnClose fnClose;

    static double raplUnit;
    static uint lastEnergy;
    static long lastEnergyTick;
    static double lastWatts = -1;
    static int intelTjMax = 100;

    public static volatile bool Installed;
    public static volatile bool ModuleLoaded;
    public static volatile string Diagnostic = "";

    static T Proc<T>(string name) where T : class {
        IntPtr p = GetProcAddress(lib, name);
        return p == IntPtr.Zero ? null : Marshal.GetDelegateForFunctionPointer(p, typeof(T)) as T;
    }

    static void DetectCpuVendor() {
        try {
            string v = (Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0", "VendorIdentifier", "") as string) ?? "";
            isAmd = v.IndexOf("AMD", StringComparison.OrdinalIgnoreCase) >= 0;
            isIntel = v.IndexOf("Intel", StringComparison.OrdinalIgnoreCase) >= 0;
        } catch { }
    }

    static string FindDll() {
        string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        string exeDir = Path.GetDirectoryName(Application.ExecutablePath) ?? "";
        string[] paths = new[] {
            Path.Combine(pf, @"PawnIO\PawnIOLib.dll"),
            Path.Combine(Environment.SystemDirectory, "PawnIOLib.dll"),
            Path.Combine(exeDir, "PawnIOLib.dll")
        };
        for (int i = 0; i < paths.Length; i++) {
            if (File.Exists(paths[i])) return paths[i];
        }
        return "";
    }

    static string FindModuleFile(string fileName) {
        string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        string local = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiniHUD", "modules");
        string exeDir = Path.GetDirectoryName(Application.ExecutablePath) ?? "";
        string[] paths = new[] {
            Path.Combine(exeDir, "modules", fileName),
            Path.Combine(exeDir, fileName),
            Path.Combine(local, fileName),
            Path.Combine(pf, "PawnIO", "modules", fileName),
            Path.Combine(pf, "PawnIO", fileName)
        };
        for (int i = 0; i < paths.Length; i++) {
            if (File.Exists(paths[i])) return paths[i];
        }
        return "";
    }

    static bool Exec1(string fn, ulong arg, out ulong result) {
        result = 0;
        if (!ready || handle == IntPtr.Zero) return false;
        ulong[] inp = new[] { arg };
        ulong[] outp = new ulong[1];
        UIntPtr ret;
        int hr = fnExec(handle, fn, inp, (UIntPtr)1, outp, (UIntPtr)1, out ret);
        if (hr != 0 || ret.ToUInt64() < 1) return false;
        result = outp[0];
        return true;
    }

    static bool Init() {
        if (tried) return ready;
        tried = true;
        DetectCpuVendor();
        if (!isAmd && !isIntel) {
            Diagnostic = "CPU vendor unknown";
            return false;
        }

        string dllPath = FindDll();
        if (string.IsNullOrEmpty(dllPath)) {
            Diagnostic = "PawnIO not installed";
            return false;
        }
        Installed = true;

        lib = LoadLibraryExW(dllPath, IntPtr.Zero, 0);
        if (lib == IntPtr.Zero) {
            Diagnostic = "PawnIOLib load failed";
            return false;
        }

        fnOpen = Proc<FnOpen>("pawnio_open");
        fnLoad = Proc<FnLoad>("pawnio_load");
        fnExec = Proc<FnExecute>("pawnio_execute");
        fnClose = Proc<FnClose>("pawnio_close");
        if (fnOpen == null || fnLoad == null || fnExec == null || fnClose == null) {
            Diagnostic = "PawnIOLib ABI mismatch";
            return false;
        }

        string modName = isAmd ? "AMDFamily17.bin" : "IntelMSR.bin";
        string modPath = FindModuleFile(modName);
        if (string.IsNullOrEmpty(modPath)) {
            Diagnostic = "PawnIO installed, missing " + modName;
            return false;
        }

        if (fnOpen(out handle) != 0 || handle == IntPtr.Zero) {
            handle = IntPtr.Zero;
            Diagnostic = "PawnIO open failed";
            return false;
        }

        byte[] blob = File.ReadAllBytes(modPath);
        if (fnLoad(handle, blob, (UIntPtr)blob.Length) != 0) {
            fnClose(handle);
            handle = IntPtr.Zero;
            Diagnostic = "PawnIO module rejected";
            return false;
        }

        ready = true;
        ModuleLoaded = true;
        Diagnostic = "PawnIO active (" + (isAmd ? "AMD" : "Intel") + ")";

        // Cache RAPL energy unit & Intel TjMax
        ulong unitRaw;
        uint unitMsr = isAmd ? 0xC0010299u : 0x606u;
        if (Exec1("ioctl_read_msr", unitMsr, out unitRaw)) {
            int esu = (int)((unitRaw >> 8) & 0x1F);
            if (esu > 0 && esu < 32) raplUnit = Math.Pow(0.5, esu);
        }
        if (isIntel) {
            ulong tjRaw;
            if (Exec1("ioctl_read_msr", 0x1A2u, out tjRaw)) {
                int tj = (int)((tjRaw >> 16) & 0xFF);
                if (tj >= 60 && tj <= 125) intelTjMax = tj;
            }
        }
        return true;
    }

    public static bool Read(out double tempC, out double watts) {
        tempC = -1;
        watts = -1;
        lock (sync) {
            if (!Init()) return false;
            try {
                if (isAmd) {
                    ulong raw;
                    if (Exec1("ioctl_read_smn", 0x00059800UL, out raw)) {
                        double t = ((raw >> 21) & 0x7FFUL) * 0.125;
                        if ((raw & 0x80000UL) != 0) t -= 49.0;
                        if (t > 5.0 && t < 130.0) tempC = t;
                    }
                } else if (isIntel) {
                    ulong raw;
                    if (Exec1("ioctl_read_msr", 0x1B1UL, out raw) && (raw & (1UL << 31)) != 0) {
                        double t = intelTjMax - (int)((raw >> 16) & 0x7FUL);
                        if (t > 5.0 && t < 130.0) tempC = t;
                    } else if (Exec1("ioctl_read_msr", 0x19CUL, out raw) && (raw & (1UL << 31)) != 0) {
                        double t = intelTjMax - (int)((raw >> 16) & 0x7FUL);
                        if (t > 5.0 && t < 130.0) tempC = t;
                    }
                }

                if (raplUnit > 0) {
                    ulong eRaw;
                    uint energyMsr = isAmd ? 0xC001029Bu : 0x611u;
                    if (Exec1("ioctl_read_msr", energyMsr, out eRaw)) {
                        uint cur = unchecked((uint)(eRaw & 0xFFFFFFFFUL));
                        long now = Stopwatch.GetTimestamp();
                        if (lastEnergyTick > 0) {
                            double sec = (now - lastEnergyTick) / (double)Stopwatch.Frequency;
                            if (sec >= 0.15) {
                                uint delta = unchecked(cur - lastEnergy);
                                double w = (delta * raplUnit) / sec;
                                if (w > 0.5 && w < 600.0) lastWatts = w;
                                lastEnergy = cur;
                                lastEnergyTick = now;
                            }
                        } else {
                            lastEnergy = cur;
                            lastEnergyTick = now;
                        }
                        if (lastWatts > 0) watts = lastWatts;
                    }
                }

                return tempC > 0 || watts > 0;
            } catch {
                return false;
            }
        }
    }

    public static void Close() {
        lock (sync) {
            if (handle != IntPtr.Zero && fnClose != null) {
                try { fnClose(handle); } catch { }
                handle = IntPtr.Zero;
            }
            ready = false;
            ModuleLoaded = false;
            lastWatts = -1;
            lastEnergyTick = 0;
        }
    }
}
