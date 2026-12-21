# Security policy

GlucoWin is a free personal project maintained by one person. Security reports are welcome and taken seriously.

## Reporting a vulnerability

Please **don't** open a public issue, discussion or pull request for a security problem.

Report it privately on GitHub instead:

1. Open this repository's **Security** tab.
2. Click **Report a vulnerability**.
3. Describe the problem, the GlucoWin version, and the steps to reproduce it.

Please don't include real passwords, tokens, glucose readings or other personal health data in the report. Use made-up values.

You'll get a reply as soon as possible, usually within a week. Once a fix is released, the report can be published as a GitHub security advisory, with credit to you if you'd like.

## Supported versions

Only the [latest release](https://github.com/marhgilbm/GlucoWin/releases/latest) gets security fixes. GlucoWin updates itself, so please update before reporting.

## How releases are protected

- Releases are built by GitHub Actions from this repository's source code ([`.github/workflows/release.yml`](.github/workflows/release.yml)).
- Each release carries a GitHub build attestation showing it was built by this workflow from the tagged commit. The maintainer checks it before signing.
- Each release includes a manifest naming the version, file size and SHA-256 checksum of `GlucoWin.exe`, signed with the maintainer's release key. That key is kept off GitHub. GlucoWin only installs an update automatically when this signature checks out with the public key built into the app.
- The `.exe` itself is not signed with a code-signing (Authenticode) certificate, so Windows may show an "unknown publisher" warning. See [If Windows or your antivirus warns you](README.md#if-windows-or-your-antivirus-warns-you).
- Every release build runs the security regression tests first; a failing test stops the release.

**Limits.** None of these checks on its own proves a file has no malware ([what each one proves](README.md#what-each-check-proves-and-what-it-doesnt)). The signed manifest protects automatic updates of copies that already have the release key built in, that is GlucoWin 2.9.0 and later. It doesn't protect:

- a **first download**, which brings its own key: check it with the release's SHA-256 and the build attestation, or build it yourself ([how](README.md#check-a-download-before-you-open-it));
- the **update to 2.9.0 from an older version**, which still uses that version's checksum-only check;
- anything signed with a **stolen release key**.

If an antivirus detects a GlucoWin release, please report the file's SHA-256 and the detection name in an issue. Don't run, restore or exclude a detected file until the antivirus maker has cleared that exact file.

## Limits of history encryption

Glucose history is encrypted with a key protected by your Windows account (DPAPI). This protects it from people who copy the files, not from software running as you. When an existing plain history file is converted, the plain file is deleted, but older copies may remain in Windows backups (File History, restore points, OneDrive version history) or on the disk until it is overwritten. History backups and CSV exports are plain files by design.

If the history can't be encrypted (the key can't be opened or created), GlucoWin doesn't write plain text on its own: it shows the problem in *General → Data → History status* and the tray, keeps new readings in memory, and asks once per run whether to save them unencrypted. Files that can't be read are never overwritten or deleted. GlucoWin never reads or writes its data files through a symbolic link or junction, and writes them as a whole through new temporary files.

## Limits of screen-sharing protection

*Hide when sharing the screen* asks Windows (10 version 2004 or later) to leave GlucoWin's windows out of captures. It works with common screen sharing, recording and screenshot tools, but it's best effort: it depends on Windows and on how each program captures the screen, and it can't stop a camera pointed at the screen.

## Scope

GlucoWin reads glucose data from LibreLinkUp, Dexcom Share, Medtrum and Nightscout. Problems in those services themselves should be reported to their makers. GlucoWin is a supplementary informational display, not a primary monitoring or alerting system.
