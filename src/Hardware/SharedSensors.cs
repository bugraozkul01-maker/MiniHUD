using System;
using System.Globalization;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Text;

static class SharedSensors {
    public struct Snapshot {
        public bool HasCpuTemp, HasCpuPower;
        public double CpuTemp, CpuPower;
        public string Source;
        public bool HasGpuData;
        public double GpuLoad, GpuTemp, GpuPower, GpuClock;
    }

    static string ReadZString(byte[] buf, int offset, int maxLen) {
        if (offset < 0 || offset >= buf.Length) return "";
        int limit = Math.Min(maxLen, buf.Length - offset);
        int end = 0;
        while (end < limit && buf[offset + end] != 0) end++;
        if (end == 0) return "";
        return Encoding.GetEncoding(1252).GetString(buf, offset, end).Trim();
    }

    static bool TryReadHWiNFO(out Snapshot snap) {
        snap = new Snapshot();
        try {
            using (var mmf = MemoryMappedFile.OpenExisting(@"Global\HWiNFO_SENS_SM2", MemoryMappedFileRights.Read))
            using (var acc = mmf.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read)) {
                byte[] hdr = new byte[44];
                acc.ReadArray(0, hdr, 0, 44);
                uint sig = BitConverter.ToUInt32(hdr, 0);
                if (sig != 0x53695748u) return false; // "HWiS"

                uint sensOff = BitConverter.ToUInt32(hdr, 20);
                uint sensSize = BitConverter.ToUInt32(hdr, 24);
                uint sensCount = BitConverter.ToUInt32(hdr, 28);
                uint readOff = BitConverter.ToUInt32(hdr, 32);
                uint readSize = BitConverter.ToUInt32(hdr, 36);
                uint readCount = BitConverter.ToUInt32(hdr, 40);

                if (readSize < 292 || readCount == 0 || readCount > 8192 || sensSize < 136 || sensCount > 512) return false;

                string[] sensorNames = new string[sensCount];
                byte[] sBuf = new byte[Math.Min(sensSize, 264u)];
                for (uint i = 0; i < sensCount; i++) {
                    acc.ReadArray(sensOff + (long)i * sensSize, sBuf, 0, sBuf.Length);
                    sensorNames[i] = ReadZString(sBuf, 8, 128).ToLowerInvariant();
                }

                int bestTempPri = 0, bestPowerPri = 0;
                double bestTemp = 0, bestPower = 0;
                double gLoad = -1, gTemp = -1, gPower = -1, gClock = -1;
                byte[] rBuf = new byte[292];

                for (uint i = 0; i < readCount; i++) {
                    acc.ReadArray(readOff + (long)i * readSize, rBuf, 0, 292);
                    int rType = BitConverter.ToInt32(rBuf, 0); // 1=Temp, 5=Power, 6=Clock, 7=Usage
                    uint sIdx = BitConverter.ToUInt32(rBuf, 4);
                    if (sIdx >= sensCount) continue;
                    double val = BitConverter.ToDouble(rBuf, 284);
                    if (double.IsNaN(val) || double.IsInfinity(val)) continue;

                    string sName = sensorNames[sIdx];
                    string label = ReadZString(rBuf, 12, 128);
                    string low = label.ToLowerInvariant();

                    bool isCpuSensor = sName.Contains("cpu") || sName.Contains("ryzen") || sName.Contains("intel") || sName.Contains("amd");
                    bool isGpuSensor = sName.Contains("gpu") || sName.Contains("radeon") || sName.Contains("geforce") || sName.Contains("arc") || sName.Contains("iris");

                    if (isCpuSensor && !isGpuSensor) {
                        if (rType == 1 && val > 5 && val < 130) {
                            int pri = 0;
                            if (low.Contains("tctl/tdie") || low == "cpu (tctl/tdie)") pri = 100;
                            else if (low == "cpu package" || low.Contains("cpu package")) pri = 95;
                            else if (low.Contains("cpu die (average)")) pri = 90;
                            else if (low.Contains("core max") || low == "cpu") pri = 75;
                            else if (low.Contains("ccd1") || low.Contains("tdie")) pri = 70;
                            if (pri > bestTempPri) { bestTempPri = pri; bestTemp = val; }
                        } else if (rType == 5 && val > 0.5 && val < 600) {
                            int pri = 0;
                            if (low == "cpu package power" || low.Contains("cpu package power")) pri = 100;
                            else if (low == "cpu ppt" || low.Contains("cpu ppt")) pri = 95;
                            else if (low == "package power" || low.Contains("package power")) pri = 85;
                            if (pri > bestPowerPri) { bestPowerPri = pri; bestPower = val; }
                        }
                    } else if (isGpuSensor) {
                        if (rType == 7 && (low == "gpu core load" || low == "gpu d3d usage") && gLoad < 0 && val >= 0 && val <= 100) gLoad = val;
                        if (rType == 1 && (low == "gpu temperature" || low == "gpu core") && gTemp < 0 && val > 5 && val < 140) gTemp = val;
                        if (rType == 5 && (low.Contains("gpu power") || low.Contains("total board power") || low.Contains("gpu package")) && gPower < 0 && val > 0 && val < 1200) gPower = val;
                        if (rType == 6 && (low == "gpu clock" || low == "gpu core clock") && gClock < 0 && val > 0 && val < 10000) gClock = val;
                    }
                }

                if (bestTempPri > 0) { snap.HasCpuTemp = true; snap.CpuTemp = bestTemp; }
                if (bestPowerPri > 0) { snap.HasCpuPower = true; snap.CpuPower = bestPower; }
                if (gTemp > 0 || gPower > 0 || gClock > 0) {
                    snap.HasGpuData = true;
                    snap.GpuLoad = gLoad;
                    snap.GpuTemp = gTemp;
                    snap.GpuPower = gPower;
                    snap.GpuClock = gClock;
                }
                if (snap.HasCpuTemp || snap.HasCpuPower || snap.HasGpuData) {
                    snap.Source = "HWiNFO64";
                    return true;
                }
            }
        } catch { }
        return false;
    }

    static bool TryReadAfterburner(out Snapshot snap) {
        snap = new Snapshot();
        try {
            using (var mmf = MemoryMappedFile.OpenExisting("MAHMSharedMemory", MemoryMappedFileRights.Read))
            using (var acc = mmf.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read)) {
                byte[] hdr = new byte[32];
                acc.ReadArray(0, hdr, 0, 32);
                uint sig = BitConverter.ToUInt32(hdr, 0);
                if (sig != 0x4D41484Du) return false; // "MAHM"

                uint hdrSize = BitConverter.ToUInt32(hdr, 8);
                uint numEntries = BitConverter.ToUInt32(hdr, 12);
                uint entrySize = BitConverter.ToUInt32(hdr, 16);
                if (hdrSize < 24 || entrySize < 1304 || numEntries == 0 || numEntries > 1024) return false;

                byte[] eBuf = new byte[1304];
                for (uint i = 0; i < numEntries; i++) {
                    acc.ReadArray(hdrSize + (long)i * entrySize, eBuf, 0, 1304);
                    float val = BitConverter.ToSingle(eBuf, 1300);
                    if (float.IsNaN(val) || float.IsInfinity(val) || val > 1e30f) continue;

                    string name = ReadZString(eBuf, 0, 260).ToLowerInvariant();
                    if (name == "cpu temperature" && val > 5 && val < 130) {
                        snap.HasCpuTemp = true;
                        snap.CpuTemp = val;
                    } else if (name == "cpu power" && val > 0.5 && val < 600) {
                        snap.HasCpuPower = true;
                        snap.CpuPower = val;
                    }
                }

                if (snap.HasCpuTemp || snap.HasCpuPower) {
                    snap.Source = "MSI Afterburner";
                    return true;
                }
            }
        } catch { }
        return false;
    }

    public static bool Read(out Snapshot snap) {
        if (TryReadHWiNFO(out snap) && (snap.HasCpuTemp || snap.HasCpuPower)) return true;
        Snapshot ab;
        if (TryReadAfterburner(out ab)) {
            if (!snap.HasCpuTemp && ab.HasCpuTemp) { snap.HasCpuTemp = true; snap.CpuTemp = ab.CpuTemp; }
            if (!snap.HasCpuPower && ab.HasCpuPower) { snap.HasCpuPower = true; snap.CpuPower = ab.CpuPower; }
            if (string.IsNullOrEmpty(snap.Source)) snap.Source = ab.Source;
            return true;
        }
        return snap.HasGpuData;
    }
}
