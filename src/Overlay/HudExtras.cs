using System;
using System.Globalization;
using System.Linq;

partial class Hud {
    int peak;
    long freeRam, totalRam;

    string ExtraVal(int i, string backup) {
        double[] src = graphOverride ?? history;
        if (i == 14 && src.Length >= 300) {
            var sorted = src.Skip(Math.Max(0, src.Length - 1000)).OrderByDescending(z => z).ToArray();
            int idx = Math.Max(0, (int)(sorted.Length * 0.001) - 1);
            if (sorted[idx] > 0) return (1000.0 / sorted[idx]).ToString("0");
        }
        if (i == 15 && src.Length > 0) return (graphOverride != null && cube != null ? cube.count : accepted).ToString();
        if (i == 14 || i == 15) return backup;
        if (i == 3) return Cards.current.name;
        if (i == 8 && peak > 0) return peak + " MHz";
        if (i == 9) return Environment.ProcessorCount + "T";
        if (i == 11 && freeRam > 0) return (freeRam / 1073741824.0).ToString("0.0") + " GB";
        if (i == 12 && totalRam > 0) return (100 - 100 * freeRam / totalRam) + "%";
        if (i == 13) return DateTime.Now.ToString("HH:mm");

        string v = Cards.current.Extra(i);
        if (string.IsNullOrEmpty(v)) return backup;
        if (i == 1 && extra[10]) {
            double tc;
            if (double.TryParse(Dig(v).Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out tc)) {
                v = Math.Round(tc * 1.8 + 32.0).ToString("0", CultureInfo.InvariantCulture) + " °F";
            }
        }
        return v;
    }

    string[] More(int group) {
        int[] ids = group == 0 ? new[] { 3, 0, 1, 2, 4, 6 } : group == 1 ? new[] { 8, 9, 11, 12 } : new[] { 14, 15, 13 };
        string[] pre = { "MEM ", "MEM ", "FAN ", "", "", "", "FAN ", "", "MAX ", "", "", "FREE ", "RAM ", "", "0.1% ", "#" };
        return ids.Where(i => extra[i] && ExtraVal(i, "") != "").Select(i => pre[i] + ExtraVal(i, "")).ToArray();
    }
}
