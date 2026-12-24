// Calculation follow-up tests (GW-CALC-10 ... GW-CALC-15, and the GW-CALC-06 evidence item): coverage basis, report and
// export formatting, AGP observation windows round midnight and time-zone rules. Synthetic readings only; the PC's time
// zone is never changed (zone-specific cases set Gl.Zone and restore it).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;

namespace GlucoPC.Tests
{
    static partial class Runner
    {
        static readonly CultureInfo EnCa = CultureInfo.GetCultureInfo("en-CA"), DeDe = CultureInfo.GetCultureInfo("de-DE"),
            FrCa = CultureInfo.GetCultureInfo("fr-CA");

        // ------------------------------------------------------------------ GW-CALC-10: coverage basis

        /// <summary>14 January days, one 100 mg/dL reading every 15 minutes from 1 January 00:00 (included) to 15 January
        /// 00:00 (excluded): 1344 readings in 20160 minutes.</summary>
        static List<GlucoseValue> Quarterly(out long from, out long end)
        {
            from = Gl.FromDate(new DateTime(2026, 1, 1)); end = Gl.FromDate(new DateTime(2026, 1, 15));
            return Run(from, end, 15, 100);
        }

        /// <summary>Would fail if a report could not tell a verified interval from an estimated one, if the verified
        /// one-minute and fifteen-minute streams gave the same coverage, or if the CSV lost the basis.</summary>
        static void Test_Calc10_BasisReachesEveryReportPath()
        {
            long from, end;
            var v = Quarterly(out from, out end);
            Eq(1344, v.Count, "CALC10: the fixture has 1344 readings");
            var day = new DateTime(2026, 1, 14);
            Func<long, ReportCalc.GmiDays> G = cad => ReportCalc.GmiByDay(v, day, 1, end, cad);

            var one = G(Min1);
            Ok(Near(one.Coverage[0] * 100, 1344 * 100.0 / 20160, 1e-9) && !one.Gmi[0].HasValue && one.Basis[0] == CoverageBasis.Verified,
                "CALC10: verified 1-minute stream: 6.67 % covered, no GMI, basis verified (got " + one.Coverage[0] * 100 + ")");
            var fif = G(15 * Min1);
            Ok(Near(fif.Coverage[0], 1, 1e-12) && fif.Gmi[0].HasValue && Near(fif.Gmi[0].Value, 5.702, 1e-9) && fif.Basis[0] == CoverageBasis.Verified,
                "CALC10: verified 15-minute stream: 100 %, GMI 5.7, basis verified");
            var est = G(0);
            Ok(Near(est.Coverage[0], 1, 1e-12) && est.Gmi[0].HasValue && est.Basis[0] == CoverageBasis.Estimated,
                "CALC10: timestamps alone: 100 % labelled estimated, GMI kept under the approved rule");

            // the export carries the coverage basis as a machine-readable word
            var rows = ReportCalc.GmiRows(est, day, false, EnCa);
            int bc = Array.IndexOf(rows[0], I18n.T("Base de la cobertura"));
            Ok(bc > 0 && rows[1][bc] == "estimated", "CALC10: the GMI by day CSV says the coverage is estimated");
            var rowsOne = ReportCalc.GmiRows(one, day, false, EnCa);
            Ok(rowsOne[1][bc] == "verified" && rowsOne[1][1] == "" && rowsOne[1][Array.IndexOf(rowsOne[0], I18n.T("Cobertura (%)"))] == "6.7",
                "CALC10: the verified 1-minute row: blank GMI, coverage 6.7, basis verified");

            // the Statistics card's path: the same window, the same answer
            var s1 = ReportCalc.Statistics(v, from, end, 70, 180, Min1);
            var s0 = ReportCalc.Statistics(v, from, end, 70, 180, 0);
            Ok(!s1.GmiOk && s1.CoveredMs == 1344 * Min1 && s1.Basis == CoverageBasis.Verified, "CALC10: Statistics, verified 1-minute: 1344 minutes covered, no GMI");
            Ok(s0.GmiOk && s0.CoveredMs == 20160 * Min1 && s0.Basis == CoverageBasis.Estimated, "CALC10: Statistics, estimated: 100 % covered, GMI shown, labelled estimated");
            Ok(ReportCalc.Statistics(new List<GlucoseValue>(), from, end, 70, 180, 0).Basis == CoverageBasis.None, "CALC10: no readings: no coverage basis at all");
            Ok(ReportCalc.CoverageLabel(0.5, CoverageBasis.Estimated) != ReportCalc.CoverageLabel(0.5, CoverageBasis.Verified),
                "CALC10: the hover text says when coverage is estimated");
        }

        /// <summary>Coverage ending exactly at the window's end, built from a verified one-minute stream.</summary>
        static List<GlucoseValue> CoveringLast(long end, long coveredMs)
        {
            var l = new List<GlucoseValue>();
            for (long t = end - coveredMs; t < end; t += Min1) l.Add(new GlucoseValue(t, 120));
            return l;
        }

        static void Test_Calc10_EdgesGapsAndRhythmChanges()
        {
            var day = new DateTime(2026, 1, 14);
            long end = Gl.FromDate(new DateTime(2026, 1, 15)), w = 14L * 24 * 60 * Min1;
            Func<List<GlucoseValue>, long, ReportCalc.GmiDays> G = (v, cad) => ReportCalc.GmiByDay(v, day, 1, end, cad);
            Ok(!G(CoveringLast(end, w * 6999 / 10000), Min1).Gmi[0].HasValue, "CALC10: 69.99 % through GMI by day: insufficient");
            Ok(G(CoveringLast(end, w * 7 / 10), Min1).Gmi[0].HasValue, "CALC10: exactly 70 % through GMI by day: shown");
            Ok(G(CoveringLast(end, w * 7001 / 10000), Min1).Gmi[0].HasValue, "CALC10: 70.01 % through GMI by day: shown");

            // a change of rhythm: seven days every 5 minutes, then seven every 15
            long from = end - w, mid = end - w / 2;
            var mixed = Run(from, mid, 5, 110).Concat(Run(mid, end, 15, 110)).ToList();
            var me = G(mixed, 0);
            Ok(Near(me.Coverage[0], 1, 1e-9) && me.Basis[0] == CoverageBasis.Estimated, "CALC10: rhythm change, estimated per stretch: 100 %, estimated");
            var m5 = G(mixed, 5 * Min1);
            Ok(Near(m5.Coverage[0], (0.5 + 0.5 / 3), 1e-9) && !m5.Gmi[0].HasValue, "CALC10: a 5-minute interval applied to the 15-minute week covers a third of it: 66.7 %, no GMI");

            // a prolonged gap: five days without readings is unknown time, never bridged
            var gap = Run(from, from + 4 * 24 * 60 * Min1, 5, 110).Concat(Run(from + 9 * 24 * 60 * Min1, end, 5, 110)).ToList();
            var gr = G(gap, 0);
            Ok(Near(gr.Coverage[0], 9.0 / 14, 1e-9) && !gr.Gmi[0].HasValue, "CALC10: a 5-day gap stays uncovered: 64.3 %, no GMI");

            // duplicates count once, in coverage and in the Statistics count
            long sf, se;
            var q = Quarterly(out sf, out se);
            var dup = q.Concat(q).ToList();
            var sd = ReportCalc.Statistics(dup, sf, se, 70, 180, 0);
            Ok(sd.Count == 1344 && sd.CoveredMs == 20160 * Min1, "CALC10: repeated readings count once (got " + sd.Count + " readings)");

            // two people with the same timestamps: separate histories, separate results
            var p2 = q.Select(x => new GlucoseValue(x.Time, 200)).ToList();
            var a = ReportCalc.Statistics(q, sf, se, 70, 180, 0);
            var b = ReportCalc.Statistics(p2, sf, se, 70, 180, 0);
            Ok(Near(a.Avg, 100, 1e-12) && Near(b.Avg, 200, 1e-12) && a.InRange == 100 && b.InRange == 0, "CALC10: two people with matching timestamps don't mix");
        }

        /// <summary>A sensor that stops sending (or keeps resending its last reading): as the clock moves on, coverage falls
        /// and the GMI eventually goes, with no new readings at all.</summary>
        static void Test_Calc10_ClockAdvanceWithoutReadings()
        {
            long now0 = Gl.FromDate(new DateTime(2026, 1, 20)), day = 24 * 60 * Min1;
            var v = Run(now0 - 20 * day, now0, 5, 120);
            var stalled = v.Concat(Enumerable.Repeat(v[v.Count - 1], 50)).ToList(); // the last reading resent
            var s0 = ReportCalc.Statistics(stalled, now0 - day, now0, 70, 180, 0);
            long now1 = now0 + 6 * 60 * Min1;
            var s1 = ReportCalc.Statistics(stalled, now1 - day, now1, 70, 180, 0);
            Ok(Near(s0.CoveredMs / (double)s0.WindowMs, 1, 1e-9), "CALC10: 24 h covered while readings arrive");
            Ok(Near(s1.CoveredMs / (double)s1.WindowMs, 18.0 / 24, 1e-9),
                "CALC10: six hours later with no new reading: 18 h of 24 h covered (got " + s1.CoveredMs / Min1 + " min)");
            var dayView = new DateTime(2026, 1, 19);
            Ok(ReportCalc.GmiByDay(stalled, dayView, 1, now0, 0).Gmi[0].HasValue, "CALC10: GMI shown while readings arrive");
            long later = Gl.FromDate(new DateTime(2026, 1, 25));
            var lateDay = ReportCalc.GmiByDay(stalled, new DateTime(2026, 1, 24), 1, later, 0);
            Ok(!lateDay.Gmi[0].HasValue && lateDay.Coverage[0] < 0.7, "CALC10: five days without readings: that day's GMI is unavailable");
        }

        /// <summary>The caches of the Statistics card, GMI by day and the stacked reports must change when the interval
        /// basis does, or a change would keep showing the old coverage.</summary>
        static void Test_Calc10_CachesFollowTheBasis()
        {
            string mf = System.IO.File.ReadAllText(@"src\MainForm.cs"), rp = System.IO.File.ReadAllText(@"src\Reports.cs");
            int keys = (mf + rp).Split(new[] { "\"|\" + ReportCalc.CoverageCadenceMs" }, StringSplitOptions.None).Length - 1;
            Ok(keys >= 3, "CALC10: the Statistics, GMI by day and stacked report caches all include the interval basis (found " + keys + ")");
            Ok(!mf.Contains("Calc.Gmi(Between(all") && !mf.Contains("Calc.TimeInBands(ctx, from, now, now, S.TargetMin, S.TargetMax, 0)"),
                "CALC10: the cards go through ReportCalc, not their own copies of the calculation");
        }

        // ------------------------------------------------------------------ GW-CALC-06: Medtrum evidence (fail-safe)

        /// <summary>No public documentation says which unit Medtrum EasyFollow uses; GlucoWin reads both endpoints as
        /// mmol/L. Would fail if a value of mg/dL size over the whole sensor range (40-400) could become a reading on either
        /// endpoint (an account sending mg/dL then shows nothing rather than wrong values), or if 20.0 stopped being 360.</summary>
        static void Test_Calc06_MedtrumMgdlSizedValuesFailSafe()
        {
            var m = new MedtrumSource();
            var parse = typeof(MedtrumSource).GetMethod("ParseMonitor", BindingFlags.Instance | BindingFlags.NonPublic);
            Func<string, Reading> P = g => (Reading)parse.Invoke(m, new object[] {
                JsonOf("{\"monitorlist\":[{\"username\":\"p1\",\"sensor_status\":{\"glucose\":" + g + ",\"updateTime\":1767225600}}]}"), "p1" });
            var r = P("20.0");
            Ok(r != null && r.Mgdl == 360, "CALC06: Medtrum live 20.0 mmol/L is 360 mg/dL");
            int live = 0, hist = 0;
            for (int mg = 40; mg <= 400; mg++)
            {
                if (P(mg.ToString(CultureInfo.InvariantCulture)) != null) live++;
                var rows = Json.Arr(JsonOf("{\"data\":[[0,1767225600,0," + mg + "]]}"), "data");
                if (MedtrumSource.ParseGraph(rows, 0).Count > 0) hist++;
            }
            Ok(live == 0 && hist == 0, "CALC06: no mg/dL-sized value 40-400 becomes a Medtrum reading (live " + live + ", history " + hist + ")");
            var h20 = MedtrumSource.ParseGraph(Json.Arr(JsonOf("{\"data\":[[0,1767225600,0,20.0]]}"), "data"), 0);
            Ok(h20.Count == 1 && h20[0].Mgdl == 360, "CALC06: Medtrum history 20.0 mmol/L is 360 mg/dL");
        }

        // ------------------------------------------------------------------ GW-CALC-11: convert before rounding

        /// <summary>Would fail if a mean were rounded to whole mg/dL before being converted to mmol/L (100.5 mg/dL would show
        /// 5.5 instead of 5.6), or if the screen and the export used different formatting.</summary>
        static void Test_Calc11_MeansConvertBeforeRounding()
        {
            Eq("5.6", ReportCalc.Mean(100.5, true, EnCa), "CALC11: 100.5 mg/dL is 5.5777 mmol/L, shown 5.6 (en-CA)");
            Eq("5,6", ReportCalc.Mean(100.5, true, DeDe), "CALC11: and 5,6 with a decimal comma (de-DE)");
            Eq("100", ReportCalc.Mean(100.4, false, EnCa), "CALC11: mg/dL stays a whole number");
            Eq("101", ReportCalc.Mean(100.6, false, DeDe), "CALC11: mg/dL rounds to the nearest whole number");
            Eq("", ReportCalc.Mean(double.NaN, true, EnCa), "CALC11: no mean: empty");

            // the Statistics mean of alternating 100 / 101 readings, through the shared path
            long from = Gl.FromDate(new DateTime(2026, 1, 1)), end = from + 2 * 3600000L;
            var v = new List<GlucoseValue>();
            for (long t = from, i = 0; t < end; t += 5 * Min1, i++) v.Add(new GlucoseValue(t, i % 2 == 0 ? 100 : 101));
            var st = ReportCalc.Statistics(v, from, end, 70, 180, 0);
            Ok(Near(st.Avg, 100.5, 1e-9), "CALC11: the fixture's mean is 100.5 mg/dL (got " + st.Avg + ")");
            Eq("5.6", ReportCalc.Mean(st.Avg, true, EnCa), "CALC11: the Statistics mean shows 5.6 mmol/L");

            // every on-screen mean goes through the shared formatter: none is rounded to whole mg/dL first
            string src = System.IO.File.ReadAllText(@"src\MainForm.cs") + System.IO.File.ReadAllText(@"src\Reports.cs");
            Ok(!src.Contains("Gl.Fmt((int)Math.Round("), "CALC11: no mean is rounded to whole mg/dL before it is shown");
            foreach (var use in new[] { "Gl.FmtAvg(st.Avg", "Gl.FmtAvg(gmiAvg[k]", "Gl.FmtAvg(hourAvg[hover]", "Gl.FmtAvg(wdSum[k] / tot",
                "Gl.FmtAvg(agp[b, p]", "Gl.FmtAvg(agp[b, 2]", "Gl.FmtAvg(drSum[hover] / drN[hover]" })
                Ok(src.Contains(use), "CALC11: shown with the shared formatter: " + use);
            Eq(ReportCalc.Mean(100.5, true, CultureInfo.CurrentCulture), Gl.FmtAvg(100.5, true), "CALC11: Gl.FmtAvg is the export's formatter in the current culture");
        }

        // ------------------------------------------------------------------ GW-CALC-13: decimal marks in exports

        /// <summary>Would fail if a percentage in the GMI by day export kept a decimal point in a decimal-comma region, or
        /// if a value written with the region's separator could not be read back.</summary>
        static void Test_Calc13_ExportsUseTheRegionsDecimalMark()
        {
            // alternating 100 / 101 every 15 minutes for 14 days: GMI 5.7 %, 39 mmol/mol, mean 5.6 mmol/L, all covered
            long from = Gl.FromDate(new DateTime(2026, 1, 1)), end = Gl.FromDate(new DateTime(2026, 1, 15));
            var v = new List<GlucoseValue>();
            int i = 0;
            for (long t = from; t < end; t += 15 * Min1) v.Add(new GlucoseValue(t, i++ % 2 == 0 ? 100 : 101));
            var d = ReportCalc.GmiByDay(v, new DateTime(2026, 1, 14), 1, end, 15 * Min1);
            var de = ReportCalc.GmiRows(d, new DateTime(2026, 1, 14), true, DeDe)[1];
            Eq("5,7", de[1], "CALC13: GMI 5,7 (de-DE)");
            Eq("39", de[2], "CALC13: GMI 39 mmol/mol");
            Eq("5,6", de[3], "CALC13: 14-day mean 5,6 mmol/L");
            Eq("100,0", de[4], "CALC13: coverage 100,0 (was 100.0)");

            var hand = new ReportCalc.GmiDays { Gmi = new double?[] { null }, Mean = new[] { 0.0 }, Coverage = new[] { 0.704 }, Partial = new[] { false },
                Basis = new[] { CoverageBasis.Estimated } };
            Eq("70.4", ReportCalc.GmiRows(hand, new DateTime(2026, 1, 14), true, EnCa)[1][4], "CALC13: 0.704 is 70.4 (en-CA)");
            Eq("70,4", ReportCalc.GmiRows(hand, new DateTime(2026, 1, 14), true, DeDe)[1][4], "CALC13: 70,4 (de-DE)");
            Eq("70,4", ReportCalc.GmiRows(hand, new DateTime(2026, 1, 14), true, FrCa)[1][4], "CALC13: 70,4 (fr-CA)");

            // round trip: every number written to the CSV reads back with the same culture
            foreach (var ci in new[] { EnCa, DeDe, FrCa })
            {
                var rows = ReportCalc.GmiRows(d, new DateTime(2026, 1, 14), true, ci);
                string csv = ReportCalc.Csv(rows, ci);
                string sep = ci.TextInfo.ListSeparator;
                if (string.IsNullOrEmpty(sep) || sep == ci.NumberFormat.NumberDecimalSeparator) sep = sep == "," || string.IsNullOrEmpty(sep) ? ";" : ",";
                var line = csv.Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries)[1];
                var cells = SplitCsv(line, sep[0]);
                Eq(7, cells.Count, "CALC13: " + ci.Name + ": seven cells, none split by a decimal mark");
                double gmi, mean, cov;
                Ok(double.TryParse(cells[1], NumberStyles.Float, ci, out gmi) && Near(gmi, 5.7, 1e-9), "CALC13: " + ci.Name + ": GMI reads back as 5.7");
                Ok(double.TryParse(cells[3], NumberStyles.Float, ci, out mean) && Near(mean, 5.6, 1e-9), "CALC13: " + ci.Name + ": mean reads back as 5.6");
                Ok(double.TryParse(cells[4], NumberStyles.Float, ci, out cov) && Near(cov, 100, 1e-9), "CALC13: " + ci.Name + ": coverage reads back as 100");
                Eq("verified", cells[5], "CALC13: " + ci.Name + ": the basis column is machine-readable");
            }
        }

        /// <summary>Splits one CSV line, honouring double quotes.</summary>
        static List<string> SplitCsv(string line, char sep)
        {
            var cells = new List<string>();
            var sb = new System.Text.StringBuilder();
            bool q = false;
            for (int k = 0; k < line.Length; k++)
            {
                char c = line[k];
                if (q) { if (c == '"') { if (k + 1 < line.Length && line[k + 1] == '"') { sb.Append('"'); k++; } else q = false; } else sb.Append(c); }
                else if (c == '"') q = true;
                else if (c == sep) { cells.Add(sb.ToString()); sb.Clear(); }
                else sb.Append(c);
            }
            cells.Add(sb.ToString());
            return cells;
        }

        // ------------------------------------------------------------------ GW-CALC-14: help says time, not readings

        /// <summary>Would fail if the hourly or weekday help still described shares of readings, or if the figures they
        /// describe were shares of readings.</summary>
        static void Test_Calc14_StackedHelpDescribesTime()
        {
            var keys = System.IO.File.ReadAllLines(@"lang\keys.txt");
            string k553 = keys.First(l => l.StartsWith("553|")), k554 = keys.First(l => l.StartsWith("554|"));
            Ok(k553.Contains("del tiempo con datos") && !k553.Contains("parte de lecturas"), "CALC14: key 553 describes time with data");
            Ok(k554.Contains("del tiempo con datos") && !k554.Contains("parte de lecturas"), "CALC14: key 554 describes time with data");
            string mf = System.IO.File.ReadAllText(@"src\MainForm.cs");
            Ok(mf.Contains("\"" + k553.Substring(4) + "\"") && mf.Contains("\"" + k554.Substring(4) + "\""), "CALC14: the help in the code is the new text");
            string en = System.IO.File.ReadAllLines(@"lang\en.txt").First(l => l.StartsWith("553|"));
            Eq("553|Each bar shows the percentage of time with data spent below, within or above your target range ({0}) for that hour. Time without data is excluded.",
                en, "CALC14: English 553 is the agreed text");
            foreach (var code in new[] { "en", "de", "fil", "fr", "it", "ja", "nl", "pl", "pt", "ru", "tr", "zh" })
            {
                var lines = System.IO.File.ReadAllLines(@"lang\" + code + ".txt");
                Ok(lines.Any(l => l.StartsWith("553|")) && lines.Any(l => l.StartsWith("554|")), "CALC14: " + code + " has 553 and 554");
            }

            // one hour at 100 mg/dL every minute, then one hour at 200 mg/dL every 5 minutes: 60 of 72 readings are in
            // range, but half of the time
            long from = Gl.FromDate(new DateTime(2026, 1, 1)), mid = from + 3600000L, end = mid + 3600000L;
            var v = Run(from, mid, 1, 100);
            v.AddRange(Run(mid, end, 5, 200));
            Eq(72, v.Count, "CALC14: 72 readings");
            var st = ReportCalc.Statistics(v, from, end, 70, 180, 0);
            Ok(Near(st.InRange, 50, 1e-9), "CALC14: 50 % of the time in range, not 60/72 = 83 % (got " + st.InRange + ")");
            Ok(Near(st.Avg, (60 * 100 + 12 * 200) / 72.0, 1e-9), "CALC14: the mean stays reading-based: 116.67 mg/dL");
            Ok(!st.GmiOk, "CALC14: two hours: no GMI");
            var hours = Calc.TimeByLocalHour(v, from, end, end, 70, 180, 0);
            int h0 = Gl.Local(from).Hour;
            Ok(Near(hours[h0].BandMs[2], 3600000.0, 1) && Near(hours[(h0 + 1) % 24].BandMs[3] + hours[(h0 + 1) % 24].BandMs[4], 3600000.0, 1),
                "CALC14: by hour: the first hour is all in range, the second all above");
        }
    }
}
