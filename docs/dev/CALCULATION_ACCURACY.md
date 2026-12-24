# GlucoWin calculation accuracy: GW-CALC-01 to GW-CALC-09

**Branch:** `fix/calculation-accuracy`, created from `security-hardening-6` at
`5043a9a6afb48b38b862d096644410304709df70` (the finished v2.10.4 security hardening).
**Handoff:** *GlucoWin calculation fixes | Claude Code handoff*, prepared 2026-12-23.
**Status:** implemented and tested on this PC. Not pushed, tagged, signed or released.

These are engineering corrections to how GlucoWin works out its figures. None of them is a clinical
validation, and the thresholds the handoff calls "proposed defaults" (70 % coverage, 2 distinct days for
the AGP, the 2× spacing rule) are product choices for the owner to confirm, not clinical standards.

## 1. Commits

| Batch | IDs | Commit | Content |
|---|---|---|---|
| 1 · Input and classification | 06, 02, 01 | `90e265b` | Explicit units, exclusive bands, episodes from real intervals |
| — | — | `6d07bfd` | Test fix: FD01 compares settings values regardless of JSON property order (see §6) |
| 2 · Time and coverage | 03, 04, 05 | `a3b5b1e` | Time-based shares, one GMI rule, real elapsed time |
| 3 · Report consistency | 07, 08, 09 | `0e56ade` | Store revision in cache keys, exact bins, AGP limits shown |
| Docs | — | (this commit) | README (EN/ES), website text, this report, test minimums |

Each batch was committed only after the full suite and the production build passed on exactly that state.

## 2. Per finding

| ID | Reproduced before the fix | Changed files | After | Tests | Status |
|---|---|---|---|---|---|
| **06** Units | `Gl.ToMg` turned any value below ~35 into mmol/L: a code 5 became 90 mg/dL. | Core.cs (`Gl.Real/FromMgdl/FromMmol`; `IsMmol/ToMg` removed), Sources.cs | Nightscout Pebble is asked for mg/dL and only a valid mg/dL value is accepted, else the mg/dL `/entries` value is used; Medtrum live and history values are read as mmol/L, and an out-of-range value is "unavailable". 5.0 mmol/L → 90, 20.0 → 360; 20 mg/dL is invalid; NaN, ∞, missing and text are rejected. | `Test_Calc06_ExplicitUnitsNeverGuess`, `_NightscoutPebbleUnits`, `_MedtrumUnits` | Done; Medtrum unit is an **unverified provider assumption** (§5) |
| **02** Bands | 9 control values at 50–180, 70–300 and reversed 160–120 each summed to 111.11 %. | Core.cs (`Stats.Band`, `TargetsValid`, `Available`), Security.cs (import check), Pages.cs + Ui.cs (editor note), MainForm.cs, Reports.cs | In-target first; very low < 54 and very high > 250 only outside the target; empty bands hidden; labels show the real intervals. Min ≥ max is refused in the editor and on import; a saved invalid pair is shown, never changed; percentages are then unavailable. 52 at 50–180 and 275 at 70–300 count as in range. | `Test_Calc02_EveryValueInOneBand`, `_RegressionControls`, `_InvalidTargetsAndEmpty`, `_LabelsShowRealIntervals` | Done |
| **01** Episodes | 60 mg/dL 08:00–08:30 then 100: 34 / 30 / 20 min at 1 / 5 / 15-min spacing. | Calc.cs (`Clean`, `LocalCadence`, `Intervals`, `Episodes`, `EpisodesByDay`), Reports.cs | 30 min at every spacing, lows and highs alike. No fixed 5-min tail; a gap ends an episode; 14/15/16-min edge tested; a day of context on both sides; clipped and ongoing episodes are labelled in hover and CSV; never past the report end or now. Counted on the start day. | `Test_Calc01_EpisodeLengthFromIntervals`, `_FifteenMinuteMinimum`, `_GapsAreUnknown`, `_Midnight` | Done |
| **03** Time vs count | Handoff fixture: 83.33 % in range by readings vs 50 % by time. | Calc.cs (`TimeBands`, `TimeInBands`, `TimeByLocalHour/Day/Weekday`), Core.cs (`Stats.ApplyTime`), MainForm.cs, Reports.cs | The ring, *In range by hour* and *By weekday* use covered time (50 %), with time without data reported on its own; reading counts exact; mean, SD, CV, GMI, AGP stay reading-based (mean 116.67 in the fixture, unchanged). A reading exactly at the window end closes the last interval but isn't counted. | `Test_Calc03_StatisticsCardUsesTime`, `_TimeIsNotSampleCount`, `_SplitAtLocalHoursAndDays` | Done |
| **04** GMI rule | Jan 1–14 fixture: GMI by day 5.7 %, Statistics "insufficient" (first timestamp rejected). | Calc.cs (`Gmi`, `CoverageEnough`, `StatsWindowStart`, `DayWindowStart/End`), Core.cs (`GmiSufficient` → `Calc.Gmi`), MainForm.cs, Reports.cs, TestsH5.cs | One rule everywhere: ≥ 14 calendar days and ≥ 70 % covered time, window never moved to the first reading; today is labelled partial; coverage shown in hover and CSV (every day listed, with a note). Fixture: both views 5.7 % with 15-min spacing. 69.99 / 70 / 70.01 % tested in integer milliseconds. | `Test_Calc04_SameRuleEverywhere`, `_SeventyPercentEdge`, `Test_H5_D05_GmiNeedsEnoughData` (updated, rationale in comments) | Done |
| **05** Clock changes | Fixed 96 periods a day: spring window 69.87 % (rejected). | Calc.cs (`OffsetAt`, `NextLocalHour`, `NextLocalMidnight`), Core.cs (`Gl.Zone` test override), MainForm.cs | Real elapsed time: Edmonton windows 1,344 / 1,340 / 1,348 periods; 939 of 1,340 = 70.0746 % accepted; repeated hour counted twice; zone without seasonal change tested. The PC's time zone is never changed. | `Test_Calc05_ClockChanges` | Done |
| **07** Stale caches | Interior change left the cached daily mean at 100 instead of 100.29784. | Core.cs (`DataStore.Key`, revision on insert/prune/merge/clear/load-blocked), MainForm.cs, Reports.cs | Store id + revision + time zone in every report, chart, Statistics and GMI cache key. 08:00 and 08:10 at 100 → 100; backfill 08:05 at 250 → 150 immediately; prune and clear change the key; two stores with identical first/last times have different keys. | `Test_Calc07_RevisionFollowsEveryChange`, `_CachesUseTheStoreKey` | Done, except *correct to 130 / remove one reading* (§4) |
| **08** Histogram | 36 mg/dL was put in the bin starting at 40. | Calc.cs (`Distribution`), Reports.cs, Core.cs (`Gl.FmtEdge`) | Lower edge included, upper excluded, in the displayed unit, from the exact value: 36 and 39 → [30,40), 40 and 49 → [40,50), 50 → [50,60), 600 → [600,610); mmol/L edges computed before rounding; counts sum to the accepted readings; 30 and 610 shown as edges; CSV header "To (not included)". | `Test_Calc08_BinsLowerInclusiveUpperExclusive` | Done |
| **09** AGP limits | 6 readings from one day filled a pooled 90-min window like a multi-day pattern. | Calc.cs (`Percentile`, `Agp`), Reports.cs | Linear percentiles unchanged ([50,100,150,200] → 87.5 / 125 / 162.5). Each half hour knows its distinct days and readings; fewer than 2 days = limited, shown in hover and CSV; missing percentiles stay empty (never 0); smoothing window shown; midnight wraps. | `Test_Calc09_LinearPercentiles`, `_AgpShowsHowMuchDataItHas` | Done; limited flag shown in hover/CSV, not drawn on the chart (§7) |

Unchanged on purpose and checked by the regression controls: GMI = 3.31 + 0.02392 × mean mg/dL, the IFCC
conversion, the 18.0182 factor, the 5-minute delta normalization (100 → 112 in 6 min = +10 per 5 min), and the
controls (mean 141, population SD 80.98971128, CV 57.43951155 %, raw GMI 6.68272, counts 1/2/3/2/1 at 70–180).

## 3. Test results (this PC, Windows 11, .NET Framework 4.8)

| | Baseline `5043a9a` | Final `fix/calculation-accuracy` |
|---|---:|---:|
| Checks passed | 1712 | 2123 |
| Test methods | 204 | 233 |
| Failures | 0 | 0 |
| Blocked | 1 (file symlink: needs Developer Mode; runs on GitHub) | 1 (same) |
| `build.bat` (production, legal check) | passed, 2.10.4 | passed, 2.10.4 |

After each batch: batch 1 state passed with the suite at that time; batch 2 state 2003 passed; batch 3 state
2097 passed; the five checks added after the mutation checks (below) bring it to 2102; the six checks for the order-free settings comparison (section 6) bring it to 2108, and the start-up tests (section 6b) to 2123. The runner's minimums
were raised to 226 methods and 2080 checks (from 202 and 1700), so a run where tests silently stop running
fails.

**Mutation checks.** In a separate scratch worktree (never committed or pushed), each fix was broken on purpose
and the full suite run:

| Mutation | Fix it breaks | First run | After the added tests |
|---|---|---|---|
| Episodes joined across a data gap | 01 | **not caught** | caught (2 failures): new gap cases in `Test_Calc01_GapsAreUnknown` |
| Target edge counted as out of range (`<=`) | 02 | caught (3) | — |
| Statistics card back to reading counts | 03 | caught (5) | — |
| Exactly 70 % coverage rejected | 04 | caught (1) | — |
| 13 days accepted instead of 14 | 04 | caught (1) | — |
| Every day 24 hours long | 05 | **not caught** | caught (2): spring-forward day checks in `Test_Calc05_ClockChanges` |
| mmol/L factor 18 instead of 18.0182 | 06 | **not caught** | caught (1): 30.0 mmol/L = 541 in `Test_Calc06_ExplicitUnitsNeverGuess` |
| New reading leaves the store key unchanged | 07 | caught (3) | — |
| mmol/L bins rounded instead of floored | 08 | caught (2) | — |
| Nearest-rank percentiles | 09 | caught (3) | — |
| One day not flagged as limited | 09 | caught (1) | — |

The first run left three gaps. Each was closed with a test, and its mutation was run again and caught.

## 4. Not executed, or not applicable

- **Manual Windows checks (handoff checklist item 2): NOT RUN.** Comparing displayed figures, hover and parsed
  CSV for one window in mg/dL and mmol/L, decimal-comma locales on screen, a history of over a year, report
  responsiveness and switching people on screen were not done in the running app. The calculations behind them
  are covered by automated tests (including mmol/L, two stores with identical boundaries, and the cache keys), but
  nothing on screen was looked at.
- **GW-CALC-07 "correct to 130" and "remove it": not applicable.** The history store has no correction or
  single-reading delete: a reading with the same time as a stored one is a duplicate and ignored, and only prune
  and clear remove readings. Both of those change the revision and are tested.
- **GW-CALC-07 "frozen sensor as the denominator grows":** covered indirectly: keys of windows that include now
  carry the current minute, and coverage is computed against `min(to, now)`. No dedicated test.
- **Real providers:** none contacted. Units were checked against code paths and synthetic responses only.

## 5. Provider assumptions not verified

- **Medtrum EasyFollow** sends no unit field. Its values are read as mmol/L, the unit its responses appear to use.
  Not verified against provider documentation or a live account. A value outside the mmol/L reading range is shown
  as unavailable rather than guessed.
- **Nightscout Pebble endpoint**: GlucoWin asks for `units=mg/dl`. xDrip+'s web server ignores it, so a Pebble
  value is accepted only when it's a valid mg/dL value; otherwise the `/entries` value (always mg/dL) is used.
- **Reading spacing**: no source reports its cadence, so it's estimated (§7).

## 6. Found outside this branch's scope

- **FD01 test flake (fixed in the test, `6d07bfd`).** About 1 in 15 full runs failed. `JavaScriptSerializer`'s
  property order can change after a garbage collection drops the runtime's member cache, so identical settings
  produced different text. The test now compares values with keys sorted.
- **Same pattern in the app, fixed (owner decision, 2026-12-24):** `src/Settings.cs` (`CommitSource`) compared
  `Json.Ser(people) == peopleBefore` as text, so a rare false "changed" after a failed connection save could replace
  the running people objects with copies. It now uses `Json.SameValues` (key order ignored; values, types and list
  order compared). Test: `Test_Calc_SameValuesIgnoresOnlyOrder`; the existing F6 test still checks that a failed
  save keeps the same people objects.

## 6b. Start-up fixes (owner request, 2026-12-24; not calculation changes)

- **Lost "show the window" request (fixed).** When GlucoWin was started twice within about a second (for example a
  double-click counted twice), the second start asked the first to show its window before that window existed, and the
  request was dropped: nothing opened. `ShowGate` keeps the request until the window exists and carries it out once.
  Tests: `Test_Startup_*` (including 300 runs of the request racing the window becoming ready). Windows Sandbox,
  2.10.3 vs this branch, with *Open only the overlay at start* on: double starts 0 to 1000 ms apart showed nothing on
  2.10.3 and the drawn main window on this branch; single starts still show only the overlay; `/min` stays hidden.
- **White main window at start (found and fixed).** Seen by the owner on 2.10.3 and on this branch (Windows preview build
  26300, *Open only the overlay at start* on). Cause: the "hide from screen sharing" setting (`SetWindowDisplayAffinity`)
  was applied to the main window while it was hidden and had never been shown; on that Windows build this alone makes
  Windows draw an empty white copy of the hidden window until GlucoWin closes. A throwaway test program reproduced it on
  the owner's PC with that one call and with no other (the dark title bar calls do not cause it); applying it while
  visible and then hiding leaves nothing. Fix: the setting is applied only to a window that is shown, and again each
  time it is shown. Test: `Test_Startup_HiddenWindowGetsCaptureSettingOnlyWhenShown` (checks the real window through
  Windows; failed before the fix). On the owner's PC after the fix: start shows only the overlay, no white window;
  a second start opens the drawn window. Earlier safety net kept: if the main window has been on screen for 3 seconds
  without being drawn, GlucoWin redraws it and logs it.

## 7. Methodology decisions for the owner

**Owner: items 1 to 7 accepted as built (2026-12-24).** Not to be released yet.

1. **Reading spacing estimate:** the median of up to 12 nearby gaps of at most 15 minutes, 5 minutes when unknown.
   A reading covers up to the next one when that's within 2× the spacing; otherwise one spacing.
2. **Time-based in-range shares** for the ring, *In range by hour* and *By weekday* (per the handoff); mean, GMI,
   SD, CV and AGP remain reading-based.
3. **Episode counting day:** an episode belongs to the day it starts; a gap in the data ends it.
4. **70 % coverage and 14 calendar days** for GMI; today partial.
5. **AGP "limited" below 2 distinct days:** shown in hover and CSV, not drawn on the chart.
6. **GMI by day CSV** now lists every day, with a note when partial or insufficient (it used to list only days with a value).
7. **Medtrum mmol/L** (§5).

## 8. Release notes draft

> **Why some historical figures may change.** This update corrects how GlucoWin works out its figures. In-range
> shares now count the time your readings cover, so a sensor that sends readings more often no longer weighs
> more. Each reading belongs to exactly one band, even with custom targets. Lows and highs are measured from
> when the readings actually changed, without an extra 5 minutes. GMI uses one rule everywhere: at least 14
> calendar days, with readings covering 70 % of the time; today is marked partial. Days with a clock change have
> their real length. The distribution report puts each value in exactly one bar, and the glucose profile says
> when it's based on data from fewer than 2 days. Reports refresh as soon as readings change. Your stored
> readings and settings are not changed; only the figures worked out from them. These figures are for information
> only and are not clinically validated; keep using your CGM app, receiver or meter.

## 9. Follow-up audit 2 (2026-12-24): GW-CALC-10 to GW-CALC-15 and GW-CALC-06 evidence

Branch `fix/calculation-followup-2`, based on `088d523` (main after v2.10.5 and the FC01 lab). Not merged, pushed,
tagged, signed or released. `main`, `security-hardening-6` (`72b83a5`) and `fix/calculation-accuracy` (`644effa`)
are unchanged.

| Batch | Commit | Items |
|---|---|---|
| 1 | `2af5a7a` | GW-CALC-10, GW-CALC-06 |
| 2 | `4939aee` | GW-CALC-11, GW-CALC-13, GW-CALC-14 |
| 3 | `7f45185` | GW-CALC-12, GW-CALC-15, handoff cross-checks |

Every finding was first reproduced: the new tests below failed on the base code (compile failure for the new
shared path, then the listed assertion failures) and pass after the fix.

### 9.1 Per finding

| ID | Before | After | Evidence and tests | Files |
|---|---|---|---|---|
| GW-CALC-10 coverage basis | Every report passed interval 0 (estimate from spacing) and showed coverage with no sign that it was estimated; screen and CSV computed separately. | One shared path (`ReportCalc`) for the Statistics card, GMI by day and the stacked reports, carrying the interval and its basis (`verified` / `estimated` / `none`). Hovers say "Estimated coverage"; the GMI, hourly, weekday and lows/highs help explains it; exports have a machine-readable *Coverage basis* column; the basis is in every report cache key. Fixture (14 January days, a reading every 15 min, 1344 readings): verified 1-min stream 6.67 %, no GMI; verified 15-min 100 %, GMI 5.7 %; timestamps alone 100 %, marked estimated. GMI stays eligible on estimated data (14 days, 70 % unchanged) and the help discloses it. | `Test_Calc10_BasisReachesEveryReportPath`, `Test_Calc10_EdgesGapsAndRhythmChanges` (69.99 / 70 / 70.01 %, interval change, 5-day gap, duplicates, two people), `Test_Calc10_ClockAdvanceWithoutReadings` (stalled sensor, clock moving on), `Test_Calc10_CachesFollowTheBasis` | `src/ReportCalc.cs` (new), `src/Calc.cs`, `src/Core.cs`, `src/MainForm.cs`, `src/Reports.cs`, `lang/*` (833-836) |
| GW-CALC-06 Medtrum units | mmol/L, never guessed (v2.10.5). | Unchanged behaviour; both endpoints (`monitor_list`, `download?flag=sg`) marked UNVERIFIED in the code. | No Medtrum documentation exists. Public third-party code (GlucoDataHandler, nightscout-clock) shows mmol/L-sized values but guesses the unit from magnitude, which GlucoWin must not restore; a `UnitGlucose` field seen in those traces has no documented meaning. Whether an mg/dL account changes these endpoints is **not established**. Fail-safe: an mg/dL-sized value (40-400) becomes over 720 mg/dL and is rejected. `Test_Calc06_MedtrumMgdlSizedValuesFailSafe`: 5.0 → 90, 20.0 → 360 (live and history), every 40-400 value rejected, an explicit 20 mg/dL can't become 360 because Medtrum is never read as mg/dL. | `src/Sources.cs` (comments only) |
| GW-CALC-11 convert before rounding | Means rounded to whole mg/dL, then converted: 100.5 mg/dL showed 5.5 mmol/L on screen and 5.6 in the CSV. | `Gl.FmtAvg` / `ReportCalc.Mean`: the unrounded value is converted, then rounded (5.6 in en-CA, 5,6 in de-DE); mg/dL stays a whole number. Applied to the Statistics mean, hourly, weekday and daily means, the GMI 14-day mean, the AGP median and percentiles, and their exports, which now share the formatter. | `Test_Calc11_MeansConvertBeforeRounding` | `src/Core.cs`, `src/MainForm.cs`, `src/Reports.cs`, `src/ReportCalc.cs` |
| GW-CALC-13 export decimal mark | GMI by day CSV coverage used a decimal point in every region (`100.0` in de-DE). | Region's decimal mark: the reproduced row reads 5,7 / 39 / 5,6 / 100,0 in de-DE; 0.704 → 70.4 (en-CA), 70,4 (de-DE, fr-CA). | `Test_Calc13_ExportsUseTheRegionsDecimalMark` (CSV round trip under en-CA, de-DE, fr-CA) | `src/ReportCalc.cs` |
| GW-CALC-14 hourly/weekday help | Help (IDs 553, 554) said "share of the range's readings"; the bars were already shares of time. | "Each bar shows the percentage of time with data spent below, within or above your target range ({0}) for that hour. Time without data is excluded." (weekday: "...for that weekday. Hover to see the average and reading count."), Spanish source and all 12 languages. Figures unchanged: one hour every minute at 100 plus one hour every 5 min at 200 gives 50 % of the time in range (60 of 72 readings), mean 116.67 mg/dL, no GMI. | `Test_Calc14_StackedHelpDescribesTime` | `src/MainForm.cs`, `lang/*` |
| GW-CALC-12 AGP round midnight | Six 1-min readings 23:57-00:02 counted 2 days for the 00:00 and 23:30 half hours, so not flagged as limited. | Neighbours across midnight count under the central half hour's date: 1 night, limited; the next night makes 2, not limited. AGP help explains it (ID 837, 12 languages). | `Test_Calc12_AgpCountsNightsNotDates`: month end, 31 Dec → 1 Jan, leap day, repeated clock hour (Denver fixture, 1 Nov 2026: 30 readings, 1 day), duplicates, fewer than 6 readings, daytime unchanged | `src/Calc.cs`, `src/MainForm.cs`, `lang/*` |
| GW-CALC-15 zone fixtures | `Test_Calc05` used Windows "Mountain Standard Time" (US rules) but called it Edmonton, asserting a November 2026 fall back Edmonton no longer has. | Fixed fixtures: Edmonton 2026 (spring change on 8 March, then UTC-6, no November change) and Denver. Edmonton: Jan 1-15 1344 periods, Mar 2-16 1340, Oct 19-Nov 2 1344, hour 01 on 1 Nov 60 min, 939/1340 = 70.0746 % accepted. Denver: 1344 / 1340 / 1348, hour 01 = 120 min. UTC Mar 2-16: 1344. Windows "Alberta Standard Time" and "Mountain Standard Time" on this PC agree with the fixtures. `Test_Calc05` now names Denver. No production code changed; the PC's zone was never changed. | `Test_Calc15_ZoneFixtures`, `Test_Calc05_ClockChanges` | `tests/TestsCalculations.cs`, `tests/TestsCalcFollowup.cs` |

Sources for the Alberta rule: alberta.ca ("Beginning in November 2026, clocks will no longer reset to Mountain
Standard Time ... Alberta Time is equivalent to UTC-6:00") and the tz database release 2026c (Alberta on permanent
UTC-6). The Edmonton fixture models 2007-2026 only, the years the tests use.

Cross-checks named in the handoff (`Test_CalcFollowup_CrossChecks`, confirmations of existing behaviour): a 30-minute
low lasts 30 minutes at 1-, 5- and 15-minute sampling; the five bands add up to 100 % with targets 50-180, 50-300,
70-180 and 70-300; a January window whose first reading is at 00:15, verified 15-minute interval, shows GMI 5.7 % in
both the Statistics card and GMI by day.

### 9.2 Test results (this PC, Windows 11 build 26300, .NET Framework 4.8)

- `tests\run-tests.bat`: **ALL PASSED, 2306 passed, 0 failed** (2123 at the base). The file symbolic-link check is
  BLOCKED here as before (needs Developer Mode); GitHub runs it.
- `build.bat`: legal documents check passed, `GlucoWin.exe` built; 21 warnings, all the existing CS0649 notices on
  test-only fields production never sets.
- `tests\signing-script-tests.ps1`: ALL PASSED, 35.

### 9.3 Not executed, or not verifiable

- Comparing the figures, hovers and CSV side by side in the running app (no automated UI check; the values come from
  the shared path the tests cover).
- Medtrum with a real account in mg/dL: no account, no documentation; UNVERIFIED (fail-safe as above).
- A verified sampling interval for any source: no provider documents the interval of the history it returns.
- History chart hover for downsampled ranges: its averaged points are whole mg/dL before conversion, so a mmol/L
  value there can differ by 0.1 from an exact mean. Not in the handoff's list; left as is (display only, no export).

### 9.4 Decisions for the owner

1. **Every coverage figure is marked estimated.** Readings keep no record of which source or interval each stretch
   came from, so nothing can honestly be called verified. Recording a per-stretch interval would need a history
   format change and provider evidence for each source; that is a separate design decision.
2. **The GMI still appears on estimated coverage** (14 days, 70 %), with the help saying regular gaps can make
   coverage look higher than it was. The alternative, hiding it until coverage is verified, would hide it always.
3. **Medtrum unit: decided by the owner (2026-12-24): the user confirms it.** Instead of only assuming mmol/L, saving a new Medtrum connection shows Medtrum's current value and asks whether it matches the user's Medtrum app; the answer is saved per connection and can be changed or checked again on the Data source and People pages. Unchecked connections are still read as mmol/L. The mmol/L and mg/dL ranges don't overlap (up to 33.3 and from 36), so only one reading of a value is ever possible and a wrong unit shows no value rather than a wrong one; GlucoWin then asks the user to check the unit (commit `0e4c420`, `tests/TestsMedtrumUnit.cs`).
4. **mg/dL means keep .NET's default rounding** (100.5 → 100, as before): unchanged by this follow-up.

### 9.5 Release notes draft (maintenance patch)

> **Calculation follow-up.** Coverage figures (the GMI's 70 % rule, hovers and CSV exports) are now marked as
> *estimated*, because they are judged from the spacing of your stored readings: regular gaps can make coverage look
> higher than it was. Averages in mmol/L are converted before rounding, so a mean can show 0.1 higher than before,
> matching the export. Exported percentages use your region's decimal mark. In the glucose profile, readings from
> the same night count as one day around midnight, so a single night is now marked as limited. The hourly and
> weekday help now says the bars are shares of time with data. Your stored readings and settings are not changed.
> These figures are for information only and are not clinically validated; keep using your CGM app, receiver or
> meter.

> Medtrum: when you set up a Medtrum connection, GlucoWin now shows the value Medtrum sends and asks whether it matches
> your Medtrum app, and reads it in that unit; you can check or change it later. Statistics: for periods of 2 days or
> more, the Readings figure shows how many days have data (for example 80 of 90 days), and for shorter periods
> how many hours (for example 3 of 24 h).

Added after the owner's review (2026-12-24): the Medtrum unit check (`0e4c420`) and, from user feedback, "80 of 90
days" on the Statistics card (`ef46e7b`), and "3 of 24 h" for shorter periods (`fbbe54d`). Tests then: 2540 passed, 0 failed; build passed. Not checked on screen:
the longer Readings text in every language on a narrow window.

Recommendation: ready as a maintenance patch (v2.10.6) after owner review. No migration, no settings change, no
change to alarms, sources' network behaviour, signing or the legal documents.

## 10. Final calculation audit (2026-12-24): GW-CALC-16 to GW-CALC-19, and GW-CALC-06 investigation

Branch `fix/final-calculation-consistency`, based on `4f1e6f6` (main after v2.10.6; no source or test difference
from the v2.10.6 tag `11339d4`). Not merged, pushed, tagged, signed or released; no version bump.
`security-hardening-6` (`72b83a5`), `fix/calculation-accuracy` (`644effa`), `fix/calculation-followup-2`
(`4f1e6f6`) and `feature/light-themes` (`e5015be`) are unchanged.

| Batch | Commit | Items |
|---|---|---|
| 1 | `3ba1119` | GW-CALC-16, GW-CALC-17 |
| 2 | `9a29b34` | GW-CALC-18 |
| 3 | (this commit) | GW-CALC-19, cross-report checks, GW-CALC-06 policy test, docs |

Each finding was reproduced first with synthetic data: the new tests failed on the base code and pass after the fix.

### 10.1 Per finding

| ID | Reproduced (before) | Correction | After | Tests |
|---|---|---|---|---|
| GW-CALC-16 | Statistics counted a reading exactly at "now" that GMI by day left out: 1345 readings, mean 102.09, GMI 5.8 against 1344, 102, 5.7 | One cutoff for both: readings from `from` up to, not including, `now`; time and GMI from the same clean list | Statistics 1344, 102, GMI 5.7, the same as GMI by day | `Test_Calc16_StatisticsAndGmiByDayShareOneCutoff`, `Test_CalcFinal_StatisticsMatchesGmiByDay` |
| GW-CALC-17 | AGP counted overnight windows as days: one full day showed "2 of 1 days" at 00:00 and 23:30, not limited | Days = distinct dates of the readings; windows counted separately; limited if fewer than 2 dates or fewer than 2 windows, with its own note | One day: 1 day, limited ("fewer than 2 days"); one night: 2 dates, 1 window, limited ("a single overnight observation"); two nights: not limited | `Test_Calc17_AgpSeparatesDatesFromOvernightWindows` |
| GW-CALC-18 | Page 1 and the data pages of a PDF read live data at different times: a reading arriving between them appeared in one only; settings changes mid-export reached the graph only | One snapshot per export (readings, settings copy, time zone, culture, "now"); every page reads only it; the export stops with a message if the person, dates, history or midnight changed | A reading added mid-export reaches neither page; mg/dL and target kept as captured; changed report: nothing written, user told | `Test_Calc18_ReportSnapshotIsOneConsistentCopy`, `Test_Calc18_ExportStopsWhenTheReportChanged` |
| GW-CALC-19 | Long History graphs stored averaged points rounded to whole mg/dL: a 100.5 bucket showed 5.5 mmol/L | The exact mean is kept per point for its position and hover text | 100.5 shows 5.6 mmol/L (5,6 in de-DE); raw graphs unchanged; a year (105,120 readings) draws in ~14 ms | `Test_Calc19_GraphAveragesKeepTheirPrecision` |

### 10.2 Test results (this PC, Windows 11 Pro build 26300, .NET Framework 4.8, csc 4.8 / C# 5)

- `tests\run-tests.bat`: 2763 passed, 0 failed. The symlink test is blocked locally (needs Developer Mode); CI runs it.
- `tests\signing-script-tests.ps1` (disposable keys): 35 passed; the real release key file was not touched.
- `build.bat`: legal documents check passed; GlucoWin.exe built (only the existing test-hook "never assigned" warnings).
- Time zones: Windows' native "Mountain Standard Time" is available; IANA names are not, so the Edmonton and Denver
  cases use the tests' built-in rule sets.
- Windows Sandbox (networking off, synthetic data, disposable folders), GW-CALC-18: 26 checks passed: mid-export
  reading and settings changes, all 11 report views from the snapshot, the real Save dialog (changed, cancelled,
  normal), and rendered pages 1 and 2 agreeing (Daily range: 100 to 300, average 140, 5 readings).

### 10.3 Not executed or not verifiable

- A disk write failure during PDF export (the existing safe-export tests cover the writer).
- 150 % display scaling; real provider accounts; a time-zone change in the middle of an export (the zone is pinned
  for the build, but Windows' own zone cache can still refresh).
- The 24-hour clock setting is not part of the snapshot (it can only change from the settings window).
- Colours of averaged graph points still follow the rounded value (a 0.5 mg/dL difference at a band edge).

### 10.4 GW-CALC-06: Medtrum confirmation (investigation only, policy unchanged)

| Path | What happens |
|---|---|
| New main connection | GlucoWin reads Medtrum's current value and asks whether it matches the Medtrum app. Yes saves the unit. No, an unreadable value or a value valid in neither unit saves the connection with no unit. |
| Existing connection (no unit) | No question; values are read as mmol/L, as before 2.10.6. |
| Another person | Same as a new main connection, one person at a time, when that person's connection is new or changes identity. |
| Changed identity with a unit set | The confirmed unit is kept; no new check. |
| Imported settings | The unit comes with the file; a blank unit behaves as unchecked. |
| A value that doesn't fit the unit | Not shown or stored; asked once per session per connection; for the main person a Yes saves the unit and reconnects to the same history. |

Declining or failing confirmation does let readings be accepted: with no unit, values are read as mmol/L. A
mg/dL-sized value read that way is above 600 and rejected, and an mmol/L value read as mg/dL is below 36 and
rejected, so a wrong unit gives no reading rather than a wrong one. Stored history is never reinterpreted.
`Test_Calc06_MedtrumPolicyAsItStands` records this behaviour so any change is deliberate.

Owner decision: should new and identity-changed Medtrum connections require a successful confirmation before
accepting readings? The handoff recommends yes, with existing connections kept working and asked once. Answered
yes on 2026-12-24: see 10.6.

### 10.5 Release notes draft

> **Calculation consistency.** Statistics and GMI by day now use the same cutoff, so they always show the same
> GMI for the same days. In the glucose profile, the days shown are the real dates of the readings; a half hour
> from fewer than 2 days, or from a single night around midnight, is marked as limited. Every page of a PDF report
> now comes from the same moment's data; if the report changes while it's being saved, nothing is written and
> GlucoWin asks you to export again. On long History graphs, the averaged points keep their decimals, so the hover
> value matches the statistics. Your stored readings and settings are not changed. These figures are for
> information only and are not clinically validated; keep using your CGM app, receiver or meter.

Recommendation: ready as a maintenance patch (for example v2.10.7) after owner review. No migration, settings
change, alarm change, network change, signing change or legal document change.

### 10.6 GW-CALC-06 decision implemented (owner: "yes", 2026-12-24)

New and switched Medtrum connections must now be confirmed before readings are accepted:

| Case | Now |
|---|---|
| New connection, or one switched to another account, server or patient (main or another person) | The check runs even if a unit was already set. Yes saves the unit. No, an unreadable value or a value valid in neither unit saves the connection as `pending`: no readings are shown or stored, and GlucoWin asks once a session to confirm. |
| The user picks mmol/L or mg/dL by hand in the same edit | Counts as their confirmation; no check. Picking "Not confirmed" doesn't skip it. |
| Password or option change on the same account | No question, as before. |
| Existing connection never checked (`""`) | Keeps reading mmol/L. GlucoWin asks once, ever (`MedLegacyAsked`): the main connection is offered the check, other people are pointed to People. Declining keeps it working. |
| Unknown stored unit | Treated as not confirmed (before: read as mmol/L). |
| Stored history | Never reinterpreted. |

Tests: `Test_Calc06_MedtrumConfirmationRequired` (replaces the policy-as-it-stood test); the existing unknown-unit
assertion in `TestsMedtrumUnit` now expects no value. Six new texts in all 12 languages (IDs 866 to 871). 2850
passed, 0 failed. Not checked on screen: the prompts in a running app (Medtrum's servers can't be faked locally).

Release notes addition:

> **Medtrum.** A new Medtrum connection, or one switched to another account or patient, now shows readings only
> after you confirm the unit against your Medtrum app, or choose it yourself. Connections set up before this
> version keep working and are asked once.
