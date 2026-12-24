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
