// The settings window reached from the tray icon.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

class SettingsForm : Form
{
    readonly TrayApp app;
    readonly PrinterMonitor monitor;

    RadioButton rbBuiltin, rbOwn;
    TextBox tbOwn;
    Button btChoose, btTest;
    TrackBar tbVolume; Label lbVolume;
    CheckBox cbRepeat; NumericUpDown nudRepeat;
    CheckBox cbQuiet; DateTimePicker dtFrom, dtTo;
    CheckedListBox clPrinters;
    CheckBox cbStartup, cbMute;
    ComboBox cbLang;
    string ownSoundPath;   // full path of a newly chosen custom sound, if any

    public SettingsForm(TrayApp app, PrinterMonitor monitor)
    {
        this.app = app; this.monitor = monitor;
        Text = T.S("set.title");
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false; MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(470, 620);
        Font = new Font("Segoe UI", 9f);
        try { Icon = Owner != null ? Owner.Icon : null; } catch { }
        Build();
        Load += delegate { LoadValues(); };
    }

    Label Header(string text, int y)
    {
        return new Label { Text = text, Left = 16, Top = y, AutoSize = true, Font = new Font(Font, FontStyle.Bold) };
    }

    void Build()
    {
        int y = 14;
        Controls.Add(Header(T.S("set.sound"), y)); y += 26;
        rbBuiltin = new RadioButton { Text = T.S("set.builtin"), Left = 24, Top = y, Width = 420 }; Controls.Add(rbBuiltin); y += 26;
        rbOwn = new RadioButton { Text = T.S("set.yoursound"), Left = 24, Top = y, Width = 110 }; Controls.Add(rbOwn);
        tbOwn = new TextBox { Left = 140, Top = y - 2, Width = 210, ReadOnly = true }; Controls.Add(tbOwn);
        btChoose = new Button { Text = T.S("set.choose"), Left = 356, Top = y - 3, Width = 90 }; btChoose.Click += ChooseSound; Controls.Add(btChoose);
        y += 30;
        btTest = new Button { Text = T.S("set.testsound"), Left = 24, Top = y, Width = 90 }; btTest.Click += delegate { TestSound(); }; Controls.Add(btTest);
        y += 40;

        Controls.Add(Header(T.S("set.volume"), y)); y += 24;
        tbVolume = new TrackBar { Left = 16, Top = y, Width = 360, Minimum = 0, Maximum = 100, TickFrequency = 10, SmallChange = 5, LargeChange = 10 };
        tbVolume.ValueChanged += delegate { lbVolume.Text = tbVolume.Value + "%"; }; Controls.Add(tbVolume);
        lbVolume = new Label { Left = 384, Top = y + 4, Width = 60, Text = "90%" }; Controls.Add(lbVolume);
        y += 50;

        cbRepeat = new CheckBox { Text = T.S("set.repeat"), Left = 16, Top = y, Width = 440 }; Controls.Add(cbRepeat); y += 24;
        var lblEvery = new Label { Text = T.S("set.repeatevery"), Left = 36, Top = y + 3, AutoSize = true }; Controls.Add(lblEvery);
        nudRepeat = new NumericUpDown { Left = 110, Top = y, Width = 60, Minimum = 3, Maximum = 600, Value = 15 }; Controls.Add(nudRepeat);
        Controls.Add(new Label { Text = T.S("set.seconds"), Left = 178, Top = y + 3, AutoSize = true });
        y += 40;

        cbQuiet = new CheckBox { Text = T.S("set.quiet"), Left = 16, Top = y, Width = 440 }; Controls.Add(cbQuiet); y += 24;
        Controls.Add(new Label { Text = T.S("set.from"), Left = 36, Top = y + 3, AutoSize = true });
        dtFrom = Time(90, y); Controls.Add(dtFrom);
        Controls.Add(new Label { Text = T.S("set.to"), Left = 190, Top = y + 3, AutoSize = true });
        dtTo = Time(220, y); Controls.Add(dtTo);
        y += 40;

        Controls.Add(Header(T.S("set.printers"), y)); y += 24;
        clPrinters = new CheckedListBox { Left = 16, Top = y, Width = 430, Height = 90, CheckOnClick = true, IntegralHeight = false }; Controls.Add(clPrinters);
        y += 100;

        cbStartup = new CheckBox { Text = T.S("set.startup"), Left = 16, Top = y, Width = 440 }; Controls.Add(cbStartup); y += 24;
        cbMute = new CheckBox { Text = T.S("set.mute"), Left = 16, Top = y, Width = 440 }; Controls.Add(cbMute); y += 30;

        Controls.Add(new Label { Text = T.S("set.language"), Left = 16, Top = y + 4, AutoSize = true });
        cbLang = new ComboBox { Left = 110, Top = y, Width = 160, DropDownStyle = ComboBoxStyle.DropDownList };
        cbLang.Items.Add(T.S("set.lang.auto")); cbLang.Items.Add("English"); cbLang.Items.Add("Hrvatski");
        Controls.Add(cbLang);
        y += 40;

        var btUninstall = new Button { Text = T.S("set.uninstall"), Left = 16, Top = y, Width = 130 }; btUninstall.Click += delegate { Close(); app.Uninstall(); }; Controls.Add(btUninstall);
        var btSave = new Button { Text = T.S("set.save"), Left = 268, Top = y, Width = 90, DialogResult = DialogResult.OK }; btSave.Click += delegate { Save(); }; Controls.Add(btSave);
        var btCancel = new Button { Text = T.S("set.cancel"), Left = 362, Top = y, Width = 90, DialogResult = DialogResult.Cancel }; Controls.Add(btCancel);
        AcceptButton = btSave; CancelButton = btCancel;

        rbBuiltin.CheckedChanged += delegate { UpdateEnabled(); };
        cbRepeat.CheckedChanged += delegate { UpdateEnabled(); };
        cbQuiet.CheckedChanged += delegate { UpdateEnabled(); };
    }

    DateTimePicker Time(int left, int y)
    {
        return new DateTimePicker { Left = left, Top = y, Width = 90, Format = DateTimePickerFormat.Custom, CustomFormat = "HH:mm", ShowUpDown = true };
    }

    void LoadValues()
    {
        string own = Config.SoundFileName;
        rbBuiltin.Checked = string.IsNullOrEmpty(own);
        rbOwn.Checked = !rbBuiltin.Checked;
        tbOwn.Text = string.IsNullOrEmpty(own) ? "" : own;
        tbVolume.Value = Config.Volume; lbVolume.Text = Config.Volume + "%";
        cbRepeat.Checked = Config.RepeatSeconds > 0;
        nudRepeat.Value = Math.Max(3, Math.Min(600, Config.RepeatSeconds > 0 ? Config.RepeatSeconds : 15));
        cbQuiet.Checked = Config.QuietOn;
        dtFrom.Value = Today(Config.QuietOn ? Config.QuietStart : 22 * 60);
        dtTo.Value = Today(Config.QuietOn ? Config.QuietEnd : 7 * 60);

        var ignored = Config.IgnoredPrinters;
        clPrinters.Items.Clear();
        foreach (var r in monitor.Printers)
        {
            if (r.IsVirtual) continue;
            int i = clPrinters.Items.Add(r.Name);
            clPrinters.SetItemChecked(i, !ignored.Contains(r.Name));
        }
        if (clPrinters.Items.Count == 0) clPrinters.Items.Add(T.S("status.checking"));

        cbStartup.Checked = Config.StartWithWindows;
        cbMute.Checked = Config.MuteWindows;
        cbLang.SelectedIndex = Config.Language == "en" ? 1 : Config.Language == "hr" ? 2 : 0;
        UpdateEnabled();
    }

    static DateTime Today(int minutes) { var d = DateTime.Today; return d.AddMinutes(minutes); }

    void UpdateEnabled()
    {
        tbOwn.Enabled = btChoose.Enabled = rbOwn.Checked;
        nudRepeat.Enabled = cbRepeat.Checked;
        dtFrom.Enabled = dtTo.Enabled = cbQuiet.Checked;
    }

    void ChooseSound(object s, EventArgs e)
    {
        using (var d = new OpenFileDialog())
        {
            d.Title = T.S("set.choose");
            d.Filter = "MP3 and WAV|*.mp3;*.wav|All files|*.*";
            if (d.ShowDialog(this) != DialogResult.OK) return;
            ownSoundPath = d.FileName;
            tbOwn.Text = Path.GetFileName(d.FileName);
            rbOwn.Checked = true;
            UpdateEnabled();
        }
    }

    // Applies the sound and volume shown right now, then plays it, without saving everything else.
    void TestSound()
    {
        try
        {
            string src = PutChosenSoundInPlace();
            string play = Sound.Prepare(src, tbVolume.Value);
            string why = Sound.Play(play);
            if (why != null) MessageBox.Show(T.F("playfail", why), T.S("app"));
        }
        catch (Exception ex) { MessageBox.Show(T.F("badfile", ex.Message), T.S("app")); }
    }

    // Copies a newly chosen custom sound into the Sounds folder and returns the path to play.
    // Returns the built-in default when "built-in" is selected.
    string PutChosenSoundInPlace()
    {
        if (rbBuiltin.Checked) return Path.Combine(Config.SoundsDir, "default.mp3");
        if (ownSoundPath != null && File.Exists(ownSoundPath))
        {
            Directory.CreateDirectory(Config.SoundsDir);
            string name = "user" + Path.GetExtension(ownSoundPath).ToLowerInvariant();
            string dest = Path.Combine(Config.SoundsDir, name);
            if (!string.Equals(Path.GetFullPath(ownSoundPath), dest, StringComparison.OrdinalIgnoreCase))
            {
                File.Copy(ownSoundPath, dest, true);
                File.SetAttributes(dest, FileAttributes.Normal);
            }
            return dest;
        }
        string existing = Config.SoundPath;
        return File.Exists(existing) ? existing : Path.Combine(Config.SoundsDir, "default.mp3");
    }

    void Save()
    {
        try
        {
            string chosen = PutChosenSoundInPlace();
            Config.SoundFileName = rbBuiltin.Checked ? null : Path.GetFileName(chosen);
            Config.Volume = tbVolume.Value;
            Config.RepeatSeconds = cbRepeat.Checked ? (int)nudRepeat.Value : 0;
            Config.QuietStart = cbQuiet.Checked ? dtFrom.Value.Hour * 60 + dtFrom.Value.Minute : 0;
            Config.QuietEnd = cbQuiet.Checked ? dtTo.Value.Hour * 60 + dtTo.Value.Minute : 0;

            var ignore = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (clPrinters.Items.Count > 0 && !(clPrinters.Items[0] is string && (string)clPrinters.Items[0] == T.S("status.checking")))
                for (int i = 0; i < clPrinters.Items.Count; i++)
                    if (!clPrinters.GetItemChecked(i)) ignore.Add(clPrinters.Items[i].ToString());
            Config.IgnoredPrinters = ignore;

            Config.StartWithWindows = cbStartup.Checked;
            Config.SetMuteWindows(cbMute.Checked);
            Config.Language = cbLang.SelectedIndex == 1 ? "en" : cbLang.SelectedIndex == 2 ? "hr" : "";

            app.Reprepare();   // rebuild the ready-to-play sound at the new volume/choice
        }
        catch (Exception ex) { MessageBox.Show(T.F("badfile", ex.Message), T.S("app")); DialogResult = DialogResult.None; return; }
        Close();
    }
}
