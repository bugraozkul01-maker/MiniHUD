using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

partial class Cube : Form {
    [StructLayout(LayoutKind.Sequential)]
    struct Pixel { public ushort size, version; public uint flags; public byte type, bits, r, rs, g, gs, b, bs, a, ash, acc, ar, ag, ab, aa, depth, stencil, aux, layer, res; public uint mask, v, damage; }

    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr w);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr w, IntPtr d);
    [DllImport("gdi32.dll")] static extern int ChoosePixelFormat(IntPtr d, ref Pixel p);
    [DllImport("gdi32.dll")] static extern bool SetPixelFormat(IntPtr d, int f, ref Pixel p);
    [DllImport("gdi32.dll")] static extern bool SwapBuffers(IntPtr d);

    const string GL = "opengl32.dll";
    [DllImport(GL)] static extern IntPtr wglCreateContext(IntPtr dc);
    [DllImport(GL)] static extern bool wglMakeCurrent(IntPtr dc, IntPtr context);
    [DllImport(GL)] static extern bool wglDeleteContext(IntPtr context);
    [DllImport(GL)] static extern void glViewport(int x, int y, int w, int h);
    [DllImport(GL)] static extern void glClearColor(float r, float g, float b, float a);
    [DllImport(GL)] static extern void glClear(int flags);
    [DllImport(GL)] static extern void glEnable(int what);
    [DllImport(GL)] static extern void glMatrixMode(int mode);
    [DllImport(GL)] static extern void glLoadIdentity();
    [DllImport(GL)] static extern void glFrustum(double l, double r, double b, double t, double n, double f);
    [DllImport(GL)] static extern void glTranslated(double x, double y, double z);
    [DllImport(GL)] static extern void glRotated(double angle, double x, double y, double z);
    [DllImport(GL)] static extern void glColor3f(float r, float g, float b);
    [DllImport(GL)] static extern void glVertex3d(double x, double y, double z);
    [DllImport(GL)] static extern void glBegin(int mode);
    [DllImport(GL)] static extern void glEnd();

    IntPtr dc, ctx;
    readonly Stopwatch sw = Stopwatch.StartNew();
    double last;
    public Action<double> report;
    public int count;

    protected override CreateParams CreateParams {
        get { var p = base.CreateParams; p.ClassStyle |= 32; return p; }
    }

    public Cube() {
        Text = L.T("cube_title_init");
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(330, 290);
        ResizeRedraw = true;
        ClientSize = new Size(900, 550);
        BackColor = Color.FromArgb(19, 21, 29);
        KeyPreview = true;
        KeyDown += (o, e) => { if (e.KeyCode == Keys.Escape) Close(); };
        SetStyle(ControlStyles.Opaque | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
    }

    protected override void OnShown(EventArgs e) {
        base.OnShown(e);
        dc = GetDC(Handle);
        var pf = new Pixel { size = (ushort)Marshal.SizeOf(typeof(Pixel)), version = 1, flags = 37, bits = 32, depth = 24 };
        int f = ChoosePixelFormat(dc, ref pf);
        if (f == 0 || !SetPixelFormat(dc, f, ref pf) || (ctx = wglCreateContext(dc)) == IntPtr.Zero || !wglMakeCurrent(dc, ctx)) {
            MessageBox.Show(L.T("cube_gl_err"), "MiniHUD", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            Close();
            return;
        }
        glEnable(0xB71);
        glClearColor(.067f, .073f, .1f, 1);
        StartPacing();
    }

    static readonly float[,] palette = { { .20f, .86f, .65f }, { .49f, .38f, .98f }, { .97f, .66f, .22f }, { .94f, .29f, .37f }, { .21f, .57f, 1f }, { .83f, .89f, 1f } };

    static void Face(int side, int i, int j) {
        int n = side / 2;
        float k = .83f + .05f * (i + j);
        glColor3f(palette[side, 0] * k, palette[side, 1] * k, palette[side, 2] * k);
        double z = side % 2 == 0 ? 1 : -1;
        for (int q = 0; q < 4; q++) {
            double x = (i - 1) * .663 + ((q == 0 || q == 3) ? -.312 : .312);
            double y = (j - 1) * .663 + (q < 2 ? -.312 : .312);
            glVertex3d(n == 0 ? z : x, n == 1 ? z : n == 0 ? x : y, n == 2 ? z : y);
        }
    }

    protected override void OnPaint(PaintEventArgs e) { }

    void DrawFrame() {
        if (ctx == IntPtr.Zero || WindowState == FormWindowState.Minimized) return;
        if (!wglMakeCurrent(dc, ctx)) return;
        double t = sw.Elapsed.TotalSeconds;
        int w = ClientSize.Width, h = Math.Max(1, ClientSize.Height);
        if (w < 1) return;
        UpdateOSD(w, h);
        int reserve = oh > 0 ? oh + 14 : 0;
        int room = Math.Max(1, h - reserve);
        double aspect = (double)w / room;
        double a = .445 * Math.Max(1, aspect), b = .445 * Math.Max(1, 1 / aspect);
        glViewport(0, bottom() ? reserve : 0, w, room);
        glClear(0x4100);
        glMatrixMode(0x1701);
        glLoadIdentity();
        glFrustum(-a, a, -b, b, 1, 40);
        glMatrixMode(0x1700);
        glLoadIdentity();
        glTranslated(0, 0, -5.4);
        glRotated(24 + 16 * Math.Sin(t * .62), 1, 0, 0);
        glRotated(36 + t * 37, 0, 1, 0);
        glRotated(t * 11, 0, 0, 1);

        glBegin(7);
        glColor3f(.025f, .028f, .04f);
        for (int axis = 0; axis < 3; axis++)
            for (int dir = -1; dir <= 1; dir += 2)
                for (int q = 0; q < 4; q++) {
                    double u = q == 0 || q == 3 ? -.995 : .995, v = q < 2 ? -.995 : .995, z = .995 * dir;
                    glVertex3d(axis == 0 ? z : u, axis == 1 ? z : axis == 0 ? u : v, axis == 2 ? z : v);
                }
        for (int s = 0; s < 6; s++)
            for (int i = 0; i < 3; i++)
                for (int j = 0; j < 3; j++)
                    Face(s, i, j);
        glEnd();

        DrawOSD(w, h);
#if DEBUG
        CaptureFrame(w, h);
#endif
        if (SwapBuffers(dc)) {
            double now = sw.Elapsed.TotalMilliseconds;
            if (last > 0 && now - last > 0 && now - last < 2000 && report != null) report(now - last);
            last = now;
            count++;
            Measured();
        }
    }

    protected override void OnFormClosed(FormClosedEventArgs e) {
        StopPacing();
        if (ctx != IntPtr.Zero && dc != IntPtr.Zero) {
            if (wglMakeCurrent(dc, ctx)) CleanupOSD();
            wglMakeCurrent(IntPtr.Zero, IntPtr.Zero);
            wglDeleteContext(ctx);
            ctx = IntPtr.Zero;
        }
        if (dc != IntPtr.Zero) {
            ReleaseDC(Handle, dc);
            dc = IntPtr.Zero;
        }
        base.OnFormClosed(e);
    }
}
