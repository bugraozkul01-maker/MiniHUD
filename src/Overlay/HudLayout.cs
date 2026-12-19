using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;

partial class Hud {
    int clockMHz, size = 20, alpha = 84, gap = 24;
    readonly string[] titles = { "GPU", "CPU", "FPS" };
    int[] order = { 0, 1, 2 };
    Color[] colors = { Color.FromArgb(63, 196, 134), Color.FromArgb(81, 176, 239), Color.FromArgb(252, 108, 105) };
    static string MetricLabel(int i) { return L.T("lbl_" + i); }
    bool[] on = Enumerable.Repeat(true, 14).ToArray();
    readonly string[] units = { "%", "°C", "W", "MHz", "GB", "%", "°C", "W", "MHz", "GB", "", "ms", "", "" };
    readonly string[] data = Enumerable.Repeat("", 14).ToArray();

    Font large, mini;
    float largeAdv = 12f, miniAdv = 8f;
    int naturalW, naturalH;
    bool testing;
    bool onlyInGame = true;
    bool userHidden;
    double[] graphOverride;
    double[] history = new double[0];

    string cfg = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiniHUD", "settings6.ini");
    string storeStatus = L.T("auto_save_on");
    double monitorHz = 60.0;
    int fpsLow = 30, fpsHigh = 60;

    void Save() {
        if (test || testing) return;
        try {
            Directory.CreateDirectory(Path.GetDirectoryName(cfg));
            File.WriteAllLines(cfg, new[] {
                string.Join(",", new[] { size, alpha, gap, corner, wide ? 1 : 0, Sensors.source }),
                string.Join(",", order),
                string.Join(",", colors.Select(x => x.ToArgb())),
                string.Concat(on.Select(v => v ? "1" : "0")),
                Cards.current.name,
                placement
            });
        } catch {
            storeStatus = L.T("save_failed");
        }
    }

    void Restore() {
        try {
            var s = File.ReadAllLines(cfg);
            var a = s[0].Split(',').Select(int.Parse).ToArray();
            var b = s[1].Split(',').Select(int.Parse).ToArray();
            var c = s[2].Split(',').Select(v => Color.FromArgb(int.Parse(v))).ToArray();
            if (a.Length == 6 && a[0] >= 14 && a[0] <= 32 && a[1] >= 40 && a[1] <= 100 && a[2] >= 8 && a[2] <= 60 && a[3] >= 0 && a[3] < 6 && a[5] >= 0 && a[5] < 4 && string.Join("", b.OrderBy(v => v)) == "012" && c.Length == 3 && s[3].Length == 14) {
                if (s.Length > 4) {
                    int match = Cards.list.FindIndex(g => g.name == s[4]);
                    if (match >= 0) Cards.selected = match;
                }
                if (s.Length > 5 && s[5].Length == 14 && s[5].OrderBy(x => x).SequenceEqual("0123456789abcd")) placement = s[5];
                size = a[0]; alpha = a[1]; gap = a[2]; corner = a[3]; wide = a[4] == 1;
                Sensors.source = 0; order = b; colors = c;
                on = s[3].Select(v => v == '1').ToArray();
            }
        } catch { }
    }

    void EnsureHudFonts() {
        if (large != null && Math.Abs(large.Size - size) < 0.01f) return;
        if (large != null) { large.Dispose(); large = null; }
        if (mini != null) { mini.Dispose(); mini = null; }
        large = MakeHudFont(size);
        mini = MakeHudFont((int)Math.Round(size * 0.65));
        using (var bmp = new Bitmap(1, 1))
        using (var mg = Graphics.FromImage(bmp)) {
            mg.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            largeAdv = mg.MeasureString("0000000000", large, PointF.Empty, StringFormat.GenericTypographic).Width / 10f;
            miniAdv = mg.MeasureString("0000000000", mini, PointF.Empty, StringFormat.GenericTypographic).Width / 10f;
        }
        if (largeAdv < 4f) largeAdv = size * 0.6f;
        if (miniAdv < 3f) miniAdv = size * 0.4f;
    }

    void SyncVisibility() {
        if (test) return;
        bool want = !userHidden && (!onlyInGame || GameLive() || testing);
        if (want) {
            Opacity = alpha / 100.0;
            if (!Visible) { Place(); Show(); }
        } else {
            if (Visible) Hide();
        }
    }

    void Changed() {
        RefreshHud();
        Save();
        if (panel != null && !panel.IsDisposed) Sync();
    }

    void LayoutSwitch() {
        wide = !wide;
        Changed();
    }

    void UpdateMonitorHz() {
        bool est;
        IntPtr fg = GetForegroundWindow();
        double hz = DisplayInfo.RefreshRateForWindow(fg, out est);
        monitorHz = hz;
    }

    void Place() {
        IntPtr fg = GetForegroundWindow();
        Rectangle b = Screen.FromHandle(fg).Bounds;
        double ratio = Math.Min(1, (b.Width - 24.0) / Math.Max(1, naturalW));
        int w = Math.Max(1, (int)(naturalW * ratio)), h = Math.Max(1, (int)(naturalH * ratio));
        if (Width != w || Height != h) {
            ClientSize = new Size(w, h);
            using (var path = new GraphicsPath()) {
                int r = 16;
                path.AddArc(0, 0, r, r, 180, 90);
                path.AddArc(w - r, 0, r, r, 270, 90);
                path.AddArc(w - r, h - r, r, r, 0, 90);
                path.AddArc(0, h - r, r, r, 90, 90);
                path.CloseFigure();
                var oldReg = Region;
                Region = new Region(path);
                if (oldReg != null) oldReg.Dispose();
            }
        }
        Location = new Point(
            corner % 3 == 0 ? b.Left + (b.Width - w) / 2 : corner % 3 == 1 ? b.Left + 10 : b.Right - w - 10,
            corner < 3 ? b.Top + 10 : b.Bottom - h - 10);
    }

    static string Dig(string s) {
        return Regex.Match(s ?? "", @"\d+(?:[.,]\d+)?").Value;
    }

    static double[] SnapshotTail(Queue<double> q, int maxItems) {
        int count = q.Count;
        if (count == 0) return new double[0];
        if (count <= maxItems) return q.ToArray();
        double[] res = new double[maxItems];
        int skip = count - maxItems;
        int idx = 0;
        foreach (double v in q) {
            if (skip > 0) { skip--; continue; }
            res[idx++] = v;
        }
        return res;
    }

    static void ComputeFrameMetrics(double[] hist, out string fpsOut, out string ftOut, out string low1Out, out string graphOut) {
        fpsOut = ftOut = low1Out = graphOut = "";
        if (hist == null || hist.Length == 0) return;
        double av = hist.Skip(Math.Max(0, hist.Length - 60)).Average();
        if (av <= 0) return;
        fpsOut = (1000.0 / av).ToString("0");
        ftOut = av.ToString("0.0");
        graphOut = L.T("lbl_13");
        if (hist.Length >= 50) {
            var sorted = hist.Skip(Math.Max(0, hist.Length - 300)).OrderByDescending(x => x).ToArray();
            int idx = Math.Max(0, (int)(sorted.Length * 0.01) - 1);
            double p99 = sorted[idx];
            if (p99 > 0) low1Out = (1000.0 / p99).ToString("0");
        }
    }

    void RefreshHud() {
        EnsureHudFonts();
        UpdateMonitorHz();
        if (cube != null) cube.dirty = true;
        string[] fields = gpu.Split(new[] { "  " }, StringSplitOptions.None);
        for (int i = 0; i < 4; i++) data[i] = fields.Length == 4 ? Dig(fields[i]) : "";
        data[4] = Dig(vram);
        data[5] = Dig(cpu);
        data[6] = Sensors.temp;
        data[7] = Sensors.power;
        data[8] = clockMHz > 0 ? clockMHz.ToString() : "";
        data[9] = Dig(ram);

        foreach (int i in new[] { 1, 6 }) {
            units[i] = extra[10] ? "°F" : "°C";
            double deg;
            if (extra[10] && data[i] != "" && double.TryParse(data[i].Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out deg)) {
                data[i] = Math.Round(deg * 1.8 + 32.0).ToString("0", CultureInfo.InvariantCulture);
            }
        }

        lock (frames) {
            bool alive = age.IsRunning && age.ElapsedMilliseconds < 1800;
            history = alive ? SnapshotTail(frames, 1000) : new double[0];
        }
        ComputeFrameMetrics(history, out data[10], out data[11], out data[12], out data[13]);
        Render(null);
        SyncVisibility();
        if (Visible) { Place(); Invalidate(); }
        if (panel != null && panel.Visible) Live();
    }

    void Render(Graphics g, int only = -1) {
        if (g != null) {
            if (!previewing) {
                g.Clear(Color.FromArgb(17, 20, 24));
                if (naturalW > 0 && naturalH > 0) g.ScaleTransform((float)Width / naturalW, (float)Height / naturalH);
            }
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            g.SmoothingMode = SmoothingMode.AntiAlias;
        }
        int x = 13, y = 8, max = 0, rows = 0;
        Action<string, Color, bool> text = (s, color, sub) => {
            var f = sub ? mini : large;
            float adv = sub ? miniAdv : largeAdv;
            if (g != null) {
                using (var br = new SolidBrush(color)) {
                    g.DrawString(s, f, br, x, y + (sub ? (int)Math.Round(size * 0.12) : 0), StringFormat.GenericTypographic);
                }
            }
            x += (int)Math.Ceiling(adv * s.Length) + 2;
        };

        foreach (int k in order) {
            if (only >= 0 && k != only) continue;
            var ids = placement.Select(c => "0123456789abcd".IndexOf(c)).Where(i => i / 5 == k).Where(i => on[i] && data[i] != "").ToArray();
            var more = More(k);
            if (ids.Length == 0 && more.Length == 0) continue;
            if (rows > 0) {
                if (wide) {
                    x += gap / 2;
                    if (g != null) g.DrawLine(Pens.DimGray, x, 9, x, 9 + size);
                    x += gap - gap / 2;
                } else {
                    x = 13;
                    y += size + Math.Max(9, gap / 2);
                }
            }
            rows++;
            if (k == 2 ? ids.Contains(10) : ids.Any(i => i % 5 != 4)) {
                text(titles[k], colors[k], false);
                x += 8;
            }
            int j = 0;
            foreach (int i in ids) {
                if (j++ > 0) x += Math.Max(8, size / 2);
                if (i == 4 || i == 9 || i == 12) {
                    text(i == 4 ? "VRAM" : i == 9 ? "RAM" : "1% Low", i == 4 ? Color.FromArgb(205, 137, 236) : i == 9 ? Color.FromArgb(239, 140, 182) : colors[2], i == 12);
                    x += 5;
                }
                if (i == 13) {
                    int width = size * 6;
                    if (g != null) {
                        double[] a = graphOverride;
                        if (a == null) {
                            lock (frames) a = SnapshotTail(frames, width + 2);
                        }
                        for (int q = 1; q < Math.Min(width, a.Length); q++) {
                            g.DrawLine(graphPen,
                                x + width - q, y + size - (float)Math.Min(size, a[a.Length - q - 1] * size / 40.0),
                                x + width - q + 1, extra[16] ? y + size : y + size - (float)Math.Min(size, a[a.Length - q] * size / 40.0));
                        }
                    }
                    x += width;
                } else {
                    Color color = Color.WhiteSmoke;
                    int load;
                    if (i == 10 && extra[17] && int.TryParse(data[i], out load)) color = load < fpsLow ? Color.FromArgb(248, 113, 113) : load < fpsHigh ? Color.FromArgb(250, 204, 21) : Color.FromArgb(74, 222, 128);
                    if (((i == 0 && extra[5]) || (i == 5 && extra[7])) && int.TryParse(data[i], out load)) color = load >= 85 ? Color.FromArgb(248, 113, 113) : load >= 60 ? Color.FromArgb(250, 204, 21) : Color.WhiteSmoke;
                    text(data[i], color, false);
                    if (units[i] != "") text(units[i], Color.Gainsboro, true);
                }
            }
            foreach (string s in more) { x += 10; text(s, Color.WhiteSmoke, true); }
            max = Math.Max(max, x);
        }
        if (rows == 0 && only >= 0) { naturalW = naturalH = 0; return; }
        if (rows == 0) {
            if (g != null) g.DrawString("MiniHUD   Ctrl+Alt+M", hint, Brushes.Silver, 10, 8);
            max = 164;
        }
        if (g == null) { naturalW = max + 13; naturalH = y + size + 12; }
    }

    protected override void OnPaint(PaintEventArgs e) {
        if (large != null && naturalW > 0) Render(e.Graphics);
    }
}
