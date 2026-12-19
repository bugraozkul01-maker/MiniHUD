using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;

partial class Hud {
    static readonly string[] flags = {
        "gpu_stats", "gpu_temp", "gpu_power", "gpu_core_clock", "vram",
        "cpu_stats", "cpu_temp", "cpu_power", "cpu_mhz", "ram",
        "fps", "frametime", "", "frame_timing",
        "gpu_mem_clock", "gpu_mem_temp", "gpu_fan", "gpu_name", "gpu_voltage", "gpu_load_change", "",
        "cpu_load_change", "", "", "temp_fahrenheit", "", "", "time", "",
        "frame_count", "histogram", "fps_color_change"
    };
    static readonly string[] positions = { "top-center", "top-left", "top-right", "bottom-center", "bottom-left", "bottom-right" };
    static readonly string[] colorNames = { "gpu_color", "cpu_color", "engine_color" };

    string[] Export() {
        var lines = new List<string> {
            "# MiniHUD",
            "legacy_layout=false",
            "position=" + positions[corner],
            "font_size=" + size,
            "background_alpha=" + (alpha / 100.0).ToString("0.00", CultureInfo.InvariantCulture),
            "fps_sampling_period=" + period,
            "fps_value=" + fpsLow + "," + fpsHigh
        };
        if (!string.IsNullOrEmpty(Cards.current.pci)) lines.Add("pci_dev=" + Cards.current.pci);
        if (wide) lines.Add("horizontal");
        for (int i = 0; i < 3; i++) lines.Add(colorNames[i] + "=" + (colors[i].ToArgb() & 0xffffff).ToString("X6"));
        foreach (int i in order.SelectMany(k => placement.Select(c => "0123456789abcd".IndexOf(c)).Where(j => j / 5 == k)).Concat(Enumerable.Range(14, extra.Length))) {
            if (flags[i] != "" && (i < 14 ? on[i] : extra[i - 14])) lines.Add(flags[i]);
        }
        if (on[12] || extra[14]) lines.Add("fps_metrics=avg" + (on[12] ? ",0.01" : "") + (extra[14] ? ",0.001" : ""));
        return lines.ToArray();
    }

    void Import(string[] lines) {
        var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var seq = new List<int>();
        foreach (string line in lines) {
            string text = line.Split('#')[0].Trim();
            if (text == "") continue;
            string[] p = text.Split(new[] { '=' }, 2);
            string k = p[0].Trim().ToLowerInvariant();
            d[k] = p.Length == 1 ? "1" : p[1].Trim();
            int ix = Array.IndexOf(flags, k);
            if (ix >= 0 && ix < 14 && !seq.Contains(ix)) seq.Add(ix);
        }

        if (d.Keys.Any(k => k != "" && flags.Contains(k))) {
            for (int i = 0; i < flags.Length; i++) {
                string v;
                if (flags[i] == "") continue;
                bool yes = d.TryGetValue(flags[i], out v) && v != "0" && !v.Equals("false", StringComparison.OrdinalIgnoreCase);
                if (i < 14) on[i] = yes;
                else extra[i - 14] = yes;
            }
            var low = d.ContainsKey("fps_metrics") ? d["fps_metrics"].Split(',') : new string[0];
            on[12] = low.Contains("0.01");
            extra[14] = low.Contains("0.001");
            order = seq.Select(v => v / 5).Concat(new[] { 0, 1, 2 }).Distinct().ToArray();
            placement = string.Concat(Enumerable.Range(0, 3).SelectMany(g => seq.Concat(Enumerable.Range(0, 14)).Distinct().Where(i => i / 5 == g)).Select(i => "0123456789abcd"[i]));
        }

        wide = d.ContainsKey("horizontal") && d["horizontal"] != "0" && !d["horizontal"].Equals("false", StringComparison.OrdinalIgnoreCase);
        string s;
        int n;
        double a;
        if (d.TryGetValue("pci_dev", out s) && !string.IsNullOrEmpty(s)) {
            int gi = Cards.list.FindIndex(c => string.Equals(c.pci, s, StringComparison.OrdinalIgnoreCase));
            if (gi >= 0) Cards.selected = gi;
        }
        if (d.TryGetValue("position", out s) && Array.IndexOf(positions, s) >= 0) corner = Array.IndexOf(positions, s);
        if (d.TryGetValue("font_size", out s) && int.TryParse(s, out n)) size = Math.Min(32, Math.Max(14, n));
        if (d.TryGetValue("fps_sampling_period", out s) && int.TryParse(s, out n)) period = Math.Min(2000, Math.Max(250, n));
        if (d.TryGetValue("fps_value", out s)) {
            var parts = s.Split(',');
            int lo, hi;
            if (parts.Length >= 2 && int.TryParse(parts[0].Trim(), out lo) && int.TryParse(parts[1].Trim(), out hi)) {
                fpsLow = Math.Max(5, Math.Min(500, lo));
                fpsHigh = Math.Max(fpsLow + 1, Math.Min(1000, hi));
            }
        }
        if (d.TryGetValue("background_alpha", out s) && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out a) && a >= 0 && a <= 1) alpha = Math.Max(40, (int)Math.Round(100 * a));
        for (int i = 0; i < 3; i++) {
            if (d.TryGetValue(colorNames[i], out s) && s.Length == 6 && int.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out n)) {
                colors[i] = Color.FromArgb(255, Color.FromArgb(n));
            }
        }
    }

    void ConfigDialog(bool export) {
        using (FileDialog fd = export ? (FileDialog)new SaveFileDialog() : new OpenFileDialog()) {
            fd.Filter = "MangoHud (*.conf)|*.conf";
            fd.FileName = export ? "MiniHUD.conf" : "";
            if (fd.ShowDialog(panel) != DialogResult.OK) return;
            try {
                if (export) {
                    File.WriteAllLines(fd.FileName, Export());
                } else {
                    if (new FileInfo(fd.FileName).Length > 1048576) throw new IOException(L.T("file_too_large"));
                    Import(File.ReadAllLines(fd.FileName));
                    Pref(true);
                    Changed();
                }
            } catch (Exception e) {
                MessageBox.Show(e.Message, "MiniHUD", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }
}
