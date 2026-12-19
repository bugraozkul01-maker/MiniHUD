using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

static class WindowsEmi {
    static Guid GUID_DEVICE_ENERGY_METER = new Guid("45BD8344-7ED6-49CF-A440-C276C933B053");

    const uint DIGCF_PRESENT = 0x00000002;
    const uint DIGCF_DEVICEINTERFACE = 0x00000010;
    const uint GENERIC_READ = 0x80000000;
    const uint FILE_SHARE_READ = 0x00000001;
    const uint FILE_SHARE_WRITE = 0x00000002;
    const uint OPEN_EXISTING = 3;
    static readonly IntPtr INVALID_HANDLE = new IntPtr(-1);

    const uint IOCTL_EMI_GET_VERSION = 0x00224000;
    const uint IOCTL_EMI_GET_METADATA_SIZE = 0x00224004;
    const uint IOCTL_EMI_GET_METADATA = 0x00224008;
    const uint IOCTL_EMI_GET_MEASUREMENT = 0x0022400C;

    [StructLayout(LayoutKind.Sequential)]
    struct SP_DEVICE_INTERFACE_DATA {
        public uint cbSize;
        public Guid InterfaceClassGuid;
        public uint Flags;
        public IntPtr Reserved;
    }

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr SetupDiGetClassDevsW(ref Guid classGuid, IntPtr enumerator, IntPtr hwndParent, uint flags);

    [DllImport("setupapi.dll", SetLastError = true)]
    static extern bool SetupDiEnumDeviceInterfaces(IntPtr devInfoSet, IntPtr devInfoData, ref Guid interfaceClassGuid, uint memberIndex, ref SP_DEVICE_INTERFACE_DATA deviceInterfaceData);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool SetupDiGetDeviceInterfaceDetailW(IntPtr devInfoSet, ref SP_DEVICE_INTERFACE_DATA deviceInterfaceData, IntPtr detailData, uint detailDataSize, out uint requiredSize, IntPtr devInfoData);

    [DllImport("setupapi.dll", SetLastError = true)]
    static extern bool SetupDiDestroyDeviceInfoList(IntPtr devInfoSet);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr CreateFileW(string fileName, uint desiredAccess, uint shareMode, IntPtr secAttrs, uint creationDisp, uint flagsAndAttrs, IntPtr templateFile);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool DeviceIoControl(IntPtr device, uint ioControlCode, IntPtr inBuf, uint inSize, IntPtr outBuf, uint outSize, out uint bytesReturned, IntPtr overlapped);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool CloseHandle(IntPtr handle);

    class DeviceEntry {
        public IntPtr Handle;
        public int Version;
        public int ChannelCount;
        public int PkgChannel;
        public ulong LastEnergy;
        public ulong LastTime;
        public bool HasPrev;
    }

    static readonly object sync = new object();
    static readonly List<DeviceEntry> devices = new List<DeviceEntry>();
    static bool initialized;
    static double lastWatts = -1;
    static long lastSampleTick;
    static readonly long minIntervalTicks = Stopwatch.Frequency / 5; // 200 ms

    public static volatile bool Available;

    static int MatchPriority(string chName) {
        if (string.IsNullOrEmpty(chName)) return 0;
        string u = chName.ToUpperInvariant();
        if (u.Contains("RAPL_PACKAGE") && u.EndsWith("_PKG")) return 100;
        if (u.Contains("RAPL") && u.Contains("_PKG")) return 90;
        if (u.Contains("PACKAGE") && u.Contains("PKG")) return 80;
        if (u.Contains("CPU") && u.Contains("PKG")) return 70;
        if (u.Contains("RAPL_PACKAGE") && u.Contains("PP0")) return 40;
        return 0;
    }

    static bool TryParseV2Channels(byte[] meta, int count, out int bestIndex) {
        bestIndex = -1;
        int bestScore = 0;
        int pos = 68; // 16*2 (OEM) + 16*2 (Model) + 2 (Rev) + 2 (ChannelCount)

        for (int i = 0; i < count; i++) {
            if (pos + 6 > meta.Length) break;
            int unit = BitConverter.ToInt32(meta, pos);
            int nameBytes = BitConverter.ToUInt16(meta, pos + 4);
            if (unit != 0 || nameBytes < 2 || nameBytes > 512 || pos + 6 + nameBytes > meta.Length) break;

            string chName = Encoding.Unicode.GetString(meta, pos + 6, nameBytes).TrimEnd('\0');
            int score = MatchPriority(chName);
            if (score > bestScore) {
                bestScore = score;
                bestIndex = i;
            }

            int nextUnaligned = pos + 6 + nameBytes;
            int nextAligned = (nextUnaligned + 3) & ~3;
            if (i + 1 < count) {
                bool okUnaligned = nextUnaligned + 6 <= meta.Length && BitConverter.ToInt32(meta, nextUnaligned) == 0 && BitConverter.ToUInt16(meta, nextUnaligned + 4) >= 2 && BitConverter.ToUInt16(meta, nextUnaligned + 4) <= 512;
                bool okAligned = nextAligned + 6 <= meta.Length && BitConverter.ToInt32(meta, nextAligned) == 0 && BitConverter.ToUInt16(meta, nextAligned + 4) >= 2 && BitConverter.ToUInt16(meta, nextAligned + 4) <= 512;
                pos = okUnaligned ? nextUnaligned : okAligned ? nextAligned : nextUnaligned;
            }
        }
        return bestIndex >= 0;
    }

    static void ProbeDevice(string path) {
        IntPtr h = CreateFileW(path, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
        if (h == IntPtr.Zero || h == INVALID_HANDLE) return;

        bool kept = false;
        IntPtr small = Marshal.AllocHGlobal(16);
        try {
            uint ret;
            if (!DeviceIoControl(h, IOCTL_EMI_GET_VERSION, IntPtr.Zero, 0, small, 4, out ret, IntPtr.Zero) || ret < 2) return;
            int ver = Marshal.ReadInt16(small, 0);
            if (ver != 1 && ver != 2) return;

            if (!DeviceIoControl(h, IOCTL_EMI_GET_METADATA_SIZE, IntPtr.Zero, 0, small, 4, out ret, IntPtr.Zero) || ret < 4) return;
            uint metaSize = unchecked((uint)Marshal.ReadInt32(small, 0));
            if (metaSize < 70 || metaSize > 65536) return;

            IntPtr metaPtr = Marshal.AllocHGlobal((int)metaSize);
            try {
                if (!DeviceIoControl(h, IOCTL_EMI_GET_METADATA, IntPtr.Zero, 0, metaPtr, metaSize, out ret, IntPtr.Zero)) return;
                byte[] meta = new byte[metaSize];
                Marshal.Copy(metaPtr, meta, 0, (int)metaSize);

                if (ver == 2) {
                    int chCount = BitConverter.ToUInt16(meta, 66);
                    if (chCount < 1 || chCount > 128) return;
                    int pkgIdx;
                    if (!TryParseV2Channels(meta, chCount, out pkgIdx)) return;
                    devices.Add(new DeviceEntry { Handle = h, Version = 2, ChannelCount = chCount, PkgChannel = pkgIdx });
                    kept = true;
                } else {
                    int nameBytes = BitConverter.ToUInt16(meta, 70);
                    if (nameBytes < 2 || 72 + nameBytes > meta.Length) return;
                    string name = Encoding.Unicode.GetString(meta, 72, nameBytes).TrimEnd('\0');
                    if (MatchPriority(name) <= 0) return;
                    devices.Add(new DeviceEntry { Handle = h, Version = 1, ChannelCount = 1, PkgChannel = 0 });
                    kept = true;
                }
            } finally {
                Marshal.FreeHGlobal(metaPtr);
            }
        } catch { } finally {
            Marshal.FreeHGlobal(small);
            if (!kept) CloseHandle(h);
        }
    }

    static void Init() {
        if (initialized) return;
        initialized = true;
        IntPtr set = SetupDiGetClassDevsW(ref GUID_DEVICE_ENERGY_METER, IntPtr.Zero, IntPtr.Zero, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);
        if (set == IntPtr.Zero || set == INVALID_HANDLE) return;

        try {
            for (uint i = 0; i < 32; i++) {
                var ifData = new SP_DEVICE_INTERFACE_DATA { cbSize = (uint)Marshal.SizeOf(typeof(SP_DEVICE_INTERFACE_DATA)) };
                if (!SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref GUID_DEVICE_ENERGY_METER, i, ref ifData)) break;

                uint reqSize;
                SetupDiGetDeviceInterfaceDetailW(set, ref ifData, IntPtr.Zero, 0, out reqSize, IntPtr.Zero);
                if (reqSize < 8 || reqSize > 4096) continue;

                IntPtr det = Marshal.AllocHGlobal((int)reqSize);
                try {
                    Marshal.WriteInt32(det, 0, IntPtr.Size == 8 ? 8 : 6);
                    if (!SetupDiGetDeviceInterfaceDetailW(set, ref ifData, det, reqSize, out reqSize, IntPtr.Zero)) continue;
                    string devPath = Marshal.PtrToStringUni(IntPtr.Add(det, 4));
                    if (!string.IsNullOrEmpty(devPath)) ProbeDevice(devPath);
                } finally {
                    Marshal.FreeHGlobal(det);
                }
            }
        } catch { } finally {
            SetupDiDestroyDeviceInfoList(set);
        }
        Available = devices.Count > 0;
    }

    public static bool ReadCpuWatts(out double watts) {
        watts = -1;
        lock (sync) {
            Init();
            if (devices.Count == 0) return false;

            long now = Stopwatch.GetTimestamp();
            if (lastSampleTick > 0 && (now - lastSampleTick) < minIntervalTicks && lastWatts > 0) {
                watts = lastWatts;
                return true;
            }

            double total = 0;
            bool gotAny = false;
            for (int i = 0; i < devices.Count; i++) {
                var d = devices[i];
                int outSize = d.ChannelCount * 16;
                IntPtr buf = Marshal.AllocHGlobal(outSize);
                try {
                    uint ret;
                    if (!DeviceIoControl(d.Handle, IOCTL_EMI_GET_MEASUREMENT, IntPtr.Zero, 0, buf, (uint)outSize, out ret, IntPtr.Zero)) continue;
                    int off = d.PkgChannel * 16;
                    if (ret < (uint)(off + 16)) continue;
                    ulong energy = unchecked((ulong)Marshal.ReadInt64(buf, off));
                    ulong time = unchecked((ulong)Marshal.ReadInt64(buf, off + 8));

                    if (d.HasPrev && time > d.LastTime && energy >= d.LastEnergy) {
                        ulong dE = energy - d.LastEnergy; // picowatt-hours
                        ulong dT = time - d.LastTime;     // 100-ns ticks
                        double w = (dE * 0.036) / (double)dT;
                        if (w > 0.5 && w < 600.0) {
                            total += w;
                            gotAny = true;
                        }
                    }
                    d.LastEnergy = energy;
                    d.LastTime = time;
                    d.HasPrev = true;
                } catch { } finally {
                    Marshal.FreeHGlobal(buf);
                }
            }

            if (gotAny) {
                lastWatts = total;
                lastSampleTick = now;
                watts = total;
                return true;
            }
            if (lastWatts > 0) {
                watts = lastWatts;
                return true;
            }
            return false;
        }
    }

    public static void Close() {
        lock (sync) {
            foreach (var d in devices) {
                if (d.Handle != IntPtr.Zero && d.Handle != INVALID_HANDLE) {
                    try { CloseHandle(d.Handle); } catch { }
                }
            }
            devices.Clear();
            Available = false;
            initialized = false;
            lastWatts = -1;
        }
    }
}
