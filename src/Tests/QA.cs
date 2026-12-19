using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

partial class Cube {
    [DllImport(GL)] static extern void glReadPixels(int x, int y, int w, int h, int format, int type, IntPtr data);
    public string shot;

    void CaptureFrame(int w, int h) {
        if (shot == null) return;
        using (var b = new Bitmap(w, h, PixelFormat.Format32bppRgb)) {
            var d = b.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
            glReadPixels(0, 0, w, h, 32993, 5121, d.Scan0);
            b.UnlockBits(d);
            b.RotateFlip(RotateFlipType.RotateNoneFlipY);
            b.Save(shot + ".png");
            Console.WriteLine(shot + " " + w + "x" + h + " OSD " + ow + "x" + oh + " frames=" + count);
            shot = null;
        }
    }
}

partial class Hud {
    void QA() {
        var t = new Timer { Interval = 800 };
        int stage = 0;
        t.Tick += (o, e) => {
            if (cube != null) Console.WriteLine(cube.Stats + "  " + cube.count);
            switch (stage++) {
                case 0:
                    for (int j = 0; j < 3; j++) {
                        PinGame(0, "");
                        foreground = 99999;
                        Parse("Application,ProcessID,SwapChainAddress,Runtime,SyncInterval,PresentFlags,Dropped,TimeInSeconds,msInPresentAPI," + new[] { "msBetweenPresents", "MsBetweenPresents", "FrameTime" }[j]);
                        for (int k = 0; k < 180; k++) {
                            foreground = k < 100 ? 99999 : own;
                            Parse("aces.exe,99999,0x01,DXGI,0,0,0,1.00,0.1,8.3333");
                        }
                        RefreshHud();
                        if (data[10] != "120" || frames.Count != 180) throw new Exception("CSV failed");
                        Console.WriteLine(FrameStatus() + " " + data[12]);
                    }
                    PinGame(12345, "Second");
                    Parse("aces.exe,99999,0x01,DXGI,0,0,0,1.00,0.1,8.3333");
                    if (frames.Count != 0) throw new Exception("pin");
                    var a = Export();
                    Import(a);
                    if (!System.Linq.Enumerable.SequenceEqual(a, Export())) throw new Exception("config");
                    Console.WriteLine("Profile PASS");
                    PinGame(0, "");
                    TestCube();
                    break;
                case 1: break;
                case 2: cube.ClientSize = new Size(1050, 460); cube.shot = "Wide"; break;
                case 3: cube.ClientSize = new Size(390, 520); cube.shot = "Narrow"; break;
                case 4: on[4] = false; on[2] = false; corner = 4; Changed(); cube.shot = "Toggled"; break;
                case 5: Toggle(); cube.shot = "Hide"; break;
                case 6: Toggle(); TestCube(); Console.WriteLine("QA PASS"); t.Stop(); Close(); break;
            }
        };
        t.Start();
    }
}
