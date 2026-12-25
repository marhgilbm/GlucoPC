<p align="center"><img src="docs/logo.png" width="128" alt="GlucoWin"></p>

<h1 align="center">GlucoWin <sup>Public Beta</sup></h1>
<p align="center"><b>English</b> · <a href="README.es.md">Español</a></p>

<p align="center"><b>Your glucose always on screen on your Windows PC.</b></p>
<p align="center">🌐 <a href="https://glucowin.macuha.com/"><b>Website: glucowin.macuha.com</b></a></p>

> [!NOTE]
> **GlucoWin is a fork of [Jaam196/GlucoPC](https://github.com/Jaam196/GlucoPC)**, the original GlucoPC created by Jaam196. All credit for the original app goes to that project. This fork was called GlucoPC too until version 2.8.0, when it was renamed GlucoWin so it isn’t mistaken for the original (see [Coming from GlucoPC](#coming-from-glucopc)).
>
> This fork is maintained separately by [marhgilbm](https://github.com/marhgilbm). It adds security fixes, a built-in installer with automatic updates, a redesigned Dashboard with new charts and statistics, history kept as long as you want, CSV and PDF export, a Filipino translation and more: see **[New in this fork](#new-in-this-fork)**. The security and installer fixes are also offered back to the original project in [pull request #3](https://github.com/Jaam196/GlucoPC/pull/3).
>
> The downloads on this page are this fork's own builds. For the original version, see [the original project's releases](https://github.com/Jaam196/GlucoPC/releases).

> [!WARNING]
> **GlucoWin is in Public Beta.** Readings can be delayed or missing, and alerts may fail. Keep using your official CGM app or receiver. Do not rely on GlucoWin for treatment decisions or emergency alerts.

<p align="center">
<a href="../../releases/latest"><b>⬇ Download GlucoWin (Public Beta)</b></a>
<br><sub><a href="#-public-beta-known-limitations">Known limitations</a> · <a href="https://glucowin.macuha.com/terms/">Terms and Conditions</a> · <a href="https://glucowin.macuha.com/privacy/">Privacy Policy</a> · <a href="../../issues">Support and feedback</a></sub>
<br><sub>⚠ Not code-signed: Windows or your antivirus may warn you. <a href="#if-windows-or-your-antivirus-warns-you">What to do</a> · 🛡 <a href="https://www.virustotal.com/gui/url/1bccfa249907ecdd3ec806c432aa6ddd241c477536ab7107c034c8fb2d2dcb39/detection">VirusTotal URL scan</a></sub>
</p>

<p align="center"><img src="docs/demo.gif" width="640" alt="GlucoWin overlay: the glucose number animates when glucose is high"></p>

## 🧪 Public Beta: known limitations

GlucoWin is still in development and is maintained in the maintainer's spare time.

- **Readings can be late or missing.** They depend on your internet connection, your PC, and the glucose services, which can change or block their connection without notice.
- **Alerts can fail.** They depend on Windows sound, notification, sleep and power settings. Keep your official app's or receiver's alarms on, especially at night.
- **Reports are estimates,** not laboratory results.
- **Support is best effort,** with no response times and no emergency service. In an emergency, contact your local emergency services.
- **Before using it,** GlucoWin asks you to read and accept its [Terms and Conditions](https://glucowin.macuha.com/terms/) (see also the [Privacy Policy](https://glucowin.macuha.com/privacy/)). Nothing starts until you accept.

Report problems and ideas in [Issues](../../issues). Please leave out passwords, personal details, glucose readings and screenshots with health information. For security issues, use [private reporting](SECURITY.md).

## ⭐ Highlights

- 🩸 **Always on screen**: a small overlay shows your glucose, trend and time on top of games, videos and work, so you never need to pick up your phone.
- 🔔 **Alarms you'll notice**: lows, highs, fast changes and no data, with sound, eye-catching overlay animations, or both.
- 📊 **A full Dashboard**: history up to a year or more, time in range, average by hour, GMI and variability, every reading by day or date range, and the exact numbers when you hover.
- 🖨️ **Print-ready PDF reports**: save any report as a PDF, with the chart on a clean white page and its data table after it, ready to print, email or bring to your diabetes appointment.
- 📡 **Works with your sensor**: FreeStyle Libre (LibreLinkUp), Dexcom Share, Medtrum and Nightscout (also Juggluco and xDrip+).
- 👨‍👩‍👧 **Follow several people**: each with their own account, history and alarms. Pick a person on the Dashboard to see their readings, statistics and reports, and see everyone at once on the overlay.
- 🔄 **Updates itself**: the installed copy checks when it starts, at most once a day, and asks before installing a new version.
- 🔒 **Private**: your data stays on your PC. GlucoWin reads your readings from the service you sign in to and saves them only on your computer: it never uploads or shares them anywhere else, and sends no usage data. Passwords are encrypted with your Windows account, and so is your glucose history, by default. It also stays hidden when you share your screen in Teams, Zoom or Discord. [Details](#-privacy-policy)
- 🌍 **13 languages** and **15 themes**, free and open source.

---

## 👋 A brand-new tool: try it and tell us what you think!

GlucoWin is a **new, free tool** made for everyone who spends many hours at the computer (working, studying or gaming) and wants to see their glucose **without picking up the phone**.

We'd love you to try it. All feedback is welcome, and you don't need to know how to code to help:

- 💬 **Ideas, questions or just telling us how it's going**: open an [Issue](../../issues/new/choose). Choose **Idea or improvement** for ideas, or a blank issue for questions.
- 🐞 **If something goes wrong**: open an [Issue](../../issues/new/choose) with your Windows version, your data source (LibreLinkUp, Dexcom, Nightscout…) and what happened. **Never include your password or personal data.**
- 🌍 **Translations**: if a text looks odd in your language, tell us or improve it yourself.

Thank you for trying it! 💙

---

## 🙏 Thanks to GlucoDataHandler

GlucoWin exists thanks to **[GlucoDataHandler](https://github.com/pachi81/GlucoDataHandler)**, the Android app by **Michael Pach ([@pachi81](https://github.com/pachi81))**, the **original creator** of the idea and of the way to read data from LibreLinkUp, Dexcom Share, Medtrum and Nightscout.
GlucoWin is **not an official** GlucoDataHandler app: it is a **PC (Windows) version** written from scratch and inspired by it. If you use Android, use and support GlucoDataHandler. Thank you very much, Michael! 💙

## 🤖 Built with Claude

This app was created by talking with **Claude** (Anthropic), without writing the code by hand. It is **finished and working**, but **it can be improved**: anyone can download it, study it, change it and build their own version. Improvements, translations and fixes are welcome (issues and pull requests).

## 🔍 Independently audited by ChatGPT

GlucoWin's code is reviewed by a **different AI**: **ChatGPT** (OpenAI) audits the source code that Claude writes. So far that means several rounds of security and privacy audits and three rounds of calculation audits.

**Why auditing matters.** GlucoWin handles sensitive things: your glucose readings, the passwords to your glucose accounts, and figures like the GMI and time in range that you may look at to understand your diabetes. A bug there isn't just annoying. It could expose your data or show a wrong number. Code that works when you try it can still go wrong in situations nobody tried, so someone else needs to look for them on purpose.

**Why a different AI.** Whoever writes code, a person or an AI, tends to miss the same things when checking it, because they check it with the same assumptions they used to write it. An AI trained differently, by a different company, has different blind spots and asks different questions. It works like a second opinion from another doctor: it's most useful when it doesn't come from the one who gave the first.

**How it works:**
1. ChatGPT reviews the source code and writes down each problem it finds.
2. Claude reproduces every finding before fixing it, so nothing is "fixed" that wasn't really broken. Then it adds an automated test that would fail if the problem came back. GlucoWin now has about 3,000 of these checks, run on every change.
3. The fixes go back to ChatGPT in the next audit round.

The reports are public in [docs/dev](docs/dev): what was found, how it was fixed and how it was tested.

**What this doesn't mean.** These audits are done by AI, not by a professional security firm. They're not a certification, they can't guarantee the app is free of bugs, and they're not a clinical validation of its figures. GlucoWin is still a **Public Beta** and a supplementary display: your CGM app, receiver or meter remains the reference.

## ✨ Features

### New in this fork

**Reports** (one card, a drop-down of reports with their own dates, separate from the Statistics card, an ⓘ explanation, hover numbers, ⤢ enlarge, ↓ export to CSV and save as PDF)

| | |
|---|---|
| 📅 **Readings by day / by date range** | Every single reading of one day or between any two dates, with no averaging, picked from a theme-coloured calendar. |
| 📈 **GMI by day** | How your 14-day GMI changes from day to day ("Insufficient Data" when there aren't enough readings). |
| 🩺 **Glucose profile (AGP)** | Your typical day: median and spread of your readings at each time of day, the report diabetes clinics use. |
| 📉 **Lows and highs by day** | How many times each day glucose stayed low or high for at least 15 minutes, and for how long. |
| 🕒 **In range by hour of day** | Stacked low / in range / high bars for each hour: when lows and highs tend to happen. |
| 📆 **By day of the week** | The same stacked bars for each weekday, with the average and number of readings. |
| ⏰ **Average by hour of day** | The average glucose of each hour over any date range. |
| 📶 **Daily range** | Each day's lowest-to-highest bar, coloured by range, with a mark at the average. |
| 📊 **Distribution** | A histogram of your readings by value, with your target range shaded. |

**Dashboard**

| | |
|---|---|
| 🧭 **Redesigned layout** | A Statistics column beside History, with Statistics and Reports about the same size, and everything fits the window without scrolling. |
| 🍩 **Statistics** | A time-in-range ring, average, GMI (% and mmol/mol), variability and standard deviation, each with an ⓘ explanation, over its own range from 3 hours to all. |
| 📉 **Longer History chart** | Ranges up to 1 year or all, with longer periods averaged so lows and highs stay visible. |
| 🖱️ **Numbers on hover** | Point at any chart to see the exact value, time, or number of readings. |
| 📄 **Export to CSV** | Save the History chart's readings, or the figures behind any report, for Excel or your doctor. |
| 🖨️ **Save a report as PDF** | The report on a white page, ready to print or bring to an appointment, with its data table on the following pages. |
| ☰ **Foldable sidebar** | Fold the menu down to icons for more room. |
| 🖱️ **Double-click the overlay** | Opens the Dashboard straight away. |

**Data, installing and updating**

| | |
|---|---|
| 🗂️ **History as long as you want** | Days, months, years or unlimited, instead of a fixed 8 days, in a faster history file. |
| 🏷️ **New name and logo** | GlucoPC is now GlucoWin, with its own logo, so it isn't mistaken for the original. An installed GlucoPC moves over by itself, with all its settings and history ([Coming from GlucoPC](#coming-from-glucopc)). |
| 📦 **Built-in installer** | Installs into your user folder and appears in Windows' installed apps; no scripts that antivirus tools flag. |
| 🔄 **Automatic updates** | A daily check that asks first, then downloads, verifies and installs the new version by itself, and reopens on the Dashboard. |
| 🔒 **Security** | Signed automatic updates, encrypted glucose history with backup and restore, encrypted usernames and tokens, safer Nightscout and server checks, a separate history when you change account, history deletion that says exactly what it did, and no glucose values, passwords or names in log files. |
| 📖 **[Data source setup guide](docs/SOURCES.md)** | Step-by-step setup for every supported service, including Ottai via Nightscout. |

**Languages**

| | |
|---|---|
| 🇵🇭 **Filipino translation** | 13 languages in all, every new screen and report translated. |
| 🌐 **Language fixes** | An alphabetical language list, "Automatic" shows the real Windows language, GlucoWin reopens in the new language, and leftover Spanish texts are translated. |

### Overlay

- **Floating on top of everything**: borderless-window games, videos, work.
- **Easy to handle**: drag to move it, **double-click to open the Dashboard**, lock it or let clicks pass through.
- **Shows what you choose**: trend arrow, delta, time, IOB/COB, the other unit, a mini chart and a **12/24 h clock**.
- **Your look**: overall and background transparency, size, corners, colours, outline, **separate fonts** for the numbers, texts and clock, and your own **background image**.
- **Level animations**: when glucose goes below or above the levels you choose, the overlay pulses, shakes, bounces, glows or flashes. **Combine two animations**, with colour, intensity and speed, and animate **only the number** or the whole overlay.

### Alarms

- **Very low, low, high, very high, no data, rising fast and falling fast.**
- **Your own sound** (wav/mp3), repeat, quiet hours and snooze.
- **Alert type per alarm**: *Sound and animation*, *Sound only* or *Animation only (no sound)*. The animation lasts as long as the alarm.
- **Notification mode (no sound)**: one switch turns **all** alarms into animation only, from the *Alarms* page or the tray icon.
- **9 alarm animations**: flashing, siren, hazard stripes, scanner, red heartbeat, earthquake, rainbow, neon border and interference.
- **Animation-only alarms still show when the overlay is off**, or if you turn it off during an alarm: a silent alarm window opens instead, and closes when the alarm ends.
- **Only current readings alarm**: a reading timed in the future (for example a wrong PC clock), an older reading downloaded later, or one from a connection you've just changed never sounds an alarm or reaches your phone. A clock problem is shown as a warning.
- The **no data** alarm counts from the first reading: it doesn't sound for a connection that has never delivered one.

### Dashboard and statistics

- **Big current value** with trend, delta, source and connection status.
- **History chart** from 3 hours to 1 year, or all of it; hover to see each reading's value and time.
- **Statistics** over its own choice of range:
  - a **time-in-range ring** (very high, high, in range, low, very low), as shares of the time your readings cover; hover it to see how much of the range had no data;
  - **average, GMI** (in % and mmol/mol), **variability (CV)**, **standard deviation** and number of readings (also how much of the period has data: "80 of 90 days", or "3 of 24 h" for shorter periods), each with an ⓘ explanation. The GMI appears only when the range spans at least 14 calendar days and readings cover at least 70 % of its time; otherwise it says "Insufficient Data".
- **Readings by day or by date range**: every reading between the dates you pick, with a theme-coloured calendar.
- **GMI by day**: a line graph of the GMI for each day of a date range, each from the 14 calendar days up to and including that day, with the same 70 % rule ("Insufficient Data" otherwise); today is marked as partial.
- **Average by hour of day**: a bar for each hour of the day with the average glucose of that hour over a date range, coloured like the values over your target band; hover a bar for its average and number of readings.
- **Glucose profile (AGP)**: all readings of a date range laid over one 24-hour day: the median line with shaded bands for the middle 50 % and 90 % of readings, the same view diabetes clinics use; hover for the half hour's figures, how many days and readings it's built from, and a note when it's limited (data from fewer than 2 days).
- **Lows and highs by day**: for each day of a date range, how many times glucose stayed below or above your target range for at least 15 minutes; a gap in the data ends an episode; hover a day for the episodes and their total time.
- **In range by hour of day**: a stacked bar for each hour of the day over a date range, as shares of time, showing when lows and highs tend to happen.
- **By day of the week**: a stacked bar for each weekday over a date range, as shares of time, with the average and number of readings on hover.
- **Daily range**: a bar for each day of a date range from its lowest to its highest reading, coloured below, within and above your target range, with a mark at the average.
- **Distribution**: a histogram of the readings in a date range by value (10 mg/dL or 0.5 mmol/L bands, each including its lower edge but not its upper edge), coloured like the values, with your target range shaded.
- **Enlarge**: the ⤢ button at the top right of the **Reports** card opens it in a big window in the middle of the screen, with the same views, dates and hover numbers. Close it, press Esc or click the card's place on the Dashboard to bring it back.
- **Export to CSV**: the History chart's range, and each report's figures with the download button beside ⤢ on the **Reports** card (the readings, or the table behind the chart, for the dates chosen).
- **Save as PDF**: the PDF button on the **Reports** card (also in the enlarged window) saves the report shown, on landscape Letter or A4 paper depending on your region. Page 1 is the chart on a white page in print colours, whatever your theme, with the report's name, its dates and the date it was made. The following pages list the same figures as the CSV export. Like a CSV export, the file is **not encrypted**.
- **Fits the window**: no scrolling at normal sizes.

**How the figures are worked out**

- Each reading stands for the time until the next one, when that comes within twice the usual spacing of your readings; otherwise for one usual spacing. Longer gaps count as "no data", never as low, in range or high.
- In-range shares (the ring, *In range by hour of day* and *By day of the week*) are shares of that covered time, so a sensor that sends a reading every minute doesn't weigh more than one that sends every 5 or 15 minutes. The average, GMI, variability, standard deviation, glucose profile and reading counts still use each reading once.
- That usual spacing is estimated from your stored readings, because no data source says how often its history was recorded. Coverage figures (the GMI's 70 % rule, hovers and exports) are therefore marked *estimated*: regular gaps can make coverage look higher than it was.
- Averages in mmol/L are converted before rounding, including the averaged points of a long History graph, and exports use your region's decimal mark.
- A reading exactly at the end of a period counts in the next one, the same way in Statistics, GMI by day and every report.
- In the glucose profile, the days shown are the real dates of the readings. A half hour is marked as limited when its readings come from fewer than 2 days, or from a single night around midnight.
- Every page of a PDF report comes from the same moment's data. If the person, the dates or the history change while it's being saved, nothing is written and GlucoWin asks you to export again.
- Days and hours follow your PC's local time, clock changes included: the day the clocks change has 23 or 25 hours.
- A value exactly on a limit belongs to one band only: your target range includes both of its ends, very low is below 54 mg/dL (3.0 mmol/L) and very high is above 250 mg/dL (13.9 mmol/L).
- Earlier versions counted readings instead of time and used slightly different edges, so figures for the same dates can differ a little from what an older version showed.
- These figures are for information only. They haven't been clinically validated; your CGM app, receiver or meter stays the reference.

### Data and people

- **Data sources**: LibreLinkUp, Dexcom Share, Medtrum EasyFollow, Nightscout (also the Juggluco / xDrip+ web server) and a demo mode. **[Step-by-step setup guide](docs/SOURCES.md)** (also covers Ottai).
- **History kept as long as you want**: unlimited by default, or any number of days (minimum 8), months or years (*General → Data*).
- **Several people at once** (optional): family, children, partner… each with their own account or server, history and alarms. The overlay shows everyone at once (one line per person); with the mini chart on, click a name to chart that person (their name is underlined). The tray icon lists everyone. On the Dashboard, **Person:** chooses whose current reading, History graph, Statistics and Reports you see, PDF and CSV exports included, and the enlarged Reports window says whose report it is (for example *Reports - Anna*). The list appears only when someone besides you is set up.
- **Changing a connection never mixes two people's readings**:
  - Changes on **Data source** and **People** apply only when you click **Save and connect**. Closing the window or leaving the page asks you first, and your current connection keeps working (and alarming) while you edit.
  - If you change the service, account, server, patient, or a Nightscout address, API secret or token, GlucoWin asks what to do with the current history: **start a new history** (recommended; the old one stays on your PC, unused), **keep using it** only if you confirm it's the same person, or **start a new one and delete the old one** (confirmed separately).
  - A new password for the same account keeps the history, with no question.
  - **Medtrum's unit**: Medtrum doesn't say whether it sends mmol/L or mg/dL. When you set up a Medtrum connection, GlucoWin shows the value Medtrum is sending and how it would read it, and asks whether that matches your Medtrum app. You can check again or change it at any time (*Unit of Medtrum values* and *Check with my app...* on **Data source**, and for each person on **People**). Until the unit is confirmed or chosen, a new connection, or one switched to another account or patient, shows no readings. Connections set up before version 2.10.7 keep reading mmol/L and are asked once. A wrong unit never shows a false value: it shows none, and GlucoWin offers to check the unit.
  - **LibreLinkUp and Medtrum** remember which person the account follows. If that account's only person changes to someone else, GlucoWin stops taking in readings and asks you to choose the patient again; it never adds them to the first person's history.
- **Delete history** (*General → Data*) deletes the readings of everyone on this PC, including histories no connection uses any more, and tells you exactly what was deleted. If a file is in use, it says so and finishes the job later, even after a restart. Until the deletion has fully finished, that history takes in no new readings and can't be restored into, so nothing new is lost when GlucoWin completes it. Deleted readings aren't downloaded again.
- **Settings backup** (*General → Data → Settings backup*): the exported file contains no passwords, tokens or sign-in details. Importing one lists what will change before anything is saved. An imported connection uses an existing history only if it's verifiably the same account and server; because an exported file contains no user names, secrets or tokens, importing one starts a new history for each connection, and the old history stays on this PC, unused.
- **See your glucose on an Android phone** (optional): sends glucose and alarms to an old phone turned into a display with [PhoneBox](https://github.com/ersinkoc/phonebox). [How to set it up →](docs/PHONEBOX.md)

### Look, languages and everyday use

- **15 themes** (dark and light, including four colour-blind friendly light themes: Sky, Mist, Lavender and Paper), customisable colours, font and **backgrounds**, animations across the app.
- **Neon Mecha theme**: a futuristic control-panel look (purple and neon green, cut corners, hexagons, warning stripes, animated boot screen and scanner page transitions). It also restyles the overlay.
- **13 languages**, with your Windows language detected automatically: English, español, português, français, Deutsch, italiano, Nederlands, polski, Türkçe, русский, 中文, 日本語, Filipino.
- **Tray icon** showing the value: click for quick *adjust mode*, right-click for the menu. A value older than *Old value after* is grey in the icon and the quick panel, and marked ⌛ in the tooltip.
- **Starts with Windows**, updates itself, and needs nothing else installed.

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

*Choose the person on the Dashboard: everything on it follows that person.*

**Neon Mecha theme**

![Neon Mecha theme](docs/tema-mecha.png)

**A report saved as PDF** (page 1, from sample data)

![Page 1 of a Glucose profile (AGP) report saved as PDF: the chart on a white page with the report's name, its dates and a note](docs/pdf-report.png)

## ⬇ Installation

**Requirements:** Windows 10 or 11. Nothing else to install: GlucoWin uses .NET Framework 4.8, which is already part of Windows. No administrator rights needed.

### Download

Download **`GlucoWin.exe`** from the [Releases page](https://github.com/marhgilbm/GlucoWin/releases) ([latest version](https://github.com/marhgilbm/GlucoWin/releases/latest)).

> ⚠ **GlucoWin is not code-signed.** Windows SmartScreen or your antivirus may warn you when you download or open it. See [If Windows or your antivirus warns you](#if-windows-or-your-antivirus-warns-you) before allowing it.

#### If your browser blocks the download

Chrome, Edge and other Chromium-based browsers may stop the download because GlucoWin "isn't commonly downloaded". The wording varies a little between browsers.

1. The download list shows a warning that the file isn't commonly downloaded:

   <img src="docs/browser-warning.png" width="456" alt="Browser warning: GlucoWin.exe isn't commonly downloaded. Make sure you trust GlucoWin.exe before you open it.">

2. Click the **⋯** (more options) next to the warning, then click **Keep**. Optionally, click **Report this file as safe** first: each report helps Microsoft learn that GlucoWin is safe, so the warning shows up less for everyone.

   <img src="docs/browser-keep.png" width="257" alt="Download menu with Delete, Keep, Report this file as safe, Learn more and Copy download link">

3. A box asks you to make sure you trust the file. Click the arrow next to **Delete**, then click **Keep anyway**. "Publisher: Unknown" is expected, because GlucoWin isn't code-signed. You can also click **Report this app as safe** here.

   <img src="docs/browser-keep-anyway.png" width="400" alt="Make sure you trust GlucoWin.exe before you open it, with the Delete menu open showing Keep anyway">

The file is then saved to your Downloads folder.

### Install

1. Download **`GlucoWin.exe`** from the [latest release](../../releases/latest). Always download it from this page, not from other websites.
2. Open `GlucoWin.exe`.
3. GlucoWin first shows its **Terms and Conditions** and the Privacy Policy. Read them, tick both boxes and click **Agree & Continue**. Nothing starts until you do.
4. Next, GlucoWin asks **"Install GlucoWin on this PC?"** Click **Yes**. GlucoWin then:
   - copies itself to `%LOCALAPPDATA%\Programs\GlucoWin`;
   - adds shortcuts to the Start menu and the desktop;
   - starts with Windows (shown in *Task Manager → Startup apps*);
   - appears in *Windows Settings → Apps → Installed apps*.

   The installed copy opens by itself. You can delete the `GlucoWin.exe` you downloaded.
5. In **Data source**, choose your service, enter your user and password and click **Save and connect**.

> Clicked **No**? GlucoWin runs from where it is and doesn't ask again. To install it later: **General → Startup → Install on this PC → Install**.

### If Windows or your antivirus warns you

There are two very different kinds of warning. Treat them differently.

**1. "Unknown publisher" warnings: about reputation, not a detection.** Your browser says the file "isn't commonly downloaded", or Windows SmartScreen says "Windows protected your PC". These appear because `GlucoWin.exe` isn't signed with a code-signing certificate and is downloaded by relatively few people. They don't mean anything was found in the file. If you downloaded it from this repository's [Releases page](../../releases/latest) and [checked it](#check-a-download-before-you-open-it):

- **Browser** (Chrome, Edge and similar): click **Keep**, then **Keep anyway**. See [If your browser blocks the download](#if-your-browser-blocks-the-download), with screenshots.
- **Windows SmartScreen**: click **More info → Run anyway**.

**2. A detection by Microsoft Defender or another antivirus** (for example `Trojan:Win32/Wacatac.H!ml`). Here the antivirus thinks the file may be harmful. Names ending in `!ml` come from machine learning, which often flags new, unsigned programs by mistake, but that can't be assumed for any particular file. So:

1. **Don't run the file**, and don't restore it, allow it or add an exception for it, not even if its checksum matches. A matching checksum only shows it's the file published here, not that the file is safe.
2. **Report it** with the file's SHA-256 (shown in the antivirus's details, or by `Get-FileHash`, see below) and the detection name:
   - to the antivirus maker for analysis (Microsoft: [submit a file](https://www.microsoft.com/wdsi/filesubmission); most others have a "submit a sample" form);
   - and here, in a [GitHub issue](../../issues), with only the hash, the detection name and the GlucoWin version; no personal data.
3. **Use it only once that exact file is cleared**: the antivirus maker's analysis says it's clean and the detection is removed. Until then, you can [build GlucoWin yourself](#-build) from the source code.

Never turn off your antivirus, or add a folder-wide exception, for GlucoWin.

### Check a download before you open it

1. Download it only from this repository's [Releases page](../../releases/latest), never from other websites.
2. Compare its SHA-256 checksum with the one listed in the release. In PowerShell:

   ```powershell
   Get-FileHash "$env:USERPROFILE\Downloads\GlucoWin.exe"
   ```

   The long code must match the release's checksum (upper or lower case doesn't matter). If it doesn't, delete the file.
3. For a stronger check, confirm GitHub built it from this repository's code, with the [GitHub CLI](https://cli.github.com):

   ```powershell
   gh attestation verify "$env:USERPROFILE\Downloads\GlucoWin.exe" --repo marhgilbm/GlucoWin --signer-workflow marhgilbm/GlucoWin/.github/workflows/release.yml
   ```

   It should report a verified attestation made by `.github/workflows/release.yml`.
4. Or skip the download and [build it yourself](#-build).

### What each check proves, and what it doesn't

| Check | Shows | Doesn't show |
|---|---|---|
| **SHA-256 checksum** (listed in each release) | The file is exactly the one published in that release: not damaged or swapped on the way to you. | Who made it, or that it's safe. The checksum is published on the same page, by the same account, as the file. |
| **Build attestation** (GitHub) | The file was built on GitHub's servers by this repository's release workflow, from a specific commit. | That the code in that commit is harmless. It relies on GitHub and on the GitHub account. |
| **Signed update manifest** (automatic updates) | An update was approved with the maintainer's release key, which is kept off GitHub. GlucoWin checks it with the public key built into the copy you already have. | Anything about your **first** download: that copy brings the key with it, so check it as above. It also can't protect you if the release key itself is ever stolen. |
| **Code-signing certificate** (Authenticode) | Would show a verified publisher in Windows. **GlucoWin doesn't have one**: the `.exe` isn't Authenticode-signed. | Even when present, a publisher certificate doesn't prove the program is harmless. |

None of these on its own proves a file has no malware.

🛡 **VirusTotal URL scan:** [results for the download link](https://www.virustotal.com/gui/url/1bccfa249907ecdd3ec806c432aa6ddd241c477536ab7107c034c8fb2d2dcb39/detection). This is a scan of the **link** (URL), as it was on the scan's date, not of a particular file, and a new release is a new file. To check the file you have, search its SHA-256 or upload it at [virustotal.com](https://www.virustotal.com).

### Update to a new version

**Automatic (installed copies of every GlucoWin version, and GlucoPC 2.6.3 and later):** the first time GlucoWin starts each day, it checks this project's GitHub releases (a GlucoWin left open for days checks again the next time it starts). If there is a new version, it asks you; if you say no, it asks again at the next day's check. Click **Yes** and it downloads the update, checks it, installs it and reopens. You can turn the daily check off, or check right away, in **General → Updates**. A copy you run without installing doesn't check for updates and has no *Updates* section: download new versions by hand.

- **GlucoWin 2.9.0 and later** install an update only when it carries a valid signature made with the maintainer's release key, and its size and SHA-256 checksum match. A release without a signature is only announced, with a link to download it by hand; one whose signature, size or checksum doesn't match is refused and not installed.
- **Older versions** don't have the release key yet, so they update the way they always did: by comparing the SHA-256 checksum published with the release. That catches a damaged download, but not a release replaced by someone who took over the GitHub account. From 2.9.0 on, the signature protects each later update. On an older version you can update by hand instead, with a download you've [checked](#check-a-download-before-you-open-it).

**By hand:**

1. Download the new `GlucoWin.exe`, [check it](#check-a-download-before-you-open-it) and open it. You don't need to close GlucoWin first.
2. GlucoWin asks **"A new version of GlucoWin is available… Update now?"** and shows the installed and new version numbers. Click **Yes**.

GlucoWin closes the running copy, replaces the installed version and opens the new one. Your settings, accounts, history and start-up choice are kept. Check the version in **General → About**.

> Opening a `GlucoWin.exe` that is the same version as the installed one (or older) doesn't ask anything: it just opens the installed GlucoWin. GlucoWin never replaces a newer version with an older one.

> **Don't run an older version on the same data.** Versions before 2.10.4 don't know about the newer history and patient records, and could show or add readings to the wrong history. If you must go back, first make a history backup (*General → Data*), and run the older version with a separate data folder. GlucoWin can't stop an older program from ignoring these records.

### Coming from GlucoPC

Until version 2.7.0 this app was called GlucoPC. If you have GlucoPC 2.5.1 or later installed, you don't need to do anything special:

- **Automatic updates** (GlucoPC 2.6.3 and later) offer GlucoWin like any other update. Click **Yes**.
- **By hand:** download `GlucoWin.exe` and open it, then click **Yes** when it offers to update.

GlucoWin then replaces GlucoPC and moves everything over by itself:

- your settings, accounts, alarms and glucose history, from `%APPDATA%\GlucoPC` to `%APPDATA%\GlucoWin`;
- the program, from `%LOCALAPPDATA%\Programs\GlucoPC` to `%LOCALAPPDATA%\Programs\GlucoWin`;
- the Start menu and desktop shortcuts, the start-with-Windows entry (including a choice you made in Task Manager) and the entry in Windows' installed apps.

GlucoPC disappears from your PC; nothing needs setting up again.

### Updating from GlucoPC 2.5 or earlier (installed with `Instalar.bat`)

These GlucoPC versions used a script installer and can't be closed automatically:

1. Close GlucoPC: right-click its icon next to the Windows clock → **Exit**.
2. Open `GlucoWin.exe`. When it asks to update, click **Yes**.

GlucoWin replaces the old GlucoPC installation, removes the old script files and adds GlucoWin to Windows' installed apps. Your settings and history are moved over, as described in [Coming from GlucoPC](#coming-from-glucopc).

### Uninstall

*Windows Settings → Apps → Installed apps → GlucoWin → Uninstall.* GlucoWin closes by itself and removes its program, shortcuts, startup entry and installed-apps entry.

It then asks whether to also delete your settings, saved passwords and glucose history from this PC. Answer **No** (the default) to keep them in `%APPDATA%\GlucoWin` in case you reinstall, or **Yes** to delete them; deleted data can't be recovered.

### Use it without installing

You can also run GlucoWin straight from the downloaded file, without installing it (a "portable" copy):

1. The first time you open `GlucoWin.exe`, accept the Terms (tick both boxes, then **Agree & Continue**). When it then asks **"Install GlucoWin on this PC?"**, click **No**.
2. Keep `GlucoWin.exe` in any folder you like, for example *Documents* or a USB stick, and open it from there whenever you want to use it.

Good to know:

- **Your settings and history are saved on this PC, not next to `GlucoWin.exe`.** They go in the folder `%APPDATA%\GlucoWin`, the same place an installed copy uses. So if you take GlucoWin on a USB stick to another PC, you'll need to set it up again there.
- **It won't start with Windows unless you set it.** Open GlucoWin and go to **General → Startup → Start when the PC starts**. On a new portable copy that switch may already show on while nothing is registered yet: turn it off and on again so Windows registers this copy. After that, leave `GlucoWin.exe` where it is: if you move or delete it, or unplug the USB stick, Windows can't start it.
- **It doesn't update itself.** Only an installed copy checks for new versions; download a new `GlucoWin.exe` by hand.
- **You can install it later:** **General → Startup → Install on this PC → Install**.

## 🛠 Build

You can build `GlucoWin.exe` yourself from this source code, for example if you'd rather not run a downloaded `.exe`.

**What you need:** Windows 10 or 11. That's all: Windows already includes .NET Framework 4.8 and its C# compiler. No Visual Studio, no other downloads, no administrator rights.

### Step by step

1. **Get the source code.** On this project's GitHub page, click the green **Code** button, then **Download ZIP**.
   (If you use Git, you can run `git clone https://github.com/marhgilbm/GlucoWin.git` instead and skip step 2.)
2. **Extract the ZIP.** Right-click the downloaded `GlucoWin-main.zip` → **Extract All…** → **Extract**.
3. **Open the extracted folder** in File Explorer: the `GlucoWin-main` folder that contains `build.bat`.
4. **Open a Command Prompt in that folder.** Click File Explorer's address bar (where the folder path is shown), type `cmd` and press **Enter**. A black Command Prompt window opens, already in that folder.
5. **Build it.** In the Command Prompt, type `build.bat` and press **Enter**.
6. **Wait a few seconds** until it shows `GlucoWin.exe creado correctamente.` ("GlucoWin.exe created successfully"; the build script's messages are in Spanish).
7. **Done.** `GlucoWin.exe` is now in the same folder. Open it and it works like a downloaded copy: it offers to install itself (see [Install](#install)). Because you built it on your own PC, Windows usually doesn't show the "unknown file" warnings described above.

> Double-clicking `build.bat` also builds it, but its window closes as soon as it finishes, so you can't see whether it worked. Running it from the Command Prompt (steps 4–5) keeps the result on screen.

### If it doesn't work

- **`ERROR al compilar`** ("build error"): the lines above it say which file and line has the problem. With unchanged source code this shouldn't happen; download the ZIP again in case a file was damaged.
- **`The system cannot find the path specified`** or `csc.exe` not found: .NET Framework 4.8 is missing, which can happen on old Windows 10 installs. Install it from [Microsoft's .NET Framework 4.8 page](https://dotnet.microsoft.com/download/dotnet-framework/net48) and try again.
- **`'build.bat' is not recognized`**: the Command Prompt isn't in the right folder. Go back to step 3 and make sure the folder you open contains `build.bat`.

### Good to know

- **Updates:** a copy you built and run from its build folder doesn't check for updates. If you install it (it offers to install itself), the installed copy checks this project's releases once a day and offers newer official versions; turn this off in **General → Updates** if you want to keep running your own build.
- **Where things are:** `src/` holds the code (C# / WinForms), `lang/` the translations, and `tools/make_icon.ps1` generates the logo and icon.
- **To add a language:** copy `lang/en.txt` to `lang/xx.txt` (`xx` = the language code), translate the text after the `|` on each line (keep the numbers), add the language to the `Languages` list in `src/I18n.cs`, then build again.

Official releases are built by GitHub Actions from this repository's source code ([`.github/workflows/release.yml`](.github/workflows/release.yml)), not on a personal computer.

## 🔒 Privacy policy

This program will not transfer any information to other networked systems unless specifically requested by the user or the person installing or operating it. GlucoWin only contacts:

- the glucose data service the user chooses and signs in to (LibreLinkUp, Dexcom Share, Medtrum EasyFollow or Nightscout), to read the user's own glucose data;
- PhoneBox on the same PC (`127.0.0.1`), only if the user turns on *Send to phone*;
- GitHub (`api.github.com`, `github.com` and GitHub's download servers), once a day when an installed copy starts, to see whether a newer GlucoWin release exists, and to download it only after the user agrees. The user can turn this off in *General → Updates*; a copy run without installing never checks. The request carries only GlucoWin's version number, no personal or glucose data; like any website, GitHub sees the PC's IP address.

It sends no analytics or usage data. Settings, encrypted credentials and glucose history stay on the user's PC in `%APPDATA%\GlucoWin`. The glucose history is encrypted with the user's Windows account (this can be turned off in *General → Data*), so it can only be read on that PC by that account. If encryption can't be used (for example after an administrator resets the Windows password), GlucoWin never quietly switches to plain text: *General → Data → History status* and the tray icon show a warning, new readings wait in memory, and GlucoWin asks once whether to save them unencrypted until encryption works again. Alarms keep working either way.

**What "your data stays on your PC" means:** GlucoWin downloads your readings from the service you chose (which already has them) and saves them only on your computer. It never uploads, sends or shares those readings with anyone else: not with the GlucoWin developers, not with GitHub, and not with any other company. The only times readings leave GlucoWin are when you choose to:

- a **CSV or PDF export** or a **history backup** (*General → Data → Save backup…*) saves a file where you pick. These files are **not encrypted**, so keep them somewhere safe;
- **Send to phone** passes them to PhoneBox running on your own PC.

**Restoring a backup** (*General → Data → Restore…*) first shows each person in the file, how many readings, and where they'll go. Nothing changes until you confirm, unclear matches must be chosen or skipped, and only missing readings are added.

**Deleting history** (*General → Data → Delete history*) removes the readings from this PC. For each deleted history GlucoWin keeps one small file (`.deleted.json`) with the time up to which readings were deleted, so the service doesn't send them back; it contains no readings. When you change account and start a new history, the earlier one stays on the PC, unused, until you delete it: *Delete history* and history backups include it.

**Screen sharing:** by default GlucoWin asks Windows to keep its windows out of screen sharing, recordings and screenshots (Teams, Zoom, Discord and similar; Windows 10 version 2004 or later). This is best effort: it depends on Windows and on how the other program captures the screen, so it isn't guaranteed to hide GlucoWin every time. Turn it off in *General → Data → Hide when sharing the screen*.

The log file (`log.txt` in the same folder) helps solve problems. It is designed never to contain glucose values, passwords or tokens, and names and e-mail addresses are removed from it (logs written by older versions may still contain names or server messages); you can delete it in *General → Data*. The *Donate with PayPal* button only opens PayPal's page in your browser; GlucoWin sends PayPal nothing.

## 🛡 Reporting a security problem

Please don't open a public issue for a security problem. Report it privately on GitHub instead: **Security** tab → **Report a vulnerability**. See [SECURITY.md](SECURITY.md).

## ⚠ Disclaimer

**GlucoWin is an independent, supplementary informational display.** It is not designed or intended for diagnosis, treatment decisions, primary glucose monitoring or emergency alerts. Keep using your official CGM app, receiver or meter. LibreLinkUp, Dexcom and Medtrum offer no official connection for PCs, so GlucoWin signs in the way their own apps do. The vendors may change or block this at any time, which would stop readings and alarms without warning, and it may break their terms of service. Don't use GlucoWin as your only alarm, especially at night.

## 📄 License

[MIT](LICENSE): free to use, copy, modify and share. See also [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) (GlucoDataHandler, MIT © 2023 Michael Pach).
