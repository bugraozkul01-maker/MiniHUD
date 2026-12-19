using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

partial class Cube {
    [DllImport("kernel32.dll")] static extern IntPtr CreateWaitableTimerExW(IntPtr attrs, IntPtr name, uint flags, uint access);
    [DllImport("kernel32.dll")] static extern bool SetWaitableTimer(IntPtr h, ref long due, int period, IntPtr callback, IntPtr arg, bool resume);
    [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr h, uint timeout);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [DllImport("user32.dll")] static extern bool PostMessageW(IntPtr hwnd, int msg, IntPtr w, IntPtr l);
    [DllImport(GL, ExactSpelling = true)] static extern IntPtr wglGetProcAddress(string name);

    delegate int Interval(int value);
    const int pulse = 0x8056;
    IntPtr window;
    volatile bool done, paused;
    int queued;
    volatile int revision;
    double hz;
    Thread scheduler;
    string display = "";
    int lastCount;
    long lastTick;
    public double actual;
    bool estimated;

    public string Rate { get { return hz.ToString("0.##") + " Hz" + (estimated ? L.T("cube_default_hz") : ""); } }
    public string Stats { get { return L.Fmt("cube_stats", Rate, hz.ToString("0.##"), actual > 0 ? actual.ToString("0.0") : "…"); } }

    void UpdateRate() {
        if (window == IntPtr.Zero || done || IsDisposed || !IsHandleCreated) return;
        try {
            string name = Screen.FromHandle(window).DeviceName;
            bool est;
            double next = DisplayInfo.QueryRate(name, out est);
            estimated = est;
            if (display != name || Math.Abs(hz - next) > .001) {
                display = name;
                Interlocked.Exchange(ref hz, next);
                revision++;
                last = 0;
                actual = 0;
                lastTick = Stopwatch.GetTimestamp();
                lastCount = count;
                Text = "MiniHUD    /    " + Stats;
            }
        } catch { }
    }

    void StartPacing() {
        window = Handle;
        UpdateRate();
        var ptr = wglGetProcAddress("wglSwapIntervalEXT");
        if (ptr.ToInt64() > 3) ((Interval)Marshal.GetDelegateForFunctionPointer(ptr, typeof(Interval)))(1);
        LocationChanged += (o, e) => {
            if (!done && IsHandleCreated && Screen.FromHandle(window).DeviceName != display) UpdateRate();
        };
        Resize += (o, e) => {
            paused = WindowState == FormWindowState.Minimized;
            if (!paused) { last = 0; revision++; lastCount = count; lastTick = Stopwatch.GetTimestamp(); }
        };
        scheduler = new Thread(Loop) { IsBackground = true, Name = "Cube frame clock" };
        scheduler.Start();
    }

    void Loop() {
        var handle = CreateWaitableTimerExW(IntPtr.Zero, IntPtr.Zero, 2, 0x100002);
        if (handle == IntPtr.Zero) handle = CreateWaitableTimerExW(IntPtr.Zero, IntPtr.Zero, 0, 0x100002);
        try {
            int version = -1;
            double next = 0, step = 0;
            while (!done) {
                if (paused) { Thread.Sleep(40); continue; }
                if (version != revision) {
                    version = revision;
                    step = Stopwatch.Frequency / Interlocked.CompareExchange(ref hz, 0, 0);
                    next = Stopwatch.GetTimestamp();
                }
                double left = next - Stopwatch.GetTimestamp();
                if (left > 0) {
                    long wait = -Math.Max(1, (long)(left * 10000000 / Stopwatch.Frequency));
                    if (handle != IntPtr.Zero && SetWaitableTimer(handle, ref wait, 0, IntPtr.Zero, IntPtr.Zero, false)) WaitForSingleObject(handle, 120);
                    else Thread.Sleep(Math.Max(1, (int)(left * 1000 / Stopwatch.Frequency)));
                    continue;
                }
                if (Interlocked.Exchange(ref queued, 1) == 0 && !PostMessageW(window, pulse, IntPtr.Zero, IntPtr.Zero)) Interlocked.Exchange(ref queued, 0);
                next += step;
                if (next < Stopwatch.GetTimestamp() - step * .5) next = Stopwatch.GetTimestamp() + step;
            }
        } finally {
            if (handle != IntPtr.Zero) CloseHandle(handle);
        }
    }

    protected override void WndProc(ref Message msg) {
        if (msg.Msg == pulse) {
            Interlocked.Exchange(ref queued, 0);
            if (!done && !paused && ctx != IntPtr.Zero) DrawFrame();
            return;
        }
        base.WndProc(ref msg);
        if (msg.Msg == 0x7E) {
            DisplayInfo.Invalidate();
            UpdateRate();
        }
    }

    void Measured() {
        long now = Stopwatch.GetTimestamp();
        double elapsed = (now - lastTick) / (double)Stopwatch.Frequency;
        if (elapsed < 1) return;
        actual = (count - lastCount) / elapsed;
        lastCount = count;
        lastTick = now;
        UpdateRate();
        Text = "MiniHUD    /    " + Stats + "    /    Esc";
    }

    void StopPacing() {
        done = true;
        if (scheduler != null) scheduler.Join(200);
    }
}
