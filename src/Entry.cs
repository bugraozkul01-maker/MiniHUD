using System;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

partial class Hud {
    [STAThread]
    static void Main(string[] args) {
        if (args.Length == 2 && args[0] == "/sensor" && (args[1] == "1" || args[1] == "2")) {
            try {
                Console.WriteLine(Sensors.Worker(int.Parse(args[1])));
            } catch (System.Management.ManagementException e) {
                Console.WriteLine(e.ErrorCode == System.Management.ManagementStatus.InvalidNamespace ? "Kurulu / aktif degil" : e.ErrorCode.ToString());
            } catch {
                Console.WriteLine("WMI erisimi yok");
            }
            return;
        }

        SetProcessDPIAware();
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        bool relaunch = args.Contains("/relaunch");
        using (var mutex = new Mutex(false, "Local\\MiniHUD_Instance")) {
            bool acquired = false;
            try {
                acquired = mutex.WaitOne(relaunch ? 6000 : 400);
            } catch (AbandonedMutexException) {
                acquired = true;
            }
            if (!acquired) {
                MessageBox.Show(L.T("already_open"), "MiniHUD", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            try {
                var hud = new Hud(false);
                hud.testing = false;
#if DEBUG
                hud.testing = true;
                hud.QA();
#endif
                hud.Shown += (o, e) => hud.BeginInvoke(new Action(() => {
                    hud.SyncVisibility();
                    hud.Settings();
                    if (args.Contains("/cube")) hud.TestCube();
                }));
                Application.Run(hud);
            } finally {
                try { mutex.ReleaseMutex(); } catch { }
            }
        }
    }
}
