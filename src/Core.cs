using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

partial class Hud : Form {
    [DllImport("user32")] static extern bool SetProcessDPIAware();
    [DllImport("user32")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32")] static extern uint GetWindowThreadProcessId(IntPtr w, out int id);
    [DllImport("user32")] static extern bool RegisterHotKey(IntPtr w, int id, int mod, int key);
    [DllImport("user32")] static extern bool UnregisterHotKey(IntPtr w, int id);
    [DllImport("kernel32")] static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
    [DllImport("kernel32")] static extern bool GlobalMemoryStatusEx([In, Out] long[] data);
    [DllImport("powrprof")] static extern uint CallNtPowerInformation(int level, IntPtr a, int b, [Out] int[] data, int len);

    protected override bool ShowWithoutActivation { get { return true; } }
    protected override CreateParams CreateParams {
        get {
            var c = base.CreateParams;
            c.ExStyle |= 0x80800A0; // WS_EX_NOACTIVATE | WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW
            return c;
        }
    }

    string vram = "", gpu = "--", cpu = "--", ram = "--", status = L.T("st_waiting_frames");
    volatile int target;
    long idleTime, totalTime;
    int lastPaintedFrameCount = -1;

    readonly Timer timer = new Timer();
    readonly NotifyIcon tray = new NotifyIcon();
    readonly Font hint = new Font("Segoe UI", 13, GraphicsUnit.Pixel);
    readonly Pen graphPen = new Pen(Color.FromArgb(74, 222, 128), 1.5f);
    readonly Queue<double> frames = new Queue<double>();
    readonly Stopwatch age = new Stopwatch();
    readonly Stopwatch clock = Stopwatch.StartNew();

    int pidcol = -1, mscol = -1, swapcol = -1, corner = 0;
    string chain;
    bool test;
    bool wide = true;

    static Icon cachedIcon;
    static string hudFontFamily;

    static Icon AppIcon() {
        if (cachedIcon != null) return cachedIcon;
        try { cachedIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
        if (cachedIcon == null) cachedIcon = SystemIcons.Application;
        return cachedIcon;
    }

    static string ResolveHudFont() {
        if (hudFontFamily != null) return hudFontFamily;
        string[] preferred = new[] { "Cascadia Mono", "Consolas" };
        using (var installed = new System.Drawing.Text.InstalledFontCollection()) {
            foreach (string name in preferred) {
                if (installed.Families.Any(f => string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase))) {
                    hudFontFamily = name;
                    return hudFontFamily;
                }
            }
        }
        hudFontFamily = FontFamily.GenericMonospace.Name;
        return hudFontFamily;
    }

    static Font MakeHudFont(int px) {
        string fam = ResolveHudFont();
        try {
            return new Font(fam, px, FontStyle.Bold, GraphicsUnit.Pixel);
        } catch {
            return new Font(FontFamily.GenericMonospace, px, FontStyle.Bold, GraphicsUnit.Pixel);
        }
    }

    void StartCapture() {
        blocked = false;
        usingDxgiFallback = false;
        if (EtwFps.Start((id, name, ms, swap) => FeedFrame(id, name, ms, swap))) {
            status = EtwFps.Status;
            return;
        }
        blocked = EtwFps.AccessDenied;
        status = EtwFps.Status;
        // Zero-permission fallback when ETW is unavailable (strictly fullscreen non-blacklisted games)
        DxgiFps.Start(FeedDxgiFrame, IsPidAllowed);
    }

    void StopCapture() {
        DxgiFps.Stop();
        EtwFps.Stop();
    }

    void RestartCapture() {
        StopCapture();
        StartCapture();
        Live();
    }

    void GrantEtwPermission() {
        string userSid = "";
        try { userSid = System.Security.Principal.WindowsIdentity.GetCurrent().User.Value; } catch { }
        string member = string.IsNullOrEmpty(userSid) ? Environment.UserName : userSid;
        string ps = "try { Add-LocalGroupMember -SID 'S-1-5-32-559' -Member '" + member + "' -ErrorAction Stop; exit 0 } catch { if ($_.Exception.Message -match 'already|zaten|1378' -or $_.FullyQualifiedErrorId -match 'MemberExists') { exit 0 } else { exit 1 } }";
        string enc = Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(ps));
        try {
            var psi = new ProcessStartInfo("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -EncodedCommand " + enc) {
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden
            };
            using (var p = Process.Start(psi)) {
                if (p != null) p.WaitForExit(15000);
                if (p != null && p.ExitCode == 0) {
                    var ans = MessageBox.Show(
                        panel,
                        L.Fmt("etw_ok_msg", Environment.UserName),
                        L.T("etw_ok_title"),
                        MessageBoxButtons.YesNo,
                        MessageBoxIcon.Information);
                    if (ans == DialogResult.Yes) RelaunchAdmin();
                    return;
                }
            }
        } catch { }

        string manual = "Add-LocalGroupMember -SID 'S-1-5-32-559' -Member '" + member + "'";
        try { Clipboard.SetText(manual); } catch { }
        MessageBox.Show(
            panel,
            L.Fmt("etw_manual_msg", manual),
            L.T("etw_manual_title"),
            MessageBoxButtons.OK,
            MessageBoxIcon.Information);
    }

    void RelaunchAdmin() {
        try {
            var psi = new ProcessStartInfo(Application.ExecutablePath, "/relaunch") {
                UseShellExecute = true,
                Verb = "runas"
            };
            Process.Start(psi);
            Hide();
            if (panel != null && !panel.IsDisposed) panel.Hide();
            Close();
        } catch { }
    }

    void Sample() {
        long i, k, u;
        GetSystemTimes(out i, out k, out u);
        if (totalTime > 0 && k + u > totalTime) {
            long dTotal = (k + u) - totalTime;
            long dIdle = i - idleTime;
            long pct = Math.Max(0, Math.Min(100, 100 - 100 * dIdle / dTotal));
            cpu = pct + "%";
        }
        totalTime = k + u;
        idleTime = i;

        int cpuCount = Math.Max(1, Environment.ProcessorCount);
        int[] f = new int[cpuCount * 6];
        double avgBase = 0, maxBase = 0;
        int ntAvg = 0, ntPeak = 0;
        if (CallNtPowerInformation(11, IntPtr.Zero, 0, f, f.Length * 4) == 0) {
            long sumBase = 0, sumCur = 0;
            for (int j = 0; j < cpuCount; j++) {
                int bMhz = f[j * 6 + 1]; // MaxMhz (nominal base frequency)
                int cMhz = f[j * 6 + 2]; // CurrentMhz (often capped at base on modern CPUs)
                if (bMhz > maxBase) maxBase = bMhz;
                if (cMhz > ntPeak) ntPeak = cMhz;
                sumBase += bMhz;
                sumCur += cMhz;
            }
            avgBase = sumBase / (double)cpuCount;
            ntAvg = (int)Math.Round(sumCur / (double)cpuCount);
        }
        int pdhAvg, pdhPeak;
        if (CpuClock.Read(avgBase, maxBase, out pdhAvg, out pdhPeak)) {
            clockMHz = pdhAvg;
            peak = pdhPeak;
        } else {
            clockMHz = Sensors.frequency > 0 ? Sensors.frequency : ntAvg;
            peak = ntPeak > 0 ? ntPeak : clockMHz;
        }

        try { vram = Cards.current.ReadVram(); } catch { }
        Sensors.Poll();

        long[] m = new long[8];
        m[0] = 64;
        if (GlobalMemoryStatusEx(m)) {
            totalRam = m[1];
            freeRam = m[2];
            ram = ((m[1] - m[2]) / 1073741824.0).ToString("0.0") + " GB";
        }
        try { gpu = Cards.current.Read(); } catch { gpu = "--"; }
    }

    void Toggle() {
        userHidden = !userHidden;
        SyncVisibility();
        if (cube != null) cube.dirty = true;
        Live();
    }

    void MoveHud() {
        corner = (corner + 1) % 6;
        Changed();
    }

    void RebuildTrayMenu() {
        if (test) return;
        var old = tray.ContextMenu;
        tray.ContextMenu = new ContextMenu(new[] {
            new MenuItem(L.T("tray_settings"), (o, e) => Settings()),
            new MenuItem(L.T("tray_toggle"), (o, e) => Toggle()),
            new MenuItem(L.T("tray_corner"), (o, e) => MoveHud()),
            new MenuItem(L.T("tray_layout"), (o, e) => LayoutSwitch()),
            new MenuItem(L.T("tray_exit"), (o, e) => Close())
        });
        if (old != null) old.Dispose();
    }

    protected override void WndProc(ref Message m) {
        if (m.Msg == 0x312) {
            switch (m.WParam.ToInt32()) {
                case 1: Toggle(); break;
                case 2: MoveHud(); break;
                case 4: LayoutSwitch(); break;
                case 5: Settings(); break;
                case 3: Close(); break;
            }
            return;
        }
        if (m.Msg == 0x7E) {
            DisplayInfo.Invalidate();
        }
        base.WndProc(ref m);
    }

    public Hud(bool probe) {
        test = probe;
        Text = "MiniHUD";
        Icon = AppIcon();
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        DoubleBuffered = true;
        BackColor = Color.FromArgb(17, 20, 24);
        Opacity = 0;
        ClientSize = new Size(500, 48);

        Cards.Find();
        ReadSlot();
        Restore();
        Pref(false);
        try { AmdDriver.Init(); } catch { }
        Sensors.Scan();
        Sample();
        RefreshHud();

        if (!test) {
            tray.Icon = AppIcon();
            tray.Text = "MiniHUD | Ctrl+Alt+M";
            RebuildTrayMenu();
            tray.DoubleClick += (o, e) => Settings();
            tray.Visible = true;

            RegisterHotKey(Handle, 1, 0x4003, 72); // H
            RegisterHotKey(Handle, 2, 0x4003, 75); // K
            RegisterHotKey(Handle, 3, 0x4003, 81); // Q
            RegisterHotKey(Handle, 4, 0x4003, 86); // V
            RegisterHotKey(Handle, 5, 0x4003, 77); // M
            StartCapture();
        }

        timer.Interval = 100;
        timer.Tick += (o, e) => {
            int id;
            GetWindowThreadProcessId(GetForegroundWindow(), out id);
            foreground = id;
            if (!testing) CheckTargetAlive();
            if (clock.ElapsedMilliseconds >= period) {
                Sample();
                clock.Restart();
                RefreshHud();
            } else {
                SyncVisibility();
            }
            if (Visible && on[13] && age.IsRunning && age.ElapsedMilliseconds < 2000) {
                int curCount = accepted;
                if (curCount != lastPaintedFrameCount) {
                    lastPaintedFrameCount = curCount;
                    Invalidate();
                }
            }
        };
        timer.Start();
    }

    protected override void OnFormClosed(FormClosedEventArgs e) {
        Save();
        if (cube != null && !cube.IsDisposed) cube.Close();
        if (panel != null && !panel.IsDisposed) {
            CloseInline(false);
            panel.Dispose();
        }
        timer.Stop();
        timer.Dispose();
        tray.Visible = false;
        tray.Dispose();
        for (int i = 1; i <= 5; i++) UnregisterHotKey(Handle, i);

        StopCapture();
        Sensors.Close();
        CpuClock.Close();
        IntelDriver.Close();
        NvidiaDriver.Close();
        AmdDriver.Close();

        if (Region != null) { Region.Dispose(); Region = null; }
        if (large != null) { large.Dispose(); large = null; }
        if (mini != null) { mini.Dispose(); mini = null; }
        hint.Dispose();
        graphPen.Dispose();
        DisposeUiFonts();
        FlagIcons.DisposeAll();
        base.OnFormClosed(e);
    }
}
