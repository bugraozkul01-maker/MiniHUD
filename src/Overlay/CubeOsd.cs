using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;

partial class Hud {
    readonly Queue<double> cubeFrames = new Queue<double>();

    Bitmap CubeOSD(int width, int height) {
        if (userHidden) return null;
        int oldW = naturalW, oldH = naturalH;
        string s10 = data[10], s11 = data[11], s12 = data[12], s13 = data[13];
        double[] cHist;
        lock (cubeFrames) cHist = SnapshotTail(cubeFrames, 1000);
        var groups = new List<int[]>();
        previewing = true;
        graphOverride = cHist;
        try {
            ComputeFrameMetrics(cHist, out data[10], out data[11], out data[12], out data[13]);
            foreach (int id in order) {
                Render(null, id);
                if (naturalW > 0) groups.Add(new[] { id, naturalW, naturalH, 0, 0 });
            }
            if (groups.Count == 0) return null;
            int row = 0, x = 0, max = 0, rh = groups[0][2], space = Math.Max(4, gap - 16);
            double factor = Math.Min(1.0, (width - 16.0) / groups.Max(a => a[1]));
            if (wide) {
                double fit = (width - 16.0) / (groups.Sum(a => a[1]) + space * (groups.Count - 1));
                if (fit >= .82) factor = Math.Min(1, fit);
            }
            foreach (var item in groups) {
                if (x > 0 && (!wide || (x + space + item[1]) * factor > width - 15.99)) { row++; x = 0; }
                if (x > 0) x += space;
                item[3] = x; item[4] = row * rh;
                x += item[1];
                max = Math.Max(max, x);
            }
            int total = (row + 1) * rh;
            factor = Math.Min(factor, .38 * height / total);
            var bmp = new Bitmap(Math.Max(1, (int)Math.Ceiling(max * factor)), Math.Max(1, (int)Math.Ceiling(total * factor)), PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp)) {
                g.Clear(Color.FromArgb(20, 22, 29));
                g.ScaleTransform((float)factor, (float)factor);
                foreach (var item in groups) {
                    var state = g.Save();
                    g.TranslateTransform(item[3], item[4]);
                    if (item[3] > 0) g.DrawLine(Pens.DimGray, -space / 2, 9, -space / 2, rh - 9);
                    Render(g, item[0]);
                    g.Restore(state);
                }
            }
            return bmp;
        } finally {
            data[10] = s10; data[11] = s11; data[12] = s12; data[13] = s13;
            graphOverride = null;
            naturalW = oldW; naturalH = oldH;
            previewing = false;
        }
    }
}

partial class Cube {
    public Func<int, int, Bitmap> osd;
    public Func<bool> bottom;
    public Func<int> align;
    public Func<float> opacity;
    public bool dirty = true;
    int ow, oh, prevW, prevH;
    uint texture;

    [DllImport(GL)] static extern void glDisable(int what);
    [DllImport(GL)] static extern void glGenTextures(int n, out uint id);
    [DllImport(GL)] static extern void glDeleteTextures(int n, ref uint id);
    [DllImport(GL)] static extern void glBindTexture(int target, uint id);
    [DllImport(GL)] static extern void glTexParameteri(int target, int p, int value);
    [DllImport(GL)] static extern void glTexImage2D(int target, int level, int internalFmt, int w, int h, int border, int fmt, int type, IntPtr data);
    [DllImport(GL)] static extern void glTexCoord2f(float u, float v);
    [DllImport(GL)] static extern void glColor4f(float r, float g, float b, float a);
    [DllImport(GL)] static extern void glBlendFunc(int src, int dst);
    [DllImport(GL)] static extern void glOrtho(double l, double r, double b, double t, double n, double f);
    const int tex = 3553;

    void UpdateOSD(int w, int h) {
        if (!dirty && w == prevW && h == prevH) return;
        dirty = false;
        prevW = w; prevH = h;
        using (var b = osd(w, h)) {
            if (b == null) { ow = oh = 0; return; }
            if (texture == 0) glGenTextures(1, out texture);
            glBindTexture(tex, texture);
            glTexParameteri(tex, 10241, 9729);
            glTexParameteri(tex, 10240, 9729);
            ow = b.Width; oh = b.Height;
            var info = b.LockBits(new Rectangle(0, 0, ow, oh), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try { glTexImage2D(tex, 0, 6408, ow, oh, 0, 32993, 5121, info.Scan0); } finally { b.UnlockBits(info); }
        }
    }

    void DrawOSD(int w, int h) {
        if (oh == 0) return;
        int x = align() == 0 ? (w - ow) / 2 : align() == 1 ? 8 : w - ow - 8;
        int y = bottom() ? h - oh - 7 : 7;
        glViewport(0, 0, w, h);
        glMatrixMode(0x1701); glLoadIdentity(); glOrtho(0, w, h, 0, -1, 1);
        glMatrixMode(0x1700); glLoadIdentity();
        glDisable(0xB71); glEnable(tex); glEnable(3042); glBlendFunc(770, 771);
        glBindTexture(tex, texture);
        glColor4f(1, 1, 1, opacity());
        glBegin(7);
        glTexCoord2f(0, 0); glVertex3d(x, y, 0);
        glTexCoord2f(1, 0); glVertex3d(x + ow, y, 0);
        glTexCoord2f(1, 1); glVertex3d(x + ow, y + oh, 0);
        glTexCoord2f(0, 1); glVertex3d(x, y + oh, 0);
        glEnd();
        glDisable(tex); glDisable(3042); glEnable(0xB71);
    }

    void CleanupOSD() {
        if (texture != 0) {
            glDeleteTextures(1, ref texture);
            texture = 0;
        }
    }
}
