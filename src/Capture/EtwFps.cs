using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

static class EtwFps {
    const string SessionName = "MiniHUD_ETW";
    const uint WNODE_FLAG_TRACED_GUID = 0x00020000;
    const uint EVENT_TRACE_REAL_TIME_MODE = 0x00000100;
    const uint EVENT_TRACE_NO_PER_PROCESSOR_BUFFERING = 0x10000000;
    const uint EVENT_TRACE_CONTROL_STOP = 1;
    const uint EVENT_CONTROL_CODE_ENABLE_PROVIDER = 1;
    const uint PROCESS_TRACE_MODE_REAL_TIME = 0x00000100;
    const uint PROCESS_TRACE_MODE_EVENT_RECORD = 0x10000000;
    const uint PROCESS_TRACE_MODE_RAW_TIMESTAMP = 0x20000000;
    const ulong INVALID_TRACE_HANDLE = 0xFFFFFFFFFFFFFFFFUL;

    static Guid GuidDxgi = new Guid("CA11C036-0102-4A2D-A6AD-F03CFED5D3C9");
    static Guid GuidD3d9 = new Guid("783ACA0A-790E-4D7F-8451-AA850511C6B9");
    static Guid GuidDxgk = new Guid("802EC45A-1E99-4B83-9920-87C98277BA9D");

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate void EventRecordCallback(IntPtr eventRecord);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    static extern uint StartTraceW(out ulong sessionHandle, string sessionName, IntPtr properties);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    static extern uint ControlTraceW(ulong sessionHandle, string sessionName, IntPtr properties, uint controlCode);

    [DllImport("advapi32.dll")]
    static extern uint EnableTraceEx2(ulong traceHandle, ref Guid providerId, uint controlCode, byte traceLevel, ulong matchAnyKeyword, ulong matchAllKeyword, uint timeout, IntPtr enableParameters);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern ulong OpenTraceW(IntPtr logFile);

    [DllImport("advapi32.dll")]
    static extern uint ProcessTrace(ulong[] handleArray, uint handleCount, IntPtr startTime, IntPtr endTime);

    [DllImport("advapi32.dll")]
    static extern uint CloseTrace(ulong traceHandle);

    struct StreamKey : IEquatable<StreamKey> {
        public int Pid;
        public ulong SwapChain;
        public bool Equals(StreamKey other) { return Pid == other.Pid && SwapChain == other.SwapChain; }
        public override bool Equals(object obj) { return obj is StreamKey && Equals((StreamKey)obj); }
        public override int GetHashCode() { return (Pid * 397) ^ SwapChain.GetHashCode(); }
    }

    class ChainState {
        public long LastQpc;
        public int BurstCount;
        public double BurstMs;
    }

    static ulong sessionHandle;
    static ulong consumerHandle = INVALID_TRACE_HANDLE;
    static Thread worker;
    static volatile bool running;
    static EventRecordCallback callbackRef;
    static Action<int, string, double, string> onFrame;

    public static volatile bool Active;
    public static volatile bool AccessDenied;
    public static volatile string Status = L.T("st_etw_not_started");

    static readonly Dictionary<StreamKey, ChainState> chains = new Dictionary<StreamKey, ChainState>();
    static readonly Dictionary<int, long> lastApiPresent = new Dictionary<int, long>();
    static readonly Dictionary<int, string> nameCache = new Dictionary<int, string>();
    static readonly double ticksToMs = 1000.0 / Stopwatch.Frequency;
    static readonly long threeSecTicks = Stopwatch.Frequency * 3;

    static IntPtr BuildProps(bool compactBuffers) {
        const int propsSize = 120;
        const int totalSize = 632;
        IntPtr mem = Marshal.AllocHGlobal(totalSize);
        byte[] zeros = new byte[totalSize];
        Marshal.Copy(zeros, 0, mem, totalSize);

        Marshal.WriteInt32(mem, 0, totalSize);
        byte[] guidBytes = Guid.NewGuid().ToByteArray();
        Marshal.Copy(guidBytes, 0, IntPtr.Add(mem, 24), 16);
        Marshal.WriteInt32(mem, 40, 1); // QPC clock
        Marshal.WriteInt32(mem, 44, (int)WNODE_FLAG_TRACED_GUID);

        Marshal.WriteInt32(mem, 48, compactBuffers ? 16 : 64);
        Marshal.WriteInt32(mem, 52, 0);
        Marshal.WriteInt32(mem, 56, 0);
        uint mode = EVENT_TRACE_REAL_TIME_MODE | (compactBuffers ? EVENT_TRACE_NO_PER_PROCESSOR_BUFFERING : 0u);
        Marshal.WriteInt32(mem, 64, unchecked((int)mode));
        Marshal.WriteInt32(mem, 68, 1);
        Marshal.WriteInt32(mem, 112, 0);
        Marshal.WriteInt32(mem, 116, propsSize);

        byte[] nameBytes = Encoding.Unicode.GetBytes(SessionName + "\0");
        Marshal.Copy(nameBytes, 0, IntPtr.Add(mem, propsSize), nameBytes.Length);
        return mem;
    }

    public static bool Start(Action<int, string, double, string> callback) {
        Stop();
        onFrame = callback;
        Active = false;
        AccessDenied = false;

        IntPtr stopProps = BuildProps(false);
        try { ControlTraceW(0, SessionName, stopProps, EVENT_TRACE_CONTROL_STOP); } catch { }
        finally { Marshal.FreeHGlobal(stopProps); }

        uint err = 0;
        for (int attempt = 0; attempt < 2; attempt++) {
            IntPtr props = BuildProps(attempt == 1);
            try {
                err = StartTraceW(out sessionHandle, SessionName, props);
            } finally {
                Marshal.FreeHGlobal(props);
            }
            if (err == 0) break;
            if (err == 5) {
                AccessDenied = true;
                Status = L.T("st_etw_denied_code");
                return false;
            }
        }

        if (err != 0) {
            Status = L.Fmt("st_etw_start_err", err);
            return false;
        }

        uint e1 = EnableTraceEx2(sessionHandle, ref GuidDxgi, EVENT_CONTROL_CODE_ENABLE_PROVIDER, 5, 0xFFFFFFFFFFFFFFFFUL, 0, 0, IntPtr.Zero);
        uint e2 = EnableTraceEx2(sessionHandle, ref GuidD3d9, EVENT_CONTROL_CODE_ENABLE_PROVIDER, 5, 0xFFFFFFFFFFFFFFFFUL, 0, 0, IntPtr.Zero);
        uint e3 = EnableTraceEx2(sessionHandle, ref GuidDxgk, EVENT_CONTROL_CODE_ENABLE_PROVIDER, 5, 0x41UL, 0, 0, IntPtr.Zero);

        if (e1 != 0 && e2 != 0 && e3 != 0) {
            IntPtr sp = BuildProps(false);
            try { ControlTraceW(sessionHandle, SessionName, sp, EVENT_TRACE_CONTROL_STOP); } catch { }
            finally { Marshal.FreeHGlobal(sp); }
            sessionHandle = 0;
            if (e1 == 5 || e3 == 5) AccessDenied = true;
            Status = L.Fmt("st_etw_prov_err", e1, e3);
            return false;
        }

        running = true;
        Active = true;
        Status = L.T("st_etw_active");
        worker = new Thread(ConsumeLoop) { IsBackground = true, Name = "MiniHUD ETW" };
        worker.Start();
        return true;
    }

    static void ConsumeLoop() {
        const int logfileSize = 448;
        IntPtr lf = Marshal.AllocHGlobal(logfileSize);
        IntPtr namePtr = Marshal.StringToHGlobalUni(SessionName);
        try {
            chains.Clear();
            lastApiPresent.Clear();
            nameCache.Clear();

            byte[] zeros = new byte[logfileSize];
            Marshal.Copy(zeros, 0, lf, logfileSize);
            callbackRef = new EventRecordCallback(OnEvent);
            IntPtr cbPtr = Marshal.GetFunctionPointerForDelegate(callbackRef);

            Marshal.WriteIntPtr(lf, 8, namePtr);
            uint mode = PROCESS_TRACE_MODE_REAL_TIME | PROCESS_TRACE_MODE_EVENT_RECORD | PROCESS_TRACE_MODE_RAW_TIMESTAMP;
            Marshal.WriteInt32(lf, 28, unchecked((int)mode));
            Marshal.WriteIntPtr(lf, 424, cbPtr);

            consumerHandle = OpenTraceW(lf);
            if (consumerHandle == INVALID_TRACE_HANDLE) {
                Active = false;
                Status = L.Fmt("st_etw_consumer_err", Marshal.GetLastWin32Error());
                return;
            }

            ulong[] arr = new ulong[] { consumerHandle };
            ProcessTrace(arr, 1, IntPtr.Zero, IntPtr.Zero);
        } catch (Exception ex) {
            Status = L.Fmt("st_etw_err", ex.Message);
        } finally {
            Active = false;
            if (consumerHandle != INVALID_TRACE_HANDLE) {
                try { CloseTrace(consumerHandle); } catch { }
                consumerHandle = INVALID_TRACE_HANDLE;
            }
            chains.Clear();
            lastApiPresent.Clear();
            nameCache.Clear();
            Marshal.FreeHGlobal(namePtr);
            Marshal.FreeHGlobal(lf);
        }
    }

    static string ResolveName(int pid) {
        string name;
        if (nameCache.TryGetValue(pid, out name)) return name;
        name = GameDetector.ResolveProcessName(pid);
        if (nameCache.Count > 256) nameCache.Clear();
        nameCache[pid] = name;
        return name;
    }

    static void OnEvent(IntPtr rec) {
        if (!running || rec == IntPtr.Zero) return;
        int pid = Marshal.ReadInt32(rec, 12);
        if (pid <= 4) return;
        uint p0 = unchecked((uint)Marshal.ReadInt32(rec, 24));
        ushort eid = unchecked((ushort)Marshal.ReadInt16(rec, 40));

        // Exact PresentMon event IDs:
        // DXGI: Present_Start(42), PresentMultiplaneOverlay_Start(55)
        // D3D9: Present_Start(1)
        // DxgKrnl: Present_Start(184) for Vulkan / OpenGL
        bool isDxgi = (p0 == 0xCA11C036u && (eid == 42 || eid == 55));
        bool isD3d9 = (p0 == 0x783ACA0Au && eid == 1);
        bool isDxgk = (p0 == 0x802EC45Au && eid == 184);
        if (!isDxgi && !isD3d9 && !isDxgk) return;

        ulong swapAddr = 0;
        if (isDxgi) {
            ushort headerFlags = unchecked((ushort)Marshal.ReadInt16(rec, 4));
            bool is32 = (headerFlags & 0x0020) != 0;
            ushort ulen = unchecked((ushort)Marshal.ReadInt16(rec, 86));
            IntPtr udata = Marshal.ReadIntPtr(rec, 96);
            int minLen = is32 ? 8 : 12;
            if (udata != IntPtr.Zero && ulen >= minLen) {
                swapAddr = is32
                    ? (ulong)unchecked((uint)Marshal.ReadInt32(udata, 0))
                    : unchecked((ulong)Marshal.ReadInt64(udata, 0));
                uint presentFlags = unchecked((uint)Marshal.ReadInt32(udata, is32 ? 4 : 8));
                // Skip DXGI_PRESENT_TEST (0x1) — occlusion probe, not an actual frame
                if ((presentFlags & 1u) != 0) return;
            }
        }

        long qpc = Marshal.ReadInt64(rec, 16);
        if (qpc <= 0) return;

        if (chains.Count > 512) {
            chains.Clear();
            lastApiPresent.Clear();
        }

        if (isDxgi || isD3d9) {
            lastApiPresent[pid] = qpc;
        } else {
            long apiTick;
            if (lastApiPresent.TryGetValue(pid, out apiTick) && (qpc - apiTick) < threeSecTicks) return;
        }

        var key = new StreamKey { Pid = pid, SwapChain = swapAddr };
        ChainState st;
        if (!chains.TryGetValue(key, out st)) {
            chains[key] = new ChainState { LastQpc = qpc };
            return;
        }

        double dt = (qpc - st.LastQpc) * ticksToMs;
        st.LastQpc = qpc;
        if (dt <= 0) dt = 0.05;

        if (dt > 250.0) {
            st.BurstCount = 0;
            st.BurstMs = 0;
            return;
        }

        // Frame Generation (XeSS FG / FSR3 FG / DLSS FG / OptiScaler) often submits real + generated frames
        // back-to-back on CPU (<1.5ms apart) before the GPU flip queue paces them evenly.
        // Never drop these bursts — distribute burst+wait evenly across the pair so FPS & frametime graph match output!
        string swapKey = swapAddr != 0 ? swapAddr.ToString("X") : null;
        if (dt < 1.5 && st.BurstCount < 4) {
            st.BurstCount++;
            st.BurstMs += dt;
            return;
        }

        if (onFrame != null) {
            string name = ResolveName(pid);
            if (st.BurstCount > 0) {
                int totalFrames = st.BurstCount + 1;
                double avgDt = (st.BurstMs + dt) / totalFrames;
                st.BurstCount = 0;
                st.BurstMs = 0;
                for (int k = 0; k < totalFrames; k++) onFrame(pid, name, avgDt, swapKey);
            } else {
                onFrame(pid, name, dt, swapKey);
            }
        }
    }

    public static void Stop() {
        running = false;
        Active = false;
        IntPtr props = BuildProps(false);
        try {
            if (sessionHandle != 0) {
                ControlTraceW(sessionHandle, SessionName, props, EVENT_TRACE_CONTROL_STOP);
                sessionHandle = 0;
            } else {
                ControlTraceW(0, SessionName, props, EVENT_TRACE_CONTROL_STOP);
            }
        } catch { } finally {
            Marshal.FreeHGlobal(props);
        }
        if (consumerHandle != INVALID_TRACE_HANDLE) {
            try { CloseTrace(consumerHandle); } catch { }
            consumerHandle = INVALID_TRACE_HANDLE;
        }
        if (worker != null && worker.IsAlive) {
            try { worker.Join(600); } catch { }
        }
        worker = null;
    }
}
