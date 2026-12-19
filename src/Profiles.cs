using System;
using System.Drawing;
using System.IO;
using System.Linq;

partial class Hud {
    string placement = "0123456789abcd";
    bool previewing;
    int slot, page;

    string slotPath { get { return Path.Combine(Path.GetDirectoryName(cfg), "active6.txt"); } }

    void ReadSlot() {
        int v;
        if (File.Exists(slotPath) && int.TryParse(File.ReadAllText(slotPath), out v) && v >= 0 && v < 3) slot = v;
        cfg = Path.Combine(Path.GetDirectoryName(cfg), "profile6-" + slot + ".ini");
    }

    void Profile(int i) {
        if (i == slot) return;
        Save();
        slot = i;
        try { File.WriteAllText(slotPath, i.ToString()); } catch { storeStatus = L.T("save_failed"); }
        cfg = Path.Combine(Path.GetDirectoryName(cfg), "profile6-" + slot + ".ini");
        size = 20;
        alpha = 84;
        gap = 24;
        wide = i != 2;
        corner = wide ? 0 : 1;
        order = new[] { 0, 1, 2 };
        placement = "0123456789abcd";
        on = Enumerable.Range(0, 14).Select(j => i != 1 || new[] { 0, 1, 4, 5, 9, 10, 11 }.Contains(j)).ToArray();
        colors = new[] { Color.FromArgb(63, 196, 134), Color.FromArgb(81, 176, 239), Color.FromArgb(252, 108, 105) };
        Restore();
        Sensors.Scan();
        Sample();
        RefreshHud();
        Save();
        Live();
    }
}
