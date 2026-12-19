using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

static class FlagIcons {
    static readonly Dictionary<int, Bitmap> menuCache = new Dictionary<int, Bitmap>();

    static GraphicsPath RoundedRect(Rectangle r, int radius) {
        var p = new GraphicsPath();
        int d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        if (d < 2) { p.AddRectangle(r); return p; }
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public static void Draw(Graphics g, int langMode, int x, int y, int w, int h, bool dark) {
        var state = g.Save();
        try {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var rect = new Rectangle(x, y, w, h);

            if (langMode == 0) {
                // System / Auto globe icon
                int d = Math.Min(w, h);
                int gx = x + (w - d) / 2;
                int gy = y + (h - d) / 2;
                Color c = dark ? Color.FromArgb(148, 210, 224) : Color.FromArgb(22, 130, 148);
                using (var pen = new Pen(c, 1.4f)) {
                    g.DrawEllipse(pen, gx + 1, gy + 1, d - 2, d - 2);
                    g.DrawEllipse(pen, gx + d * 0.28f, gy + 1, d * 0.44f, d - 2);
                    g.DrawLine(pen, gx + 1, gy + d * 0.5f, gx + d - 1, gy + d * 0.5f);
                }
                return;
            }

            using (var clip = RoundedRect(rect, 3)) {
                g.SetClip(clip, CombineMode.Intersect);
                if (langMode == 2) {
                    // Turkey flag (TR)
                    using (var red = new SolidBrush(Color.FromArgb(227, 10, 23)))
                    using (var white = new SolidBrush(Color.White)) {
                        g.FillRectangle(red, rect);
                        float cy = y + h * 0.5f;
                        float rOut = h * 0.28f;
                        float rIn = h * 0.22f;
                        float cxOut = x + w * 0.36f;
                        float cxIn = x + w * 0.42f;
                        g.FillEllipse(white, cxOut - rOut, cy - rOut, rOut * 2f, rOut * 2f);
                        g.FillEllipse(red, cxIn - rIn, cy - rIn, rIn * 2f, rIn * 2f);

                        // 5-pointed star
                        float sx = x + w * 0.63f;
                        float srOut = h * 0.145f;
                        float srIn = srOut * 0.42f;
                        PointF[] pts = new PointF[10];
                        for (int i = 0; i < 10; i++) {
                            double ang = Math.PI + i * Math.PI / 5.0;
                            float rad = (i % 2 == 0) ? srOut : srIn;
                            pts[i] = new PointF(sx + (float)(Math.Cos(ang) * rad), cy + (float)(Math.Sin(ang) * rad));
                        }
                        g.FillPolygon(white, pts);
                    }
                } else if (langMode == 1) {
                    // United Kingdom / English flag (GB)
                    using (var blue = new SolidBrush(Color.FromArgb(1, 33, 105)))
                    using (var wPen = new Pen(Color.White, h * 0.24f))
                    using (var rDiag = new Pen(Color.FromArgb(200, 16, 46), h * 0.10f))
                    using (var wCross = new Pen(Color.White, h * 0.32f))
                    using (var rCross = new Pen(Color.FromArgb(200, 16, 46), h * 0.18f)) {
                        g.FillRectangle(blue, rect);
                        g.DrawLine(wPen, x, y, x + w, y + h);
                        g.DrawLine(wPen, x + w, y, x, y + h);
                        g.DrawLine(rDiag, x, y, x + w, y + h);
                        g.DrawLine(rDiag, x + w, y, x, y + h);
                        float cx = x + w * 0.5f, cy = y + h * 0.5f;
                        g.DrawLine(wCross, x, cy, x + w, cy);
                        g.DrawLine(wCross, cx, y, cx, y + h);
                        g.DrawLine(rCross, x, cy, x + w, cy);
                        g.DrawLine(rCross, cx, y, cx, y + h);
                    }
                } else if (langMode == 3) {
                    // Russia flag (RU)
                    float sh = h / 3f;
                    using (var white = new SolidBrush(Color.White))
                    using (var blue = new SolidBrush(Color.FromArgb(0, 57, 166)))
                    using (var red = new SolidBrush(Color.FromArgb(213, 43, 30))) {
                        g.FillRectangle(white, x, y, w, sh + 0.6f);
                        g.FillRectangle(blue, x, y + sh, w, sh + 0.6f);
                        g.FillRectangle(red, x, y + sh * 2f, w, h - sh * 2f + 1f);
                    }
                }
            }

            // Crisp subtle border around flag
            using (var border = RoundedRect(new Rectangle(x, y, w - 1, h - 1), 3))
            using (var pen = new Pen(Color.FromArgb(dark ? 90 : 70, dark ? 255 : 0, dark ? 255 : 0, dark ? 255 : 0), 1f)) {
                g.DrawPath(pen, border);
            }
        } finally {
            g.Restore(state);
        }
    }

    public static Bitmap MenuIcon(int langMode, bool dark) {
        int key = langMode * 2 + (dark ? 1 : 0);
        Bitmap bmp;
        if (menuCache.TryGetValue(key, out bmp)) return bmp;
        bmp = new Bitmap(22, 16, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp)) {
            g.Clear(Color.Transparent);
            Draw(g, langMode, 0, 1, 22, 14, dark);
        }
        menuCache[key] = bmp;
        return bmp;
    }

    public static void DisposeAll() {
        foreach (var bmp in menuCache.Values) {
            try { bmp.Dispose(); } catch { }
        }
        menuCache.Clear();
    }
}
