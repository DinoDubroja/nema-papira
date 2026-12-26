// Nema Papira - plays a sound when a printer runs out of paper. Lives in the tray.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: System.Reflection.AssemblyTitle("Nema Papira")]
[assembly: System.Reflection.AssemblyProduct("Nema Papira")]
[assembly: System.Reflection.AssemblyCompany("Nema Papira")]
[assembly: System.Reflection.AssemblyVersion("2.0.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("2.0.0.0")]

class TrayApp : Form
{
    readonly NotifyIcon tray = new NotifyIcon();
    readonly PrinterMonitor monitor = new PrinterMonitor();
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    Icon iconOk, iconAlert;
    int repeatsLeft;
    DateTime nextRepeat = DateTime.MaxValue;
    bool alerting;
    volatile bool quitting;
    SettingsForm settings;

    public TrayApp()
    {
        ShowInTaskbar = false;
        T.Pick();
        iconOk = MakeIcon(false);
        iconAlert = MakeIcon(true);

        tray.Icon = iconOk;
        tray.Text = T.S("app");
        tray.Visible = true;
        tray.DoubleClick += delegate { ShowStatus(); };
        BuildMenu();

        var force = Handle;   // create the window handle now, so BeginInvoke works though the form is never shown
        GC.KeepAlive(force);

        monitor.Start();
        timer.Interval = 1000;
        timer.Tick += delegate { Tick(); };
        timer.Start();

        BeginInvoke((Action)FirstRun);
    }

    protected override void SetVisibleCore(bool value) { base.SetVisibleCore(false); }

    void BuildMenu()
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add(T.S("menu.status"), null, delegate { ShowStatus(); });
        menu.Items.Add(T.S("menu.test"), null, delegate { PlayNow(); });
        menu.Items.Add(T.S("menu.stop"), null, delegate { StopAlert(); });
        var snooze = new ToolStripMenuItem(T.S("menu.snooze"));
        snooze.DropDownItems.Add(T.S("snooze.30m"), null, delegate { Snooze(30); });
        snooze.DropDownItems.Add(T.S("snooze.1h"), null, delegate { Snooze(60); });
        snooze.DropDownItems.Add(T.S("snooze.untilon"), null, delegate { Snooze(100000); });
        var unsnooze = new ToolStripMenuItem(T.S("snooze.off"), null, delegate { Snooze(0); });
        snooze.DropDownItems.Add(unsnooze);
        menu.Items.Add(snooze);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(T.S("menu.settings"), null, delegate { OpenSettings(); });
        menu.Items.Add(T.S("menu.history"), null, delegate { OpenHistory(); });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(T.S("menu.exit"), null, delegate { Quit(); });
        menu.Opening += delegate
        {
            unsnooze.Enabled = Config.SnoozeUntil > DateTime.Now;
        };
        tray.ContextMenuStrip = menu;
    }

    void FirstRun()
    {
        // The installer puts the default sound in place, but make sure a playable copy exists.
        try
        {
            Directory.CreateDirectory(Config.SoundsDir);
            if (Config.PlayPath == null || !File.Exists(Config.PlayPath)) Reprepare();
        }
        catch (Exception ex) { Diag.Log("firstrun", "preparing sound: " + ex.Message); }
    }

    // Re-decodes the chosen sound at the chosen volume, ready for instant playback.
    public void Reprepare()
    {
        try
        {
            string src = Config.SoundPath;
            if (!File.Exists(src)) { Config.PlayPath = null; return; }
            Config.PlayPath = Sound.Prepare(src, Config.Volume);
        }
        catch (Exception ex) { Diag.Log("prepare", "preparing sound: " + ex.Message); Config.PlayPath = null; }
    }

    void Tick()
    {
        monitor.RescueIfStuck();

        if (monitor.TakeNewlyOut()) StartAlert();

        // Icon and tooltip follow the current out-of-paper state.
        var outs = monitor.OutNames;
        tray.Icon = outs.Count > 0 ? iconAlert : iconOk;
        string tip = outs.Count == 0 ? T.S("app") : outs.Count == 1 ? T.F("tip.out", outs[0]) : T.S("tip.anyout");
        tray.Text = tip.Length > 60 ? tip.Substring(0, 60) : tip;

        if (outs.Count == 0) alerting = false;   // everything refilled

        // Repeat the sound if asked, while still out of paper and not muted by snooze/quiet hours.
        if (alerting && Config.RepeatSeconds > 0 && repeatsLeft > 0 && DateTime.Now >= nextRepeat)
        {
            if (outs.Count > 0 && CanPlayNow())
            {
                repeatsLeft--;
                nextRepeat = DateTime.Now.AddSeconds(Config.RepeatSeconds);
                Play(false);
            }
            else nextRepeat = DateTime.Now.AddSeconds(Config.RepeatSeconds);
        }
    }

    bool CanPlayNow()
    {
        if (DateTime.Now < Config.SnoozeUntil) return false;
        if (Config.InQuietHours(DateTime.Now)) return false;
        return true;
    }

    void StartAlert()
    {
        alerting = true;
        repeatsLeft = Config.RepeatSeconds > 0 ? Math.Max(0, Config.RepeatLimit) - 1 : 0;
        nextRepeat = DateTime.Now.AddSeconds(Config.RepeatSeconds);
        string reason = DateTime.Now < Config.SnoozeUntil ? "snoozed" : Config.InQuietHours(DateTime.Now) ? "quiet hours" : null;
        if (reason != null) { Diag.Write("out of paper but staying silent (" + reason + ")"); return; }
        Play(true);
    }

    void Play(bool first)
    {
        string path = Config.PlayPath;
        if (path == null) { Reprepare(); path = Config.PlayPath; }
        if (path == null) { Diag.Write("ALERT: no sound available to play"); return; }
        string why = Sound.Play(path);
        if (first) Diag.Write("ALERT sound: " + (why == null ? "played" : "FAILED - " + why));
    }

    void StopAlert() { alerting = false; repeatsLeft = 0; Sound.Stop(); }

    void PlayNow()
    {
        Reprepare();
        string why = Sound.Play(Config.PlayPath);
        if (why != null) MessageBox.Show(T.F("playfail", why), T.S("app"));
    }

    void Snooze(int minutes)
    {
        if (minutes <= 0) { Config.SnoozeUntil = DateTime.MinValue; Diag.Write("snooze cancelled"); }
        else { Config.SnoozeUntil = DateTime.Now.AddMinutes(minutes); Diag.Write("snoozed for " + minutes + " min"); StopAlert(); }
    }

    void ShowStatus()
    {
        var sb = new StringBuilder();
        HashSet<string> ignored = Config.IgnoredPrinters;
        var outs = new HashSet<string>(monitor.OutNames, StringComparer.OrdinalIgnoreCase);
        foreach (var r in monitor.Printers)
        {
            bool skip = ignored.Contains(r.Name);
            bool o = outs.Contains(r.Name);
            sb.AppendLine(r.Name + "  -  " + (o ? T.S("status.out") : T.S("status.ok")) + (skip ? "  " + T.S("status.ignored") : ""));
            sb.AppendLine("     " + T.S("status.port") + ": " + r.Port);
            sb.AppendLine("     Windows: " + r.PrinterWords + (r.RawJobs != 0 || r.JobText != "" ? "; " + r.JobWords : ""));
            if (r.Host != "") sb.AppendLine("     " + r.NetWords);
        }
        if (sb.Length == 0) sb.AppendLine(monitor.Ready ? T.S("status.none") : T.S("status.checking"));
        string problem = monitor.Problem;
        if (problem != "") sb.AppendLine().AppendLine(T.S("status.problem") + ": " + problem);
        if (Config.SnoozeUntil > DateTime.Now) sb.AppendLine().AppendLine(T.F("snoozing", Config.SnoozeUntil.ToString("HH:mm")));
        MessageBox.Show(sb.ToString(), T.S("status.title"));
    }

    void OpenHistory()
    {
        try { if (File.Exists(Config.HistoryFile)) Process.Start(new ProcessStartInfo("notepad.exe", "\"" + Config.HistoryFile + "\"") { UseShellExecute = true }); }
        catch (Exception ex) { Diag.Log("history", ex.Message); }
    }

    void OpenSettings()
    {
        if (settings != null && !settings.IsDisposed) { settings.Activate(); return; }
        settings = new SettingsForm(this, monitor);
        settings.FormClosed += delegate { settings = null; T.Pick(); BuildMenu(); };
        settings.Show();
    }

    public void Uninstall()
    {
        if (MessageBox.Show(T.S("uninstall.confirm"), T.S("app"), MessageBoxButtons.YesNo) != DialogResult.Yes) return;
        StopAlert();
        Config.RemoveAll();
        try { Directory.Delete(Config.SoundsDir, true); } catch { }
        // Hand off to the uninstaller for the files that are locked while we run.
        string unins = Path.Combine(Config.Dir, "uninstall.cmd");
        try { if (File.Exists(unins)) Process.Start(new ProcessStartInfo(unins) { UseShellExecute = true, WindowStyle = ProcessWindowStyle.Hidden }); }
        catch { }
        MessageBox.Show(T.F("uninstall.done", Config.Dir), T.S("app"));
        Quit();
    }

    void Quit()
    {
        quitting = true;
        StopAlert();
        timer.Stop();
        tray.Visible = false;
        Application.Exit();
    }

    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
    static Icon MakeIcon(bool alert)
    {
        using (var b = new Bitmap(32, 32))
        {
            using (var g = Graphics.FromImage(b))
            using (var body = new SolidBrush(alert ? Color.FromArgb(214, 48, 49) : Color.FromArgb(52, 120, 200)))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                g.FillRectangle(Brushes.White, 8, 2, 16, 13);     // sheet of paper
                g.DrawRectangle(Pens.Gray, 8, 2, 16, 13);
                g.FillRectangle(body, 2, 12, 28, 13);             // printer body
                g.FillRectangle(Brushes.White, 8, 20, 16, 10);    // output tray
                g.DrawRectangle(Pens.Gray, 8, 20, 16, 10);
            }
            IntPtr h = b.GetHicon();
            try { return (Icon)Icon.FromHandle(h).Clone(); }
            finally { DestroyIcon(h); }
        }
    }

    // ---- startup: one instance, install itself, replace an older running copy ----
    [STAThread]
    static int Main(string[] args)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        T.Pick();
        bool isNew;
        using (var m = new Mutex(true, "NemaPapira.SingleInstance", out isNew))
        {
            string me = Application.ExecutablePath;
            bool installed = string.Equals(me, Config.InstalledExe, StringComparison.OrdinalIgnoreCase);
            if (!isNew)
            {
                if (installed) { MessageBox.Show(T.S("running"), T.S("app")); return 0; }
                ReplaceRunningCopy(m);
            }
            try
            {
                Directory.CreateDirectory(Config.Dir);
                Directory.CreateDirectory(Config.SoundsDir);
                if (!installed) InstallFromNextTo(me);
            }
            catch (Exception ex) { MessageBox.Show("Could not set up:\n" + ex.Message, T.S("app")); return 1; }

            string build = "";
            try { using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion")) if (k != null) build = k.GetValue("CurrentBuild") + "." + k.GetValue("UBR"); } catch { }
            Diag.Write("--- started version " + Application.ProductVersion + ", Windows build " + build + ", " + (IntPtr.Size * 8) + "-bit, language " + (Config.Language == "" ? "auto" : Config.Language));

            var app = new TrayApp();
            Application.Run();
            GC.KeepAlive(app);
        }
        return 0;
    }

    // If run from somewhere other than the install folder (e.g. a first run from Downloads),
    // copy the exe and the bundled default sound into place.
    static void InstallFromNextTo(string exe)
    {
        CopyOver(exe, Config.InstalledExe);
        string dir = Path.GetDirectoryName(exe);
        foreach (string name in new[] { "default.mp3" })
        {
            string from = Path.Combine(dir, name), to = Path.Combine(Config.SoundsDir, name);
            try { if (File.Exists(from) && !File.Exists(to)) File.Copy(from, to, false); } catch { }
        }
        Config.StartWithWindows = true;
    }

    static void ReplaceRunningCopy(Mutex m)
    {
        int self = Process.GetCurrentProcess().Id;
        foreach (var p in Process.GetProcesses())
            try
            {
                if (p.Id == self || !p.ProcessName.StartsWith("NemaPapira", StringComparison.OrdinalIgnoreCase)) continue;
                p.Kill();
                p.WaitForExit(5000);
            }
            catch { }
        try { m.WaitOne(5000); } catch (AbandonedMutexException) { }
    }

    static void CopyOver(string from, string to)
    {
        if (string.Equals(from, to, StringComparison.OrdinalIgnoreCase)) return;
        for (int i = 0; ; i++)
            try { File.Copy(from, to, true); return; }
            catch (IOException) { if (i >= 10) throw; Thread.Sleep(300); }
    }
}
