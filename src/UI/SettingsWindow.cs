using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

partial class Hud {
    class Surface : Form {
        public Surface() { DoubleBuffered = true; ResizeRedraw = true; }
    }
    class SliderZone {
        public int x, low, high, defVal;
        public Rectangle track, box;
        public Action<int> apply;
    }

    Surface panel;
    Cube cube;
    volatile bool cubeActive;
    int theme = 1;
    int langMode = 0; // 0 = System, 1 = English, 2 = Türkçe, 3 = Русский
    bool dark;
    readonly bool[] extra = new bool[18];
    int period = 500;

    string path7 { get { return Path.Combine(Path.GetDirectoryName(cfg), "preferences7.ini"); } }

    void Pref(bool write) {
        try {
            if (write) {
                if (testing) return;
                Directory.CreateDirectory(Path.GetDirectoryName(path7));
                File.WriteAllLines(path7, new[] {
                    theme.ToString(),
                    string.Concat(extra.Select(v => v ? "1" : "0")),
                    period.ToString(),
                    "",
                    onlyInGame ? "1" : "0",
                    langMode.ToString(),
                    fpsLow + "," + fpsHigh
                });
            } else {
                var a = File.ReadAllLines(path7);
                theme = Math.Max(0, Math.Min(2, int.Parse(a[0])));
                if (a[1].Length <= extra.Length) {
                    for (int j = 0; j < a[1].Length; j++) extra[j] = a[1][j] == '1';
                }
                period = Math.Max(250, Math.Min(2000, int.Parse(a[2])));
                if (a.Length > 4) onlyInGame = a[4].Trim() != "0";
                if (a.Length > 5) {
                    int lm;
                    if (int.TryParse(a[5].Trim(), out lm)) langMode = Math.Max(0, Math.Min(3, lm));
                }
                if (a.Length > 6) {
                    var fp = a[6].Split(',');
                    int lo, hi;
                    if (fp.Length == 2 && int.TryParse(fp[0].Trim(), out lo) && int.TryParse(fp[1].Trim(), out hi)) {
                        fpsLow = Math.Max(5, Math.Min(500, lo));
                        fpsHigh = Math.Max(fpsLow + 1, Math.Min(1000, hi));
                    }
                }
                L.Set(langMode);
                storeStatus = L.T("auto_save_on");
            }
        } catch {
            L.Set(langMode);
            storeStatus = L.T("auto_save_on");
        }
    }

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    void Theme() {
        dark = theme == 1 || (theme == 2 && (int)Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) == 0);
        int enabled = dark ? 1 : 0;
        if (panel != null && !panel.IsDisposed) {
            try { DwmSetWindowAttribute(panel.Handle, 20, ref enabled, 4); } catch { }
        }
    }

    void TestCube() {
        if (cube != null) { cube.Close(); return; }
        cube = new Cube { Icon = AppIcon() };
        cubeActive = true;
        cube.osd = CubeOSD;
        cube.bottom = () => corner >= 3;
        cube.align = () => corner % 3;
        cube.opacity = () => alpha * .01f;
        lock (cubeFrames) cubeFrames.Clear();
        cube.report = ms => {
            lock (cubeFrames) {
                cubeFrames.Enqueue(ms);
                if (cubeFrames.Count > 3000) cubeFrames.Dequeue();
            }
            if (cube != null) cube.dirty = true;
        };
        Rectangle previous = panel.Bounds, docked = Rectangle.Empty;
        var area = Screen.FromControl(panel).WorkingArea;
        if (panel.Visible && area.Width - panel.Width >= 396) {
            int cw = Math.Min(1020, area.Width - panel.Width - 56), ch = Math.Min(640, area.Height - 90);
            int start = area.Left + (area.Width - panel.Width - cw - 16) / 2;
            panel.Location = new Point(start, area.Top + (area.Height - panel.Height) / 2);
            docked = panel.Bounds;
            cube.StartPosition = FormStartPosition.Manual;
            cube.Bounds = new Rectangle(panel.Right + 16, area.Top + (area.Height - ch) / 2, cw, ch);
        }
        cube.FormClosed += (o, e) => {
            if (!panel.IsDisposed && panel.Bounds == docked) panel.Bounds = previous;
            cube = null;
            cubeActive = false;
            lock (cubeFrames) cubeFrames.Clear();
            RefreshHud();
        };
        cube.Show();
        Live();
    }

    void Live() { if (panel != null && !panel.IsDisposed && panel.Visible) panel.Invalidate(); }
    void Sync() { Live(); }

    readonly Font regular = new Font("Segoe UI", 14, GraphicsUnit.Pixel);
    readonly Font strong = new Font("Segoe UI", 16, FontStyle.Bold, GraphicsUnit.Pixel);
    readonly Font section = new Font("Segoe UI", 20, FontStyle.Bold, GraphicsUnit.Pixel);
    readonly Font symbol = new Font("Segoe MDL2 Assets", 17, GraphicsUnit.Pixel);
    readonly Font tiny = new Font("Segoe UI", 12, FontStyle.Bold, GraphicsUnit.Pixel);

    void DisposeUiFonts() {
        regular.Dispose();
        strong.Dispose();
        section.Dispose();
        symbol.Dispose();
        tiny.Dispose();
    }

    Color ink, sub, tint, flat, canvas;
    Graphics gg;
    Point pointer = new Point(-1, -1);
    Rectangle lastHoverRect = Rectangle.Empty;
    readonly Dictionary<Rectangle, Action> hits = new Dictionary<Rectangle, Action>();
    readonly List<SliderZone> sliders = new List<SliderZone>();
    SliderZone dragging;
    TextBox inlineBox;
    Font inlineFont;
    SliderZone editingZone;
    bool inlineBusy;
    float scale = 1;

    void CloseInline(bool commit) {
        if (inlineBusy || inlineBox == null) return;
        inlineBusy = true;
        try {
            if (commit && editingZone != null) {
                int v;
                if (int.TryParse(inlineBox.Text.Trim(), out v)) {
                    v = Math.Max(editingZone.low, Math.Min(editingZone.high, v));
                    editingZone.apply(v);
                    Pref(true);
                    Changed();
                }
            }
            if (panel != null && !panel.IsDisposed) panel.Controls.Remove(inlineBox);
            inlineBox.Dispose();
            inlineBox = null;
            if (inlineFont != null) { inlineFont.Dispose(); inlineFont = null; }
            editingZone = null;
            Live();
        } finally {
            inlineBusy = false;
        }
    }

    void OpenInline(SliderZone z, int currentVal) {
        CloseInline(true);
        if (panel == null || panel.IsDisposed) return;
        editingZone = z;
        inlineFont = new Font("Segoe UI", Math.Max(10f, 15f * scale), FontStyle.Bold, GraphicsUnit.Pixel);
        inlineBox = new TextBox {
            Text = currentVal.ToString(),
            TextAlign = HorizontalAlignment.Center,
            BorderStyle = BorderStyle.FixedSingle,
            Font = inlineFont,
            BackColor = dark ? Color.FromArgb(34, 37, 45) : Color.White,
            ForeColor = dark ? Color.White : Color.FromArgb(30, 33, 40),
            MaxLength = 5,
            Bounds = new Rectangle((int)(z.box.X * scale), (int)((z.box.Y + 3) * scale), (int)(z.box.Width * scale), (int)(Math.Max(24, z.box.Height - 6) * scale))
        };
        inlineBox.KeyDown += (o, e) => {
            if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; CloseInline(true); }
            else if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; CloseInline(false); }
        };
        inlineBox.LostFocus += (o, e) => CloseInline(true);
        panel.Controls.Add(inlineBox);
        inlineBox.Focus();
        inlineBox.SelectAll();
    }

    void ApplyDrag(SliderZone z, int px) {
        int v = z.low + (int)Math.Round(Math.Min(1.0, Math.Max(0.0, (px - z.x) / 239.0)) * (z.high - z.low));
        z.apply(v);
        RefreshHud();
        Live();
    }

    void Box(int x, int y, int w, int h, int r, Color c) {
        using (var p = new GraphicsPath())
        using (var b = new SolidBrush(c)) {
            int d = Math.Min(r * 2, Math.Min(w, h));
            if (d < 2) { gg.FillRectangle(b, x, y, w, h); return; }
            p.AddArc(x, y, d, d, 180, 90);
            p.AddArc(x + w - d, y, d, d, 270, 90);
            p.AddArc(x + w - d, y + h - d, d, d, 0, 90);
            p.AddArc(x, y + h - d, d, d, 90, 90);
            p.CloseFigure();
            gg.FillPath(b, p);
        }
    }

    void Txt(string v, int x, int y, Font f, Color c, int width = 0) {
        using (var b = new SolidBrush(c)) {
            if (width > 0) x += (width - (int)gg.MeasureString(v, f).Width) / 2;
            gg.DrawString(v, f, b, x, y);
        }
    }

    void Hit(int x, int y, int w, int h, Action a) { hits[new Rectangle(x, y, w, h)] = a; }

    void Button7(int x, int y, int w, string s, Action a, bool active = false) {
        var b = new Rectangle(x, y, w, 39);
        hits[b] = a;
        Box(x, y, w, 39, 10, active ? tint : b.Contains(pointer) ? Color.FromArgb(dark ? 64 : 215, dark ? 69 : 222, dark ? 74 : 226) : flat);
        Txt(s, x, y + 8, strong, active ? Color.White : ink, w);
    }

    void SmallReset(int x, int y, int w, string s, Action a) {
        var r = new Rectangle(x, y, w, 24);
        hits[r] = a;
        Box(x, y, w, 24, 7, r.Contains(pointer) ? Color.FromArgb(dark ? 66 : 214, dark ? 71 : 220, dark ? 82 : 228) : flat);
        Txt(s, x, y + 4, tiny, sub, w);
    }

    void NumPill(int x, int y, int w, int h, int value, int low, int high, Color dotColor, Action<int> apply) {
        var r = new Rectangle(x, y, w, h);
        bool hov = r.Contains(pointer);
        Box(x, y, w, h, 8, hov ? Color.FromArgb(dark ? 64 : 216, dark ? 68 : 222, dark ? 78 : 230) : flat);
        using (var pen = new Pen(hov ? tint : Color.FromArgb(dark ? 70 : 200, dark ? 74 : 205, dark ? 84 : 214), 1f)) {
            gg.DrawRectangle(pen, x + 1, y + 1, w - 2, h - 2);
        }
        Box(x + 8, y + (h - 8) / 2, 8, 8, 4, dotColor);
        Txt(value.ToString(), x + 18, y + (h - 19) / 2, strong, ink, w - 20);
        var zone = new SliderZone { x = x, low = low, high = high, defVal = value, track = Rectangle.Empty, box = r, apply = apply };
        hits[r] = () => OpenInline(zone, value);
    }

    void Switch(int col, int y, string name, string desc, bool enabled, Action a) {
        int x = 21 + col * 270;
        var r = new Rectangle(x - 7, y - 5, 262, 55);
        hits[r] = a;
        if (r.Contains(pointer)) Box(r.X, r.Y, r.Width, r.Height, 10, flat);
        Box(x, y + 9, 49, 27, 14, enabled ? tint : dark ? Color.FromArgb(83, 86, 94) : Color.FromArgb(213, 215, 218));
        int dx = x + (enabled ? 24 : 2);
        Box(dx, y + 12, 23, 23, 12, Color.FromArgb(45, 0, 0, 0));
        Box(dx, y + 11, 23, 23, 12, Color.White);
        Txt(name, x + 59, y, strong, ink);
        Txt(desc, x + 59, y + 23, regular, sub);
    }

    void Metric(int id, int col, int y, string hintText) {
        string d = data[id];
        Switch(col, y, MetricLabel(id), d == "" ? hintText : (id == 13 ? hintText : d + " " + units[id]), on[id], () => { on[id] = !on[id]; Changed(); });
    }

    void Option(int i, int col, int y, string title, string desc) {
        Switch(col, y, title, desc, extra[i], () => { extra[i] = !extra[i]; Pref(true); Changed(); });
    }

    static readonly int[] LangOrder = { 2, 1, 3, 0 }; // Türkçe, English, Русский, Sistem

    static string LangTitle(int mode) {
        if (mode == 2) return L.T("lang_tr");
        if (mode == 1) return L.T("lang_en");
        if (mode == 3) return L.T("lang_ru");
        return L.T("lang_system");
    }

    void LangButton(int x, int y, int w, int mode, bool active) {
        var b = new Rectangle(x, y, w, 39);
        hits[b] = () => SetLang(mode);
        Box(x, y, w, 39, 10, active ? tint : b.Contains(pointer) ? Color.FromArgb(dark ? 64 : 215, dark ? 69 : 222, dark ? 74 : 226) : flat);
        string text = LangTitle(mode);
        int textW = (int)gg.MeasureString(text, strong).Width;
        int flagW = 22, flagH = 15, sp = 9;
        int startX = x + Math.Max(10, (w - (flagW + sp + textW)) / 2);
        FlagIcons.Draw(gg, mode, startX, y + (39 - flagH) / 2, flagW, flagH, active ? true : dark);
        Txt(text, startX + flagW + sp, y + 8, strong, active ? Color.White : ink);
    }

    void Pick7(string[] names, Action<int> choose) {
        CloseInline(true);
        var pop = new ContextMenuStrip { ShowImageMargin = false, Font = regular, BackColor = dark ? Color.FromArgb(36, 38, 44) : Color.White, ForeColor = ink, Padding = new Padding(4) };
        pop.Renderer = new FlatMenuRenderer(dark, canvas, flat, ink);
        for (int i = 0; i < names.Length; i++) {
            int id = i;
            var item = new ToolStripMenuItem(names[id]) { Padding = new Padding(6, 5, 12, 5) };
            item.Click += (o, e) => choose(id);
            pop.Items.Add(item);
        }
        pop.Closed += (o, e) => panel.BeginInvoke(new Action(() => pop.Dispose()));
        pop.Show(Cursor.Position);
    }

    void PickLangMenu() {
        CloseInline(true);
        var pop = new ContextMenuStrip { ShowImageMargin = true, ImageScalingSize = new Size(22, 16), Font = regular, BackColor = dark ? Color.FromArgb(36, 38, 44) : Color.White, ForeColor = ink, Padding = new Padding(4) };
        pop.Renderer = new FlatMenuRenderer(dark, canvas, flat, ink);
        for (int i = 0; i < LangOrder.Length; i++) {
            int mode = LangOrder[i];
            string label = LangTitle(mode) + (mode == langMode ? "  ✓" : "");
            var item = new ToolStripMenuItem(label, FlagIcons.MenuIcon(mode, dark)) { Padding = new Padding(4, 5, 12, 5) };
            item.Click += (o, e) => SetLang(mode);
            pop.Items.Add(item);
        }
        pop.Closed += (o, e) => panel.BeginInvoke(new Action(() => pop.Dispose()));
        pop.Show(Cursor.Position);
    }

    void OpenColorPicker(int k) {
        CloseInline(true);
        Color before = colors[k];
        using (var dlg = new ColorPopup(L.Fmt("color_title", titles[k]), before, dark, AppIcon(), c => { colors[k] = c; RefreshHud(); Live(); })) {
            if (dlg.ShowDialog(panel) == DialogResult.OK) { colors[k] = dlg.SelectedColor; Changed(); }
            else { colors[k] = before; Changed(); }
        }
    }

    void Head(string s, int y) { Txt(s, 17, y, section, ink); }

    void Preview(int y, int height) {
        Box(18, y, 1064, height, 13, Color.FromArgb(21, 23, 28));
        var state = gg.Save();
        float ratio = Math.Min(1, Math.Min(1030f / Math.Max(1, naturalW), (height - 10f) / Math.Max(1, naturalH)));
        gg.TranslateTransform((1100 - ratio * naturalW) / 2, y + (height - ratio * naturalH) / 2);
        gg.ScaleTransform(ratio, ratio);
        previewing = true;
        try { Render(gg); } finally { previewing = false; gg.Restore(state); }
    }

    void Slider(int x, int y, string title, int value, int low, int high, int defVal, Action<int> apply) {
        Txt(title, x, y, strong, ink);
        int n = (value - low) * 239 / (high - low);
        Box(x, y + 43, 240, 5, 2, flat);
        Box(x, y + 43, n + 1, 5, 2, tint);
        Box(x + n - 10, y + 35, 22, 22, 11, Color.FromArgb(150, 130, 135, 138));
        Box(x + n - 9, y + 35, 20, 20, 10, Color.White);
        var valBox = new Rectangle(x + 262, y + 26, 68, 38);
        bool hoverBox = valBox.Contains(pointer);
        Box(valBox.X, valBox.Y, valBox.Width, valBox.Height, 9, hoverBox ? Color.FromArgb(dark ? 64 : 216, dark ? 68 : 222, dark ? 78 : 230) : flat);
        using (var pen = new Pen(hoverBox ? tint : Color.FromArgb(dark ? 70 : 200, dark ? 74 : 205, dark ? 84 : 214), 1f)) {
            gg.DrawRectangle(pen, valBox.X + 1, valBox.Y + 1, valBox.Width - 2, valBox.Height - 2);
        }
        Txt(value.ToString(), valBox.X, valBox.Y + 8, strong, ink, valBox.Width);
        var zone = new SliderZone { x = x, low = low, high = high, defVal = defVal, track = new Rectangle(x - 12, y + 24, 264, 38), box = valBox, apply = apply };
        sliders.Add(zone);
        hits[valBox] = () => OpenInline(zone, value);
        if (value != defVal) {
            SmallReset(x, y + 67, 168, L.Fmt("btn_reset_val", defVal), () => { CloseInline(false); apply(defVal); Pref(true); Changed(); });
        }
    }

    void Shift7(int group, int delta) {
        int a = Array.IndexOf(order, group), b = (a + delta + 3) % 3;
        order[a] = order[b]; order[b] = group;
        Changed();
    }

    void Move7(int id) {
        int ix = placement.IndexOf("0123456789abcd"[id]);
        int start = id / 5 * 5;
        placement = placement.Remove(ix, 1).Insert(start, "0123456789abcd"[id].ToString());
        Changed();
    }

    void Paint7(Graphics graphics) {
        gg = graphics;
        hits.Clear();
        sliders.Clear();
        gg.SmoothingMode = SmoothingMode.AntiAlias;
        gg.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        gg.ScaleTransform(scale, scale);

        canvas = dark ? Color.FromArgb(26, 28, 33) : Color.FromArgb(248, 249, 251);
        flat = dark ? Color.FromArgb(46, 49, 58) : Color.FromArgb(232, 235, 240);
        ink = dark ? Color.WhiteSmoke : Color.FromArgb(36, 39, 46);
        sub = dark ? Color.FromArgb(166, 173, 184) : Color.FromArgb(98, 104, 116);
        tint = dark ? Color.FromArgb(29, 147, 161) : Color.FromArgb(22, 145, 163);

        gg.Clear(canvas);
        Box(0, 0, 1100, 58, 0, dark ? Color.FromArgb(33, 35, 41) : Color.White);
        Box(0, 57, 1100, 1, 0, flat);
        Button7(12, 9, 92, cubeActive ? L.T("btn_stop") : L.T("btn_test"), TestCube, cubeActive);

        string[] tabs = { L.T("tab_metrics"), L.T("tab_extras"), L.T("tab_perf"), L.T("tab_visual"), L.T("tab_sensors") };
        int[] glyph = { 0xE9D9, 0xE74C, 0xE9D2, 0xE790, 0xE713 };
        for (int t = 0; t < 5; t++) {
            int x = 124 + t * 158, k = t;
            var rect = new Rectangle(x, 8, 153, 41);
            if (page == t || rect.Contains(pointer)) Box(x, 8, 153, 41, 11, flat);
            Txt(((char)glyph[t]).ToString(), x + 13, 20, symbol, ink);
            Txt(tabs[t], x + 38, 17, strong, ink);
            hits[rect] = () => { CloseInline(true); page = k; Live(); };
        }

        // Top-right quick controls: Language (Active Flag) • Theme (Sun/Moon) • Menu
        var langBtn = new Rectangle(918, 8, 54, 41);
        if (langBtn.Contains(pointer)) Box(langBtn.X, langBtn.Y, langBtn.Width, langBtn.Height, 10, flat);
        int activeFlag = L.Code == "tr" ? 2 : L.Code == "ru" ? 3 : 1;
        FlagIcons.Draw(gg, activeFlag, langBtn.X + 16, langBtn.Y + 13, 22, 15, dark);
        hits[langBtn] = PickLangMenu;

        var themeBtn = new Rectangle(978, 8, 50, 41);
        if (themeBtn.Contains(pointer)) Box(themeBtn.X, themeBtn.Y, themeBtn.Width, themeBtn.Height, 10, flat);
        Txt(dark ? "\uE706" : "\uE708", 994, 20, symbol, ink);
        hits[themeBtn] = Themes;

        var menuBtn = new Rectangle(1034, 8, 52, 41);
        if (menuBtn.Contains(pointer)) Box(menuBtn.X, menuBtn.Y, menuBtn.Width, menuBtn.Height, 10, flat);
        Txt("\uE700", 1051, 20, symbol, ink);
        hits[menuBtn] = () => Pick7(new[] { L.T("menu_prof_std"), L.T("menu_prof_min"), L.T("menu_prof_vert"), L.T("menu_toggle"), L.T("menu_exit") }, i => {
            if (i < 3) Profile(i); else if (i == 3) Toggle(); else Close();
        });

        if (page == 0) {
            Head(L.T("head_gpu"), 75);
            Metric(0, 0, 122, L.T("hint_gpu_load")); Metric(1, 1, 122, L.T("hint_gpu_temp")); Metric(4, 2, 122, L.T("hint_vram")); Metric(3, 3, 122, L.T("hint_gpu_clock"));
            Metric(2, 0, 184, L.T("hint_gpu_power")); Option(0, 1, 184, L.T("opt_vram_clock"), ExtraVal(0, L.T("desc_vram_clock"))); Option(1, 2, 184, L.T("opt_vram_temp"), ExtraVal(1, L.T("desc_vram_temp"))); Option(2, 3, 184, L.T("opt_fan_rpm"), ExtraVal(2, L.T("desc_fan_rpm")));
            Option(3, 0, 246, L.T("opt_gpu_model"), L.T("desc_gpu_model")); Option(4, 1, 246, L.T("opt_voltage"), ExtraVal(4, L.T("desc_voltage"))); Option(5, 2, 246, L.T("opt_gpu_color_load"), L.T("desc_load_scale")); Option(6, 3, 246, L.T("opt_fan_pct"), ExtraVal(6, L.T("desc_fan_pct")));
            Head(L.T("head_cpu"), 316);
            Metric(5, 0, 361, L.T("hint_cpu_load")); Metric(6, 1, 361, L.T("hint_cpu_temp")); Metric(7, 2, 361, L.T("hint_cpu_power")); Metric(8, 3, 361, L.T("hint_cpu_clock"));
            Option(7, 0, 424, L.T("opt_cpu_color_load"), L.T("desc_load_scale")); Option(8, 1, 424, L.T("opt_peak_clock"), L.T("desc_peak_clock")); Option(9, 2, 424, L.T("opt_threads"), L.T("desc_threads")); Option(10, 3, 424, L.T("opt_fahrenheit"), L.T("desc_fahrenheit"));
            Head(L.T("head_mem"), 495);
            Metric(9, 0, 541, L.T("hint_ram")); Option(11, 1, 541, L.T("opt_free_ram"), L.T("desc_free_ram")); Option(12, 2, 541, L.T("opt_ram_pct"), L.T("desc_ram_pct")); Option(13, 3, 541, L.T("opt_clock"), L.T("desc_clock"));
            Preview(613, 76);
        } else if (page == 1) {
            Head(L.T("head_profile"), 74);
            string[] profNames = { L.T("prof_std"), L.T("prof_min"), L.T("prof_vert") };
            for (int i = 0; i < 3; i++) { int k = i; Button7(20 + 355 * i, 112, 344, profNames[i], () => Profile(k), i == slot); }

            Head(L.T("head_theme"), 174);
            string[] themeNames = { L.T("theme_light"), L.T("theme_dark"), L.T("theme_system") };
            for (int i = 0; i < 3; i++) { int k = i; Button7(20 + 355 * i, 212, 344, themeNames[i], () => SetTheme(k), i == theme); }

            Head(L.T("head_lang"), 274);
            for (int i = 0; i < LangOrder.Length; i++) {
                int mode = LangOrder[i];
                LangButton(20 + 268 * i, 312, 254, mode, mode == langMode);
            }

            Head(L.T("head_hotkeys"), 376);
            string[] keys = { L.T("hk_h"), L.T("hk_v"), L.T("hk_k"), L.T("hk_m"), L.T("hk_q") };
            for (int i = 0; i < 5; i++) Txt("Ctrl + Alt + " + keys[i], 20 + i % 3 * 355, 414 + i / 3 * 38, strong, ink);

            Button7(20, 508, 252, !userHidden ? L.T("btn_hide_hud") : L.T("btn_show_hud"), Toggle);
            Button7(288, 508, 252, L.T("btn_quit"), Close);
            Preview(570, 116);
        } else if (page == 2) {
            Head(L.T("head_frames"), 80);
            string[] frameHints = { L.T("hint_fps"), L.T("hint_ft"), L.T("hint_low1"), L.T("hint_graph") };
            for (int i = 0; i < 4; i++) Metric(10 + i, i, 131, frameHints[i]);
            Option(14, 0, 193, L.T("opt_low01"), L.T("desc_low01"));
            Option(15, 1, 193, L.T("opt_frame_cnt"), L.T("desc_frame_cnt"));
            Option(16, 2, 193, L.T("opt_histogram"), L.T("desc_histogram"));
            string fpsDesc = string.Format("<{0}  •  {0}–{1}  •  {2}+", fpsLow, Math.Max(fpsLow, fpsHigh - 1), fpsHigh);
            Option(17, 3, 193, L.T("opt_color_fps"), fpsDesc);

            // Clickable inline FPS color threshold boxes (MangoHud fps_value=30,60 style)
            Txt(L.T("fps_thresh_lbl"), 831, 248, regular, sub);
            NumPill(831, 270, 72, 34, fpsLow, 5, 500, Color.FromArgb(248, 113, 113), v => {
                fpsLow = v;
                if (fpsHigh <= fpsLow) fpsHigh = fpsLow + 1;
            });
            Txt("/", 907, 277, strong, sub);
            NumPill(922, 270, 72, 34, fpsHigh, 6, 1000, Color.FromArgb(74, 222, 128), v => {
                fpsHigh = v;
                if (fpsLow >= fpsHigh) fpsLow = Math.Max(5, fpsHigh - 1);
            });
            if (fpsLow != 30 || fpsHigh != 60) {
                SmallReset(1002, 275, 78, L.T("fps_thresh_reset"), () => { CloseInline(false); fpsLow = 30; fpsHigh = 60; Pref(true); Changed(); });
            }

            Head(L.T("head_gl_test"), 256);
            Button7(20, 306, 253, cubeActive ? L.T("btn_cube_stop") : L.T("btn_cube_start"), TestCube, true);
            Txt(cubeActive ? cube.Stats : L.T("cube_hint"), 290, 315, regular, sub);
            Head(L.T("head_auto_fps"), 366);
            Box(20, 408, 1060, 44, 10, flat);
            Box(34, 424, 12, 12, 6, GameLive() ? Color.FromArgb(63, 196, 134) : (EtwFps.Active || DxgiFps.Active) ? Color.FromArgb(251, 191, 36) : Color.FromArgb(252, 108, 105));
            Txt(FrameStatus(), 58, 419, strong, ink);
            Slider(24, 466, L.T("slider_period"), period, 250, 2000, 500, v => period = v);
            Button7(412, 492, 200, L.T("btn_refresh_stream"), RestartCapture);
            Button7(626, 492, 216, L.T("btn_grant_etw"), GrantEtwPermission);
            if (!Sensors.admin) Button7(856, 492, 224, L.T("btn_run_admin"), RelaunchAdmin, blocked);
            else Button7(856, 492, 224, L.T("btn_admin_active"), RestartCapture, false);
            Preview(576, 110);
        } else if (page == 3) {
            Head(L.T("head_layout"), 77);
            Switch(0, 127, L.T("opt_horizontal"), L.T("desc_horizontal"), wide, LayoutSwitch);
            Switch(1, 127, L.T("opt_only_game"), L.T("desc_only_game"), onlyInGame, () => { onlyInGame = !onlyInGame; Pref(true); Changed(); });
            string[] posNames = { L.T("pos_0"), L.T("pos_1"), L.T("pos_2"), L.T("pos_3"), L.T("pos_4"), L.T("pos_5") };
            Button7(580, 129, 254, posNames[corner] + "  ▾", () => Pick7(posNames, i => { corner = i; Changed(); }));
            Slider(26, 200, L.T("slider_font"), size, 14, 32, 20, v => size = v);
            Slider(385, 200, L.T("slider_alpha"), alpha, 40, 100, 84, v => alpha = v);
            Slider(742, 200, L.T("slider_gap"), gap, 8, 60, 24, v => gap = v);
            Head(L.T("head_colors"), 316);
            Color[] defCols = new[] { Color.FromArgb(63, 196, 134), Color.FromArgb(81, 176, 239), Color.FromArgb(252, 108, 105) };
            int rx = 240;
            if (colors[0].ToArgb() != defCols[0].ToArgb() || colors[1].ToArgb() != defCols[1].ToArgb() || colors[2].ToArgb() != defCols[2].ToArgb()) {
                SmallReset(rx, 318, 168, L.T("btn_reset_colors"), () => { colors = new[] { defCols[0], defCols[1], defCols[2] }; Changed(); });
                rx += 180;
            }
            if (order[0] != 0 || order[1] != 1 || order[2] != 2 || placement != "0123456789abcd") {
                SmallReset(rx, 318, 176, L.T("btn_reset_order"), () => { order = new[] { 0, 1, 2 }; placement = "0123456789abcd"; Changed(); });
            }
            for (int j = 0; j < 3; j++) {
                int k = order[j], x = 19 + j * 356;
                string hex = "#" + (colors[k].ToArgb() & 0xffffff).ToString("X6");
                Button7(x, 370, 194, "      " + titles[k] + "  " + hex, () => OpenColorPicker(k));
                Box(x + 12, 379, 22, 22, 7, colors[k]);
                Button7(x + 202, 370, 56, "←", () => Shift7(k, -1));
                Button7(x + 264, 370, 58, "→", () => Shift7(k, 1));
                Button7(x, 424, 322, L.T("btn_first_metric"), () => Pick7(Enumerable.Range(k * 5, k == 2 ? 4 : 5).Select(i => MetricLabel(i)).ToArray(), i => Move7(k * 5 + i)));
            }
            Preview(515, 160);
        } else {
            Head(L.T("head_hardware"), 75);
            Button7(20, 123, 650, Cards.current.name + (Cards.current.pci != "" ? "  [" + Cards.current.pci + "]" : "") + "   ▾",
                () => Pick7(Cards.list.Select(c => c.vendorName + "  •  " + c.name + (c.pci != "" ? "  (" + c.pci + ")" : "")).ToArray(), i => { Cards.selected = i; Sample(); Changed(); }));
            Button7(700, 123, 368, L.T("btn_scan_sys"), () => {
                long k = Cards.current.luid;
                Cards.Find();
                Cards.selected = Math.Max(0, Cards.list.FindIndex(c => c.luid == k));
                Sensors.Scan();
                Sample();
                Changed();
            }, true);
            Head(L.T("head_live"), 201);
            string cpuSrc = string.IsNullOrEmpty(Sensors.active) ? L.T("cpu_sensor_none") : Sensors.active;
            string cpuLine = cpu + "   " + clockMHz + " MHz"
                + (Sensors.temp != "" ? "   " + Sensors.temp + " °C" : "")
                + (Sensors.power != "" ? "   " + Sensors.power + " W" : "")
                + "   •   " + cpuSrc;
            string[] rows = { L.T("row_gpu"), L.T("row_vram"), L.T("row_cpu"), L.T("row_ram"), L.T("row_display"), L.T("row_game") };
            string[] details = {
                Cards.current.Summary() + "   •   " + gpu.Replace("--", "").Trim(),
                vram,
                cpuLine,
                ram,
                monitorHz.ToString("0.##") + " Hz",
                FrameStatus()
            };
            for (int i = 0; i < 6; i++) {
                Txt(rows[i], 22, 246 + i * 42, strong, ink);
                Txt(details[i], 240, 246 + i * 42, regular, sub);
            }
            Head(L.T("head_conf"), 515);
            Button7(20, 565, 251, L.T("btn_import"), () => ConfigDialog(false));
            Button7(287, 565, 251, L.T("btn_export"), () => ConfigDialog(true));
            Txt(L.T("conf_note"), 564, 574, regular, sub);
            Txt(storeStatus, 20, 651, regular, sub);
        }
    }

    void Themes() { Pick7(new[] { L.T("theme_light"), L.T("theme_dark"), L.T("theme_system") }, SetTheme); }
    void SetTheme(int k) { theme = k; Theme(); Pref(true); Live(); }

    void SetLang(int k) {
        langMode = Math.Max(0, Math.Min(3, k));
        L.Set(langMode);
        storeStatus = L.T("auto_save_on");
        RebuildTrayMenu();
        Pref(true);
        RefreshHud();
        Live();
    }

    void Settings() {
        if (panel != null && !panel.IsDisposed) {
            panel.Show();
            panel.WindowState = FormWindowState.Normal;
            panel.Activate();
            return;
        }
        var area = Screen.PrimaryScreen.WorkingArea;
        scale = Math.Min(1, Math.Min((area.Width - 24) / 1100f, (area.Height - 56) / 706f));
        panel = new Surface {
            Text = "MiniHUD",
            Icon = AppIcon(),
            ClientSize = new Size((int)(1100 * scale), (int)(706 * scale)),
            StartPosition = FormStartPosition.CenterScreen,
            FormBorderStyle = FormBorderStyle.FixedSingle,
            MaximizeBox = false,
            AutoScaleMode = AutoScaleMode.None
        };
        Theme();
        panel.Paint += (o, e) => Paint7(e.Graphics);
        panel.FormClosing += (o, e) => {
            CloseInline(true);
            if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; panel.Hide(); }
        };
        panel.MouseMove += (o, e) => {
            pointer = new Point((int)(e.X / scale), (int)(e.Y / scale));
            if (dragging != null && (e.Button & MouseButtons.Left) != 0) {
                ApplyDrag(dragging, pointer.X);
                return;
            }
            Rectangle hovered = hits.Keys.FirstOrDefault(r => r.Contains(pointer));
            if (hovered.IsEmpty) {
                var sl = sliders.FirstOrDefault(s => s.track.Contains(pointer));
                if (sl != null) hovered = sl.track;
            }
            panel.Cursor = !hovered.IsEmpty ? Cursors.Hand : Cursors.Default;
            if (hovered != lastHoverRect) {
                lastHoverRect = hovered;
                Live();
            }
        };
        panel.MouseLeave += (o, e) => {
            pointer = new Point(-1, -1);
            if (!lastHoverRect.IsEmpty) {
                lastHoverRect = Rectangle.Empty;
                Live();
            }
        };
        panel.MouseDown += (o, e) => {
            if (e.Button != MouseButtons.Left) return;
            pointer = new Point((int)(e.X / scale), (int)(e.Y / scale));
            var sl = sliders.FirstOrDefault(s => s.track.Contains(pointer));
            if (sl != null) { CloseInline(true); dragging = sl; ApplyDrag(sl, pointer.X); return; }
            var act = hits.FirstOrDefault(p => p.Key.Contains(pointer)).Value;
            if (act != null) act(); else CloseInline(true);
        };
        panel.MouseUp += (o, e) => {
            if (dragging != null) { dragging = null; Pref(true); Save(); Live(); }
        };
        panel.Show();
        panel.Activate();
    }
}
