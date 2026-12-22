# GlucoWin — follow-up security verification: GW-14 … GW-17 (v2.10.3 candidate)

This report records how the four findings of the v2.10.2 follow-up security handoff were handled, which test proves each required scenario, and what was not tested. It is written for an independent auditor. It is evidence, not a certification: GlucoWin is not claimed to be "100% secure", malware-free, certified or clinically validated.

- Baseline: `b87804b` (v2.10.2 + VirusTotal link), the audited main. Branch: `security-hardening-5`. Implementation commit: `d4d245c`; independent-review fixes: `1f9e7dd`. Version: 2.10.3 (not released).
- Environment for every automated result below: the owner's PC, Windows 11 Pro build 26300, .NET Framework 4.8, legacy `csc` (C# 5). CI results are added when the branch is pushed.
- Paid Authenticode signing remains deferred by the owner. The RSA-PSS signed update manifest, the trusted release key and build provenance are unchanged.
- Test data: synthetic readings only, a temporary data folder (`GLUCOWIN_DATA`), in-process fake providers. No network, no real accounts, no real health data.
- One owner-requested change outside the findings: on the General page, *About* (with the donation button) is now the last section, after *Terms and privacy*.

## 1. Summary of changes

| Finding | Status | Main code |
|---|---|---|
| GW-14 Live-reading eligibility | **Fixed** | `src/ReadingRules.cs` (new), `src/Engine.cs` (Poll, Offer, Publish, PromotePending, IsLive, CheckClock), `src/Core.cs` (DataStore.Current, TrySetCurrent, AddOne, Prune), `src/PhoneBox.cs`, `src/MainForm.cs` (WireMain, people listeners, OnClockChanged), AlarmManager.Check |
| GW-15 Transactional source change, patient isolation | **Fixed** | `src/SourceBinding.cs` (new), `src/Settings.cs` (MainHistoryId, CommitSource, PollCopy/AdoptSession, Frozen), `src/Pages.cs` (drafts, ApplySource, ApplyPeople, AskHistoryChoice, LeaveSource/LeavePeople), `src/MainForm.cs` (CommitMainSource, ReplaceMainEngine, StopPeople, close/navigate/exit) |
| GW-16 Import never rebinds history | **Fixed** | `src/SettingsTransfer.cs` (binding plan, CleanUrl), `src/Security.cs` (MainHistoryId validation), `src/Pages.cs` (Import, ReadImport) |
| GW-17 Durable deletion | **Fixed** | `src/HistoryIntegrity.cs` (per-history deletion record, DeleteDurably, Finish, Resume, ResumeAll, checked listings, DeleteResult), `src/Core.cs` (Clear, Load, FinishPendingDeletion, ResolveUnknownDeletion), `src/MainForm.cs` (DeleteAllHistory, ShowDeleteResult), `src/Pages.cs` (RecoveryCopies, RemovePerson, BackupHistory) |

## 2. Rules as implemented

### GW-14: one rule set for "stored" and "live"

`ReadingRules.Classify(time, value, now, deletedBefore)` returns, in this order: `InvalidValue` (outside the meter range), `InvalidTime` (≤ 0 or after 9999-12-31), `Deleted` (at or before the history's deletion boundary), `Future` (ahead of the clock by at most 2 minutes), `FarFuture` (more than 2 minutes ahead), else `Eligible`.

- **Stored:** Eligible and Future; FarFuture only if less than 24 hours ahead (the existing storage policy, now explicit). Invalid and Deleted are never stored from a provider.
- **Live** (current value, dashboard, tray, overlay, quick panel, alarms, sound, PhoneBox): only a valid reading whose time is not after "now". A Future reading waits and is promoted once the clock reaches it, for the same generation only, and only if still eligible then.
- **Generation fencing:** a poll records the history's generation before fetching. Changing the connection, deleting the history, or stopping the engine increments it. Results of an older generation are dropped at three layers: after the fetch, in `DataStore.AddOne`, and in `TrySetCurrent`. Every listener calls `Engine.IsLive(r)` when it runs, so a value queued on the UI thread or for PhoneBox is rechecked at delivery. `PhoneBox.PushReading` takes a `stillLive` check that runs on the worker just before sending.
- **Order:** an older or replayed reading is history only. It never replaces a newer live value, never fires "new value", and cannot change IOB/COB.
- **Clock changes:** the current value is not shown while it is ahead of the clock, and a warning is shown (not silent). Pruning uses `min(now, newest stored + 24 h)`, so a clock set forward cannot prune stored readings. Times are UTC milliseconds, so time-zone and DST changes do not alter them. Repeated diagnostics are limited to once per 30 minutes per kind, timed with a monotonic clock, and never include values.
- **Test hooks:** `Gl.Clock`, `Engine.SourceFactory` and `PhoneBox.SendHook` are `internal`, documented "tests only", and never assigned by the app. The compiler reports "never assigned" warnings for them in the app build. They are not reachable from outside the process.

### GW-15: drafts and atomic commit

- **Drafts:** the Data source and People pages edit copies (`SourceIdentity.MainOf`, `Clone`). The committed settings, the running engines and the histories don't change until the user applies.
  - Other settings saved meanwhile write only the committed connection.
  - Closing the window, leaving the page, exiting or an import offers Apply / Discard / Cancel, or discards. None of them ever applies silently.
  - The committed connection keeps polling while a draft exists, so alarms are not interrupted. The draft is invisible to the engine. This is the safe alternative to pausing when editing starts.
- **Classification** (`SourceIdentity.Compare`):
  - `Identity`: the service, account (normalised email or user), server or region, Nightscout address (normalised scheme, host, port and path), or selected patient changed.
  - `Credentials`: only the password of the same account changed. The history is kept and the session reset.
  - A new Nightscout API secret or token on the same address is `Identity`, not `Credentials`: a local address (xDrip, Juggluco) can be reused by another phone or person, so the handoff's "same endpoint with changed token; isolation default" applies (review finding F3).
  - `Options`: other options only.
  - A display name, an email alone or a profile ID never proves identity. `Verified` requires both connections to be resolved and to have the same key; for Nightscout, an imported secret or token that is not blank must also be the same (a cleaned export with blank secrets still keeps the history).
- **Choice:** when the change is Identity and the current history has data, a dialog offers three options:
  - a separate history: preselected and recommended;
  - continue: only after a second, informed confirmation that it is the same person;
  - separate and delete: after a separate confirmation.

  Cancel applies nothing. A change to "no source" keeps the binding without asking.
- **Atomic commit:** the connection and its history ID are written in one `settings.json` replace (`AppSettings.CommitSource`). A crash leaves the old pair or the new pair, never a mix. A failed write restores the settings in memory and returns false; the draft stays. The old engine is stopped and fenced before the new one starts.
- **Deletion after commit:** with "separate and delete", the old history is deleted only after the commit succeeded, using the GW-17 procedure.
- **Sessions:** the provider works on a per-poll copy of the settings (`PollCopy`). A sign-in session it creates is adopted only if the connection version is unchanged (`AdoptSession`), so an old poll can never write a session into the new connection.
- **Other people** follow the same rules, by person ID:
  - Their changes are applied together in one atomic write, after their engines are stopped.
  - Removing a person stops their engine and commits first. Their files are deleted durably only after that.
  - A new or re-added person gets an unused ID. An ID with a deletion record is never reused.
- **Migration:** `MainHistoryId` is new. Settings from 2.10.2 or older have none, so the main person keeps `history.csv`. Invalid or duplicate person IDs get new unused IDs (the first holder keeps theirs). `EnsureDefaults` is idempotent, so repeating it after a crash changes nothing. History files are not converted or moved.

### GW-16: import binding plan

- IDs in an imported file are hints only. A connection keeps the history it has on this PC only if it is `Verified` against the current one: the same resolved account and server, for the same person ID. Otherwise it gets a new ID that no settings entry, history file, recovery copy, deletion record or other imported entry uses. The file's `MainHistoryId` is never taken.
- Exported settings contain no sign-in details, so an import of them is unresolved and always starts new histories. The earlier histories stay on the PC as unused histories.
- The plan is always shown before anything is written:
  - a new main history;
  - other people given new histories;
  - kept bindings;
  - unresolved connections;
  - less-private changes;
  - dropped items.
- The file is read once, at most 5 MiB (a larger file is refused without reading it all), as strict UTF-8. Invalid JSON, invalid or duplicate IDs and an invalid `MainHistoryId` are refused without any change.
- Before writing: drafts are discarded, the settings are frozen (no later save can overwrite the imported file), and all engines are stopped. On write failure, everything is unfrozen and restarted. On success, the app restarts without saving the old settings.
- Exports remove user info, query and fragment from Nightscout addresses, for the main person and everyone else.

### GW-17: durable, truthful deletion

- **Order:** a deletion record `<history>.deleted.json` (cutoff, pending, archives flag, kind) is written atomically and read back before anything is deleted. If that fails, nothing is deleted, the readings stay in memory and on disk, and the result says `MarkerFailed`. The boundary is also mirrored into `integrity.json` for older versions.
- **Completion:** files are deleted, then listed again. Only when every file is confirmed gone and the listing was complete is the record marked finished. Otherwise it stays pending: the history is neither read, written nor shown, and the deletion is resumed:
  - at start-up (`ResumeAll`, before any history loads);
  - on load;
  - before any save or convert, at most once a minute.
- **Cutoff:** the newest reading the history held, in the provider's time, plus the 30-second window in which two readings count as the same one (so the same reading sent again with a slightly later time is refused). "Now" only if the history held no reading. Readings GlucoWin never stored were not deleted, so they are not blocked, and a PC clock that is ahead can no longer hide new readings for hours (review finding F2). A stored reading more than 24 hours ahead of the clock is ignored, so an invalid future reading cannot block readings for years. Keeping the files after an unreadable deletion record uses the same rule (the newest kept reading). A boundary already recorded is never lowered, so a clock set back cannot reopen it. A boundary that lies ahead of the clock produces a visible warning, not silent "no new data". Load takes in every stored reading regardless of the boundary, so a backup the user restores after a deletion survives restarts. Provider replays from before the boundary are refused.
- **Scope:** each history has its own record, so there is no shared cap that could evict a boundary. When `integrity.json` is full, reviewed entries without a boundary go first, then reviewed entries whose boundary the history's own deletion record already holds (the copy there is only for older versions); unreviewed problems are never evicted, and if nothing can go the write fails (review finding F4).
  - Deletion uses exact names only: `history_<id>.csv` and `.dat`, its own temporary files and its own recovery copies. Similarly named files are not touched.
  - "Delete all history" covers the active histories, the unused (orphan) ones, and, if chosen, orphan recovery copies.
- **Discovery:** listings report `Complete = false` on any error, and `Exists` treats only "not found" as absent. An unknown recovery-copy count is never shown as "none": the user gets an explicit three-way question.
- **Result** (`DeleteResult`) counts deleted, already absent, failed, refused and unverified files, plus the recovery copies kept (or unknown), an incomplete listing, a failed record, a failed finalisation and pending. The message never says "deleted" unless every count confirms it.
- **Unreadable record:** fails closed. The history is not loaded, written or deleted, and the status says so. In *Recovery copies → Review*, the user either keeps it (the bad record is moved aside, not erased, and a new finished record is written) or deletes it.
- **Readings not yet written:** a history that closes (connection applied, people rebuilt) with readings it could not write hands them to the next copy of the same history opened in this run, which writes them at its first save; deleting the history drops them, and the exit question still warns about them (review finding F1).
- **Kept:** recovery copies, unless the user chose to delete them. The shared history key is never deleted by a history deletion. Settings, the acceptance record and exports are untouched.

## 3. Scenario results

PASS = executed in this cycle and passed. NOT RUN = not executed (reason given). Automated and manual results are listed separately. All automated results come from one run of `tests\run-tests.bat` on the environment above. Methods are in `tests/TestsH6.cs` unless stated, and each assertion message starts with its scenario ID.

| Scenario | Automated (method) | Result | Evidence | Manual |
|---|---|---|---|---|
| GW14-T01 | `Test_H6_GW14_T01_InvalidTimes` | PASS | 0, −1, MinValue, MaxValue and beyond 9999 are InvalidTime; no publish, no current value, nothing stored, an error is shown | — |
| GW14-T02 | `Test_H6_GW14_T02_FutureReadings` | PASS | +1 ms, +1 min, +2 min Future; >2 min, +24 h and extreme FarFuture; storage policy; +1 min published only after the clock reaches it; +3 h never published and flagged; no PhoneBox push for a future reading (control push arrives) | — |
| GW14-T03 | `Test_H6_GW14_T03_T04_DeletionFloor` | PASS | At the floor and 1 ms before: Deleted; not published, not current, not stored | — |
| GW14-T04 | same | PASS | 1 ms after: Eligible; valid reading after the floor stored and shown | — |
| GW14-T05 | `Test_H6_GW14_T05_T06_DuplicatesAndOldValues` | PASS | Same reading twice: one publish, one row; IOB refresh on the same reading; an invalid value and a reading 30 h ahead are polled and change neither IOB, COB, the current value nor the history; older reading cannot change IOB | — |
| GW14-T06 | same | PASS | Backfilled older value: history only, not published, current unchanged | — |
| GW14-T07 | `Test_H6_GW14_T07_ClockChanges` | PASS | Clock back 3 h: current hidden + warning, no loss; fixed: shown again, warning cleared; +10 days: no pruning; restart with cached future value: flagged, hidden, no loss | Real Windows DST/time-zone change: NOT RUN (times are UTC ms; reasoned) |
| GW14-T08 | `Test_H6_GW14_T08_GenerationFencing` | PASS | Source switch and deletion during the fetch: nothing stored or shown; queued UI reading no longer live; PhoneBox stillLive blocks the send | — |
| GW14-T09 | `Test_H6_GW14_T09_T10_PeopleAndRecovery` | PASS | Second person's future value never current; one person's reading never live for another; alarms ignore future and invalid readings (control alarm fires) | Visual check of tray, overlay and quick panel: NOT RUN (they read `Store.Current`/`IsLive`, covered above) |
| GW14-T10 | same | PASS | Fresh reading after the problem published at once and the clock warning ends; earlier stored reading kept; diagnostics rate-limited per kind | — |
| GW15-T01 | `Test_H6_GW15_T01_T02_T03_DraftsAndAtomicCommit` | PASS | Draft edits leave committed settings unchanged (tests the draft copies the page uses, not the page itself) | Edit, cancel and restart in the app: NOT RUN |
| GW15-T02 | same | PASS | Saving another setting never commits the draft (the primitive; the page flow is reviewed in code) | Close/hide and navigation prompts in the app: NOT RUN |
| GW15-T03 | same | PASS | Failed write: memory and disk unchanged; frozen: no commit; success: connection and history ID in the same file; temporary settings cannot be committed | Killing the process mid-write: NOT RUN (atomic replace; reasoned) |
| GW15-T04 | `Test_H6_GW15_T04_T05_IdentityClassification` | PASS | Other account, same name, same email in another region, other patient, other address, other service → Identity; same address + new token or new API secret → Identity (isolation default); an import with another token is not Verified, a cleaned one is | — |
| GW15-T05 | same | PASS | Password refresh → Credentials, Verified; rename or option → not Identity; unresolved never Verified | Choice dialog wording and defaults: NOT RUN |
| GW15-T06 | `Test_H6_GW15_T06_T07_SeparateAndDelete` | PASS | New unused ID, new history empty, old history kept and listed as unused | — |
| GW15-T07 | same | PASS | Record write failure: reported, nothing deleted; locked file: pending, not shown, finishes when unlocked | Read-only folder: NOT RUN |
| GW15-T08 | `Test_H6_GW15_T08_T09_InFlightPollAcrossChange` | PASS | Commit during a blocked fetch: the old session is not adopted; stop during a blocked fetch: nothing stored or published | — |
| GW15-T09 | same | PASS | 4 threads saving/committing + polling: all finish within 20 s, settings file valid | — |
| GW15-T10 | `Test_H6_GW15_T10_PeopleBinding` | PASS | History follows the ID after reordering; account change detected; removal deletes; removed ID never reused; disabling keeps binding | People page apply flow in the app: NOT RUN |
| GW15-T11 | `Test_H6_GW15_T11_T12_ImportFreezeAndMigration` | PASS | After an import write, a frozen settings object cannot overwrite it (the freeze itself; that `Import()` sets it is reviewed in code) | Import with a dirty draft in the app (confirmation): NOT RUN |
| GW15-T12 | same | PASS | Legacy settings keep `history.csv`; duplicate and invalid IDs replaced; repeat is idempotent | Upgrade of a real 2.10.2 install: NOT RUN |
| GW16-T01 | `Test_H6_GW16_T01_T04_ImportBinding` | PASS | Same person ID, other account → new ID | — |
| GW16-T02 | same | PASS | Other main account → new main history | — |
| GW16-T03 | same | PASS | Same verified accounts renamed → bindings kept and counted | — |
| GW16-T04 | same | PASS | Sanitized export → new histories, 2 unresolved; foreign DPAPI values → new history | — |
| GW16-T05 | `Test_H6_GW16_T05_T06_CollisionsAndPurity` | PASS | Collisions with an orphan, a deleted history (record), the main ID and an unused ID: all unique, none taken over | — |
| GW16-T06 | same | PASS | Preparing changes nothing and writes no file; a failed write leaves the settings | Cancel in the plan dialog: NOT RUN |
| GW16-T07 | `Test_H6_GW16_T07_T08_T09_T10_ImportInputAndExport` | PASS | A late poll's session adoption cannot write frozen settings | Restart after import in the app: NOT RUN |
| GW16-T08 | same | PASS | >5 MiB refused; BOM handled; invalid JSON, invalid IDs, invalid MainHistoryId, case-insensitive duplicate IDs refused without change | Growing file during read: NOT RUN (single bounded read; reasoned) |
| GW16-T09 | same | PASS | Less-private changes listed; consent and invalid certificates never imported | — |
| GW16-T10 | same | PASS | User info, token query and fragment stripped for all people; scheme/host/port/path kept; multiple `@` and scheme-less | — |
| GW17-T01 | `Test_H6_GW17_T01_T02_MarkerAndCrash` | PASS | Record write failure: MarkerFailed, nothing deleted in memory or on disk, history keeps working | Disk-full/access-denied on a real disk: NOT RUN (simulated by hook) |
| GW17-T02 | same | PASS | Crash after the record: pending, survives restart, finished on load, files gone; crash before: nothing happened | Process kill mid-deletion: NOT RUN (simulated by hook) |
| GW17-T03 | `Test_H6_GW17_T03_T04_ListingAndLockedFiles` | PASS | Listing failure: incomplete + pending, blocked, never "all deleted"; archive listing incomplete; retry finishes | — |
| GW17-T04 | same | PASS | Locked file: failed + pending + blocked, retry finishes; missing files: nothing to delete; invalid name refused | Reparse point inside the data folder: data files that are links are never followed: existing `Test_R07_FileSymlinkIsNeverFollowed` (BLOCKED locally: needs Developer Mode; runs in CI) and `Test_H4_F09_PurgeNeverFollowsLinks` |
| GW17-T05 | `Test_H6_GW17_T05_T06_T07_Cutoffs` | PASS | In-flight poll and delayed backfill cannot bring deleted readings back; cached current not live; nothing after restart | — |
| GW17-T06 | same | PASS | New reading after the cutoff accepted; separate history takes its backfill | — |
| GW17-T07 | same | PASS | Clock back + repeat clear never lowers the boundary (memory and disk); a far-future stored reading never sets it; clock 3 h ahead at deletion: new readings stored and published at once (`Test_H7_F2_DeletionWithClockAhead`) | — |
| GW17-T08 | `Test_H6_GW17_T08_T12_Scope` | PASS | Selected history only; similarly named history, other plain history and unrelated file untouched; orphan histories found; recovery copies kept and counted | — |
| GW17-T09 | `Test_H6_GW17_T09_T10_CapsAndCorruption` | PASS | 70 deletions (old cap 64): every boundary kept; oldest still refuses replay; a new problem can still be recorded afterwards (`Test_H7_F4_IntegrityCapEvictsMirroredBoundaries`) | — |
| GW17-T10 | same | PASS | Corrupt record: unknown state, not shown, files neither deleted nor overwritten; keep restores all readings, bad record kept aside; delete works | Unusable backup file: covered by existing `Test_SEC04_RestoreValidation` |
| GW17-T11 | `Test_H6_GW17_T11_T13_RestoreAndStress` | PASS | Explicit restore after deletion kept after restart; provider replay still refused | Restore preview identity choice: existing `Test_R05_*` (e.g. `Test_R05_UnclearMustBeChosen`) |
| GW17-T12 | `Test_H6_GW17_T08_T12_Scope` | PASS | Archive-only deletion removes only copies; shared key, other histories, unrelated files untouched | — |
| GW17-T13 | `Test_H6_GW17_T11_T13_RestoreAndStress` | PASS | Concurrent add/save, clear, listing and reload: no deadlock, no exception; final deletion complete, nothing resurrected | — |

**Manual testing:** none was run in this cycle. The built program was not started, because it would offer to replace the owner's installed copy. Every NOT RUN item above is a UI flow or a real-OS condition. They are listed for the next auditor.

## 4. Test counts and mutation checks

- C# suite: **ALL PASSED: 1510 passed, 0 failed**, 175 test methods (minimums raised to 174 / 1480), including the Privacy Policy 1.3 test. Before the review fixes: 1434 passed, 169 methods. 1 BLOCKED: file symbolic link needs Developer Mode; it runs in CI.
- Signing-script suite: **ALL PASSED: 35 passed**.
- Legal documents check: passed (approved texts unchanged).
- Baseline at `b87804b`: 1216 passed, 147 methods.
- Old tests changed: `Test_H4_ClearKeepOut` and `Test_H4_Review_RestoreAfterDeleteSurvivesRestart` use the new `Clear(bool)`. `Test_H4_B04_ImportNeverTakesAnotherHistory` now expects a file's unused ID **not** to be taken over, which is the GW-16 rule (it previously expected the opposite).

Mutation checks: each fix was broken on purpose, the suite was run, and the code was restored.

| Mutation | Result |
|---|---|
| `Live` allows future readings | 5 checks fail (GW14-T02, T07, T09) |
| Deletion proceeds without a durable record | 6+ fail and one test crashes (GW15-T07, GW17-T01) |
| Import always keeps the main binding | 3 fail (GW16-T02, T04) |
| No generation check after the fetch | 0 fail: `AddOne` and `TrySetCurrent` still fence (defence in depth) |
| … and none in `AddOne` either | 1 fails (GW14-T08) |
| Implausible future reading sets the cutoff | 1 fails (GW17-T07) |
| F1: a closed history does not carry unwritten readings | 8 fail (F1 tests) |
| F2: deletion cutoff from the PC clock | 5 fail (GW14-T03, F2) |
| F3: Nightscout token change counted as a password change | 2 fail (GW15-T04) |
| F4: integrity.json never evicts a boundary held by a deletion record | 2 fail (F4) |
| F5: no exception guard around the PhoneBox send check | the test process crashes (unhandled exception on the worker), as GlucoWin would |
| F6: a failed commit replaces the person objects | 1 fails (F6) |

## 5. Compatibility, migration and rollback

- **Upgrade from 2.10.2 or older:** nothing is converted.
  - The main person keeps `history.csv`; other people keep `history_<id>`.
  - The new `MainHistoryId` is written the next time settings are saved.
  - A pending deletion from an older version doesn't exist; boundaries in `integrity.json` are still honoured.
- **New files:** `history*.deleted.json` (one per deleted history; a cutoff time, no readings), and `.bad-<time>` copies of an unreadable record.
- **Rollback to 2.10.2:** history and settings are still read.
  - 2.10.2 ignores `MainHistoryId`: a main person moved to a separate history appears with the original `history.csv` (the earlier connection's history) until 2.10.3 is reinstalled. No file is deleted or rewritten by this.
  - 2.10.2 ignores the deletion records, but the boundary mirrored in `integrity.json` still blocks replays. If more than 64 histories have records, older mirrored boundaries may have been evicted from `integrity.json` (finding F4), so 2.10.2 would not block replays for those.
  - A deletion left pending is not finished by 2.10.2.

## 6. Residual risks

1. **Readings GlucoWin never stored can arrive after a deletion.** The boundary is the newest reading GlucoWin had, so if polling was failing for a while before the user deleted, readings measured in that gap (never on this PC) can be downloaded afterwards. This is the price of not trusting the PC clock (finding F2); normally polling runs every minute and the gap is under one reading. An empty history still uses "now", so deleting an empty history while the clock is far ahead can block readings until the clock catches up; a warning is shown when the boundary is more than a day ahead.
2. **Unused histories accumulate** after account changes until the user deletes them ("Delete history" includes them, and backups include them). Privacy Policy 1.3 (approved by the owner, effective 2026-12-21, current from v2.10.3) discloses this.
3. **The UI flows are not automated** (dialogs, prompts on close and navigation). They are covered by reading the code, and by tests of the functions they call.
4. **Identity cannot be proved.** Two different people sharing one account with the same patient selection look the same. That is inherent to the providers.
5. **Readings not yet written still live in memory only.** They now survive a connection change, but not closing GlucoWin or a crash; the exit question warns, as before.
6. **Unchanged from earlier cycles:** malware or an administrator running as the user; unencrypted exports; no paid code signing.

## 7. Independent review

An independent reviewer read `b87804b..d4d245c` against the handoff, without the author's conclusions, and ran the suite (1434 passed) plus its own probes in a scratch folder. No high-severity finding. Every finding was checked against the code and fixed in `1f9e7dd`, with tests:

| # | Severity | Finding | Fix |
|---|---|---|---|
| F1 | Medium, confirmed by probe | Applying any connection change built a new engine that reloaded the history from disk: readings only in memory (disk full, file locked, key unavailable) were lost without warning. The same applied when the other people were rebuilt. | A closing history hands unwritten readings to the next copy of the same history in this run; that copy writes them at its first save. Read-only copies include them. Deletion drops them. The exit question still warns. |
| F2 | Medium, confirmed by probe | Deleting while the PC clock was ahead set the cutoff ahead too: for hours new readings were refused with no alarm and only "no new data". | The cutoff is the newest deleted reading in the provider's time (plus the 30-second same-reading window); "now" only for an empty history. Same rule when keeping files after an unreadable record. |
| F3 | Medium, spec deviation | A new Nightscout secret or token on the same address continued the history without asking; the handoff lists it as "isolation default". | It is now a possible change of person: the history choice, with a separate history preselected. An import with a different (not blank) token no longer keeps the history. |
| F4 | Low | Deletion boundaries mirrored into `integrity.json` were never evicted: after 64 deletions no new problem could be recorded. | Reviewed entries whose boundary the history's own deletion record holds can be evicted; unreviewed problems never are. |
| F5 | Low | The PhoneBox send check ran on a worker thread without a guard, and read the people list the window changes: a rare exception would end GlucoWin. | The check is guarded (an error means "not current", nothing is sent). No worker or poll thread reads the list: each person's position is fixed when its runner is created, and a removed person is always stopped first. |
| F6 | Low | A failed connection commit replaced the person objects, detaching the running people from the saved settings. | The same objects are put back when their saved values are unchanged. |

Test-quality findings, also fixed: GW14-T05 now polls the rejected readings (an invalid value and one 30 h ahead) and checks IOB, COB, the current value and the history; GW14-T10's check could not fail and now requires the clock warning to end. GW15-T01, T02 and T11 test the primitives the page uses (draft copies, the freeze), not the page itself; the table says so, and the UI flows stay NOT RUN.

The reviewer also confirmed as correct: the reading classifier and its boundaries, validation before date conversion, the hidden future current value, generation checks under the store lock, the pending future reading, every listener rechecking at delivery, the clock handling, drafts and atomic commits, the import rules, durable deletion, "Delete all history", the lock order (no deadlock found) and that production code never sets a test hook.
