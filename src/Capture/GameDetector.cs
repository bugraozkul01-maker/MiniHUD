using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

static class GameDetector {
    const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
    const uint PROCESS_QUERY_INFORMATION = 0x0400;
    const uint PROCESS_VM_READ = 0x0010;
    const uint LIST_MODULES_ALL = 0x03;

    delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll")] static extern bool GetExitCodeProcess(IntPtr handle, out uint code);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageNameW(IntPtr hProcess, uint flags, StringBuilder exeName, ref uint size);

    [DllImport("psapi.dll")] static extern bool EnumProcessModulesEx(IntPtr hProcess, [Out] IntPtr[] modules, uint cb, out uint needed, uint filterFlag);
    [DllImport("psapi.dll", CharSet = CharSet.Unicode)] static extern uint GetModuleBaseNameW(IntPtr hProcess, IntPtr hModule, StringBuilder baseName, uint size);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassNameW(IntPtr hwnd, StringBuilder className, int maxCount);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int pid);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumWindowsProc proc, IntPtr lParam);

    class Verdict {
        public string Name;
        public bool Allowed;
        public long Stamp;
    }

    static readonly object cacheLock = new object();
    static readonly Dictionary<int, Verdict> cache = new Dictionary<int, Verdict>();
    static readonly long cacheTtl = Stopwatch.Frequency * 8;

    static readonly HashSet<string> BlockedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
        // Windows shell & desktop
        "dwm.exe", "explorer.exe", "shellexperiencehost.exe", "startmenuexperiencehost.exe", "searchhost.exe",
        "searchapp.exe", "applicationframehost.exe", "textinputhost.exe", "lockapp.exe", "runtimebroker.exe",
        "systemsettings.exe", "taskmgr.exe", "rundll32.exe", "tabtip.exe", "snippingtool.exe", "screenclippinghost.exe",
        "notepad.exe", "mspaint.exe", "calc.exe", "calculatorapp.exe", "photos.exe", "phoneexperiencehost.exe",
        "widgetservice.exe", "widgets.exe", "gamebar.exe", "gamebarpresencewriter.exe", "crossdeviceresume.exe",
        "pickerhost.exe", "smartscreen.exe", "consent.exe", "dllhost.exe", "svchost.exe", "csrss.exe", "sihost.exe",
        // Browsers, PWAs & AI apps
        "chrome.exe", "chrome_proxy.exe", "msedge.exe", "msedge_proxy.exe", "msedgewebview2.exe", "pwahost.exe",
        "firefox.exe", "brave.exe", "opera.exe", "opera_gx.exe", "vivaldi.exe", "zen.exe", "arc.exe", "iexplore.exe",
        "comet.exe", "yandex.exe", "browser.exe", "waterfox.exe", "librewolf.exe", "floorp.exe", "thorium.exe",
        "chromium.exe", "helium.exe", "maxthon.exe", "duckduckgo.exe", "gemini.exe", "chatgpt.exe", "claude.exe",
        "copilot.exe", "perplexity.exe", "electron.exe", "webviewhost.exe",
        // Chat, productivity, media & creator apps
        "discord.exe", "discordptb.exe", "discordcanary.exe", "spotify.exe", "telegram.exe", "whatsapp.exe",
        "slack.exe", "teams.exe", "ms-teams.exe", "zoom.exe", "notion.exe", "obsidian.exe",
        "code.exe", "cursor.exe", "windsurf.exe", "devenv.exe", "rider64.exe", "idea64.exe", "pycharm64.exe",
        "notepad++.exe", "sublime_text.exe", "windowsterminal.exe", "powershell.exe", "pwsh.exe", "cmd.exe", "conhost.exe",
        "vlc.exe", "mpv.exe", "potplayermini64.exe", "potplayermini.exe", "mpc-hc64.exe", "mpc-be64.exe",
        "winword.exe", "excel.exe", "powerpnt.exe", "outlook.exe", "onenote.exe", "acrobat.exe", "acrord32.exe",
        "photoshop.exe", "afterfx.exe", "premiere.exe", "resolve.exe", "blender.exe", "gimp-2.10.exe", "krita.exe",
        "orca-slicer.exe", "bambu-studio.exe", "prusa-slicer.exe", "fusion360.exe",
        "obs64.exe", "obs32.exe", "streamlabs obs.exe", "sharex.exe", "powertoys.exe",
        // Hardware tools, overlays & RGB suites
        "radeonsoftware.exe", "amdrsserv.exe", "amdow.exe", "nvidia overlay.exe", "nvidia app.exe", "nvcontainer.exe",
        "msiafterburner.exe", "rtss.exe", "rtsshooksloader64.exe", "hwinfo64.exe", "librehardwaremonitor.exe",
        "openhardwaremonitor.exe", "cpuz.exe", "gpu-z.exe", "ryzenmaster.exe", "icue.exe", "lghub.exe", "razerappengine.exe",
        "armourycrate.exe", "presentmon-x64.exe", "presentmon.exe", "capframex.exe", "wallpaper32.exe", "wallpaper64.exe",
        // Game launchers (aligned with MangoHud blacklist)
        "steam.exe", "steamwebhelper.exe", "epicgameslauncher.exe", "epicwebhelper.exe",
        "eadesktop.exe", "ealauncher.exe", "ealaunchhelper.exe", "eacefsubprocess.exe",
        "origin.exe", "originthinsetupinternal.exe", "battle.net.exe", "bethesdanetlauncher.exe",
        "galaxyclient.exe", "uplaywebcore.exe", "upc.exe", "amazon games ui.exe",
        "redlauncher.exe", "redprelauncher.exe", "socialclubhelper.exe", "launcher.exe",
        "leagueclient.exe", "leagueclientuxrender.exe", "riotclientux.exe", "riotclientuxrender.exe",
        "ffxivlauncher.exe", "ffxivlauncher64.exe", "rsi launcher.exe", "starcitizen_launcher.exe",
        "marvelrivals_launcher.exe", "frostymodmanager.exe", "insurgencyeac.exe", "plutonium.exe",
        "gaijin_downloader.exe", "bpreport.exe", "crashreportclient.exe", "xboxpcapp.exe", "xboxpcappft.exe"
    };

    static readonly string[] BlockedPathFragments = new[] {
        @"\windows\",
        @"\google\chrome\",
        @"\microsoft\edge\",
        @"\microsoft\edgewebview\",
        @"\mozilla firefox\",
        @"\bravesoftware\",
        @"\opera software\",
        @"\vivaldi\",
        @"\yandexbrowser\",
        @"\perplexity\",
        @"\comet\",
        @"\discord\",
        @"\spotify\",
        @"\telegram desktop\",
        @"\microsoft vs code\",
        @"\cursor\",
        @"\amd\cnext\",
        @"\nvidia corporation\",
        @"\program files\windowsapps\microsoft.windows",
        @"\program files\windowsapps\microsoft.paint",
        @"\program files\windowsapps\microsoft.screensketch",
        @"\program files\windowsapps\microsoft.gamingapp",
        @"\program files\windowsapps\microsoft.xboxgamingoverlay",
        @"\program files\windowsapps\microsoft.yourphone",
        @"\program files\windowsapps\microsoft.copilot",
        @"\program files\windowsapps\microsoft.bing",
        @"\program files\windowsapps\microsoft.teams",
        @"\program files\windowsapps\microsoft.outlook",
        @"\program files\windowsapps\microsoft.office",
        @"\program files\windowsapps\microsoft.photos",
        @"\program files\windowsapps\microsoft.zune",
        @"\program files\windowsapps\microsoft.clipchamp",
        @"\program files\windowsapps\microsoft.desktopappinstaller",
        @"\program files\windowsapps\microsoft.windowsterminal",
        @"\program files\windowsapps\microsoft.store"
    };

    public static bool IsIgnoredName(string name) {
        if (string.IsNullOrWhiteSpace(name)) return true;
        string low = name.Trim().ToLowerInvariant();
        if (BlockedNames.Contains(low)) return true;
        if (low.StartsWith("minihud") || low.StartsWith("pid ")) return true;
        if (low.Contains("webhelper") || low.Contains("webview") || low.Contains("cefsubprocess") ||
            low.Contains("edgewebview") || low.Contains("crashreport") || low.Contains("crashhandler") ||
            low.Contains("chrome") || low.Contains("msedge") || low.Contains("pwahost")) return true;
        return false;
    }

    public static bool IsBlockedWindowClass(string cls) {
        if (string.IsNullOrEmpty(cls)) return false;
        // Every Chromium / Edge / Chrome / Brave / Opera / Vivaldi / Arc / Comet / Electron / Gemini PWA window!
        if (cls.StartsWith("Chrome_WidgetWin_", StringComparison.OrdinalIgnoreCase)) return true;
        if (cls.StartsWith("Mozilla", StringComparison.OrdinalIgnoreCase)) return true;
        if (cls.StartsWith("HwndWrapper[", StringComparison.OrdinalIgnoreCase)) return true;
        if (cls.Equals("Progman", StringComparison.OrdinalIgnoreCase) ||
            cls.Equals("WorkerW", StringComparison.OrdinalIgnoreCase) ||
            cls.Equals("Shell_TrayWnd", StringComparison.OrdinalIgnoreCase) ||
            cls.Equals("Shell_SecondaryTrayWnd", StringComparison.OrdinalIgnoreCase) ||
            cls.Equals("CabinetWClass", StringComparison.OrdinalIgnoreCase) ||
            cls.Equals("ExploreWClass", StringComparison.OrdinalIgnoreCase) ||
            cls.Equals("ApplicationFrameWindow", StringComparison.OrdinalIgnoreCase) ||
            cls.Equals("Windows.UI.Core.CoreWindow", StringComparison.OrdinalIgnoreCase) ||
            cls.Equals("CASCADIA_HOSTING_WINDOW_CLASS", StringComparison.OrdinalIgnoreCase) ||
            cls.Equals("ConsoleWindowClass", StringComparison.OrdinalIgnoreCase) ||
            cls.Equals("TaskManagerWindow", StringComparison.OrdinalIgnoreCase) ||
            cls.Equals("XamlExplorerHostIslandWindow", StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    public static string GetWindowClass(IntPtr hwnd) {
        if (hwnd == IntPtr.Zero) return "";
        var sb = new StringBuilder(128);
        int len = GetClassNameW(hwnd, sb, sb.Capacity);
        return len > 0 ? sb.ToString() : "";
    }

    public static string GetProcessImagePath(int pid) {
        if (pid <= 4) return "";
        IntPtr h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (h == IntPtr.Zero) return "";
        try {
            var sb = new StringBuilder(512);
            uint sz = (uint)sb.Capacity;
            return QueryFullProcessImageNameW(h, 0, sb, ref sz) ? sb.ToString() : "";
        } finally {
            CloseHandle(h);
        }
    }

    public static string ResolveProcessName(int pid) {
        string path = GetProcessImagePath(pid);
        if (!string.IsNullOrEmpty(path)) {
            try { return Path.GetFileName(path); } catch { }
        }
        try {
            using (var p = Process.GetProcessById(pid)) return p.ProcessName + ".exe";
        } catch {
            return "";
        }
    }

    public static bool IsProcessAlive(int pid) {
        if (pid <= 0) return false;
        IntPtr h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (h == IntPtr.Zero) return false;
        try {
            uint code;
            return GetExitCodeProcess(h, out code) && code == 259;
        } finally {
            CloseHandle(h);
        }
    }

    static bool HasBlockedUiModules(int pid) {
        // Anti-cheat games deny PROCESS_VM_READ -> returns false (never blocks protected games!)
        IntPtr h = OpenProcess(PROCESS_QUERY_INFORMATION | PROCESS_VM_READ, false, pid);
        if (h == IntPtr.Zero) return false;
        try {
            IntPtr[] mods = new IntPtr[512];
            uint needed;
            if (!EnumProcessModulesEx(h, mods, (uint)(mods.Length * IntPtr.Size), out needed, LIST_MODULES_ALL)) return false;
            int count = (int)Math.Min(mods.Length, needed / (uint)IntPtr.Size);

            bool hasAngleGles = false, hasAngleEgl = false;
            bool hasXamlOrWpf = false;
            bool hasGameApi = false;
            var sb = new StringBuilder(128);

            for (int i = 0; i < count; i++) {
                sb.Length = 0;
                if (GetModuleBaseNameW(h, mods[i], sb, (uint)sb.Capacity) == 0) continue;
                string m = sb.ToString().ToLowerInvariant();

                // Definitive browser / web-runtime engines
                if (m == "chrome.dll" || m == "msedge.dll" || m == "xul.dll" ||
                    m == "embeddedbrowserwebview.dll" || m == "webview2loader.dll" ||
                    m == "qt5webenginecore.dll" || m == "qt6webenginecore.dll") return true;

                if (m == "libglesv2.dll") hasAngleGles = true;
                else if (m == "libegl.dll") hasAngleEgl = true;
                else if (m == "wpfgfx_v0400.dll" || m == "wpfgfx_cor3.dll" ||
                         m == "windows.ui.xaml.dll" || m == "microsoft.ui.xaml.dll") hasXamlOrWpf = true;
                else if (m == "d3d12.dll" || m == "d3d12core.dll" || m == "vulkan-1.dll" ||
                         m == "d3d9.dll" || m == "d3d10.dll" || m == "opengl32.dll" ||
                         m == "unityplayer.dll" || m == "steam_api64.dll" || m == "steam_api.dll" ||
                         m == "xinput1_3.dll" || m == "xinput1_4.dll" || m == "xinput9_1_0.dll" ||
                         m == "amd_ags_x64.dll" || m == "nvngx_dlss.dll") hasGameApi = true;
            }

            if (hasAngleGles && hasAngleEgl && !hasGameApi) return true;
            if (hasXamlOrWpf && !hasGameApi) return true;
            return false;
        } catch {
            return false;
        } finally {
            CloseHandle(h);
        }
    }

    static bool HasBlockedVisibleWindow(int pid) {
        bool blocked = false;
        try {
            EnumWindows((hwnd, lParam) => {
                if (!IsWindowVisible(hwnd)) return true;
                int wpid;
                GetWindowThreadProcessId(hwnd, out wpid);
                if (wpid != pid) return true;
                if (IsBlockedWindowClass(GetWindowClass(hwnd))) {
                    blocked = true;
                    return false;
                }
                return true;
            }, IntPtr.Zero);
        } catch { }
        return blocked;
    }

    public static bool IsAllowedGameWindow(IntPtr hwnd, int pid) {
        if (hwnd == IntPtr.Zero || pid <= 4) return false;
        if (IsBlockedWindowClass(GetWindowClass(hwnd))) return false;
        string name;
        return Classify(pid, "", out name);
    }

    public static bool Classify(int pid, string hintName, out string resolvedName) {
        long now = Stopwatch.GetTimestamp();
        lock (cacheLock) {
            Verdict v;
            if (cache.TryGetValue(pid, out v) && (now - v.Stamp) < cacheTtl) {
                resolvedName = v.Name;
                return v.Allowed;
            }
        }

        string path = GetProcessImagePath(pid);
        string name = "";
        if (!string.IsNullOrEmpty(path)) {
            try { name = Path.GetFileName(path); } catch { }
        }
        if (string.IsNullOrEmpty(name)) name = !string.IsNullOrEmpty(hintName) ? hintName : ResolveProcessName(pid);

        bool allowed = true;
        if (string.IsNullOrEmpty(name) || IsIgnoredName(name)) {
            allowed = false;
        } else if (!string.IsNullOrEmpty(path)) {
            string lowPath = path.ToLowerInvariant();
            for (int i = 0; i < BlockedPathFragments.Length; i++) {
                if (lowPath.Contains(BlockedPathFragments[i])) {
                    allowed = false;
                    break;
                }
            }
        }

        if (allowed && HasBlockedVisibleWindow(pid)) allowed = false;
        if (allowed && HasBlockedUiModules(pid)) allowed = false;

        lock (cacheLock) {
            if (cache.Count > 256) cache.Clear();
            cache[pid] = new Verdict { Name = name, Allowed = allowed, Stamp = now };
        }
        resolvedName = name;
        return allowed;
    }

    public static void Invalidate(int pid) {
        lock (cacheLock) cache.Remove(pid);
    }
}
