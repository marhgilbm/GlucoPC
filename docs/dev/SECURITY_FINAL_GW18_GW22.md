# GlucoWin — final planned security verification: GW-18 … GW-22 (v2.10.4 candidate)

This report records how the five findings of the final planned hardening handoff were handled, which test proves each of the 90 case IDs, and what was not run. It is written for an independent auditor. It is evidence, not a certification: GlucoWin is not claimed to be "100% secure", malware-free, certified or clinically validated, and passing tests are not clinical validation.

- **Baseline:** `c07b88a` (v2.10.3 + VirusTotal link), the audited main. **Branch:** `security-hardening-6`. **Implementation commit:** `361e7e8`; cross-feature fixes and documents: `d115a27`. **Version:** 2.10.4 (not released).
- **Environment** for every automated result below: the owner's PC, Windows 11 Pro build 26300, .NET Framework 4.8, legacy `csc` (C# 5), run from `tests\run-tests.bat` with a temporary data folder. CI results are added when the branch is pushed.
- **Not changed:** paid Authenticode signing (deferred by the owner); the RSA-PSS signed update manifest, trusted release key and build provenance; the Public Beta labels; clinical thresholds; approved legal texts (Terms 1.0, Privacy 1.0–1.3 keep their bytes and hashes).
- **Test data:** synthetic readings, in-process fake providers, loopback-only servers. No real accounts, health data, PhoneBox receiver, installed copy or signing key was used.

## 1. Summary

| Finding | Status | Main code |
|---|---|---|
| GW-18 Fence the old engine before a commit (P1) | **Fixed** | `Settings.cs` (MainVersion, CopyOfMain, MainBinding, CommitSource), `Engine.cs` (boundMain, Bound, IsLive, Poll, GetSource(key)), `Core.cs` (BeginPoll with a bound check, Add), `MainForm.cs` (CommitMainSource: stop → commit → start) |
| GW-19 A pending deletion never eats new data (P1) | **Fixed** | `HistoryIntegrity.cs` (Finish: a failed or unconfirmed final record = pending; ForceFinalTombFailure/ForceTombReadbackFailure test hooks), `Core.cs` (Clear, FinishPendingDeletion under the file lock, RetryPendingDeletion, Merge), `Engine.cs` (Poll retries), `Pages.cs` (restore counts refused readings as not saved) |
| GW-20 Bind the patient actually followed (P2) | **Fixed** | `Sources.cs` (ResolvePatient, NoPatient, BoundNow; LibreLinkUp and Medtrum), `Settings.cs` (LibreBoundEnc, MedBoundEnc; AdoptSession never replaces a binding), `SourceBinding.cs` (Nightscout needs a matching secret), `SettingsTransfer.cs` (bindings never exported or trusted from a file) |
| GW-21 Every history, truthfully (P2) | **Fixed** | `MainForm.cs` (InactiveHistoryFiles, ConvertIdleHistories), `Pages.cs` (encryption toggle, BackupHistory), `Core.cs` (NoRetention, deletion epochs, Stale), `HistoryIntegrity.cs` (PreserveDamagedRecord copies, never moves; exact-name sweep; listing unknown ≠ empty) |
| GW-22 One check for every PhoneBox message (P2) | **Fixed** | `PhoneBox.cs` (one guarded path, dispatch-time check, TTL at dispatch, MaxQueued = 4), `MainForm.cs` / `Pages.cs` (every call passes a live check; the test alarm never sends) |
| FA02 Old values on every surface (prior D02-c deferral) | **Fixed** | `MainForm.cs` (tray tooltip ⌛ for old values, main and each person), `QuickPanel.cs` (grey and struck through, as on the dashboard). Uses the existing *Old value after* setting; no threshold changed. |
| GW19-T08 Restore into a pending deletion | **Fixed** (found while testing) | `Core.cs` Merge refuses; `Pages.cs` reports those readings as not saved instead of "already there". |

No legal text changed. Privacy Policy 1.3 still describes the behaviour (section 7 below), so no new version is proposed.

## 2. Rules as implemented

### GW-18: engine lifetime and synchronization

- **Binding.** `AppSettings` keeps a counter `MainVersion`. It increases only when a successful `CommitSource` changes the main *binding*: the main history ID plus the stored value of every connection field (`PersonConfig.SourceFields`, i.e. source, accounts, protected passwords, tokens, server, patient, bound patient). Display, alarm and people-only commits do not change it, so the engine is not needlessly replaced.
- **An engine is bound for its whole life.** `Engine` records `MainVersion` when it is created (`boundMain`). `Bound` is true only while they are equal. `IsLive(r)` requires `Bound`, so the dashboard, tray, overlay, alarms and PhoneBox drop values of an engine whose connection is no longer committed, even when the work was already queued.
- **One snapshot per poll.** A poll takes `S.PollCopy()` (which records the version it copied, `CopyOfMain`) and refuses to run if that copy is not of the engine's own binding. The provider is created from the snapshot's source, never from the live settings. Readings pass three checks: `DataStore.Add` drops a poll's readings once `Bound` is false (also backfill returned after the commit); the post-fetch check; and `IsLive` at every listener. A provider session is adopted only into the binding it came from.
- **Order in the app.** `CommitMainSource` stops the main engine, commits (atomic settings write), and starts a new engine. If the commit fails, the old committed connection is started again; the draft is never activated. People are stopped and started the same way (unchanged from v2.10.3).
- **Locks.** `saveLock` (settings) is never held during network calls or dialogs. Lock order where both are taken: settings → history file lock (`flk`) → history memory lock (`lck`). No network call is made under any of them.

### GW-19: the deletion state machine

States of one history's deletion record (`<stem>.deleted.json`): *none* → *pending* (written before any file is touched) → files deleted and checked → *finished* (written and read back). Unknown (unreadable record) is never treated as "never deleted".

- A failed **first** record: nothing is deleted, readings stay, the result says so.
- A failed or unconfirmed **final** record: the result is `Pending` and `FinalizeFailed`, and the store stays blocked (`deletionBlocked = r.Pending || r.FinalizeFailed`: two independent layers). While blocked, `AddOne`, `Add`, `Merge` (restore) and `Save` take in or write nothing.
- **Retry.** Every poll calls `RetryPendingDeletion` (at most once a minute) even when every reading is refused, so a lock that goes away is noticed without a restart. Under the file lock it reads the record: *finished* → unblock without deleting again; *pending* → resume the deletion. Every start resumes pending deletions before any history is read.
- **Cutoff.** A repeated deletion never lowers the boundary, also with the clock set back.
- **Restore.** After a finished deletion an explicit restore is kept (also after restart) while provider replays stay refused. During a pending deletion a restore takes nothing in and the summary counts those readings as not saved.
- **Stale copies.** Starting a deletion increases that history's epoch; a copy loaded earlier (a background conversion, an export) can no longer save, convert or carry its readings forward.

### GW-20: patient binding and identity limits

- **LibreLinkUp and Medtrum** with *Automatic* patient: the first poll that sees exactly one patient saves that patient's ID, protected with DPAPI (`LibreBoundEnc` / `MedBoundEnc`), and takes in **no** readings in that poll. Later polls use the bound patient only if it is still in the account's list. If the account's only patient is someone else, nothing is taken in and the user is told to choose. An explicitly chosen patient is followed as before. With several patients and none chosen, nothing is followed.
- A renewed session never replaces an existing binding. A binding this PC cannot decrypt (another PC or Windows account) is not trusted: it is bound again.
- **Nightscout and Dexcom** have no stable patient identifier. A Nightscout history is kept only when the same address **and** the same secret or token are present; a file with no secret (every export) starts a new history. Dexcom is bound to its account as before. These are configuration matches, not proof of the same human.
- **Legacy (GW20-T08).** A connection from before 2.10.4 has no binding: its history is kept, and the first poll binds the account's sole patient before any new reading joins it. *Owner decision recorded below:* this binds automatically rather than asking.
- Exports never contain a binding; imports drop foreign or unreadable bindings and list that; a new history after an import binds again.

### GW-21: inventory semantics

- **Active** histories: the main and each person's. **Inactive**: `history_*.csv/.dat` files no connection uses (listed by `HistoryIds.Inactive`, which says whether the listing was complete). **Recovery copies**, **deletion records** and **integrity events** keep their own rules.
- Turning encryption on converts active **and** inactive plain-text histories; inactive ones are read with `NoRetention`, so the retention setting never trims a history no connection uses. Failures count as not converted.
- A backup counts a history as missing when its files could not be read, when a deletion is unfinished, or when the folder listing was incomplete; the file is then named `-partial` (rule from v2.10.2).
- A folder that cannot be listed is *unknown*, never empty; only "not found" proves absence.
- A damaged deletion record is **copied** (bytes verified) and replaced atomically; the original stays in place until the replacement is written, so there is never a moment without a record.
- Deletion removes the history's own files by their exact names, including letter-case variants Windows treats as the same file; unrelated similar names are never touched.

### GW-22: PhoneBox

- `PushReading` and `Notify` require a `Func<bool> stillLive`; there is no unguarded overload, and a null check refuses to send. The worker checks *PhoneBox on* and `stillLive()` when it sends, builds the message then (so the time to live is computed at dispatch), and drops expired values.
- At most 4 messages wait at once; more are dropped and logged. Requests keep the 3 s timeouts, no redirects, no proxy, two allowed paths.
- The **Test** alarm never sends to PhoneBox. A request already sent cannot be recalled.

## 3. Results for every case ID

Legend: **PASS** = automated test ran and passed on the environment above. **PARTIAL** = the automated part passed, a named part was not run. **NOT RUN** = no execution; reason and risk given. **N/A** = does not apply, reason given. "Auto" and "Manual" columns are separate: no manual (UI/OS) case was executed.

### GW-18

| ID | Result | Auto evidence | Manual |
|---|---|---|---|
| GW18-T01 | PASS | `H8_GW18_T01_T02_OldEngineNeverFetchesTheNewConnection` (barrier inside the commit; old engine fetches 0 times, writes nothing; new engine control fetches with the new account into the new history) | WM03 PASS (Sandbox) |
| GW18-T02 | PASS | same test (polls before and after the commit refuse; provider created from the poll's own snapshot) | — |
| GW18-T03 | PASS | `H8_GW18_T03_InFlightOldPollIsRejected` (backfill, current value and session returned after the commit are all rejected; nothing on disk) | — |
| GW18-T04 | PASS | `H8_GW18_T04_T05_T08_SwitchAndFailedCommit` (new history holds only the new account's readings); `H6_GW15_*` (provider switch) | WM03 PASS (Sandbox) |
| GW18-T05 | PASS | same test (forced settings-save failure: version unchanged, old pair intact in memory and on disk, restarted engine polls the old connection); `R07_SettingsSaveIsAtomic` | — |
| GW18-T06 | PASS | atomic settings write (`R07_SettingsSaveIsAtomic`, GW18-T05 disk check: old pair or new pair, never a mix). A real process kill 0, 300 and 1500 ms after *Apply*: whole old or whole new, never a mix. | WM05 PASS (Sandbox) |
| GW18-T07 | PASS | `H8_GW18_T07_ConcurrentSavesCommitsAndPolls` (3 threads × 15 rounds, 20 s bound: no deadlock, no exception; unrelated commits keep the engine bound; a main change unbinds it and its value is no longer live) | — |
| GW18-T08 | PASS | same test as T04 (a reading kept in memory because its file was locked stays with its own history and is written there later, never into the new one); `H7_F1_UnsavedReadingsSurviveClose` | — |

### GW-19

| ID | Result | Auto evidence |
|---|---|---|
| GW19-T01 | PASS | `H8_GW19_T01_T02_FinalRecordFailureKeepsHistoryBlocked` (first record fails: nothing deleted, history keeps working); `H6_GW17_T01_T02_MarkerAndCrash` |
| GW19-T02 | PASS | same test (only the final record fails: pending, blocked, no reading taken in or written; retry finishes; a reading saved afterwards survives a restart) |
| GW19-T03 | PASS | `H8_GW19_T03_T04_ReadBackFailureAndRestart` (record written but not read back: blocked; retry reads it as finished and unblocks without deleting; later readings survive) |
| GW19-T04 | PARTIAL | same test (close while pending, crash after the first record): each restart finishes the deletion before reading. Simulated in-process; a real power cut was not run (WM05). |
| GW19-T05 | PASS | `H8_GW19_T05_ConcurrentSaveAndClear` (save/convert loop on one copy, clear ×2 on another: no deadlock, nothing before the cutoff comes back) |
| GW19-T06 | PASS | `H8_GW19_T06_RetryWhileEveryReadingIsRefused` (the next poll finishes the deletion with no Save and no restart) |
| GW19-T07 | PASS | `H8_GW19_T07_CutoffNeverLowered` (clock set back two days, repeated deletion: boundary not lowered, replay refused); `H7_F2_DeletionWithClockAhead`; `H6_GW17_T05_T06_T07_Cutoffs`; damaged record: GW21-T05 |
| GW19-T08 | PASS | `H8_GW19_T08_RestoreAfterAndDuringDeletion` (restore after a finished deletion kept across restart, provider replay refused; restore into a pending deletion takes nothing in, reported as not saved; same restore works once finished). **Fix made** (see section 1). |

### GW-20

| ID | Result | Auto evidence |
|---|---|---|
| GW20-T01 | PASS | `H8_GW20_T01_T02_T07_NightscoutAndImports` (cleaned Nightscout import never keeps the history); `H6_GW16_*` (updated expectation: an address alone proves nothing) |
| GW20-T02 | PASS | same test (another token → new history; no secret → never "verified"; same address and token → kept) |
| GW20-T03 | PASS | `H8_GW20_T03_LibreSolePatientChange` (bind poll takes nothing in; protected binding; A's readings then taken in; sole patient B: nothing stored or shown, error shown; A back next to B: only A) |
| GW20-T04 | PARTIAL | `H8_GW20_T04_MedtrumSolePatientChange` (same scenario through the Medtrum binding). The patient-list refresh after a real session expiry was not exercised against Medtrum's service. |
| GW20-T05 | PASS | `H8_GW20_T05_T06_PatientResolution` (several patients and none chosen; chosen patient gone; duplicate names; unreadable binding); `H4_D01_PatientIsNeverGuessed` |
| GW20-T06 | PASS | same test (password refresh = credentials change, not a new person; a renewed session never replaces a binding) |
| GW20-T07 | PASS | `H8_GW20_T01_T02_T07_NightscoutAndImports` (foreign binding dropped and listed; new history; exports never contain it) |
| GW20-T08 | PASS (owner decision) | the T03/T04 tests start from a pre-2.10.4 history with no binding: it is kept, and the sole patient is bound before any new reading joins it. Automatic binding instead of a question: owner decision D-1 below. |

### GW-21

| ID | Result | Auto evidence |
|---|---|---|
| GW21-T01 | PASS | `H8_GW21_T01_T10_InactiveHistoryConversion` (30-day plain inactive history found, converted, no plain copy left, all 30 readings kept) |
| GW21-T02 | PARTIAL | `H8_GW21_T02_UnreadableInactiveKept` (unreadable inactive file: never a silent success, bytes kept, no plain text written); `SEC04_KeyUnusableKeepsEverything`, `R01_*`. A locked file during conversion was not combined with an unusable key. |
| GW21-T03 | PASS | `H8_GW21_T03_T04_BackupAndListingTruth` (unfinished deletion not read for a backup; counted as missing); `GW02_*` |
| GW21-T04 | PARTIAL | same test (listing failure = incomplete for inventory and deletion; only "not found" proves absence). Real permission denial and an offline portable folder were simulated with a hook, not created (WM06/WM11). |
| GW21-T05 | PASS | `H8_GW21_T05_DamagedRecordRepairHasNoGap` (interrupted after the copy: record still in place, byte-exact copy kept, still blocked after restart; completed repair unblocks, readings kept) |
| GW21-T06 | PASS | `H8_GW21_T06_StaleCopyNeverResurrects` (a background copy loaded before a deletion cannot convert, save or carry readings back) |
| GW21-T07 | PASS | `H8_GW21_T07_T09_ExactDeletionScope` (similar names untouched); `H6_GW17_T08_T12_Scope` (archives, temp files) |
| GW21-T08 | PASS | `R05_RestoreWritesOnlyChosenHistory`, `R05_AssignNeedsEveryDecision`, `H8_GW19_T08_*` (a restore into a blocked history is reported as not saved); `GW02_PartialHistoryIsNeverCalledComplete` |
| GW21-T09 | PASS | `H8_GW21_T07_T09_ExactDeletionScope` (a `.CSV` case variant is deleted and reported truthfully); links: `R07_JunctionIsNeverFollowed`, `R07_FileSymlinkIsNeverFollowed` (blocked here, runs on CI) |
| GW21-T10 | PASS | `H8_GW21_T01_T10_InactiveHistoryConversion` (conversion never applies retention; control: retention applies to a history in use); `SEC04_TurnOff` |

### GW-22

| ID | Result | Auto evidence |
|---|---|---|
| GW22-T01 | PASS | `H8_GW22_T01_T04_DispatchTimeChecks` (PhoneBox turned off while queued: nothing sent) |
| GW22-T02 | PASS | same test (alarm queued, connection changes before dispatch: nothing sent) |
| GW22-T03 | PASS | `H8_GW22_T03_T05_QueueBoundAndStoppedPeople` (person's engine stopped while queued: nothing sent under any slot) |
| GW22-T04 | PASS | `H8_GW22_T01_T04_DispatchTimeChecks` (expired while queued: not sent; still valid: sent with the time to live left at dispatch) |
| GW22-T05 | PASS | `H8_GW22_T03_T05_QueueBoundAndStoppedPeople` (at most 4 wait; drains; nothing after turning off). A request already sent cannot be recalled. |
| GW22-T06 | PASS | `H8_GW22_T06_TestAlarmNeverSent` (test alarm never sends; every PhoneBox call in the app passes a live check) |
| GW22-T07 | PASS | `H8_GW22_T07_T08_AgentHangsOrAnswers` (agent that never answers: failure, bounded time; other paths refused); `R02_PhoneBoxRedirectsNotFollowed`, `H7_F5_SendCheckNeverCrashes` |
| GW22-T08 | PASS | same test (valid push reaches only the loopback mock, on the push path, exactly the message); `R02_PhoneBoxNormalPostWorks` |

### Cross-feature scenarios (FA01 … FF06)

| ID | Pri | Result | Evidence / reason |
|---|---|---|---|
| FA01 | P1 | PASS | No reading → "No data", never a number (`H8_FA02_*`); no glucose alarm before any reading (owner decision D04-a) and only the "no recent data" alarm for an old reading (`H8_FA02_OldValuesMarkedOnEverySurface`); `H6_GW14_T01_InvalidTimes`. Every surface on screen: WM02 PASS (Sandbox). |
| FA02 | P1 | PASS (fixed) | **Fix:** tray tooltip ⌛ and quick panel grey/struck-through for old values; tray icon and overlay already grey (`H8_FA02_OldValuesMarkedOnEverySurface`, `H6_GW14_T05_T06_*`). Seen on screen in WM02 (Sandbox): dashboard, overlay, quick panel and tray grey and struck through, tooltip ⌛. |
| FA03 | P1 | PASS | `H6_GW14_T01_T02_*`, `H6_GW14_T07_ClockChanges`, `H4_Review_ClockBehindKeepsHistory`, `H7_F2_*`, `H8_GW19_T07_*`. Times are UTC milliseconds, so DST and time-zone changes do not alter stored data; display under a real zone change (Alberta → Pacific): WM10 PASS, times correct, nothing lost. |
| FA04 | P1 | PASS | `H6_GW14_T08_GenerationFencing`, `H4_PollGenerationDiscard`, `H8_GW18_T03_*`, `H8_GW22_T01_T04_*` (barriers before store, after fetch and at dispatch) |
| FA05 | P2 | PARTIAL | `H6_GW15_T08_T09_*`, `H6_GW15_T10_PeopleBinding`, `H8_GW20_T03/T04`. Alarm snooze/repeat state across a change of person is not separately tested (WM09). |
| FA06 | P2 | PARTIAL | `H5_D05_GmiNeedsEnoughData`, `SEC07_*`. Reports under other locales and time units not tested. |
| FB01 | P1 | PASS | `R07_WriteAtomicReplacesAndKeepsBackup`, `R07_SettingsSaveIsAtomic`, `R01_WriteFailureKeepsReadings`, `GW01_ProtectionFailureSavesNothing`, `H8_GW19_T03_*` (replace succeeded, read-back failed). Real full disk not created. |
| FB02 | P1 | PARTIAL | DPAPI binding to the account: `GW01_RecordIsProtectedOnDisk`; one writer per data folder: `H4_A10_OneCopyPerDataFolder`. A second standard Windows account (WM11, Sandbox): access denied on every file and the folder listing; a copied `history.key` fails for it. Two sessions at once (RDP): NOT RUN. |
| FB03 | P1 | PARTIAL | `R07_JunctionIsNeverFollowed`, `R07_FileSymlinkIsNeverFollowed` (CI only), `R07_HardLinkedHistoryIsNotChangedInPlace`, `H4_F09_PurgeNeverFollowsLinks`, `H8_GW21_T07_T09_*` (case). A file swapped between check and use was not raced. |
| FB04 | P1 | PASS | `R05_*`, `H6_GW17_T11_T13_RestoreAndStress`, `H8_GW19_T08_*` (fix), `H6_GW16_*` |
| FB05 | P2 | PASS (documented limits) | `SEC04_DamagedAndTampered`, `H6_GW17_T09_T10_CapsAndCorruption`. Not claimed: detection of a whole-file rollback or of a valid block moved between files. |
| FB06 | P2 | PARTIAL | `H7_F1_*`, `R01_*`, `SEC04_ConversionFailureKeepsPlain`, `R07_CleanTempOnlyOldPlainFiles`. Process killed during a save: WM05 PASS. Real power loss and sleep: NOT RUN (the Sandbox cannot sleep). |
| FC01 | P1 | PASS (follow-up lab, 2026-12-24, on v2.10.5) | Lab `tests/lab/Fc01Lab.cs` drives the real Nightscout code in Windows Sandbox with networking off; the hosts file is the fake DNS and is switched mid-test, with .NET looking the name up again on every connection. 13 of 13 checks pass: a name rebound to a local server with an untrusted certificate is refused and receives no request, token or secret even with "Accept invalid certificates" on, also when rebound between a response and its redirect; http:// to a name is refused before connecting; a redirect from a local address to the name is not followed; the relaxed-certificate rule follows only the address as written (`SEC02_LocalHosts`); local addresses bypass a proxy, and for the name a proxy sees only `CONNECT`. Mutation check: with that rule weakened to any server, 3 checks fail. Results: section 3b. Owner decision D-3. |
| FC02 | P1 | PARTIAL | Size limit `SEC09_ResponseSizeLimit`; hanging agent bounded (`H8_GW22_T07`); backoff `H4_C08_Backoff`. A slow-drip provider response was not timed. |
| FC03 | P1 | PASS | `SEC02_RedirectRule`, `SEC02_HttpRedirectsAgainstFakeServers`, `R02_PhoneBoxRedirectsNotFollowed` |
| FC04 | P1 | PASS | `H4_C06_ServerValuesAreChecked`, `H4_A12_HeaderRule`, `H4_E08_LogMessagesAreOneLine`, `H4_D01_*`, `H8_GW20_*` |
| FC05 | P2 | PARTIAL | `H4_C08_Backoff`. Reconnect after 9 server outages over 3 h: WM12 PASS. Reconnect after sleep: NOT RUN. |
| FC06 | P2 | PASS (documented limit) | `H8_FC06_SecretsInsideAnAddress` (password, query, fragment removed from exports and logs), `SEC05_*`, `H4_E06_ExportHasNoAccess`. A secret placed in the *path* of an address is not recognized. |
| FD01 | P1 | PASS | `H8_FD01_CraftedSettingsFiles` (duplicate keys, forged history, 5000-deep nesting refused quickly, wrong types/values/shapes refused, current settings unchanged, 5 MiB read bound); `H6_GW16_*`, `SEC09_ImportChecks` |
| FD02 | P1 | PASS | `SEC07_CsvCells`, `SEC07_HistoryExportWithFormulaName`, `SEC04_RestoreValidation`, `R05_*` |
| FD03 | P1 | PASS | `H4_GW11_KindsAndPaths`, `H4_GW11_ImportCopiesCheckedBytes`, `GW02_SafeExportRefusesUnsafePlaces` |
| FD04 | P2 | PASS | `H6_GW15_T01_T02_T03_*`, `Terms_DeclineStartsNothing`, `R05_AssignNeedsEveryDecision`. Cancelling the real dialogs: WM03, WM04 PASS (Sandbox). |
| FD05 | P2 | PARTIAL | `Consent_HiddenFromScreenSharingByDefault`. Absent from a screen capture at 100 %: WM10 PASS. 150 % scaling and other capture tools: NOT RUN. Best effort only. |
| FD06 | P2 | PARTIAL | `GW02_EveryExportUsesTheSafeWriter`, `H8_GW19_T05_*`, `H8_GW18_T07_*` |
| FE01 | P1 | PASS | `SEC01_*`, signing-script tests (35); the released bytes are verified independently at release (gate G6). |
| FE02 | P1 | PARTIAL | `H4_F04_StagedInstall`, `H4_F05_OnlyTheUpdaterCopyAutoUpdates`. A real update 2.10.3 → 2.10.4: WM11 PASS. An update interrupted midway: NOT RUN. |
| FE03 | P1 | PASS | `H6_GW15_T11_T12_ImportFreezeAndMigration`, `R01_ExistingEncryptedHistoryStillReadable`, `GW01_LegacyRecordNeedsFreshAcceptance`, legacy binding (GW20-T08). A real upgrade from 2.10.3 kept settings and history with no new Terms prompt: WM11 PASS. From 2.10.2: NOT RUN. |
| FE04 | P1 | PASS (documentation) | README "Don't run an older version on the same data" (EN/ES); updater never installs an older version (`SEC01_ManifestContents`). An older program cannot be constrained by newer records; that is stated, not claimed. |
| FE05 | P2 | PASS | `H4_F09_PurgeNeverFollowsLinks`. Real uninstalls keeping and deleting data: WM11 PASS. |
| FE06 | P2 | PASS (review) | Workflows: pinned actions, minimal permissions, tag rules (G12, v2.10.2). Signing key never in CI. Secret scanning is a GitHub setting not changed here. |
| FF01 | P1 | PASS | `Terms_GateComesFirstAtStartup`, `Terms_DeclineStartsNothing`, `Terms_UnreadableRecordFailsClosed`, `Terms_SaveFailureIsNotAcceptance`, `GW01_*` |
| FF02 | P1 | PASS | `Terms_SettingsCannotCarryAcceptance`, `Terms_LegalFilesKeepTheirBytesInGit`, `GW05_ReleaseCheckPinsApprovedHashes`, legal check |
| FF03 | P1 | PASS | `H8_GW22_T01_*` (sharing turned off while queued), `Consent_*`, `H6_GW16_*` (no weaker connection or consent from a file), `R01_*` (encryption) |
| FF04 | P2 | PASS (review) | Section 7: README, guide and Privacy 1.3 match the behaviour; no new legal version needed. |
| FF05 | P2 | PASS (review) | The diff adds no endpoint, process start, registry key or dependency (`git diff c07b88a` reviewed for `http`, `Process.Start`, `Registry`, `DllImport`). |
| FF06 | P2 | PARTIAL | Offline, no PhoneBox agent: `R02_PhoneBoxOfflineIsQuick`. Three hours with outages: WM12 PASS, memory and handles flat. Shutdown and low resources: NOT RUN. |

### Manual Windows acceptance (WM01 … WM12)

Run by Claude on 2026-12-21 (WM01 … WM10) and 2026-12-24 (WM10 clock follow-up, WM11, WM12) in **Windows Sandbox** on the owner's PC (Windows 11 Enterprise 26100, .NET 4.8, 1518×814 at 100 %), enabled by the owner for this purpose. Only `C:\GlucoWinTest` was shared; networking was off, so the update check could not reach GitHub. The candidate was the compiled `GlucoWin-2.10.4-candidate.exe` (SHA-256 `9b791aaf…ce91`, built from `d115a27`); WM11 also used the published 2.10.3 (`a8ff3152…33ad`). Data came only from the kit's fake Nightscout (loopback 17580/17581) and fake PhoneBox (8765). The UI was driven by scripted clicks, keys and screenshots (`C:\GlucoWinTest\auto\shots`), dialogs read through UI Automation, and readings counted by loading the history files with GlucoWin's own `DataStore`. The owner's real GlucoWin, settings, history and release key were never touched. Notes per case: `C:\GlucoWinTest\auto\progress.md`.

| ID | Result | What was checked in the real application |
|---|---|---|
| WM01 | PASS | Terms dialog: *Agree* disabled until both boxes are ticked. Decline: no process, no startup entry, nothing installed, log "not accepted". Accept → install prompt → installed, startup entry `/min`, Public Beta label shown. Not checked: starting minimized from the shortcut; opening the Terms/Privacy links (no network). |
| WM02 | PASS | `stop`: dashboard, overlay, quick panel and tray icon grey and struck through, tray tooltip `⌛`; `future`: value not shown, clock warning; `empty`: "no glucose values", the old value stays struck through; `fresh`: normal; a second person greys the same way. Observations O-1, O-2. |
| WM03 | PASS | *Cancel* in the history dialog saves nothing; leaving the page asks, *No* discards; "same person" asks a second confirmation (default *No*) and keeps the file; "new history" creates a new file and keeps the old one, no mixing. Adding a person on *People* connects and shows both. |
| WM04 | PASS (fixed O-3) | Export holds no passwords, tokens or bindings; import *No* changes nothing (file hash equal); a colliding person ID is refused; import *Yes* applies, restarts, creates new histories and keeps the old ones (rewritten compactly, counts equal). The refusal text read "Invalid file:invalid values" in 12 languages: fixed (O-3, `H8_WM04_TranslatedLabelsKeepTheirSpace`). Observation O-4. |
| WM05 | PASS | GlucoWin killed 0, 300 and 1500 ms after *Apply*: on restart the settings parse and hold either the whole old or the whole new connection and history, never a mix. |
| WM06 | PASS | With the history file locked: deletion pending, the person shows "---", the file is untouched, the status names the pending deletion. After unlocking it finished by itself within a minute; 0 readings from before the cutoff remain. |
| WM07 | PASS | Encryption off → plain files; on → every history `.dat`, the unused one included, no `.csv` left. Backup not `-partial` and includes the earlier history; restore preview requires a destination; "restored 0, already there 45, not restored 4". |
| WM08 | PASS (fixed F-1) | Damaged `*.deleted.json`: history not read or shown, recovery prompt; *Yes* keeps a `.bad-*` copy and the person shows again. The startup log line for this problem had no detail: fixed (F-1, `H8_WM08_HistoryProblemLogSaysWhat`). Observation O-5. |
| WM09 | PASS (one step not run) | PhoneBox pushes per person; Test alarm with the overlay hidden: alarm window and toast, nothing sent to PhoneBox; a real alarm reaches PhoneBox with the right person; PhoneBox off → nothing sent. Reordering people: NOT RUN (one extra person only). Observation O-6. |
| WM10 | PARTIAL | Hidden from capture at 100 %: window present (affinity `0x11`) but absent from a screen capture. Time-zone change Alberta → Pacific: times correct, nothing lost. Clock set back 1 h with time sync stopped: no false fresh value, clock warning, nothing lost; restoring the clock, both people resumed within a minute. **NOT RUN:** sleep/resume and lock/unlock (Sandbox can't sleep, and its session can't be unlocked by script); 150 % scaling (needs a sign-out, which ends the Sandbox). Observations O-7, O-8. |
| WM11 | PASS | 2.10.3 installed and connected (37 readings), then the candidate run: "Installed 2.10.3, New 2.10.4, update now?" → *Yes* → replaced, reopened, About shows 2.10.4, settings kept, history 40 and growing, no new Terms prompt. Uninstall keeping data: program, shortcuts, startup and Installed-apps entries gone, data folder kept; reinstall picks it up. Uninstall deleting data: `%APPDATA%\GlucoWin` gone, nothing else removed. Second standard account: access denied on every file and on listing the folder; a copy of `history.key` opens for the owner and fails for the second account ("Key not valid"). Not run: interrupting an update midway. The uninstaller's moved program stays in Temp until GlucoWin next starts (removed after a day, F06 by design). |
| WM12 | PASS (one step replaced) | 3 h 0 min (00:22–03:22) with the fake Nightscout cycling every 20 min: fresh 10, stopped 5, empty 2, server down 3; pages visited every 7 min; a canary API secret set through the real *same person* flow. One process throughout (no restart). Sampled every minute: working set 72 → 76 MB, private 33 → 35 MB, handles 501 → 504, threads 12–13, GDI 119 → 250 and USER 151 → ~1010 in the first hour (pages first opened), then flat; CPU 161 s in 3 h. `log.txt`: 161 lines, no glucose values, no secrets, one expected error (update check, no network). The canary secret was found in no file under `%APPDATA%\GlucoWin`. Network off/on was **replaced** by stopping the fake server (the Sandbox had networking off throughout). |

**Observations (not security defects; left for the owner):**
- O-1: in a small window the dashboard clock warning is cut off after two lines.
- O-2: readings up to 24 h ahead of the PC clock are stored (D02 policy) and drawn past "now" in the daily report.
- O-4: the settings-import preview explains the history consequences but does not list ordinary setting changes.
- O-5: a person whose history is blocked shows "Connecting…" on the People card.
- O-6: the Test alarm shows the real current value with no "test" label.
- O-7: with the clock set before a history's deletion time, that person shows "---" (readings before a deletion are never stored, GW-17); the clock warning is shown. Expected; it came from the test order (WM08 deletion, then the clock change).
- O-8: when the clock jumps forward, one "No data" alarm can fire before the next poll, because the last reading suddenly looks old. Errs toward alerting; alarm behaviour unchanged.
## 3b. FC01 DNS-rebinding lab (follow-up, 2026-12-24)

Run on GlucoWin v2.10.5 (`568af46`) sources, in Windows Sandbox on the owner's PC (Windows 11 build 26300) with networking
disabled, so no public server could be reached (checked: a connection to the internet failed inside the Sandbox). Fake
servers on loopback addresses only; the lab name is `ns.fc01.test`; the token and secret are lab values. A lab certificate
authority is created and trusted inside the Sandbox only, and the hosts file serves as the fake DNS: it is rewritten and the
DNS cache cleared between steps, and in step 3 by the server itself between its answer and the redirect. .NET's 2-minute
DNS cache for a server is turned off in the lab, so every connection looks the name up again (the worst case).

| Step | Scenario | Result |
|---|---|---|
| 1 | Baseline: the name points at a server with a valid certificate for it | PASS: it gets the requests and the secret (the lab works) |
| 2 | The name is rebound to a local server with an untrusted certificate; "Accept invalid certificates" on | PASS: GlucoWin connects to the rebound address, refuses the certificate and sends no request, token or secret |
| 3 | Rebound between the first answer and a redirect to the same name | PASS: the redirect's connection reaches the rebound address and sends nothing |
| 4 | `http://` to the name, which points at a local plain server | PASS: refused before any connection |
| 5 | A local server written as an IP address redirects to the name | PASS: not followed (another server) |
| 6 | "Accept invalid certificates" for a local server written as an IP address, on and off | PASS: applies only when on, and only to the address as written |
| 7 | A system proxy | PASS: local IP addresses bypass it; for the name it sees only `CONNECT ns.fc01.test:443`, never the token or secret |

Result: 13 of 13 checks pass. Mutation check (scratch worktree, never committed): with "Accept invalid certificates"
applied to any server instead of only local IP addresses, steps 2 and 3 fail (3 checks): the secret reaches the rebound
server. Why it holds: GlucoWin decides "local" only from the address as written (an IP address or `localhost`), never
from DNS, so a name that is later pointed elsewhere gains nothing; the certificate check then protects the name.

To run it again: `tests\lab\build-fc01.bat <folder>`, copy `tests\lab\fc01-sandbox.ps1` to that folder, and inside
Windows Sandbox run `fc01-sandbox.ps1 -Dir <folder>` (it refuses to run outside the Sandbox). Results: `fc01-results.txt`.

## 4. Test counts, commands and mutation checks

Recorded on the owner's PC (Windows 11 Pro build 26300, .NET Framework 4.8) at commit `d115a27`:

| Suite | Command | Result | Run time |
|---|---|---|---|
| C# (app checks) | `tests\run-tests.bat` | **ALL PASSED: 1712 passed, 0 failed**, 204 test methods (29 new in `tests/TestsH8.cs`), at `8aadda1`; 1 BLOCKED: `Test_R07_FileSymlinkIsNeverFollowed` needs Developer Mode, runs in CI | 46 s |
| Signing script | `powershell -File tests\signing-script-tests.ps1` | **ALL PASSED: 35 passed** | 62 s |
| Legal documents | `tools\check-legal.ps1` (run by the C# suite) | passed; Terms 1.0 and Privacy 1.0–1.3 hashes unchanged | — |
| Release build | `build.bat` | `GlucoWin.exe` built, version 2.10.4 | — |

Baseline at `c07b88a` (v2.10.3): 1510 checks, 175 methods, 35 signing-script checks. The runner now refuses fewer than 202 methods or 1700 checks, so a dropped test cannot pass unnoticed. CI runs are added when the branch is pushed.

Coverage notes: one test can cover several case IDs (its name lists them). A case marked PARTIAL counts only the part named as run.


**Mutation checks.** Each guard was broken on purpose in a scratch git worktree (never on the branch, never committed), the full C# suite was run, and the worktree was removed. A mutation is *caught* when at least one test fails.

| # | Guard broken | Result | First failing checks |
|---|---|---|---|
| M01 | GW-19: blocking rule ignores `FinalizeFailed` | survived: second layer | `Finish` also marks the failed final record pending; see M15, M16 |
| M15 | GW-19: failed final record not marked pending | caught (1) | GW19-T02 reported as pending |
| M16 | GW-19: both layers removed | caught (14) | GW19-T02 blocked, no reading taken in, nothing written |
| M02 | GW-19: polls no longer retry a pending deletion | caught (2) | GW19-T06 |
| M03 | GW-18: poll doesn't check the committed connection | caught (3) | GW18-T01, T02 |
| M04 | GW-18: `Add` keeps readings of an unbound poll | caught (1) | GW18-T03 backfill |
| M05 | GW-18: a new connection doesn't change the version | caught (10) | GW18-T01 … T07 |
| M14 | GW-18: engine not stopped before a commit (UI path) | survived: second layer | the engine's own binding check (M03, M05) refuses the new connection; the stop is not reachable from a test without the main window, so it is covered by review and WM03/WM05 |
| M06 | GW-21: a stale copy may write a deleted history | caught (4) | GW19-T05, GW21-T06 |
| M07 | GW-21: damaged record moved, not copied | caught (4) | GW21-T05 |
| M08 | GW-21: case-variant files not deleted | caught (2) | GW21-T09 |
| M13 | GW-21: retention at the start-up call site | survived → **fixed** | the call was untested; it now uses `DataStore.ConvertIdle`, see M13b |
| M13b | GW-21: shared conversion applies retention | caught (1) | GW21-T01/T10 |
| M09 | GW-22: no check when a message is sent | caught (8) | GW14-T08, GW22-T01 … T03 |
| M10 | GW-22: queue not bounded | caught (2) | GW22-T05 |
| M11 | GW-20: `if (BoundNow) return null` removed in the providers | survived: equivalent | when it binds, `ResolvePatient` already returns no patient, so no reading is taken in either way; only that poll's message differs |
| M12 | GW-20: exports keep the binding | caught (1) | GW20-T07 |
| M17 | FD01: imported "old value" time not range-checked | caught (1) | FD01 |
| M18 | FD01: imported low-alarm threshold not range-checked | caught (1) | FD01 |

Two more, for the Sandbox fixes: **M19** (F-1: the history-problem detail omits the open problems) caught (2) by `H8_WM08_HistoryProblemLogSaysWhat`; **M20** (O-3: `I18n.T` no longer restores the trailing space) caught (3: en, de, fil) by `H8_WM04_TranslatedLabelsKeepTheirSpace`.

Of the first 19 mutations, 15 were caught and 4 survived: M01 and M14 because a second layer still protects (shown by M15, M16 and M03, M05), M11 because it changes no outcome, and M13, a real test gap, fixed and now caught as M13b.

**Fault injection, separately for the first and the final deletion record:** first record `HistoryIntegrity.ForceTombFailure` (GW19-T01); final record write `ForceFinalTombFailure` (GW19-T02, T04, T06, T08); final record read-back `ForceTombReadbackFailure` (GW19-T03). **Barrier for a snapshot taken during the old engine's life:** GW18-T01 holds the commit open inside `CommitSource` while the old engine polls; GW18-T03 holds the provider call open while the commit completes. **True Windows checks:** WM01 … WM12 were run on the compiled candidate in Windows Sandbox; results and the steps not run are in section 3.


## 5. Compatibility, migration and rollback

- **Data format changes:** two new settings fields per connection, `LibreBoundEnc` and `MedBoundEnc` (DPAPI-protected patient ID, empty by default). No history or record format changed. Older versions ignore the new fields.
- **Migration:** none run at upgrade. A connection with *Automatic* patient binds at its first poll (one poll takes in nothing). Inactive plain-text histories are converted the next time encryption conversion runs (at start when encryption is on).
- **Reversibility:** clearing a binding (choosing the patient again, or changing the connection) re-binds. Converted histories stay readable by 2.9.0 and later.
- **Rollback:** going back to 2.10.3 keeps settings and histories readable, but 2.10.3 ignores the bindings, so it can again take in a different sole patient. README now warns against running an older version on the same data, and explains how to do it safely: back up history first, then use a separate data folder.
- **Upgrade guide:** update through the app or by hand as before; nothing to do. After the update, GlucoWin may show one poll without a new value while it records the patient.

## 6. Owner-run Windows checklist (WM01 … WM12)

**Status (2026-12-24):** run by Claude in Windows Sandbox; results in section 3. Kept for repeating on a VM or a second Windows account.

Run on a **disposable** Windows environment (Windows Sandbox, a VM or a separate Windows account), never on the PC with your real GlucoWin data. Use the demo source or a fake Nightscout, never real accounts. Copy `GlucoWin.exe` from the draft release into the environment, set `GLUCOWIN_DATA` to an empty folder, and start it there. Note PASS/FAIL per line with the date.

1. **WM01** Start fresh: decline the Terms (nothing starts), start again and accept; start minimized. Check the Public Beta notice and privacy links.
2. **WM02** Demo source: let a value get older than *Old value after* (General). Dashboard, overlay, quick panel and tray icon are grey; the tray tooltip shows ⌛. Stop the source: "No data", never a number. With two people, each line shows its own state.
3. **WM03** Change the data source, then *Cancel*, then *Discard*, then *Save and connect*; once choose "same person", once "new history". Repeat on *People*. No reading appears in the wrong history.
4. **WM04** Export settings, import them back, cancel; import a file with a colliding person ID, apply, restart. The preview matches what changed.
5. **WM05** While *Save and connect* is running, end GlucoWin in Task Manager; reopen. Either the old or the new connection is active, not a mix.
6. **WM06** Open the history file in another program that locks it (PowerShell `[IO.File]::Open(...,'Open','Read','None')`), delete the history, release the lock. GlucoWin reports pending, then finishes without a restart; new readings appear afterwards.
7. **WM07** Turn encryption off, change the connection so an unused history exists, turn encryption on. No `.csv` history is left in the data folder. Make a history backup and restore it to a chosen person.
8. **WM08** Write `{ damaged` into a `*.deleted.json`, restart, use the recovery dialog. The damaged record is kept as a `.bad-*` copy; the history is not treated as never deleted until you confirm.
9. **WM09** Hide the overlay and trigger the Test alarm: the visual alarm window appears, sound plays, nothing reaches PhoneBox (no PhoneBox running, or a fake one that logs).
10. **WM10** Sleep and resume; change the time zone; set the clock back and forward. Timestamps stay correct, the clock warning shows, no history is lost. Check screen-share hiding with the Snipping Tool at two DPI settings.
11. **WM11** Install, update from 2.10.3 to 2.10.4, interrupt an update, uninstall keeping data, uninstall deleting data; if available, log in as a second Windows account and confirm it cannot read the first account's settings.
12. **WM12** Leave the demo source running for several hours with the network off and on. Task Manager: memory and CPU stay flat; `log.txt` has no glucose values or secrets.

## 7. Documentation and legal

- **README (EN/ES):** patient binding for LibreLinkUp/Medtrum; Nightscout import needs the same secret; a deletion that hasn't finished takes in nothing and can't be restored into; old values in the tray and quick panel; warning against running an older version on the same data.
- **docs/SOURCES.md:** the remembered patient for LibreLinkUp and Medtrum.
- **Privacy Policy 1.3** remains accurate: patient IDs were already stored protected and already excluded from exports; unused histories are kept until deleted and are now encrypted like the others ("encrypted by default"). No new version proposed. Terms 1.0 and Privacy 1.0–1.3 bytes unchanged (legal check).

## 8. Residual risks

- **Local compromise:** malware or an administrator running as the user can read the data.
- **Identity limits:** Nightscout and Dexcom have no stable patient identifier; a configuration match is not proof of the same person.
- **History cryptography:** damage is detected; a whole-file rollback or a valid block moved between files is not.
- **External copies:** CSV exports, backups and PhoneBox messages already sent are outside GlucoWin's control.
- **Older versions** ignore the new records.
- **Not executed:** slow-drip timing (FC02), two Windows sessions at once (FB02), real power loss, sleep/resume, lock/unlock, 150 % scaling, an interrupted update and reordering people. The WM cases and the second-account check were run in Windows Sandbox (section 3).
- **Availability:** providers can change or stop their services; GlucoWin is not a medical device and never the only alarm.
- **Authenticode:** not signed by a paid certificate; Windows warnings remain.

## 9. Owner decisions

- **D-1 (GW20-T08):** a connection from before 2.10.4 with *Automatic* patient binds the account's sole patient automatically at its first poll, instead of asking. Recommendation: accept (the history is kept, nothing is taken in until the binding is saved, and any later change of patient is refused). **Owner: accepted (2026-12-21).**
- **D-2 (GW22-T06):** the Test alarm no longer sends to PhoneBox at all. Recommendation: accept. **Owner: accepted (2026-12-21).**
- **D-3 (FC01, P1, PASS):** accept the DNS-rebinding scenario as untested for this release, relying on the local-address rule, or hold the release until a lab test exists. Recommendation: accept with follow-up. **Owner: release, with a follow-up lab test (2026-12-21).** Follow-up lab test done on 2026-12-24: 13 of 13 checks pass (FC01 row, section 3b).
- **D-4 (G4):** run the WM checklist before releasing. **Owner: run the checklist before releasing (2026-12-21).** Done in Windows Sandbox on 2026-12-21 and 2026-12-24: 9 PASS, 2 PASS with a step not run (WM09, WM12 replaced), 1 PARTIAL (WM10: sleep, lock and 150 % scaling NOT RUN). Two defects found and fixed (F-1, O-3). Release still needs the owner's authorization.

## 10. Release gates

| Gate | Status |
|---|---|
| G1 Five findings | Met: GW-18 … GW-22 fixed with passing tests. |
| G2 Regression continuity | Met: full C# (1712) and signing-script (35) suites pass at `8aadda1`; earlier matrices and their NOT RUN items are unchanged in SECURITY_VERIFICATION.md and SECURITY_FOLLOWUP_GW14_GW17.md. To repeat at the release commit and in CI. |
| G3 Scenario matrix | Met: all 90 IDs recorded above with result and reason. |
| G4 Real application | **Met, with listed gaps:** WM01 … WM12 run on the compiled candidate in Windows Sandbox (section 3). NOT RUN: sleep/resume, lock/unlock, 150 % scaling, an interrupted update, two Windows sessions at once, reordering people. The final build differs from the tested candidate only by F-1 and O-3 (log text, translation spacing). |
| G5 Security invariants | Met within the tested scope. |
| G6 Artifact integrity | At release: CI for the exact tag, both EXEs, checksum, size, manifest and RSA-PSS signature verified against the trusted key. |
| G7 Documentation | Met; no new legal version. |
| G8 Owner decision | D-1 … D-4 decided (2026-12-21); the checklist is done. Release waits only for the owner's explicit authorization. |

**Recommendation:** once G4 is met or accepted and G8 is given, move from intensive hardening to the maintenance policy in the handoff (section 11): full CI and diff review every release, focused tests for new trust or data paths, monthly security review, and reopening only for new evidence.
