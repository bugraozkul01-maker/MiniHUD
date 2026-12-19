using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;

static class Sensors {
    [DllImport("gdi32.dll")] static extern int D3DKMTQueryStatistics([In, Out] byte[] b);

    static long Segment(long id) {
        byte[] b = new byte[8192];
        BitConverter.GetBytes(id).CopyTo(b, 4);
        b[0] = 3;
        if (D3DKMTQueryStatistics(b) != 0 || BitConverter.ToInt32(b, 64) != 0) return -1;
        long limit = BitConverter.ToInt64(b, 24), used = BitConverter.ToInt64(b, 40);
        return limit > 0 && Cards.current.bytes > 0 && limit <= Cards.current.bytes + 67108864 && used >= 0 && used <= limit ? used : -1;
    }

    public static string Video() {
        long luid = Cards.current.luid;
        if (luid == 0) return "";
        long v = Segment(luid);
        return v < 0 ? "" : (v / 1073741824.0).ToString("0.0") + " GB";
    }

    public static readonly bool admin = new System.Security.Principal.WindowsPrincipal(
        System.Security.Principal.WindowsIdentity.GetCurrent()).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
    public static readonly string[] names = { "Ryzen Master", "LibreHardwareMonitor", "OpenHardwareMonitor" };
    public static readonly string[] state = { "Hazırlanıyor", "Hazırlanıyor", "Hazırlanıyor" };
    public static readonly string[] reads = { "", "", "" };
    public static int source, frequency;
    public static volatile string temp = "", power = "", active = "";
    static DateTime nextWmi;
    static int wmiBusy, forceWmi;

    static volatile string wmiTemp = "", wmiPower = "", wmiOrigin = "";

    static readonly string cli = @"C:\Program Files\AMD\RyzenMasterSDK\AMDRyzenMasterCLI\bin-prebuilt\AMDRyzenMasterCLI.exe";

    public static void Scan() {
        Interlocked.Exchange(ref forceWmi, 1);
        Poll();
    }

    public static string Worker(int id) {
        double ct = 0, cw = 0;
        double gl = 0, gt = 0, gw = 0, gc = 0, gmc = 0, gmt = 0, gfr = 0, gfp = 0, gv = 0;
        using (var q = new ManagementObjectSearcher(@"root\" + names[id], "SELECT Name,Value,SensorType,Identifier FROM Sensor")) {
            foreach (ManagementObject item in q.Get()) {
                if (item["Value"] == null) continue;
                string name = (item["Name"] as string) ?? "";
                string key = ((item["Identifier"] as string) ?? "").ToLowerInvariant();
                string stype = (item["SensorType"] as string) ?? "";
                double value;
                try { value = Convert.ToDouble(item["Value"], CultureInfo.InvariantCulture); } catch { continue; }
                if (double.IsNaN(value) || double.IsInfinity(value)) continue;

                if (key.Contains("cpu")) {
                    if (stype == "Temperature" && (name == "CPU Package" || name.Contains("Tctl/Tdie") || name == "Core Max" || (ct == 0 && name.Contains("Package")))) ct = value;
                    if (stype == "Power" && (name == "CPU Package" || name == "Package" || name.Contains("PPT"))) cw = value;
                } else if (key.Contains("gpu")) {
                    if (stype == "Load" && (name == "GPU Core" || name == "D3D 3D" || gl == 0)) gl = value;
                    if (stype == "Temperature" && (name == "GPU Core" || name == "GPU Package" || gt == 0) && !name.Contains("Hot Spot") && !name.Contains("Memory")) gt = value;
                    if (stype == "Temperature" && name.Contains("Memory")) gmt = value;
                    if (stype == "Power" && (name == "GPU Package" || name == "GPU Power" || gw == 0)) gw = value;
                    if (stype == "Clock" && (name == "GPU Core" || gc == 0) && !name.Contains("Memory")) gc = value;
                    if (stype == "Clock" && name.Contains("Memory")) gmc = value;
                    if (stype == "Fan" && gfr == 0) gfr = value;
                    if (stype == "Control" && gfp == 0) gfp = value;
                    if (stype == "Voltage" && gv == 0) gv = value < 10 ? value * 1000 : value;
                }
            }
        }
        return string.Format(CultureInfo.InvariantCulture,
            "GetCurrentTemperature ... {0} Celsius\n PPT Current Value : {1} W\nGPU_LOAD:{2}\nGPU_TEMP:{3}\nGPU_POWER:{4}\nGPU_CLOCK:{5}\nGPU_MCLOCK:{6}\nGPU_MTEMP:{7}\nGPU_FRPM:{8}\nGPU_FPCT:{9}\nGPU_VOLT:{10}",
            ct, cw, gl, gt, gw, gc, gmc, gmt, gfr, gfp, gv);
    }

    static double Num(string v) {
        double n;
        return double.TryParse(v.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out n) ? n : 0;
    }

    static double Extract(string s, string pattern) {
        return Num(Regex.Match(s, pattern, RegexOptions.IgnoreCase).Groups[1].Value);
    }

    static string CleanInt(double v, double min, double max) {
        return v > min && v < max ? Math.Round(v).ToString(CultureInfo.InvariantCulture) : "";
    }

    public static string Parse(string s, out string t, out string w, out int f) {
        double a = Extract(s, @"GetCurrentTemperature[.\s:]+([\d.,]+)\s*Celsius");
        double b = Extract(s, @"PPT Current Value\s*:\s*([\d.,]+)\s*W");
        t = a > 0 && a < 130 ? Math.Round(a).ToString(CultureInfo.InvariantCulture) : "";
        w = b > 0 && b < 600 ? Math.Round(b).ToString(CultureInfo.InvariantCulture) : "";
        var values = Regex.Matches(s, @"GetCurrentFrequency Core\s*:\s*\d+\s+\.+\s+([\d.,]+)\s*MHz")
            .Cast<Match>().Select(x => Num(x.Groups[1].Value)).Where(x => x > 0 && x < 8000).ToArray();
        f = values.Length > 0 ? (int)Math.Round(values.Average()) : 0;
        return ((t != "" ? t + " °C  " : "") + (w != "" ? w + " W" : "")).Trim();
    }

    static void ParseGpu(string s, string provider) {
        if (!s.Contains("GPU_TEMP:")) return;
        string gl = CleanInt(Extract(s, @"GPU_LOAD:([\d.,]+)"), -0.1, 100.5);
        string gt = CleanInt(Extract(s, @"GPU_TEMP:([\d.,]+)"), 0, 140);
        string gw = CleanInt(Extract(s, @"GPU_POWER:([\d.,]+)"), 0, 1200);
        string gc = CleanInt(Extract(s, @"GPU_CLOCK:([\d.,]+)"), 0, 10000);
        if (gt == "" && gw == "" && gc == "") return;
        IntelDriver.wmiLoad = gl;
        IntelDriver.wmiTemp = gt;
        IntelDriver.wmiPower = gw;
        IntelDriver.wmiClock = gc;
        IntelDriver.wmiMemClock = CleanInt(Extract(s, @"GPU_MCLOCK:([\d.,]+)"), 0, 30000);
        IntelDriver.wmiMemTemp = CleanInt(Extract(s, @"GPU_MTEMP:([\d.,]+)"), 0, 140);
        IntelDriver.wmiFanRpm = CleanInt(Extract(s, @"GPU_FRPM:([\d.,]+)"), 0, 15000);
        IntelDriver.wmiFanPct = CleanInt(Extract(s, @"GPU_FPCT:([\d.,]+)"), -0.1, 100.5);
        IntelDriver.wmiVolt = CleanInt(Extract(s, @"GPU_VOLT:([\d.,]+)"), 0, 5000);
        IntelDriver.wmiProvider = provider;
    }

    static string ReadProcess(int id) {
        if (id == 0 && !File.Exists(cli)) return "SDK";
        if (id == 0 && !admin) return "Admin";
        var psi = new ProcessStartInfo(id == 0 ? cli : System.Windows.Forms.Application.ExecutablePath, id == 0 ? "--api GetPMTableData" : "/sensor " + id) {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true
        };
        psi.WorkingDirectory = Path.GetDirectoryName(psi.FileName);
        using (var p = Process.Start(psi)) {
            if (p == null) return "";
            var data = p.StandardOutput.ReadToEndAsync();
            if (!p.WaitForExit(id == 0 ? 6500 : 2400)) {
                try { p.Kill(); } catch { }
                return "";
            }
            if (!data.Wait(300)) return "";
            return data.Result.Trim();
        }
    }

    static void AddOrigin(ref string acc, string label) {
        if (string.IsNullOrEmpty(label)) return;
        if (acc.IndexOf(label, StringComparison.OrdinalIgnoreCase) >= 0) return;
        acc = string.IsNullOrEmpty(acc) ? label : (acc + " + " + label);
    }

    public static void Poll() {
        // 1. Fast zero-process native & shared-memory polling (runs every Sample() tick)
        string fastT = "", fastW = "", fastSrc = "";

        double pioT, pioW;
        if (PawnIoCpu.Read(out pioT, out pioW)) {
            if (pioT > 0) { fastT = Math.Round(pioT).ToString(CultureInfo.InvariantCulture); AddOrigin(ref fastSrc, "PawnIO"); }
            if (pioW > 0) { fastW = Math.Round(pioW).ToString(CultureInfo.InvariantCulture); AddOrigin(ref fastSrc, "PawnIO"); }
        }

        SharedSensors.Snapshot sh;
        if (SharedSensors.Read(out sh)) {
            if (fastT == "" && sh.HasCpuTemp) { fastT = Math.Round(sh.CpuTemp).ToString(CultureInfo.InvariantCulture); AddOrigin(ref fastSrc, sh.Source); }
            if (fastW == "" && sh.HasCpuPower) { fastW = Math.Round(sh.CpuPower).ToString(CultureInfo.InvariantCulture); AddOrigin(ref fastSrc, sh.Source); }
            if (sh.HasGpuData) {
                if (sh.GpuLoad >= 0) IntelDriver.wmiLoad = Math.Round(sh.GpuLoad).ToString(CultureInfo.InvariantCulture);
                if (sh.GpuTemp > 0) IntelDriver.wmiTemp = Math.Round(sh.GpuTemp).ToString(CultureInfo.InvariantCulture);
                if (sh.GpuPower > 0) IntelDriver.wmiPower = Math.Round(sh.GpuPower).ToString(CultureInfo.InvariantCulture);
                if (sh.GpuClock > 0) IntelDriver.wmiClock = Math.Round(sh.GpuClock).ToString(CultureInfo.InvariantCulture);
                IntelDriver.wmiProvider = sh.Source;
            }
        }

        if (fastW == "") {
            double emiW;
            if (WindowsEmi.ReadCpuWatts(out emiW)) {
                fastW = Math.Round(emiW).ToString(CultureInfo.InvariantCulture);
                AddOrigin(ref fastSrc, "Windows EMI");
            }
        }

        // Merge with cached background WMI/CLI results
        string finalT = fastT != "" ? fastT : wmiTemp;
        string finalW = fastW != "" ? fastW : wmiPower;
        string finalSrc = fastSrc;
        if ((fastT == "" && wmiTemp != "") || (fastW == "" && wmiPower != "")) AddOrigin(ref finalSrc, wmiOrigin);

        temp = finalT;
        power = finalW;
        active = finalSrc;

        // 2. Only poll slow WMI/CLI workers in background if temp or power is still missing (or forced scan)
        bool needSlow = (fastT == "" || fastW == "");
        if (!needSlow && forceWmi == 0) return;
        if ((forceWmi == 0 && DateTime.UtcNow < nextWmi) || Interlocked.Exchange(ref wmiBusy, 1) != 0) return;

        bool full = Interlocked.Exchange(ref forceWmi, 0) == 1;
        int choice = source;
        ThreadPool.QueueUserWorkItem(delegate {
            string T = "", W = "", origin = "";
            int F = 0;
            try {
                for (int i = 0; i < 3; i++) {
                    bool use = choice == 0 || choice == i + 1;
                    if (!full && (!use || (T != "" && W != ""))) continue;
                    reads[i] = "";
                    try {
                        string s = ReadProcess(i), t, w;
                        int f;
                        reads[i] = Parse(s, out t, out w, out f);
                        if (i > 0) ParseGpu(s, names[i]);
                        if (use) {
                            if (F == 0) F = f;
                            if ((T == "" && t != "") || (W == "" && w != "")) AddOrigin(ref origin, names[i]);
                            if (T == "") T = t;
                            if (W == "") W = w;
                        }
                    } catch { }
                }
            } finally {
                wmiTemp = T;
                wmiPower = W;
                wmiOrigin = origin;
                if (F > 0) frequency = F;
                nextWmi = DateTime.UtcNow.AddSeconds(T != "" || W != "" || IntelDriver.wmiTemp != "" ? 2 : 30);
                Interlocked.Exchange(ref wmiBusy, 0);
            }
        });
    }

    public static void Close() {
        PawnIoCpu.Close();
        WindowsEmi.Close();
    }
}
