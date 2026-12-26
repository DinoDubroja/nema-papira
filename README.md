# Nema Papira

A tiny Windows tray app that **plays a sound when your printer runs out of paper** — no matter which app or device sent the job.

It was built for one recurring annoyance: a print job silently stalls because a tray is empty, and nobody notices for ten minutes. Nema Papira watches every installed printer and, the moment one reports *out of paper*, plays a sound you choose.

## Install

1. Download **[NemaPapira-Setup.exe](dist/NemaPapira-Setup.exe?raw=1)** (in the `dist` folder).
2. Run it. It installs just for you — no administrator rights needed.
3. Windows may warn that the publisher is unknown (the app isn't code-signed yet): click **More info → Run anyway**.

Direct download: <https://github.com/DinoDubroja/nema-papira/raw/main/dist/NemaPapira-Setup.exe>

A small printer icon appears next to the clock. Right-click it for everything.

## Features

- Watches **all** installed printers (local USB and network).
- Reads the out-of-paper state four ways: the Windows print queue, the print job's status, the printer driver's own status text, and — for network printers — by asking the printer directly over SNMP and IPP.
- Plays any **MP3 or WAV** you like. Ships with a built-in default.
- **Settings** (right-click → Settings): sound, volume, repeat-until-refilled, quiet hours, snooze, and which printers to watch.
- Silences the standard Windows print-notification sound so you don't get both.
- **English and Croatian**, auto-detected.
- Keeps a status log so a missed alert can always be explained.
- Starts with Windows. Uninstalls cleanly from **Settings → Apps** or from the app's own Settings window.

## How it detects "out of paper"

| Source | What it reads |
|---|---|
| Windows spooler | `PRINTER_STATUS_PAPER_OUT` on the printer |
| Print job | `JOB_STATUS_PAPEROUT` on a queued job |
| Driver text | the printer maker's own status string (e.g. "Error - Paper out") |
| Network (SNMP) | `hrPrinterDetectedErrorState` bit 1 (`noPaper`), RFC 2790 |
| Network (IPP) | `printer-state-reasons` = `media-empty` / `media-needed`, RFC 8011 |

A printer only needs to report it one of these ways.

## Build it yourself

The app is a single self-contained `.exe` targeting **.NET Framework 4.5+**, which every Windows 10 and 11 already has. No SDK or NuGet needed — it builds with the C# compiler already in Windows.

```
build.cmd
```

To build the installer, install [NSIS](https://nsis.sourceforge.io), put `NemaPapira.exe` and `src/default.mp3` into `installer/`, then:

```
makensis installer\setup.nsi
```

See [BUILD.txt](BUILD.txt) for details.

## License

[MIT](LICENSE). Includes [NLayer](https://github.com/naudio/NLayer) (MIT) for MP3 decoding.
