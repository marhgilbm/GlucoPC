# GlucoWin — security verification (hardening 4, 5 and 6, v2.10.4 candidate)

This file records how each item of the v2.10.1 comprehensive security hardening handoff was handled: what was changed, what already existed, which test proves it, and what remains. It is evidence for the owner's release decision, not a certification. GlucoWin is not claimed to be "100% secure", malware-free, certified or clinically validated.

- Hardening 4 (v2.10.2): baseline `c75af70` (v2.10.1 + VirusTotal link), branch `security-hardening-4`, released as v2.10.2.
- Hardening 5 (v2.10.3 candidate, GW-14 … GW-17): baseline `b87804b`, branch `security-hardening-5`. Scenario-by-scenario evidence for GW14-T01 … GW17-T13 is in [SECURITY_FOLLOWUP_GW14_GW17.md](SECURITY_FOLLOWUP_GW14_GW17.md); this file summarises it in sections 3, 4 and 7.
- Hardening 6 (v2.10.4 candidate, GW-18 … GW-22, the final planned cycle): baseline `c07b88a` (v2.10.3), branch `security-hardening-6`. Evidence for all 90 case IDs (GW18-T01 … GW22-T08, FA01 … FF06, WM01 … WM12) is in [SECURITY_FINAL_GW18_GW22.md](SECURITY_FINAL_GW18_GW22.md); this file summarises it in sections 4 and 7.
- Test families: `tests/Tests*.cs` (C#, run by `tests\run-tests.bat`) and `tests/signing-script-tests.ps1` (PowerShell). Both run in GitHub Actions before any release file is built.
- Results on the owner's PC (Windows 11 Pro 26300) are given in the final section. CI results are added when the branch is pushed.

**Labels.** *Fixed* = changed in this cycle, with a test. *Verified* = an existing control, checked and covered by a named test. *Verified (review)* = checked by reading the code; no automated test (reason given). *Owner* = needs the owner's decision. *Not tested* = not executed in this cycle (reason given). *N/A* = does not apply (reason given).

## 1. Threat model

**Assets.** Provider credentials, tokens and sessions; names of people followed; glucose history, statistics and reports (health data); settings; the Terms acceptance record and receipts; the history key; recovery copies and the integrity record; exported files (CSV, backups, settings, receipts); the log; the updater's trust root (embedded RSA public key), signed manifests and release files; the owner's private release key (on the owner's PC only); build provenance; correctness and availability of the display and alarms.

**Trust boundaries.** Provider HTTPS services; a user-configured Nightscout (HTTPS, or HTTP only on this PC or a private network); DNS, proxies and redirects; PhoneBox on `127.0.0.1`; files the user picks (settings, backups, CSV, pictures, sounds); the data folder (`%APPDATA%\GlucoWin` or `GLUCOWIN_DATA`); the install, temp and start-up locations; the browser (fixed URLs only); GitHub (repository, Actions, Releases, Pages).

**Attackers and failures modelled.** A malicious or broken server response; a corrupted or full disk, a crash or power loss; a crafted file the user is tricked into importing; ordinary user error; two copies of GlucoWin at once; someone who can write some files in the data folder but cannot use the user's DPAPI keys; a compromised GitHub account without the offline release key.

**Out of scope (cannot be contained by the app).** Malware or an administrator already running as the same Windows user (it can call DPAPI and read memory); physical access to an unlocked PC; a malicious official provider; a compromised operating system.

## 2. Data flow

```mermaid
flowchart LR
  subgraph PC["User's PC (one Windows account)"]
    UI["GlucoWin UI, overlay, tray, alarms"]
    ENG["Engine: one source per person"]
    DATA[("%APPDATA%\\GlucoWin<br/>settings.json (secrets DPAPI)<br/>history*.dat (AES+HMAC, key DPAPI)<br/>integrity.json, recovery copies<br/>legal-agreements.json (DPAPI)<br/>log.txt (redacted), fondos/, sonidos/")]
    EXP["Files the user saves<br/>(CSV, backup, settings, receipt)<br/>NOT encrypted"]
    PB["PhoneBox 127.0.0.1 (optional)"]
  end
  P["LibreLinkUp / Dexcom / Medtrum / Nightscout"]
  GH["GitHub API + release downloads<br/>(update check, opt-out)"]
  ENG -- "HTTPS (HTTP only to this PC or a private network)" --> P
  P -- "readings (size, time and value limits)" --> ENG
  ENG --> DATA
  DATA --> UI
  UI -- "user's choice, safe writer" --> EXP
  ENG -- "if turned on" --> PB
  UI -- "version only; signed manifest checked before install" --> GH
```

**New network endpoints in this cycle: none.** No telemetry, analytics or paid services were added.

## 3. Inventory

**Network.** Unchanged from v2.10.1: the chosen provider (fixed hosts, or the user's Nightscout); `127.0.0.1` PhoneBox; `api.github.com`, `github.com`, `objects.githubusercontent.com` / `release-assets.githubusercontent.com` for updates. Changes in this cycle: connections to this PC never use a proxy (C05); one overall 120-second limit per request including redirects and body (C07); update downloads limited to 10 minutes (C07).

**Files written in the data folder.** `settings.json` (+`.bak`), `history.*` / `history_<id>.*`, `history.key` (+ `.unusable-<time>` after a user reset), `integrity.json` (+`.bak`), deletion records `history*.deleted.json` (v2.10.3: one per deleted history, a cutoff time and whether the deletion finished, no readings; an unreadable one is moved aside as `.deleted.json.bad-<time>`), recovery copies `history*.(csv|dat).(damaged|unreadable|malformed|key-reset|context)-<time>[-n]`, `legal-agreements*.json`, `log.txt` (+`.old`), `instance.lock` (new), `fondos\<random>.<ext>` and `sonidos\<random>.<ext>` (new). Temporary files `~<name>.<12 hex>.tmp` only. Nothing in the data folder is followed if it is a link.

**Processes and other locations.** Install folder `%LOCALAPPDATA%\Programs\GlucoWin` (staged copy, F04); temp `GlucoWin-update-<32 hex>` (updater) and `GlucoWin-uninstalled-<8 hex>.exe` (old program after uninstall, removed after a day); HKCU Run key (start with Windows); Explorer opened with a full path; the browser with fixed URLs. No new privileges, services or scheduled tasks.

**Build and dependencies.** .NET Framework 4.8 system libraries only; no NuGet or third-party packages. GitHub Actions pinned by full commit SHA. The trusted release public key in `src/Updater.cs` is unchanged.

**Formats and migration.** History file format unchanged, except that new encrypted files carry one encrypted "context" line naming their history (A04); older files without it are still read, so upgrading converts nothing. Settings format unchanged (exported settings simply omit secrets). Downgrade to 2.10.1: history, settings and acceptance record are all still read; the new `integrity.json`, `instance.lock` and media folders are ignored by older versions. v2.10.3 adds `MainHistoryId` to the settings (the main person's history file; empty = `history.csv`, so upgrades convert nothing). Downgrading from 2.10.3 to 2.10.2 ignores `MainHistoryId` and the deletion records: a main person moved to a separate history shows the original `history.csv` again until 2.10.3 is reinstalled, and boundaries mirrored in `integrity.json` still block replays. Nothing is deleted by a downgrade.

## 4. Audit findings (GW-08 … GW-22)

| ID | Disposition | Where | Tests | Notes |
|---|---|---|---|---|
| GW-08 Persistent integrity state, incomplete backups | **Fixed** | `HistoryIntegrity.cs` (new), `Core.cs` DataStore, `Legal.cs` HistoryReader.KnownGaps, `Pages.cs` BackupHistory / RecoveryCopies, `MainForm.cs` HistoryStatusText | `Test_H4_GW08_OpenProblemsAndReview`, `_NoCopyNoRewrite`, `_UnnamedRecoveryCopyIsOpen`, `Test_H4_A14_DamagedRecordNeverHidesCopies`, GW02 tests | Problems survive restarts in `integrity.json`; unreviewed problems keep the status ⚠ and make every copy "partial"; empty backups refused; reviewed events stay on record. |
| GW-09 Archive retention, complete deletion | **Fixed** | `HistoryIntegrity.DeleteHistory/DeleteArchives`, `DataStore.Clear/DeleteFiles`, `MainForm.DeleteAllHistory`, person removal in `Pages.cs` | `Test_SEC04_ClearAndDelete`, `Test_H4_ClearKeepOut`, `Test_H4_GW08_*` | Deletion asks about recovery copies; reports what could not be deleted; deleted readings are not downloaded again. |
| GW-10 Export path validation fails closed | **Fixed** | `SafeExport.cs` | `Test_H4_GW10_ReservedNamesAndLinkTags`, `Test_GW02_SafeExport*` | Unresolvable folder, any name-surrogate reparse point, unknown link count or a file replaced mid-write → refused; console and superscript device names refused; only its own temp file is ever deleted. |
| GW-11 Background image and media import | **Fixed** | `Media.cs` (new), `Ui.cs`, `Overlay.cs`, `Engine.cs` AlarmSound, `Pages.cs` | `Test_H4_GW11_KindsAndPaths`, `Test_H4_GW11_ImportCopiesCheckedBytes` | Real type by content, size/dimension/frame limits, copied once into GlucoWin's folder under a random name; network paths never opened or played; unplayable sound → built-in tone. |
| GW-12 Privacy statement accuracy | Fixed (owner approved 2026-12-21) | `legal/privacy/v1.2/en.md` (new version folder), `legal/manifest.json`, `tools/check-legal.ps1` pin | `Test_H5_GW12_PrivacyPolicy12`, `Test_GW05_ReleaseCheckPinsApprovedHashes`, `Test_Terms_BuiltInDocumentsMatchManifestAndSource` | Privacy 1.2 (SHA-256 `184019b0…68fe2b`) is current and built in; 1.0 and 1.1 bytes unchanged and still published. 1.2 describes the integrity record, recovery copies, media copies, export stripping, uninstall data choice, local connections without proxy and DPAPI limits. |
| GW-13 Regulatory wording | Fixed (owner approved 2026-12-21) | README.md, README.es.md, LEEME.md, docs/index.html, docs/SOURCES.md, docs/PHONEBOX(.es).md, SECURITY.md, legal page footer, About section (key 781, 13 languages) | `Test_H5_GW13_IntendedUseWording` | "Not a medical device" replaced by the approved intended-use wording; the official-app and alarm warnings stay. Approved Terms/Privacy texts untouched. Not a classification finding; qualified review still advised. |
| GW-14 Live-reading eligibility | **Fixed** (v2.10.3) | `ReadingRules.cs` (new), `Engine.cs` Poll/Offer/Publish/IsLive/CheckClock, `Core.cs` DataStore.Current/TrySetCurrent/AddOne/Prune, `PhoneBox.cs`, `MainForm.cs` listeners, AlarmManager | `Test_H6_GW14_*` (GW14-T01 … T10) | One rule set for stored and live; future, invalid, deleted and older-generation readings never shown, alarmed or sent; every listener rechecks at delivery; clock changes said, never pruning. |
| GW-15 Transactional source change, patient isolation | **Fixed** (v2.10.3) | `SourceBinding.cs` (new), `Settings.cs` MainHistoryId/CommitSource/PollCopy/AdoptSession/Frozen, `Pages.cs` drafts and apply, `MainForm.cs` CommitMainSource/ReplaceMainEngine | `Test_H6_GW15_*` (GW15-T01 … T12) | Drafts are never applied implicitly; a possible change of person gets a separate history by default; connection and history ID written in one atomic replace; old polls fenced; same rules for other people. |
| GW-16 Import never rebinds history | **Fixed** (v2.10.3) | `SettingsTransfer.cs` binding plan and CleanUrl, `Security.cs`, `Pages.cs` Import/ReadImport | `Test_H6_GW16_*` (GW16-T01 … T10), `Test_H4_B04_ImportNeverTakesAnotherHistory` (updated) | IDs in a file are hints; only a verified same account keeps its history; plan always shown; single bounded read; drafts discarded, settings frozen and engines stopped before the write; exported addresses without sign-in parts. |
| GW-17 Durable deletion | **Fixed** (v2.10.3) | `HistoryIntegrity.cs` deletion records/DeleteDurably/Resume/checked listings, `Core.cs` Clear/Load/ResolveUnknownDeletion, `MainForm.cs` DeleteAllHistory/ShowDeleteResult, `Pages.cs` RecoveryCopies/RemovePerson | `Test_H6_GW17_*` (GW17-T01 … T13), updated `Test_H4_ClearKeepOut` | Record before deletion (abort if it fails); pending survives restart and blocks the history; never "deleted" unless confirmed; boundaries never lowered nor set by implausible future readings; unreadable record needs the user's decision; copies and key kept unless chosen. Privacy Policy 1.3 approved by the owner and current (effective 2026-12-21, SHA-256 `d76767c6…a832`); 1.0 to 1.2 unchanged and still listed. |
| GW-18 Fence the old engine before a commit | **Fixed** (v2.10.4) | `Settings.cs` MainVersion/CommitSource, `Engine.cs` Bound/Poll, `Core.cs` BeginPoll/Add, `MainForm.cs` CommitMainSource | `Test_H8_GW18_*` | Stop → commit → start; an engine never fetches, stores or shows anything for a newer connection. |
| GW-19 Pending deletion never eats new data | **Fixed** (v2.10.4) | `HistoryIntegrity.cs` Finish, `Core.cs` Clear/FinishPendingDeletion/RetryPendingDeletion/Merge, `Engine.cs` Poll, `Pages.cs` restore | `Test_H8_GW19_*` | A failed or unconfirmed final record keeps the history blocked; polls retry; restore refused while pending. |
| GW-20 Bind the patient actually followed | **Fixed** (v2.10.4) | `Sources.cs` ResolvePatient, `Settings.cs` LibreBoundEnc/MedBoundEnc, `SourceBinding.cs`, `SettingsTransfer.cs` | `Test_H8_GW20_*` | Legacy single-patient connections bind automatically at the first poll (owner decision D-1). |
| GW-21 Every history, truthfully | **Fixed** (v2.10.4) | `MainForm.cs` InactiveHistoryFiles/ConvertIdleHistories, `Pages.cs`, `Core.cs` NoRetention/epochs, `HistoryIntegrity.cs` PreserveDamagedRecord/exact-name sweep | `Test_H8_GW21_*` | Unused histories converted without retention; damaged records copied, never moved. |
| GW-22 One check for every PhoneBox message | **Fixed** (v2.10.4) | `PhoneBox.cs`, `MainForm.cs`, `Pages.cs` | `Test_H8_GW22_*` | Dispatch-time check, TTL at dispatch, queue of 4; the Test alarm never sends (owner decision D-2). |
| FA02 Old values on every surface (D02-c) | **Fixed** (v2.10.4) | `MainForm.cs` tray tooltip, `QuickPanel.cs` | `Test_H8_FA02_OldValuesMarkedOnEverySurface` | Closes the D02-c deferral; no threshold changed. On-screen check is WM02 (not run). |

## 5. Scenario coverage

### A. Storage, crypto, history authenticity, crash consistency

| ID | Disposition | Where / test | Result and limits |
|---|---|---|---|
| A01 | Verified | `HistoryCrypto.GetKey`; `Test_SEC04_KeyUnusableKeepsEverything`, `_KeyMissingWithHistoryNotRecreated`, `Test_R01_KeyCreationFailureReported` | No silent new key while encrypted files exist; files kept. |
| A02 | Verified (review) | `HistoryCrypto` key cache | A key file replaced while running is not used until restart; files written meanwhile stay readable with the cached key. Replacement by same-user malware is out of scope. |
| A03 | Fixed | `HistoryCrypto.AnyEncryptedFiles` (counts recovery copies too), `ResetKey`; tests above | A new key only on the user's explicit "Start with a new key", which first sets every encrypted file aside as a recovery copy. |
| A04 | Fixed | `HistoryCrypto.ContextLine`; `Test_H4_A04_HistoryContext` | One person's encrypted file copied under another's name is refused and kept as a recovery copy. Old files without the line are still read (limit: they have no context). |
| A05 | Verified | `Paths.WriteAtomic`, encrypted append; `Test_R07_WriteAtomicReplacesAndKeepsBackup`, `Test_SEC04_DamagedAndTampered`, `Test_R01_WriteFailureKeepsReadings` | Torn last line = damaged block, counted and copied. Real power loss not simulated. |
| A06 | Fixed | `DataStore.ReadDat/ReadCsv`, `HistoryIntegrity.CopyArchive` (unique `-n` names); `Test_H4_GW08_NoCopyNoRewrite`, `Test_SEC04_DamagedFileCopiedBeforeRewrite` | A damaged file is never rewritten unless its copy was made first. |
| A07 | Verified | `Test_SEC04_AutomaticConversion`, `_ConversionFailureKeepsPlain`, `_DowngradeMerge`, `_TurnOff`, `Test_R01_ConversionNeverReportsSuccessWithoutEncryption` | |
| A08 | Verified | `Test_R01_NoSilentPlainTextWithoutConsent`, `_AllowedFallbackThenRecovery`, `_RecoveryMergesWaitingReadings` | |
| A09 | Fixed | 512 MB cap per history file (`HistoryCrypto`, `DataStore`); `Test_SEC09_ResponseSizeLimit` (network side) | Larger files are refused and kept, not loaded. No memory-pressure test of a multi-GB history. |
| A10 | Fixed | `Paths.LockData`, `Program.Main`; `Test_H4_A10_OneCopyPerDataFolder` | Second copy (e.g. same account in another session) waits 5 s, explains, exits. Two sessions not run for real. |
| A11 | Fixed | `Paths.CleanTemp`; `Test_R07_CleanTempOnlyOldPlainFiles` | Only GlucoWin's own temp names, older than 10 minutes, never links, and only when the real file exists. |
| A12 | Fixed | `DataStore.ParsePlainCounted` HeaderRx; `Test_H4_A12_HeaderRule`, `Test_GW02_PlainRowsAreCountedNotGuessed` | |
| A13 | Verified (review) | `HistoryCrypto`: random key and IV, encrypt-then-MAC, constant-time MAC check before decrypt; `Test_SEC04_DamagedAndTampered` | Key never logged or exported (`Test_SEC05_*`). |
| A14 | Fixed / Verified | `HistoryIntegrity.Read/Change`; `Test_H4_A14_DamagedRecordNeverHidesCopies` | A broken record is kept as `.bak`; copies on disk always count. |
| A15 | Verified, residual | `RecoveryCopies` UI, `DeleteArchives` | No automatic limit on recovery copies, by design (they may be the only copy of readings); they are listed and deletable. |
| A16 | Verified (review) | `Paths.MoveOldFolder` (GlucoPC → GlucoWin) | Runs under the single-instance lock; not retested this cycle. |
| A17 | Verified | `HistoryStatus`, `Test_GW02_StoreSaysWhenHistoryIsIncomplete`, `_NothingReadableMeansNoCopy` | |

### B. Settings, import, backup, CSV, media, filesystem

| ID | Disposition | Where / test | Result and limits |
|---|---|---|---|
| B01 | Verified | `Safe.SettingsProblems`, `AppSettings.Load` (.bak); `Test_SEC09_*`, `Test_R07_SettingsSaveIsAtomic` | |
| B02 | Fixed | `SettingsTransfer.Prepare`; `Test_H4_B02_ImportIsMadeSafe`, `Test_Terms_SettingsCannotCarryAcceptance` | Consent, certificate trust and bad versions are never imported. |
| B03 | Fixed | same | Another PC's protected values are cleared and listed. |
| B04 | Fixed | same; `Test_H4_B04_ImportNeverTakesAnotherHistory` | |
| B05 | Fixed (review) | `Pages.cs` import: one read, checked text saved via `WriteAtomic` | The checked bytes are the ones saved; no second read. |
| B06 | Verified | `Test_R05_*` | |
| B07 | Verified | `Test_SEC04_RestoreValidation`, `_RestoreFromExport`, `Test_R05_NamesWithLineBreaksRoundTrip` | |
| B08 | Verified | `Test_R05_RestoreWritesOnlyChosenHistory`, `Test_SEC04_MergeNeverChanges` | Disk-full during a multi-person restore not simulated. |
| B09 | Verified | `Test_SEC07_CsvCells`, `_HistoryExportWithFormulaName` | |
| B10 | Verified / Fixed | `Paths.Checked/WriteAtomic`, `SafeExport`, `Media.SaveOwned` (CreateNew); `Test_R07_*`, `Test_GW02_EveryExportUsesTheSafeWriter` | |
| B11 | Fixed | `Media.IsLocalPath`, `Installer.DeleteTree`; `Test_H4_GW11_KindsAndPaths`, `Test_H4_F09_PurgeNeverFollowsLinks`, `Test_R07_JunctionIsNeverFollowed` | File symlink test BLOCKED on this PC (needs Developer Mode); runs in CI. |
| B12 | Verified | `SafeExport.FinalPath/Inside`; `Test_GW02_SafeExportRefusesUnsafePlaces`, `Test_H4_GW10_*` | |
| B13 | Fixed | `Media.DecodeImage`, `SoundKind`; `Test_H4_GW11_*` | Sound length is not decoded (size cap only). |
| B14 | Not tested | — | Portable run from read-only or network locations not executed; data always goes to `%APPDATA%`. |
| B15 | Fixed | `SettingsTransfer.ForExport`; `Test_H4_E06_ExportHasNoAccess` | |
| B16 | Fixed / Verified (review) | `Media` (no UNC), Explorer opened by full path, browser only fixed URLs | |

### C. Network, TLS, providers

| ID | Disposition | Where / test | Result and limits |
|---|---|---|---|
| C01 | Verified (review) | Inventory in section 3 | No new endpoints. |
| C02 | Verified | `Http.Send` trust-all only for local Nightscout; `Test_SEC02_*` | |
| C03 | Verified | `Test_SEC02_RedirectRule`, `_HttpRedirectsAgainstFakeServers`, `Test_R02_PhoneBoxRedirectsNotFollowed` | |
| C04 | Verified | `Test_SEC02_NightscoutAddresses`, `_LocalHosts` | |
| C05 | Fixed | `Http.Request`: no proxy for this PC | DNS rebinding of a local name not simulated; local mode accepts addresses on this PC and private networks only. |
| C06 | Fixed | `LibreSource.VersionOk/PatientIdOk`, Dexcom session must be a GUID; `Test_H4_C06_ServerValuesAreChecked`, `Test_SEC03_*` | |
| C07 | Fixed | 120 s total per request, 10 min per update download, body size limits; `Test_SEC09_ResponseSizeLimit` | Slow-drip timing not unit-tested (needs a slow fake server). |
| C08 | Fixed | `Engine.BackoffMs`; `Test_H4_C08_Backoff` | No jitter; Retry-After not read (fixed 15 min). |
| C09 | Fixed | Poll generation in `DataStore`/`Engine.Poll`; `Test_H4_PollGenerationDiscard` | |
| C10 | Verified | `Log.Secrets`, redaction; `Test_SEC05_*` | |
| C11 | Verified (review) | One source object per person; Medtrum cookie jar per source | |
| C12 | Fixed (review) | `Engine.Paused` while the source page is edited; results of a stopped engine discarded | |
| C13 | Verified | `Test_SEC01_DownloadHosts` | |
| C14 | Verified | `Test_R02_*` | |
| C15 | Verified | `Test_R02_PhoneBoxOnlyKnownPaths`, `Test_SEC05_*` | |
| C16 | Fixed | Dexcom parse errors reported, not crashed | Provider changes can still stop readings; documented to users. |

### D. People, measurements, alarms

| ID | Disposition | Where / test | Result and limits |
|---|---|---|---|
| D01 | Fixed | `Source.PickPatient`; `Test_H4_D01_PatientIsNeverGuessed`; source change clears or keeps history only on the user's answer | **Behaviour change:** an account with several patients and none chosen now shows an error instead of the first patient. |
| D02 | Fixed | Readings without a time are rejected; future times no longer re-stamped as "now"; `Test_H4_PollGenerationDiscard` | D02-c (a "stale" marker in tray and quick panel) **Owner/deferred**. Closed in v2.10.4 (FA02: tray tooltip ⌛, quick panel grey and struck through). |
| D03 | Fixed | `NightscoutSource.EntryMg`; `Test_H4_D03_NightscoutEntryRange` | Units and thresholds unchanged. |
| D04 | Fixed | Unplayable sound → built-in tone (D04-b). D04-c: a visual-only alarm (per-alarm mode or the general silent setting) opens the alarm window, silently and with a note, when the overlay is off, also if the overlay is turned off during the alarm (`MainForm.NeedsVisualFallback`, `ShowVisualFallback`); `Test_H5_D04c_VisualAlarmFallback` | D04-a: owner decided no alarm when no reading has ever arrived (unchanged). |
| D05 | Fixed (owner decision) | The Statistics GMI is shown only with at least 14 days and readings in at least 70 % of the window's 15-minute periods, the rule the GMI by day report already used; otherwise "Insufficient data" (`Stats.GmiSufficient`, `MainForm.StatsFor`); `Test_H5_D05_GmiNeedsEnoughData` | No new threshold; the GMI formula is unchanged. The window is the chosen range, from the first stored reading at the earliest. Since GW-CALC-04, both use one rule: at least 14 calendar days and readings covering at least 70 % of the window's time (see `CALCULATION_ACCURACY.md`). |
| D06 | Verified (review) | UI reads a snapshot (`Current`) per paint | No stress test of paint/poll races. |
| D07 | Fixed | `SystemEvents.TimeChanged` refreshes time zone; screen-capture failure shown | Sleep/lock/RDP not executed manually. |
| D08 | Verified (review) | Alarm repeat intervals; log one line per message | |
| D09 | Not tested | — | Screen reader, high DPI 150/200 % and RTL not executed this cycle. |
| D10 | Verified | `Test_Terms_GateComesFirstAtStartup`, `_DeclineStartsNothing`; `/pagina` range-checked | |

### E. Consent, privacy, credentials, logs, UI

| ID | Disposition | Where / test | Result and limits |
|---|---|---|---|
| E01 | Verified | `Test_GW01_*` | Second real Windows account not used. |
| E02 | Verified | `Test_GW01_ProtectionFailureSavesNothing`, `Test_Terms_SaveFailureIsNotAcceptance` | |
| E03 | Verified | `Test_GW05_*`, `Test_Terms_ProductionBuildRefusesDrafts` | |
| E04 | Verified / Fixed | `Test_Terms_GateComesFirstAtStartup`; `/autoupdate` only from the updater's copy (`Test_H4_F05_*`) | |
| E05 | Verified | `Test_Terms_RecordHoldsNoPersonalData` | |
| E06 | Fixed | `Test_H4_E06_ExportHasNoAccess`, `Test_SEC05_KnownSecretsNeverReachTheLog` | |
| E07 | Verified | `Test_SEC05_RedactPatterns` | |
| E08 | Fixed | `Log.OneLine`; `Test_H4_E08_LogMessagesAreOneLine`, `Test_SEC05_LogRotationStillWorks` | |
| E09 | Fixed | Screen-capture exclusion result checked and shown | Best effort; some capture tools ignore it (said in the app). |
| E10 | Fixed | Save dialogs say "UNENCRYPTED copy"; settings export explains what is left out | |
| E11 | Fixed | Retention applied to every person (`SetHistoryKeep`) | |
| E12 | Owner | Privacy 1.2 draft; README/SECURITY.md | |

### F. Installer, updater, start-up

| ID | Disposition | Where / test | Result and limits |
|---|---|---|---|
| F01 | Verified | `Test_SEC01_ManifestSignature`, `_ManifestContents`, `_TagsAndAssets` | |
| F02 | Verified (review) | `Updater`: verified file in a fresh random temp folder, then started | Same-user swap between check and start is out of scope. |
| F03 | Verified | `Test_SEC01_TagsAndAssets` (same/lower version refused) | |
| F04 | Fixed | `Installer.Stage`; `Test_H4_F04_StagedInstall` | |
| F05 | Fixed | `Installer.IsUpdaterCopy`; `Test_H4_F05_OnlyTheUpdaterCopyAutoUpdates` | |
| F06 | Fixed | `Installer.CleanUninstalled` | Exact names only; not unit-tested (it touches the real temp and install folders). |
| F07 | Fixed | Autostart refreshed only by the installed copy or the copy it points to | |
| F08 | Fixed | `Paths.LockData` (see A10) | Mutex and event names unchanged, for compatibility with older versions. |
| F09 | Fixed | `Installer.RunUninstall/PurgeData`; `Test_H4_F09_PurgeNeverFollowsLinks` | Data removal asked, default No. |
| F10 | Fixed | `SetDefaultDllDirectories(System32)`, `DefaultDllImportSearchPaths` | |
| F11 | Fixed | One update question at a time; download time limit | |
| F12 | Fixed | README verification command now names `release.yml` (`--signer-workflow`) | Checked against the real v2.10.1 file: passes; another workflow name fails. |

### G. Source, build, release, CI, website

| ID | Disposition | Where / test | Result and limits |
|---|---|---|---|
| G01 | Verified | Search of every tracked file for private keys and token patterns: none | |
| G02 | Verified (review) | .NET Framework only; actions pinned by SHA | |
| G03 | Fixed | `release.yml`: tag must be on `main`, one run per tag, time limits; `tests.yml` time limit | Takes effect on the next tag. |
| G04 | Fixed | Runner fails if fewer than 147 methods / 1100 checks ran | |
| G05 | Verified | `signing-script-tests.ps1` (pinned fixture by hash, throwaway keys, sentinel APPDATA) | |
| G06 | Fixed | `-Sign` checks GlucoPC.exe is the same file and the commit is on `main`; strict manifest reader; 12 new signing-script checks | |
| G07 | Verified | Owner's key: DPAPI on the owner's PC + passphrase-protected backups (checked with `-CheckBackup`) | |
| G08 | Fixed | `build-legal-pages.ps1` validates manifest values; regenerated pages unchanged | |
| G09 | Fixed | Every website page has a Content-Security-Policy: only its own files, only its inline script by SHA-256, no forms, no base changes; inline `onclick` and `style` removed from the home page; generated legal pages too; `Test_H5_G09_WebsiteContentSecurityPolicy` | Checked in headless Edge: the page script runs with the right fingerprint and is blocked with a wrong one. A meta policy can't set `frame-ancestors` (GitHub Pages sets no headers). |
| G10 | Verified | `SECURITY.md`, private vulnerability reporting on | |
| G11 | Owner | VirusTotal links are supplied by the owner after each release | |
| G12 | Fixed (GitHub settings) | 2FA on (owner). Rulesets: `refs/tags/v*` cannot be deleted or moved; `main` cannot be deleted or force-pushed; no bypass. Actions: only GitHub's own actions, pinned to a full commit; workflow tokens read-only by default; pull requests from outside contributors need approval to run. Secret scanning and push protection on. | Read back through the API; a test run on `main` passed under the new policy. Generic-secret patterns and validity checks need paid Advanced Security: not available. |

## 6. Independent review of this change

A separate reviewer read the whole change without the author's conclusions, and ran the code with synthetic data. All five findings were fixed in this cycle:

| # | Severity | Finding | Fix | Regression test |
|---|---|---|---|---|
| R1 | High (confirmed) | The new "not before a deletion / not a day in the future" limits were also applied when loading stored history: with the PC clock more than a day behind, the next save erased the history. | Limits apply to new downloads only; a load takes in every valid stored reading. | `Test_H4_Review_ClockBehindKeepsHistory` (fails on the earlier code: 713 of 1000 loaded) |
| R2 | High (confirmed) | A backup restored after "Delete history" was lost at the next restart. | Same fix. | `Test_H4_Review_RestoreAfterDeleteSurvivesRestart` (fails on the earlier code: 0 of 1000 after restart) |
| R3 | Medium | Uninstall's "delete my data" removed everything in the data folder, also other files when `GLUCOWIN_DATA` points at a shared folder, and also while a copy ran in another Windows session. | Only GlucoWin's own file names and folders are deleted; refused while another copy holds the data folder. | `Test_H4_F09_PurgeNeverFollowsLinks` |
| R4 | Medium-low | Removing a person while that person's history was being converted could deadlock the UI (lock order). | `DeleteFiles` no longer holds the shared lock while waiting for the file lock. | Review only (timing-dependent) |
| R5 | Low | Importing settings gave a renamed person a new ID, detaching their history. | A person already in the current settings keeps their ID. | `Test_H4_B04_ImportNeverTakesAnotherHistory` |

Second independent review, of the owner-decision commit `5cdb9af` (D04-c, D05, G09, GW-12, GW-13). No high-severity findings; the four below were fixed:

| # | Severity | Finding | Fix | Regression test |
|---|---|---|---|---|
| R6 | Medium-low | The visual alarm's stand-in window stayed open after the alarm condition ended, unlike the overlay animation it replaces. | The visual-alarm state moved to `VisualAlarmFallback` (src/VisualAlarm.cs); `CheckVisualEnd` closes the window when the alarm ends; closing it by code is not counted as the user's close. | `Test_H5_D04c_VisualAlarmFallback` (fails if the window isn't closed) |
| R7 | Low | The Statistics GMI needed a full 14 × 24 h window, the GMI by day report 13 calendar days plus today: the same data could show a GMI in one and not the other. | `Stats.GmiLatestStart`: the card uses the report's shortest window. | `Test_H5_D05_GmiNeedsEnoughData` edge cases (fail with the 14 × 24 h rule) |
| R8 | Low | The D04-c tests checked source text, so they would pass with a broken fallback. | The tests drive `VisualAlarmFallback` itself: opening, no second window, overlay turned off mid-alarm, user close, replacement, end. | Mutations (window not closed; second window allowed) both fail the tests |
| R9 | Low (plausible) | "Insufficient data" in the large value font could overlap the GMI label in long translations. | Drawn in the card's small, dimmed text. | Visual only; not run in the app |

Not changed: keys 380 and 522 (the old wording) stay in the language files unused, which is harmless.

## 7. Test results

Recorded on the owner's PC, Windows 11 Pro (build 26300), .NET Framework 4.8:

- C# suite: **ALL PASSED: 1216 passed, 0 failed**, 147 test methods; 1 BLOCKED (file symbolic link needs Developer Mode; covered in CI).
- PowerShell signing-script suite: **ALL PASSED: 35 passed**.
- Baseline at `c75af70` for comparison: 840 passed (117 methods); 23 passed.

Mutation checks for the owner-decision items: GMI rule forced to "enough": 5 checks fail; the earlier 14 × 24 h window: 1 fails; the stand-in window not closed when the alarm ends: 2 fail; a second window allowed: 3 fail. All pass with the code as committed.

Hardening 5 (v2.10.3 candidate, `d4d245c` plus the independent-review fixes `1f9e7dd`), same PC:

- C# suite: **ALL PASSED: 1510 passed, 0 failed**, 175 test methods (1434 / 169 before the review fixes); 1 BLOCKED (`Test_R07_FileSymlinkIsNeverFollowed` needs Developer Mode; runs in CI).
- PowerShell signing-script suite: **ALL PASSED: 35 passed**. Legal documents check passed.
- Mutation checks for GW-14 … GW-17: see SECURITY_FOLLOWUP_GW14_GW17.md section 4 (every mutation caught, the generation check by its second layer), including one per review fix (F1 … F6). Independent review: six findings (three medium, three low, none high), all fixed; see section 7 there.

Hardening 6 (v2.10.4 candidate, `361e7e8` + `d115a27` + `8aadda1`), same PC:

- C# suite: **ALL PASSED: 1712 passed, 0 failed**, 204 test methods at `8aadda1`; 1 BLOCKED (`Test_R07_FileSymlinkIsNeverFollowed` needs Developer Mode; runs in CI).
- PowerShell signing-script suite: **ALL PASSED: 35 passed**. Legal documents check passed.
- Mutation checks for GW-18 … GW-22 and FD01: 19 mutations: 15 caught; 4 survived: two covered by a second layer, one with no effect on the outcome, and one real gap (M13), fixed and now caught (M13b). See SECURITY_FINAL_GW18_GW22.md section 4.
- Manual Windows cases WM01 … WM12: **run** by Claude in Windows Sandbox on the compiled candidate (2026-12-21 and 2026-12-24): 9 PASS, WM09 and WM12 PASS with one step not run or replaced, WM10 PARTIAL (sleep, lock and 150 % scaling NOT RUN). Two defects found and fixed in `8aadda1`: F-1 (the history-problem log line had no detail) and O-3 (translated labels lost their trailing space); mutations M19 and M20 caught. Details: SECURITY_FINAL_GW18_GW22.md section 3.

CI runs: added when the branch is pushed.
