using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

static class AmdDriver {
    const string LibPath = @"C:\Windows\System32\atiadlxx.dll";
    delegate IntPtr Alloc(int n);
    static readonly Alloc alloc = Marshal.AllocHGlobal;

    [DllImport(LibPath)] static extern int ADL2_Main_Control_Create(Alloc a, int b, out IntPtr ctx);
    [DllImport(LibPath)] static extern int ADL2_Main_Control_Destroy(IntPtr c);
    [DllImport(LibPath)] static extern int ADL2_Adapter_NumberOfAdapters_Get(IntPtr c, out int n);
    [DllImport(LibPath)] static extern int ADL2_Adapter_AdapterInfo_Get(IntPtr c, IntPtr p, int n);
    [DllImport(LibPath)] static extern int ADL2_New_QueryPMLogData_Get(IntPtr c, int idx, IntPtr p);

    static IntPtr ctx;
    static IntPtr buf;
    static readonly Dictionary<string, int> map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

    public static void Init() {
        if (!File.Exists(LibPath)) return;
        int n;
        if (ADL2_Main_Control_Create(alloc, 1, out ctx) != 0 || ctx == IntPtr.Zero) {
            ctx = IntPtr.Zero;
            return;
        }
        if (ADL2_Adapter_NumberOfAdapters_Get(ctx, out n) != 0 || n < 1 || n > 40) return;

        buf = Marshal.AllocHGlobal(65536);
        int size = 1572;
        Marshal.WriteInt32(buf, size);
        if (ADL2_Adapter_AdapterInfo_Get(ctx, buf, size * n) != 0) return;

        for (int i = 0; i < n; i++) {
            IntPtr a = IntPtr.Add(buf, i * size);
            string name = Marshal.PtrToStringAnsi(IntPtr.Add(a, 280), 256).Split('\0')[0].Trim();
            int id = Marshal.ReadInt32(a, 4);
            if (!string.IsNullOrEmpty(name) && !map.ContainsKey(name)) map.Add(name, id);
        }
    }

    public static string Val(int i, string unit) {
        if (buf == IntPtr.Zero) return "--";
        return Marshal.ReadInt32(buf, 4 + i * 8) == 1 ? Marshal.ReadInt32(buf, 8 + i * 8) + unit : "--";
    }

    public static string Read() {
        if (ctx == IntPtr.Zero || buf == IntPtr.Zero) return "";
        int index;
        string curName = Cards.current.name.Trim();
        if (!map.TryGetValue(curName, out index) || Cards.list.FindAll(g => g.name == Cards.current.name).Count > 1) return "";
        Marshal.WriteInt32(buf, 2052);
        if (ADL2_New_QueryPMLogData_Get(ctx, index, buf) != 0) return "--";
        return Val(19, "%") + "  " + Val(8, " °C") + "  " + (curName.Contains("(TM) Graphics") ? "--" : Val(73, " W")) + "  " + Val(1, " MHz");
    }

    public static void Close() {
        if (ctx != IntPtr.Zero) {
            try { ADL2_Main_Control_Destroy(ctx); } catch { }
            ctx = IntPtr.Zero;
        }
        if (buf != IntPtr.Zero) {
            Marshal.FreeHGlobal(buf);
            buf = IntPtr.Zero;
        }
        map.Clear();
    }
}
