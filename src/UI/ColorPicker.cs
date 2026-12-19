using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Forms;

class FlatMenuColors : ProfessionalColorTable {
    readonly Color bg, hover, border;
    public FlatMenuColors(bool dark, Color canvas, Color flat) {
        bg = dark ? Color.FromArgb(36, 38, 44) : Color.White;
        hover = dark ? Color.FromArgb(56, 60, 70) : Color.FromArgb(234, 238, 244);
        border = dark ? Color.FromArgb(68, 72, 82) : Color.FromArgb(212, 216, 224);
    }
    public override Color ToolStripDropDownBackground { get { return bg; } }
    public override Color MenuBorder { get { return border; } }
    public override Color MenuItemBorder { get { return hover; } }
    public override Color MenuItemSelected { get { return hover; } }
    public override Color MenuItemSelectedGradientBegin { get { return hover; } }
    public override Color MenuItemSelectedGradientEnd { get { return hover; } }
    public override Color ImageMarginGradientBegin { get { return bg; } }
    public override Color ImageMarginGradientMiddle { get { return bg; } }
    public override Color ImageMarginGradientEnd { get { return bg; } }
    public override Color SeparatorDark { get { return border; } }
    public override Color SeparatorLight { get { return bg; } }
}

class FlatMenuRenderer : ToolStripProfessionalRenderer {
    readonly Color textColor;
    public FlatMenuRenderer(bool dark, Color canvas, Color flat, Color ink)
        : base(new FlatMenuColors(dark, canvas, flat)) {
        RoundedEdges = false;
        textColor = ink;
    }
    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e) {
        e.TextColor = textColor;
        base.OnRenderItemText(e);
    }
}

class ColorPopup : Form {
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    static readonly Color[] Swatches = new Color[] {
        Color.FromArgb(63, 196, 134),
        Color.FromArgb(81, 176, 239),
        Color.FromArgb(252, 108, 105),
        Color.FromArgb(205, 137, 236),
        Color.FromArgb(239, 140, 182),
        Color.FromArgb(251, 191, 36),
        Color.FromArgb(45, 212, 191),
        Color.FromArgb(163, 230, 53),
        Color.FromArgb(249, 115, 22),
        Color.FromArgb(99, 102, 241),
        Color.FromArgb(244, 63, 94),
        Color.FromArgb(56, 189, 248),
        Color.FromArgb(226, 232, 240),
        Color.FromArgb(255, 255, 255)
    };

    readonly bool dark;
    readonly Color original;
    readonly Action<Color> onPreview;
    readonly TextBox hexBox;
    readonly Font hexFont = new Font("Consolas", 11f, FontStyle.Bold);
    readonly Font rgbFont = new Font("Segoe UI", 12, GraphicsUnit.Pixel);
    readonly Font btnFont = new Font("Segoe UI", 14, FontStyle.Bold, GraphicsUnit.Pixel);

    readonly Rectangle svRect = new Rectangle(18, 18, 284, 168);
    readonly Rectangle hueRect = new Rectangle(18, 200, 284, 18);
    readonly Rectangle okRect = new Rectangle(166, 344, 136, 36);
    readonly Rectangle cancelRect = new Rectangle(18, 344, 136, 36);

    float hue, sat, val;
    bool dragSV, dragHue, updatingHex;
    Point mousePos = new Point(-1, -1);
    int lastHoverIdx = -1;
    Bitmap svCache;
    float cachedHue = -1;
    Bitmap hueBar;

    public Color SelectedColor { get; private set; }

    public ColorPopup(string title, Color start, bool isDark, Icon icon, Action<Color> previewCallback) {
        dark = isDark;
        original = start;
        SelectedColor = start;
        onPreview = previewCallback;

        Text = title;
        Icon = icon;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(320, 396);
        DoubleBuffered = true;
        AutoScaleMode = AutoScaleMode.None;
        BackColor = dark ? Color.FromArgb(30, 32, 38) : Color.FromArgb(248, 249, 251);

        int en = dark ? 1 : 0;
        try { DwmSetWindowAttribute(Handle, 20, ref en, 4); } catch { }

        RgbToHsv(start, out hue, out sat, out val);
        BuildHueBar();

        hexBox = new TextBox {
            Location = new Point(78, 234),
            Size = new Size(106, 28),
            Font = hexFont,
            BorderStyle = BorderStyle.FixedSingle,
            BackColor = dark ? Color.FromArgb(44, 47, 55) : Color.White,
            ForeColor = dark ? Color.WhiteSmoke : Color.FromArgb(32, 35, 42),
            MaxLength = 7
        };
        hexBox.TextChanged += OnHexChanged;
        Controls.Add(hexBox);
        SyncHex();

        MouseDown += OnDown;
        MouseMove += OnMove;
        MouseUp += (o, e) => { dragSV = false; dragHue = false; };
        KeyPreview = true;
        KeyDown += (o, e) => {
            if (e.KeyCode == Keys.Escape) CancelAndClose();
            else if (e.KeyCode == Keys.Enter) { DialogResult = DialogResult.OK; Close(); }
        };
    }

    void CancelAndClose() {
        SelectedColor = original;
        if (onPreview != null) onPreview(original);
        DialogResult = DialogResult.Cancel;
        Close();
    }

    void SyncHex() {
        updatingHex = true;
        hexBox.Text = "#" + (SelectedColor.ToArgb() & 0xFFFFFF).ToString("X6");
        updatingHex = false;
    }

    void OnHexChanged(object sender, EventArgs e) {
        if (updatingHex) return;
        string s = hexBox.Text.Trim().TrimStart('#');
        int rgb;
        if (s.Length == 6 && int.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out rgb)) {
            Color c = Color.FromArgb(255, Color.FromArgb(rgb));
            SelectedColor = c;
            RgbToHsv(c, out hue, out sat, out val);
            if (onPreview != null) onPreview(c);
            Invalidate();
        }
    }

    void ApplyHsv() {
        SelectedColor = HsvToRgb(hue, sat, val);
        SyncHex();
        if (onPreview != null) onPreview(SelectedColor);
        Invalidate();
    }

    void UpdateFromSV(Point p) {
        sat = Math.Max(0f, Math.Min(1f, (p.X - svRect.X) / (float)svRect.Width));
        val = Math.Max(0f, Math.Min(1f, 1f - (p.Y - svRect.Y) / (float)svRect.Height));
        ApplyHsv();
    }

    void UpdateFromHue(Point p) {
        hue = Math.Max(0f, Math.Min(359.9f, (p.X - hueRect.X) / (float)hueRect.Width * 360f));
        ApplyHsv();
    }

    Rectangle SwatchRect(int i) {
        int col = i % 7;
        int row = i / 7;
        return new Rectangle(18 + col * 42, 274 + row * 30, 32, 22);
    }

    void OnDown(object sender, MouseEventArgs e) {
        if (e.Button != MouseButtons.Left) return;
        if (svRect.Contains(e.Location)) { dragSV = true; UpdateFromSV(e.Location); return; }
        if (hueRect.Contains(e.Location)) { dragHue = true; UpdateFromHue(e.Location); return; }
        for (int i = 0; i < Swatches.Length; i++) {
            if (SwatchRect(i).Contains(e.Location)) {
                SelectedColor = Swatches[i];
                RgbToHsv(SelectedColor, out hue, out sat, out val);
                SyncHex();
                if (onPreview != null) onPreview(SelectedColor);
                Invalidate();
                return;
            }
        }
        if (okRect.Contains(e.Location)) { DialogResult = DialogResult.OK; Close(); return; }
        if (cancelRect.Contains(e.Location)) { CancelAndClose(); return; }
    }

    void OnMove(object sender, MouseEventArgs e) {
        mousePos = e.Location;
        if (dragSV) { UpdateFromSV(e.Location); return; }
        if (dragHue) { UpdateFromHue(e.Location); return; }

        int hoverIdx = -1;
        if (svRect.Contains(e.Location)) hoverIdx = 100;
        else if (hueRect.Contains(e.Location)) hoverIdx = 101;
        else if (okRect.Contains(e.Location)) hoverIdx = 102;
        else if (cancelRect.Contains(e.Location)) hoverIdx = 103;
        else {
            for (int i = 0; i < Swatches.Length; i++) {
                if (SwatchRect(i).Contains(e.Location)) { hoverIdx = i; break; }
            }
        }
        Cursor = hoverIdx >= 0 ? Cursors.Hand : Cursors.Default;
        if (hoverIdx != lastHoverIdx) {
            lastHoverIdx = hoverIdx;
            Invalidate();
        }
    }

    void BuildHueBar() {
        hueBar = new Bitmap(hueRect.Width, hueRect.Height, PixelFormat.Format32bppArgb);
        for (int x = 0; x < hueRect.Width; x++) {
            Color c = HsvToRgb(x * 360f / hueRect.Width, 1f, 1f);
            for (int y = 0; y < hueRect.Height; y++) hueBar.SetPixel(x, y, c);
        }
    }

    void EnsureSvCache() {
        if (svCache != null && Math.Abs(cachedHue - hue) < 0.25f) return;
        if (svCache != null) svCache.Dispose();
        cachedHue = hue;
        svCache = new Bitmap(svRect.Width, svRect.Height, PixelFormat.Format32bppArgb);
        BitmapData bd = svCache.LockBits(new Rectangle(0, 0, svRect.Width, svRect.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        int stride = bd.Stride;
        byte[] buf = new byte[stride * svRect.Height];
        for (int y = 0; y < svRect.Height; y++) {
            float v = 1f - y / (float)(svRect.Height - 1);
            int row = y * stride;
            for (int x = 0; x < svRect.Width; x++) {
                float s = x / (float)(svRect.Width - 1);
                Color c = HsvToRgb(hue, s, v);
                int idx = row + x * 4;
                buf[idx] = c.B;
                buf[idx + 1] = c.G;
                buf[idx + 2] = c.R;
                buf[idx + 3] = 255;
            }
        }
        Marshal.Copy(buf, 0, bd.Scan0, buf.Length);
        svCache.UnlockBits(bd);
    }

    static void FillRounded(Graphics g, Rectangle r, int rad, Color c) {
        using (var path = new GraphicsPath())
        using (var b = new SolidBrush(c)) {
            int d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            g.FillPath(b, path);
        }
    }

    protected override void OnPaint(PaintEventArgs e) {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;

        Color ink = dark ? Color.WhiteSmoke : Color.FromArgb(35, 38, 45);
        Color sub = dark ? Color.FromArgb(165, 172, 182) : Color.FromArgb(100, 108, 120);
        Color flat = dark ? Color.FromArgb(50, 54, 64) : Color.FromArgb(228, 232, 238);
        Color accent = dark ? Color.FromArgb(29, 147, 161) : Color.FromArgb(22, 145, 163);

        EnsureSvCache();
        g.DrawImage(svCache, svRect);
        using (var pen = new Pen(dark ? Color.FromArgb(75, 80, 92) : Color.FromArgb(190, 196, 206))) {
            g.DrawRectangle(pen, svRect);
        }

        int sx = svRect.X + (int)(sat * svRect.Width);
        int sy = svRect.Y + (int)((1f - val) * svRect.Height);
        using (var p1 = new Pen(Color.Black, 3f))
        using (var p2 = new Pen(Color.White, 2f)) {
            g.DrawEllipse(p1, sx - 7, sy - 7, 14, 14);
            g.DrawEllipse(p2, sx - 6, sy - 6, 12, 12);
        }

        g.DrawImage(hueBar, hueRect);
        int hx = hueRect.X + (int)(hue / 360f * hueRect.Width);
        FillRounded(g, new Rectangle(hx - 4, hueRect.Y - 3, 8, hueRect.Height + 6), 3, Color.White);
        using (var hp = new Pen(Color.FromArgb(140, 0, 0, 0), 1.5f)) {
            g.DrawRectangle(hp, hx - 4, hueRect.Y - 3, 8, hueRect.Height + 6);
        }

        FillRounded(g, new Rectangle(18, 232, 48, 28), 8, SelectedColor);
        using (var sb = new SolidBrush(sub)) {
            string rgb = string.Format("R {0}  G {1}  B {2}", SelectedColor.R, SelectedColor.G, SelectedColor.B);
            g.DrawString(rgb, rgbFont, sb, 194, 239);
        }

        for (int i = 0; i < Swatches.Length; i++) {
            Rectangle sr = SwatchRect(i);
            FillRounded(g, sr, 6, Swatches[i]);
            if (Swatches[i].ToArgb() == SelectedColor.ToArgb() || sr.Contains(mousePos)) {
                using (var sp = new Pen(dark ? Color.White : Color.FromArgb(40, 44, 52), 2f)) {
                    g.DrawRectangle(sp, sr.X - 1, sr.Y - 1, sr.Width + 2, sr.Height + 2);
                }
            }
        }

        Color cBg = cancelRect.Contains(mousePos) ? (dark ? Color.FromArgb(66, 70, 82) : Color.FromArgb(212, 218, 226)) : flat;
        Color oBg = okRect.Contains(mousePos) ? Color.FromArgb(36, 168, 184) : accent;
        FillRounded(g, cancelRect, 9, cBg);
        FillRounded(g, okRect, 9, oBg);
        using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
        using (var b1 = new SolidBrush(ink))
        using (var b2 = new SolidBrush(Color.White)) {
            g.DrawString(L.T("btn_cancel"), btnFont, b1, cancelRect, sf);
            g.DrawString(L.T("btn_apply"), btnFont, b2, okRect, sf);
        }
    }

    protected override void Dispose(bool disposing) {
        if (disposing) {
            if (svCache != null) { svCache.Dispose(); svCache = null; }
            if (hueBar != null) { hueBar.Dispose(); hueBar = null; }
            hexFont.Dispose();
            rgbFont.Dispose();
            btnFont.Dispose();
        }
        base.Dispose(disposing);
    }

    static void RgbToHsv(Color c, out float h, out float s, out float v) {
        float r = c.R / 255f, g = c.G / 255f, b = c.B / 255f;
        float max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
        float d = max - min;
        h = 0f;
        if (d > 0.0001f) {
            if (max == r) h = 60f * (((g - b) / d) % 6f);
            else if (max == g) h = 60f * (((b - r) / d) + 2f);
            else h = 60f * (((r - g) / d) + 4f);
            if (h < 0f) h += 360f;
        }
        s = max <= 0.0001f ? 0f : d / max;
        v = max;
    }

    static Color HsvToRgb(float h, float s, float v) {
        float c = v * s;
        float x = c * (1f - Math.Abs((h / 60f) % 2f - 1f));
        float m = v - c;
        float r = 0, g = 0, b = 0;
        if (h < 60f) { r = c; g = x; }
        else if (h < 120f) { r = x; g = c; }
        else if (h < 180f) { g = c; b = x; }
        else if (h < 240f) { g = x; b = c; }
        else if (h < 300f) { r = x; b = c; }
        else { r = c; b = x; }
        return Color.FromArgb(255,
            Math.Max(0, Math.Min(255, (int)Math.Round((r + m) * 255))),
            Math.Max(0, Math.Min(255, (int)Math.Round((g + m) * 255))),
            Math.Max(0, Math.Min(255, (int)Math.Round((b + m) * 255))));
    }
}
