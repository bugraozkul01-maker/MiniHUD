using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;

partial class Hud {
    readonly int own = Process.GetCurrentProcess().Id;
    volatile int foreground, pinned;
    volatile bool blocked;
    int appcol = -1;
    volatile string gameName = "";
    int headerSize;
    int accepted;
    string pendingChain = "";
    int pendingCount;
    volatile bool usingDxgiFallback;

    class StreamInfo { public string name; public long tick; public long windowStart; public int recent; }
    readonly Dictionary<int, StreamInfo> candidates = new Dictionary<int, StreamInfo>();

    static bool IsPidAllowed(int pid) {
        string name;
        return GameDetector.Classify(pid, "", out name);
    }

    static int Column(string[] fields, string key) {
        return Array.FindIndex(fields, x => x.Trim(' ', '"', '\t', '\uFEFF').Equals(key, StringComparison.OrdinalIgnoreCase));
    }

    bool GameLive() {
        lock (frames) {
            if (target == 0 || !age.IsRunning || age.ElapsedMilliseconds >= 2000) return false;
            if (testing) return frames.Count >= 2;
            if (frames.Count < 10) return false;
            if (usingDxgiFallback) return DxgiFps.GameFocused || foreground == own;
            // Only show HUD when the detected game itself (or MiniHUD Settings) is in the foreground!
            // Alt-Tabbing to Desktop, Chrome, Gemini, Discord, etc. automatically hides the HUD.
            return foreground == target || foreground == own;
        }
    }

    void CheckTargetAlive() {
        bool cleared = false;
        lock (frames) {
            if (target > 0 && (!GameDetector.IsProcessAlive(target) || (age.IsRunning && age.ElapsedMilliseconds >= 1800))) {
                candidates.Remove(target);
                GameDetector.Invalidate(target);
                target = 0; chain = null; frames.Clear(); age.Reset();
                gameName = ""; accepted = 0; pendingCount = 0; usingDxgiFallback = false;
                cleared = true;
            } else if (usingDxgiFallback && age.IsRunning && age.ElapsedMilliseconds >= 1800) {
                target = 0; chain = null; frames.Clear(); age.Reset();
                gameName = ""; accepted = 0; usingDxgiFallback = false;
                cleared = true;
            }
        }
        if (cleared) RefreshHud();
    }

    void FeedDxgiFrame(double ms) {
        if (double.IsNaN(ms) || ms <= 0 || ms > 250) return;
        lock (frames) {
            if (!usingDxgiFallback && age.IsRunning && age.ElapsedMilliseconds < 2200) return;
            if (!usingDxgiFallback) {
                usingDxgiFallback = true;
                target = -1; chain = null; frames.Clear(); accepted = 0;
                gameName = L.T("st_dxgi_game");
            }
            frames.Enqueue(ms);
            if (frames.Count > 3000) frames.Dequeue();
            age.Restart();
            accepted++;
        }
    }

    void FeedFrame(int id, string name, double ms, string swapKey) {
        if (id <= 0 || id == own || double.IsNaN(ms) || ms <= 0 || ms > 3000) return;

        string resolvedName = name;
        if (testing) {
            if (GameDetector.IsIgnoredName(name)) return;
        } else {
            if (!GameDetector.Classify(id, name, out resolvedName)) return;
        }

        lock (frames) {
            long now = Stopwatch.GetTimestamp();
            StreamInfo entry;
            if (!candidates.TryGetValue(id, out entry)) {
                if (candidates.Count >= 128) candidates.Remove(candidates.OrderBy(k => k.Value.tick).First().Key);
                candidates[id] = entry = new StreamInfo { name = resolvedName, windowStart = now };
            }
            entry.name = resolvedName;
            entry.tick = now;
            if (now - entry.windowStart > Stopwatch.Frequency) {
                entry.windowStart = now;
                entry.recent = 1;
            } else {
                entry.recent++;
            }

            int wanted = target;
            if (pinned > 0) {
                wanted = pinned;
            } else if (id == foreground) {
                wanted = id;
            } else if (foreground == own || testing) {
                // Only attach to a background game when MiniHUD's own Settings panel is focused (never while user is in Gemini/Desktop!)
                bool targetFresh = target > 0 && age.IsRunning && age.ElapsedMilliseconds < 1500 && !usingDxgiFallback;
                if (!targetFresh) {
                    StreamInfo curInfo = null;
                    if (target > 0) candidates.TryGetValue(target, out curInfo);
                    bool curAlive = curInfo != null && (now - curInfo.tick) < Stopwatch.Frequency * 2;
                    if (!curAlive || entry.recent >= Math.Max(6, curInfo.recent + 3)) wanted = id;
                }
            } else {
                // Foreground app is a non-game (Desktop, Gemini, Chrome, etc.) — do not hijack HUD onto random background processes
                return;
            }

            if (id != wanted) return;
            if (usingDxgiFallback || target != id) {
                usingDxgiFallback = false;
                target = id; chain = null; frames.Clear(); age.Reset();
                gameName = resolvedName; accepted = 0; pendingCount = 0;
            }
            if (ms > 250.0) {
                age.Restart();
                return;
            }
            if (swapKey != null) {
                if (chain != swapKey && age.IsRunning && age.ElapsedMilliseconds < 450) {
                    if (pendingChain != swapKey) { pendingChain = swapKey; pendingCount = 0; }
                    if (++pendingCount < 8) return;
                }
                if (chain != swapKey) { frames.Clear(); chain = swapKey; }
                pendingCount = 0;
            }
            frames.Enqueue(ms);
            if (frames.Count > 3000) frames.Dequeue();
            age.Restart();
            accepted++;
        }
    }

    // CSV parser retained for QA verification
    void Parse(string row) {
        if (string.IsNullOrWhiteSpace(row)) return;
        row = row.Replace("\0", "");
        var s = row.Split(',');
        if (row.IndexOf("ProcessID", StringComparison.OrdinalIgnoreCase) >= 0 && Column(s, "ProcessID") >= 0) {
            pidcol = Column(s, "ProcessID");
            appcol = Column(s, "Application");
            mscol = Column(s, "msBetweenPresents");
            if (mscol < 0) mscol = Column(s, "FrameTime");
            if (mscol < 0) mscol = Column(s, "MsBetweenDisplayChange");
            swapcol = Column(s, "SwapChainAddress");
            headerSize = s.Length;
            status = mscol < 0 ? L.T("st_csv_no_col") : L.T("st_csv_ready");
            return;
        }
        if (pidcol < 0 || mscol < 0 || s.Length < headerSize) return;
        int delta = appcol == 0 ? s.Length - headerSize : 0;
        int id;
        double ms;
        if (!int.TryParse(s[pidcol + delta].Trim(' ', '"'), out id) || id <= 0 || id == own ||
            !double.TryParse(s[mscol + delta].Trim(' ', '"'), NumberStyles.Float, CultureInfo.InvariantCulture, out ms) ||
            double.IsNaN(ms) || ms <= 0 || ms > 3000) return;
        string name = appcol < 0 ? "PID " + id : s[appcol].Trim(' ', '"');
        FeedFrame(id, name, ms, swapcol >= 0 ? s[swapcol + delta] : null);
    }

    string FrameStatus() {
        lock (frames) {
            if (age.IsRunning && age.ElapsedMilliseconds < 1800 && target != 0 && (testing || frames.Count >= 10)) {
                string src = usingDxgiFallback ? L.T("st_src_dxgi") : L.T("st_src_etw");
                return gameName + "   •   " + (data[10] == "" ? L.T("st_measuring") : data[10] + " FPS") + "   •   " + src;
            }
            if (EtwFps.Active) return L.T("st_etw_ready");
            if (DxgiFps.Active) return L.T("st_dxgi_ready") + (blocked ? L.T("st_dxgi_etw_hint") : "");
            if (blocked) return L.T("st_etw_blocked");
            return status;
        }
    }

    void PinGame(int id, string name) {
        lock (frames) {
            pinned = id;
            usingDxgiFallback = false;
            target = id;
            frames.Clear();
            age.Reset();
            chain = null;
            accepted = 0;
            gameName = name;
        }
        RefreshHud();
    }
}
