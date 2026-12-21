# Releasing GlucoWin

The maintainer's checklist for publishing a release. GlucoWin is in **Public Beta** and is **not Authenticode-signed**
(a paid certificate is deferred): updates are protected by the maintainer's release key, as described in
[SECURITY.md](SECURITY.md). Nothing is published until every step below has passed.

## 1. Before tagging (on the maintainer's PC)

1. Bump the version in `src/AssemblyInfo.cs` (three lines, e.g. `2.10.1.0`, `2.10.1.0`, `2.10.1`).
2. Production build: `build.bat` (with `GLUCOWIN_LEGAL_PREVIEW` unset). It stops unless the built-in Terms and
   Privacy Policy are owner-approved, unchanged from their approved hashes, dated and match their published pages.
3. App tests: `tests\run-tests.bat`. Every check must pass. "BLOCKED" lines are cases this PC cannot set up (for
   example file symbolic links without Developer Mode); list them in the release report, never count them as passed.
4. Release-signing script tests: `powershell -NoProfile -NonInteractive -ExecutionPolicy Bypass -File tests\signing-script-tests.ps1`.
   They use a throwaway key only; the real key is never read.
5. `git diff --check` is clean, and the change has been reviewed.

## 2. Build on GitHub

1. Push to `main`. The **Tests** workflow must pass (app tests and signing-script tests).
2. Tag `vX.Y.Z` on that commit and push the tag. The **Build release** workflow checks the tag matches the app
   version, builds, runs both test suites (a failure stops it before anything is checksummed, attested or uploaded),
   attests the build and creates a **draft** release.
3. Never move or reuse a tag. A failed release gets a new patch version.

## 3. Sign and verify (on the maintainer's PC)

1. `tools\release-signing.ps1 -Sign vX.Y.Z`: checks GitHub's build attestation names this repository's release
   workflow and the tagged commit, then signs the manifest (version, size, SHA-256) and adds it to the draft.
2. `tools\release-signing.ps1 -Verify vX.Y.Z`: downloads the draft's files and checks them the way GlucoWin's updater
   does.
3. Download the draft's `GlucoWin.exe` and confirm its version (`(Get-Item GlucoWin.exe).VersionInfo.ProductVersion`)
   and SHA-256 (`Get-FileHash`).

## 4. Smoke tests before publishing

Use a test Windows account or a throwaway data folder (`GLUCOWIN_DATA`), synthetic or test-account data only, and
never real health data or real credentials. Record what was actually run; anything not run is listed as not tested.

| Area | Check |
|---|---|
| Fresh start | The Terms screen appears first; nothing connects before acceptance; decline exits; accept starts monitoring. |
| Upgrade | The previous release updates itself to the draft (its own updater accepts the signature) and keeps settings and history. |
| Acceptance record | After an upgrade from 2.10.0 the Terms are asked once again; afterwards no prompt at restart. |
| Damaged record | A damaged `legal-agreements.json` asks for acceptance again and is set aside, not deleted. |
| History copy | Export without accepting the Terms: a complete history says "Copy saved"; a damaged one warns and names the file `-partial`. |
| Exports | CSV export, report export, history backup, settings export and receipt save to a normal folder; saving into the GlucoWin data folder is refused. |
| Offline | Starting without a network shows the Terms (built in) and the app works with what it has. |
| Display | 100 %, 150 % and 200 % scaling: the Terms screen and the safety notice are readable without cut-off text. |
| Accessibility | Keyboard only: the Terms screen can be read, both boxes checked and Accept reached; a screen reader reads the safety notice. |
| Languages | English and at least one other language show the new messages translated. |
| Rollback | The previous release can be republished as latest if needed (see below). |

## 5. Publish

1. Paste the release notes (Public Beta label, what changed, anything the user must do, known limitations).
2. Publish as the **latest** release. Never mark it a pre-release: installed copies look for the latest release only.
3. Check the live release: the files, the signed manifest and the checksum.
4. VirusTotal: link the **file** scan, `https://www.virustotal.com/gui/file/<SHA-256 of GlucoWin.exe>`, which names
   one exact file. A URL scan only describes the download link at the time of the scan.

## Rollback

Republish the previous release as the latest (edit it: "Set as the latest release"); its signed manifest is still
valid. Installed copies never downgrade on their own: people who already updated keep the new version until a fixed
patch release. Version 2.10.0 cannot read the acceptance record of 2.10.1 and later: it asks for acceptance again and
sets that record aside (nothing else changes).

## What a release never does

- It is not signed with, and never uses, a key stored on GitHub; the release key stays on the maintainer's PC.
- It never changes approved legal text: a changed agreement is a new version, approved by the owner first.
- It never claims approval, certification, clearance or exemption by Health Canada or any regulator.
