// Every piece of on-screen text, in English and Croatian. The app picks a language from the
// setting, or from Windows if the setting is "automatic".
using System.Collections.Generic;
using System.Globalization;
using System.Threading;

static class T
{
    static Dictionary<string, string[]> m = new Dictionary<string, string[]>();   // key -> { en, hr }
    static int lang;   // 0 = en, 1 = hr

    static void A(string k, string en, string hr) { m[k] = new[] { en, hr }; }

    static T()
    {
        A("app", "Nema Papira", "Nema Papira");
        A("tagline", "Plays a sound when your printer runs out of paper.", "Svira zvuk kad pisaču ponestane papira.");
        A("menu.status", "Printer status\u2026", "Stanje pisača\u2026");
        A("menu.test", "Play the sound now", "Pusti zvuk sada");
        A("menu.stop", "Stop the sound", "Zaustavi zvuk");
        A("menu.snooze", "Snooze for\u2026", "Odgodi na\u2026");
        A("menu.settings", "Settings\u2026", "Postavke\u2026");
        A("menu.history", "Status history\u2026", "Povijest stanja\u2026");
        A("menu.exit", "Exit", "Izlaz");
        A("snooze.30m", "30 minutes", "30 minuta");
        A("snooze.1h", "1 hour", "1 sat");
        A("snooze.untilon", "Until I turn it back on", "Dok ponovno ne uključim");
        A("snooze.off", "Stop snoozing", "Prekini odgodu");
        A("snoozing", "Snoozed until {0}", "Odgođeno do {0}");
        A("set.title", "Nema Papira settings", "Nema Papira postavke");
        A("set.sound", "Sound", "Zvuk");
        A("set.builtin", "Built-in sound (Nema jebenog papira)", "Ugrađeni zvuk (Nema jebenog papira)");
        A("set.yoursound", "Your own sound:", "Vlastiti zvuk:");
        A("set.choose", "Choose\u2026", "Odaberi\u2026");
        A("set.testsound", "Test", "Isprobaj");
        A("set.volume", "Volume", "Glasnoća");
        A("set.repeat", "Repeat the sound until the paper is refilled", "Ponavljaj zvuk dok se ne doda papir");
        A("set.repeatevery", "every", "svakih");
        A("set.seconds", "seconds", "sekundi");
        A("set.quiet", "Quiet hours (no sound)", "Tihi sati (bez zvuka)");
        A("set.from", "From", "Od");
        A("set.to", "to", "do");
        A("set.printers", "Watch these printers", "Prati ove pisače");
        A("set.startup", "Start automatically with Windows", "Pokreni se automatski s Windowsima");
        A("set.mute", "Silence the Windows printer notification sound", "Utišaj Windowsov zvuk obavijesti o ispisu");
        A("set.language", "Language", "Jezik");
        A("set.lang.auto", "Automatic", "Automatski");
        A("set.save", "Save", "Spremi");
        A("set.cancel", "Cancel", "Odustani");
        A("set.uninstall", "Uninstall\u2026", "Deinstaliraj\u2026");
        A("status.title", "Nema Papira \u2013 printers", "Nema Papira \u2013 pisači");
        A("status.none", "Windows gave this app no printers.", "Windows ovoj aplikaciji nije dao nijedan pisač.");
        A("status.checking", "Still checking. Try again in a few seconds.", "Još provjeravam. Pokušaj za nekoliko sekundi.");
        A("status.out", "OUT OF PAPER", "NEMA PAPIRA");
        A("status.ok", "paper OK or not reported", "papir OK ili nije prijavljeno");
        A("status.port", "Port", "Priključak");
        A("status.ignored", "(not watched)", "(ne prati se)");
        A("status.problem", "Problem", "Problem");
        A("tip.out", "Out of paper: {0}", "Nema papira: {0}");
        A("tip.anyout", "A printer is out of paper", "Pisaču je ponestalo papira");
        A("uninstall.confirm", "Remove Nema Papira, stop it starting with Windows, delete its sounds, and restore the Windows printer sound?", "Ukloniti Nema Papira, zaustaviti pokretanje s Windowsima, izbrisati zvukove i vratiti Windowsov zvuk ispisa?");
        A("uninstall.done", "Done. You can delete this folder:\n{0}", "Gotovo. Ovu mapu možeš izbrisati:\n{0}");
        A("badfile", "That file could not be used:\n{0}", "Ta se datoteka ne može koristiti:\n{0}");
        A("playfail", "That sound could not be played:\n{0}", "Taj se zvuk ne može reproducirati:\n{0}");
        A("running", "It is already running. Look for the icon next to the clock.", "Već je pokrenuto. Potraži ikonu pored sata.");
    }

    public static void Pick()
    {
        string set = Config.Language;
        if (set == "hr") lang = 1;
        else if (set == "en") lang = 0;
        else
        {
            string two = "";
            try { two = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName; }
            catch { }
            lang = two == "hr" ? 1 : 0;
        }
    }

    public static string S(string key)
    {
        string[] v;
        return m.TryGetValue(key, out v) ? v[lang] : key;
    }
    public static string F(string key, params object[] args) { return string.Format(S(key), args); }
}
