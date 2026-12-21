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
- The `.exe` itself is not signed with a commercial code-signing certificate, so Windows may show an "unknown publisher" warning. See [If Windows or your antivirus warns you](README.md#if-windows-or-your-antivirus-warns-you).

## Limits of history encryption

Glucose history is encrypted with a key protected by your Windows account (DPAPI). This protects it from people who copy the files, not from software running as you. When an existing plain history file is converted, the plain file is deleted, but older copies may remain in Windows backups (File History, restore points, OneDrive version history) or on the disk until it is overwritten. History backups and CSV exports are plain files by design.

## Scope

GlucoWin reads glucose data from LibreLinkUp, Dexcom Share, Medtrum and Nightscout. Problems in those services themselves should be reported to their makers. GlucoWin is not a medical device.
