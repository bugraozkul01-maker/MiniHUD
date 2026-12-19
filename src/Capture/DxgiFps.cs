using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

static class DxgiFps {
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("dxgi.dll")] static extern int CreateDXGIFactory1(ref Guid guid, out IntPtr factory);
    [DllImport("d3d11.dll")] static extern int D3D11CreateDevice(IntPtr adapter, int driverType, IntPtr software, uint flags, IntPtr featureLevels, uint numLevels, uint sdkVersion, out IntPtr device, out int featureLevel, out IntPtr context);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int pid);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);

    delegate int EnumAdapters1(IntPtr self, uint index, out IntPtr adapter);
    delegate int EnumOutputs(IntPtr self, uint index, out IntPtr output);
    delegate int DuplicateOutput(IntPtr self, IntPtr device, out IntPtr duplication);
    delegate int AcquireNextFrame(IntPtr self, uint timeoutMs, IntPtr frameInfo, out IntPtr desktopResource);
    delegate int ReleaseFrame(IntPtr self);

    static T Method<T>(IntPtr obj, int slot) where T : class {
        return Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(Marshal.ReadIntPtr(obj), slot * IntPtr.Size), typeof(T)) as T;
    }

    static Thread worker;
    static volatile bool running;
    public static volatile bool Active;
    public static volatile string Status = "";
    static Action<double> onFrame;
    static Func<int, bool> isAllowedGame;
    static readonly double ticksToMs = 1000.0 / Stopwatch.Frequency;
    static readonly int ownPid = Process.GetCurrentProcess().Id;

    public static volatile bool GameFocused;

    static bool IsFullscreenGameForeground() {
        try {
            IntPtr hwnd = GetForegroundWindow();
            if (hwnd == IntPtr.Zero) { GameFocused = false; return false; }
            int pid;
            GetWindowThreadProcessId(hwnd, out pid);
            if (pid <= 4 || pid == ownPid) { GameFocused = false; return false; }
            if (!GameDetector.IsAllowedGameWindow(hwnd, pid)) { GameFocused = false; return false; }
            if (isAllowedGame != null && !isAllowedGame(pid)) { GameFocused = false; return false; }
            RECT r;
            if (!GetWindowRect(hwnd, out r)) { GameFocused = false; return false; }
            var scr = Screen.FromHandle(hwnd);
            Rectangle bounds = scr.Bounds;
            Rectangle work = scr.WorkingArea;
            int w = r.Right - r.Left, h = r.Bottom - r.Top;
            // Must cover full screen including taskbar (excludes maximized desktop/browser/PWA windows!)
            bool fullBounds = w >= bounds.Width && h >= bounds.Height && r.Left <= bounds.Left + 2 && r.Top <= bounds.Top + 2;
            bool notJustMaximized = bounds.Height == work.Height || h > work.Height + 4;
            GameFocused = fullBounds && notJustMaximized;
            return GameFocused;
        } catch {
            GameFocused = false;
            return false;
        }
    }

    public static void Start(Action<double> callback, Func<int, bool> gameFilter) {
        Stop();
        onFrame = callback;
        isAllowedGame = gameFilter;
        running = true;
        worker = new Thread(Loop) { IsBackground = true, Name = "MiniHUD DXGI FPS" };
        worker.Start();
    }

    static void Loop() {
        var factoryGuid = new Guid("770aae78-f26f-4dba-a829-253c83d1b387");
        var output1Guid = new Guid("00cddea8-939b-4b83-a340-a685226666cc");
        IntPtr infoPtr = Marshal.AllocHGlobal(64);
        byte[] zeros = new byte[64];

        try {
            while (running) {
                IntPtr factory = IntPtr.Zero, adapter = IntPtr.Zero, output = IntPtr.Zero, output1 = IntPtr.Zero;
                IntPtr device = IntPtr.Zero, context = IntPtr.Zero, dupl = IntPtr.Zero;
                try {
                    if (CreateDXGIFactory1(ref factoryGuid, out factory) != 0 || factory == IntPtr.Zero) {
                        Status = "DXGI fabrika açılamadı";
                        Thread.Sleep(1500);
                        continue;
                    }

                    for (uint ai = 0; ai < 16 && output == IntPtr.Zero; ai++) {
                        IntPtr cand;
                        if (Method<EnumAdapters1>(factory, 12)(factory, ai, out cand) != 0) break;
                        IntPtr out0;
                        if (Method<EnumOutputs>(cand, 7)(cand, 0, out out0) == 0 && out0 != IntPtr.Zero) {
                            adapter = cand;
                            output = out0;
                        } else {
                            Marshal.Release(cand);
                        }
                    }

                    if (adapter == IntPtr.Zero || output == IntPtr.Zero) {
                        Status = "DXGI ekran çıkışı bulunamadı";
                        Thread.Sleep(1500);
                        continue;
                    }

                    int fl;
                    if (D3D11CreateDevice(adapter, 0, IntPtr.Zero, 0, IntPtr.Zero, 0, 7, out device, out fl, out context) != 0 || device == IntPtr.Zero) {
                        Status = "DXGI cihaz açılamadı";
                        Thread.Sleep(1500);
                        continue;
                    }

                    if (Marshal.QueryInterface(output, ref output1Guid, out output1) != 0 || output1 == IntPtr.Zero) {
                        Status = "IDXGIOutput1 alınamadı";
                        Thread.Sleep(1500);
                        continue;
                    }

                    if (Method<DuplicateOutput>(output1, 22)(output1, device, out dupl) != 0 || dupl == IntPtr.Zero) {
                        Status = "DXGI sunum izleyicisi bekliyor";
                        Thread.Sleep(1000);
                        continue;
                    }

                    Active = true;
                    Status = "DXGI yedek aktif (tam ekran oyun bekleniyor)";
                    var acquire = Method<AcquireNextFrame>(dupl, 8);
                    var release = Method<ReleaseFrame>(dupl, 14);
                    long prevTime = 0;

                    while (running) {
                        Marshal.Copy(zeros, 0, infoPtr, 64);
                        IntPtr res = IntPtr.Zero;
                        int ahr = acquire(dupl, 120, infoPtr, out res);
                        if (ahr == 0) {
                            if (res != IntPtr.Zero) Marshal.Release(res);
                            long presentTime = Marshal.ReadInt64(infoPtr, 0);
                            int acc = Marshal.ReadInt32(infoPtr, 16);
                            release(dupl);

                            if (!IsFullscreenGameForeground()) {
                                prevTime = 0;
                                continue;
                            }

                            if (presentTime > 0 && acc > 0) {
                                if (prevTime > 0 && presentTime > prevTime) {
                                    double dt = (presentTime - prevTime) * ticksToMs / acc;
                                    if (dt >= 0.4 && dt <= 250.0 && onFrame != null) {
                                        int n = Math.Min(acc, 4);
                                        for (int k = 0; k < n; k++) onFrame(dt);
                                    }
                                }
                                prevTime = presentTime;
                            }
                        } else if (ahr == unchecked((int)0x887A0027)) {
                            continue;
                        } else {
                            break;
                        }
                    }
                } catch {
                    Thread.Sleep(800);
                } finally {
                    Active = false;
                    if (dupl != IntPtr.Zero) Marshal.Release(dupl);
                    if (output1 != IntPtr.Zero) Marshal.Release(output1);
                    if (output != IntPtr.Zero) Marshal.Release(output);
                    if (context != IntPtr.Zero) Marshal.Release(context);
                    if (device != IntPtr.Zero) Marshal.Release(device);
                    if (adapter != IntPtr.Zero) Marshal.Release(adapter);
                    if (factory != IntPtr.Zero) Marshal.Release(factory);
                }
                if (running) Thread.Sleep(400);
            }
        } finally {
            Active = false;
            Marshal.FreeHGlobal(infoPtr);
        }
    }

    public static void Stop() {
        running = false;
        Active = false;
        if (worker != null && worker.IsAlive) {
            try { worker.Join(400); } catch { }
        }
        worker = null;
    }
}
