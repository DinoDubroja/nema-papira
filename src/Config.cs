// Where settings are stored (per user, no admin rights needed) and the Windows notification-sound switch.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Microsoft.Win32;

static class Config
{
    public const string AppName = "Nema Papira";
    public static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NemaPapira");
    public static readonly string InstalledExe = Path.Combine(Dir, "NemaPapira.exe");
    public static readonly string HistoryFile = Path.Combine(Dir, "history.txt");
    public static readonly string SoundsDir = Path.Combine(Dir, "Sounds");
    const string Key = @"Software\NemaPapira";
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string ToastKey = @"Software\Microsoft\Windows\CurrentVersion\Notifications\Settings";

    public static string Get(string name)
    {
        using (var k = Registry.CurrentUser.OpenSubKey(Key)) return k == null ? null : k.GetValue(name) as string;
    }
    public static void Set(string name, string value)
    {
        using (var k = Registry.CurrentUser.CreateSubKey(Key))
        {
            if (value == null) k.DeleteValue(name, false); else k.SetValue(name, value);
        }
    }
    public static int GetInt(string name, int def)
    {
        int v; return int.TryParse(Get(name), out v) ? v : def;
    }

    // Which sound to play. "" or missing means the built-in default.
    public static string SoundFileName { get { return Get("Sound"); } set { Set("Sound", value); } }
    public static string SoundPath
    {
        get
        {
            string f = SoundFileName;
            return string.IsNullOrEmpty(f) ? Path.Combine(SoundsDir, "default.mp3") : Path.Combine(SoundsDir, f);
        }
    }
    public static string PlayPath
    {
        get { string f = Get("Play"); return string.IsNullOrEmpty(f) ? null : Path.Combine(SoundsDir, f); }
        set { Set("Play", value == null ? null : Path.GetFileName(value)); }
    }

    public static int Volume { get { return Math.Max(0, Math.Min(100, GetInt("Volume", 90))); } set { Set("Volume", value.ToString()); } }
    public static int RepeatSeconds { get { return GetInt("RepeatSeconds", 0); } set { Set("RepeatSeconds", value.ToString()); } }   // 0 = play once
    public static int RepeatLimit { get { return GetInt("RepeatLimit", 20); } set { Set("RepeatLimit", value.ToString()); } }        // most repeats for one run-out

    // Quiet hours: minutes from midnight. Equal start and end means off.
    public static int QuietStart { get { return GetInt("QuietStart", 0); } set { Set("QuietStart", value.ToString()); } }
    public static int QuietEnd { get { return GetInt("QuietEnd", 0); } set { Set("QuietEnd", value.ToString()); } }
    public static bool QuietOn { get { return QuietStart != QuietEnd; } }

    public static bool InQuietHours(DateTime now)
    {
        if (!QuietOn) return false;
        int m = now.Hour * 60 + now.Minute, a = QuietStart, b = QuietEnd;
        return a < b ? (m >= a && m < b) : (m >= a || m < b);   // b < a means the span crosses midnight
    }

    // Snooze: no sound until this moment (stored as a sortable timestamp).
    public static DateTime SnoozeUntil
    {
        get { DateTime d; return DateTime.TryParse(Get("SnoozeUntil"), null, System.Globalization.DateTimeStyles.RoundtripKind, out d) ? d : DateTime.MinValue; }
        set { Set("SnoozeUntil", value.ToString("o")); }
    }

    public static HashSet<string> IgnoredPrinters
    {
        get
        {
            var h = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string s in (Get("Ignore") ?? "").Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries)) h.Add(s);
            return h;
        }
        set { Set("Ignore", value == null ? "" : string.Join("\n", new List<string>(value).ToArray())); }
    }

    public static string Language   // "hr", "en", or "" for automatic
    {
        get { return Get("Language") ?? ""; }
        set { Set("Language", string.IsNullOrEmpty(value) ? null : value); }
    }

    public static bool StartWithWindows
    {
        get { using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && k.GetValue("NemaPapira") != null; }
        set
        {
            using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (value) k.SetValue("NemaPapira", "\"" + InstalledExe + "\"");
                else k.DeleteValue("NemaPapira", false);
            }
        }
    }

    public static bool MuteWindows { get { return Get("Muted") == "1"; } }

    // Same per-sender value as the "Play a sound" switch in Settings > Notifications.
    // Only the printing sender is touched; every other app keeps its sound.
    public static void SetMuteWindows(bool mute)
    {
        try
        {
            using (var root = Registry.CurrentUser.CreateSubKey(ToastKey))
            {
                if (mute)
                {
                    var ids = new List<string>();
                    ids.Add("Windows.SystemToast.Print.Notification");
                    foreach (string n in root.GetSubKeyNames())
                        if (n.StartsWith("Windows.SystemToast.Print", StringComparison.OrdinalIgnoreCase) && !ids.Contains(n)) ids.Add(n);
                    foreach (string id in ids)
                        using (var k = root.CreateSubKey(id))
                        {
                            string old = k.GetValue("SoundFile") as string;
                            if (old != null) Set("Old|" + id, old);
                            k.SetValue("SoundFile", "");
                        }
                    Set("MutedIds", string.Join("|", ids.ToArray()));
                }
                else
                {
                    foreach (string id in (Get("MutedIds") ?? "").Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries))
                        using (var k = root.OpenSubKey(id, true))
                        {
                            if (k == null) continue;
                            string old = Get("Old|" + id);
                            if (old != null) k.SetValue("SoundFile", old); else k.DeleteValue("SoundFile", false);
                        }
                }
            }
            Set("Muted", mute ? "1" : "0");
        }
        catch (Exception ex) { Diag.Log("mute", "changing Windows sound: " + ex.Message); }
    }

    public static void RemoveAll()
    {
        StartWithWindows = false;
        SetMuteWindows(false);
        try { Registry.CurrentUser.DeleteSubKeyTree(Key, false); } catch { }
    }
}

// Writes problems and status changes to history.txt. The same line is written once, not every few seconds.
static class Diag
{
    static readonly Dictionary<string, string> last = new Dictionary<string, string>();
    public static void Log(string key, string text)
    {
        lock (last)
        {
            string old;
            if (last.TryGetValue(key, out old) && old == text) return;
            last[key] = text;
            Write(text);
        }
    }
    public static void Write(string text)
    {
        lock (last)
        {
            try
            {
                Directory.CreateDirectory(Config.Dir);
                var f = new FileInfo(Config.HistoryFile);
                if (f.Exists && f.Length > 500000) f.Delete();
                File.AppendAllText(Config.HistoryFile, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + text + "\r\n", Encoding.UTF8);
            }
            catch { }
        }
    }
}
