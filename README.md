<p align="center"><img src="docs/logo.png" width="128" alt="GlucoPC"></p>

<h1 align="center">GlucoPC</h1>
<p align="center"><b>English</b> · <a href="README.es.md">Español</a></p>

<p align="center"><b>Your glucose always on screen on your Windows PC, like an FPS counter.</b></p>

> [!NOTE]
> **This is a fork of [Jaam196/GlucoPC](https://github.com/Jaam196/GlucoPC)**, the original GlucoPC created by Jaam196. All credit for the app goes to the original project.
>
> This fork is maintained separately by [marhgilbm](https://github.com/marhgilbm). It adds security fixes, a built-in installer with automatic updates (fewer antivirus warnings), releases built by GitHub Actions, and translation fixes. These changes are also offered back to the original project in [pull request #3](https://github.com/Jaam196/GlucoPC/pull/3).
>
> The downloads on this page are this fork's own builds. For the original version, see [the original project's releases](https://github.com/Jaam196/GlucoPC/releases).

<p align="center">
<a href="../../releases/latest"><b>⬇ Download GlucoPC.exe (Windows)</b></a>
<br><sub>Code signing by <a href="https://signpath.org">SignPath Foundation</a> (application pending) · <a href="#-code-signing-policy">policy</a></sub>
</p>

<p align="center"><img src="docs/demo.gif" width="640" alt="GlucoPC overlay: the glucose number animates when glucose is high"></p>

---

## 👋 A brand-new tool: try it and tell us what you think!

GlucoPC is a **new, free tool** made for everyone who spends many hours at the computer (working, studying or gaming) and wants to see their glucose **without picking up the phone**.

We'd love you to try it. All feedback is welcome, and you don't need to know how to code to help:

- 💬 **Ideas, questions or just telling us how it's going**: open an [Issue](../../issues/new/choose). Choose **Idea or improvement** for ideas, or a blank issue for questions.
- 🐞 **If something goes wrong**: open an [Issue](../../issues/new/choose) with your Windows version, your data source (LibreLinkUp, Dexcom, Nightscout…) and what happened. **Never include your password or personal data.**
- 🌍 **Translations**: if a text looks odd in your language, tell us or improve it yourself.

Thank you for trying it! 💙

---

## 🙏 Thanks to GlucoDataHandler

GlucoPC exists thanks to **[GlucoDataHandler](https://github.com/pachi81/GlucoDataHandler)**, the Android app by **Michael Pach ([@pachi81](https://github.com/pachi81))**, the **original creator** of the idea and of the way to read data from LibreLinkUp, Dexcom Share, Medtrum and Nightscout.
GlucoPC is **not an official** GlucoDataHandler app: it is a **PC (Windows) version** written from scratch and inspired by it. If you use Android, use and support GlucoDataHandler. Thank you very much, Michael! 💙

## 🤖 Built with Claude

This app was created by talking with **Claude** (Anthropic), without writing the code by hand. It is **finished and working**, but **it can be improved**: anyone can download it, study it, change it and build their own version. Improvements, translations and fixes are welcome (issues and pull requests).

## ✨ Features

- **Floating overlay** on top of everything (borderless-window games, videos, work):
  - drag to move it, **double-click to open the Dashboard**, lock it or let clicks pass through;
  - overall and background transparency, size, corners, colours, outline;
  - **separate fonts** for the numbers, the texts and the clock;
  - trend arrow, delta, time, IOB/COB, other unit, mini chart and **12/24 h clock**;
  - your own **background image** inside the overlay;
  - **level animations**: when glucose goes below or above the levels you choose, the overlay pulses, shakes, bounces, glows, flashes… (**combine two animations**, with colour, intensity and speed);
  - animate **only the glucose number** or the whole overlay.
- **Alert type per alarm**: each alarm (very low, low, high, very high…) can be *Sound and animation*, *Sound only* or *Animation only (no sound)*. The animation lasts as long as the alarm.
- **Notification mode (no sound)**: one switch that turns **all** alarms into animation only. From the *Alarms* page or the tray icon.
- **See your glucose on an Android phone** (optional, off by default): sends glucose and alarms to an old phone turned into a display with [PhoneBox](https://github.com/ersinkoc/phonebox). [How to set it up →](docs/PHONEBOX.md)
- **Several people at once** (optional, off by default): add as many people as you want (family, children, partner…), each with their own account or server, history and alarms. Shown in the dashboard, the overlay (one line per person) and the tray icon.
- **Data sources**: LibreLinkUp, Dexcom Share, Medtrum EasyFollow, Nightscout (also the Juggluco / xDrip+ web server) and a demo mode. **[Step-by-step setup guide](docs/SOURCES.md)** (also covers Ottai).
- **Alarms**: very low, low, high, very high, no data, rising and falling fast; your own sound (wav/mp3), repeat, quiet hours and snooze.
- **Dashboard** with a big value, chart (3 h – 7 days, and up to 1 year or all with a longer history; hover it to see each reading's value and time) and a statistics column (time-in-range donut and average-by-hour bar chart, both showing their numbers on hover; average, GMI, CV) over the same choice of ranges, all fitting the window without scrolling, and **export to CSV** of the range selected on the chart, for Excel or your doctor.
- **History kept as long as you want**: 8 days by default, or any number of days, months or years, or unlimited (*General → Data*).
- **Tray icon** showing the value; click = quick *adjust mode*, right-click = menu.
- **11 themes** (dark and light), customisable colours, font and **backgrounds**, animations across the app.
- **Neon Mecha theme**: a futuristic control-panel look (purple and neon green, cut corners, hexagons, warning stripes, animated boot screen, scanner page transitions and an animated warning when glucose is high or low). It also restyles the overlay.
- **9 alarm animations** for the overlay: flashing, siren, hazard stripes, scanner, red heartbeat, earthquake, rainbow, neon border and interference.
- **13 languages** (Windows language detected automatically): English, español, português, français, Deutsch, italiano, Nederlands, polski, Türkçe, русский, 中文, 日本語, Filipino.
- Starts with Windows, passwords encrypted with your Windows user (DPAPI), nothing else to install.

## 📸 Screenshots

*(Screenshots use demo data and the English interface.)*

| Dashboard | Animated overlay |
|---|---|
| ![Dashboard](docs/panel.png) | ![Overlay](docs/overlay-animado.png) |

| Appearance | Overlay settings |
|---|---|
| ![Appearance](docs/apariencia.png) | ![Overlay settings](docs/overlay.png) |

**Several people**

![Several people](docs/personas.png)

**Neon Mecha theme**

![Neon Mecha theme](docs/tema-mecha.png)

## ⬇ Installation

**Requirements:** Windows 10 or 11. Nothing else to install: GlucoPC uses .NET Framework 4.8, which is already part of Windows. No administrator rights needed.

### Download

Download **`GlucoPC.exe`** from the [Releases page](https://github.com/marhgilbm/GlucoPC/releases) ([latest version](https://github.com/marhgilbm/GlucoPC/releases/latest)).

**Code signing:** this project uses free code signing provided by [SignPath.io](https://about.signpath.io), certificate by [SignPath Foundation](https://signpath.org). The application to SignPath Foundation is pending: until it is approved, releases are not signed yet. See the [code signing policy](#-code-signing-policy).

### Install

1. Download **`GlucoPC.exe`** from the [latest release](../../releases/latest). Always download it from this page, not from other websites.
2. Open `GlucoPC.exe`.
3. The first time, GlucoPC asks **"Install GlucoPC on this PC?"** Click **Yes**. GlucoPC then:
   - copies itself to `%LOCALAPPDATA%\Programs\GlucoPC`;
   - adds shortcuts to the Start menu and the desktop;
   - starts with Windows (shown in *Task Manager → Startup apps*);
   - appears in *Windows Settings → Apps → Installed apps*.

   The installed copy opens by itself. You can delete the `GlucoPC.exe` you downloaded.
4. In **Data source**, choose your service, enter your user and password and click **Save and connect**.

> Clicked **No**? GlucoPC runs from where it is and doesn't ask again. To install it later: **General → Startup → Install on this PC → Install**.

### If Windows or your antivirus warns you

GlucoPC is free and open source, but the `.exe` is **not digitally signed** yet. Programs that are new and unsigned are often treated as suspicious until enough people have used them.

- **Windows SmartScreen** ("Windows protected your PC"): click **More info → Run anyway**.
- **Antivirus (e.g. ESET)** blocks the download or the file: this is a false positive. Before allowing the file, check that it came from this repository's [Releases page](../../releases/latest). Your antivirus can then restore it or add an exception for it. Please also report it to your antivirus maker as a false positive (most have a "submit a sample" or "false positive" form on their website). That helps everyone.
- If you'd rather not trust a downloaded `.exe`, **build it yourself** from this source code: see [Build](#-build). It takes one command.

### Update to a new version

**Automatic (2.6.3 and later):** the first time GlucoPC opens each day, it checks this project's GitHub releases. If there is a new version, it asks you once. Click **Yes** and it downloads the update, checks it against the published SHA-256 checksum, installs it and reopens. You can turn the daily check off, or check right away, in **General → Updates**.

**By hand:**

1. Download the new `GlucoPC.exe` and open it. You don't need to close GlucoPC first.
2. GlucoPC asks **"A new version of GlucoPC is available… Update now?"** and shows the installed and new version numbers. Click **Yes**.

GlucoPC closes the running copy, replaces the installed version and opens the new one. Your settings, accounts, history and start-up choice are kept. Check the version in **General → About**.

> Opening a `GlucoPC.exe` that is the same version as the installed one (or older) doesn't ask anything: it just opens the installed GlucoPC. GlucoPC never replaces a newer version with an older one.

### Updating from version 2.5 or earlier (installed with `Instalar.bat`)

Older versions used a script installer and can't be closed automatically:

1. Close GlucoPC: right-click its icon next to the Windows clock → **Exit**.
2. Open the new `GlucoPC.exe`. When it asks to update, click **Yes**.

It replaces the old installation, removes the old script files and adds GlucoPC to Windows' installed apps. Your settings are kept.

### Uninstall

*Windows Settings → Apps → Installed apps → GlucoPC → Uninstall.* GlucoPC closes by itself and removes its program, shortcuts and startup entry.

Your settings and glucose history stay in `%APPDATA%\GlucoPC`, in case you reinstall. Delete that folder to remove them too.

### Use it without installing

Click **No** when asked and keep `GlucoPC.exe` wherever you like (for example a USB stick). Settings are still saved in `%APPDATA%\GlucoPC`. To start it with Windows anyway, turn on **General → Startup → Start when the PC starts**.

## 🛠 Build

No Visual Studio needed: it uses the C# compiler that already comes with Windows.

```bat
build.bat
```

- `src/` code (C# / WinForms) · `lang/` translations (`keys.txt` + one file per language) · `tools/make_icon.ps1` generates the logo.
- To add a language: copy `lang/en.txt` to `lang/xx.txt`, translate the lines (`number|text`) and add it to the list in `src/I18n.cs`.

Releases are built by GitHub Actions from this repository's source code ([`.github/workflows/release.yml`](.github/workflows/release.yml)), not on a personal computer.

## 🔏 Code signing policy

Free code signing provided by [SignPath.io](https://about.signpath.io), certificate by [SignPath Foundation](https://signpath.org).

> **Status:** applied for, not approved yet. Until it is, releases are **not signed**. Check a download against the `GlucoPC.exe.sha256` file published with each release.

**What is signed:** only `GlucoPC.exe` files that GitHub Actions builds from this repository's source code. Signed files show *SignPath Foundation* as the publisher. A file signed this way is published on this repository's [Releases page](../../releases).

### Team roles

- Committers and reviewers: [marhgilbm](https://github.com/marhgilbm)
- Approvers (each release is approved by hand before it is signed): [marhgilbm](https://github.com/marhgilbm)

Changes from other people, including the [original GlucoPC project](https://github.com/Jaam196/GlucoPC), are reviewed by a committer before they are merged.

All team members use multi-factor authentication for GitHub and SignPath.

### Privacy policy

This program will not transfer any information to other networked systems unless specifically requested by the user or the person installing or operating it. GlucoPC only contacts:

- the glucose data service the user chooses and signs in to (LibreLinkUp, Dexcom Share, Medtrum EasyFollow or Nightscout), to read the user's own glucose data;
- PhoneBox on the same PC (`127.0.0.1`), only if the user turns on *Send to phone*;
- GitHub (`api.github.com` and `github.com`), once a day, to see whether a newer GlucoPC release exists, and to download it only after the user agrees. The user can turn this off in *General → Updates*. The request carries only GlucoPC's version number, no personal or glucose data.

It sends no analytics or usage data. Settings, encrypted credentials and glucose history stay on the user's PC in `%APPDATA%\GlucoPC`.

## ⚠ Disclaimer

**GlucoPC is not a medical device.** Do not make treatment decisions based only on this data. Always use your meter or your sensor's official app. The LibreLinkUp, Dexcom and Medtrum APIs are unofficial and may change.

## 📄 License

[MIT](LICENSE): free to use, copy, modify and share. See also [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) (GlucoDataHandler, MIT © 2023 Michael Pach).
