// Third calculation audit (handoff "Final calculation and reporting fixes", 24 December 2026): GW-CALC-16 to GW-CALC-19.
// Synthetic readings only; the zone is set per test and restored.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace GlucoPC.Tests
{
    static partial class Runner
    {
        // ------------------------------------------------------------------ GW-CALC-16: one reporting cutoff

        /// <summary>Would fail if the Statistics card counted a reading exactly at its cutoff ("now") while GMI by day for the
        /// same window did not, or took its displayed GMI from a different set of readings than its GMI eligibility.</summary>
        static void Test_Calc16_StatisticsAndGmiByDayShareOneCutoff()
        {
            var keep = Gl.Zone;
            try
            {
                Gl.Zone = EdmontonZone();
                long start = LocalMs(2026, 1, 1, 0, 0), now = LocalMs(2026, 1, 15, 0, 0);
                var v = Run(start, now, 15, 102);
                Ok(v.Count == 1344 && v.Last().Time == LocalMs(2026, 1, 14, 23, 45), "CALC16: 1,344 readings of 102 to 14 January 23:45");
                v.Add(new GlucoseValue(now, 220)); // exactly at the cutoff
                long from = Calc.StatsWindowStart(336, now, start);
                Ok(from == start, "CALC16: 336 hours before 15 January 00:00 is 1 January 00:00 (no clock change in between)");
                var day = new DateTime(2026, 1, 14);
                Ok(Calc.DayWindowStart(day) == from && Calc.DayWindowEnd(day) == now, "CALC16: GMI by day for 14 January spans the same instants");

                var st = ReportCalc.Statistics(v, from, now, 70, 180, ReportCalc.CoverageCadenceMs);
                var g = ReportCalc.GmiByDay(v, day, 1, now, ReportCalc.CoverageCadenceMs);
                Ok(st.Count == 1344, "CALC16: Statistics counts 1,344 readings, not the one at the cutoff (got " + st.Count + ")");
                Ok(Near(st.Avg, 102, 1e-9), "CALC16: Statistics mean 102 mg/dL (got " + st.Avg.ToString("0.000000", CultureInfo.InvariantCulture) + ")");
                Ok(st.GmiOk && g.Gmi[0].HasValue, "CALC16: both say the GMI may be shown");
                Ok(g.Gmi[0].HasValue && Near(st.Gmi, g.Gmi[0].Value, 1e-12) && Near(g.Mean[0], 102, 1e-9),
                    "CALC16: Statistics and GMI by day give the identical GMI for the same window");
                Ok(st.Gmi.ToString("0.0", CultureInfo.InvariantCulture) == "5.7", "CALC16: displayed GMI 5.7 % (got " + st.Gmi.ToString("0.0", CultureInfo.InvariantCulture) + ")");
                Ok(st.DaysWithData == 14 && st.DaysTotal == 14, "CALC16: 14 of 14 days, the cutoff reading adds no day (got " + st.DaysWithData + " of " + st.DaysTotal + ")");

                // the cutoff reading belongs to the next window exactly once
                var next = ReportCalc.Statistics(v, from + 3600000L, now + 3600000L, 70, 180, ReportCalc.CoverageCadenceMs);
                Ok(next.Count == 1344 - 4 + 1, "CALC16: an hour later the cutoff reading counts (1,341 got " + next.Count + ")");
                var g2 = ReportCalc.GmiByDay(v, day.AddDays(1), 1, now + 3600000L, ReportCalc.CoverageCadenceMs);
                Ok(!g2.Gmi[0].HasValue || g2.Mean[0] > 102, "CALC16: GMI by day for 15 January includes it once the clock passes it");

                // boundary instants: start - 1 ms, start, end - 1 ms, end, end + 1 ms
                long a = LocalMs(2026, 1, 10, 0, 0), b = a + 3600000L;
                var probe = new List<GlucoseValue> { new GlucoseValue(a - 1, 100), new GlucoseValue(a, 110), new GlucoseValue(b - 1, 120), new GlucoseValue(b, 130), new GlucoseValue(b + 1, 140) };
                var w1 = ReportCalc.Statistics(probe, a, b, 70, 180, ReportCalc.CoverageCadenceMs);
                var w2 = ReportCalc.Statistics(probe, b, b + 3600000L, 70, 180, ReportCalc.CoverageCadenceMs);
                Ok(w1.Count == 2 && Near(w1.Avg, 115, 1e-9), "CALC16: [start, end) holds start and end - 1 ms only (got " + w1.Count + ")");
                Ok(w2.Count == 2 && Near(w2.Avg, 135, 1e-9), "CALC16: the adjacent window starts with the reading at end (got " + w2.Count + ")");
                Ok(w1.Count + w2.Count == probe.Count(x => x.Time >= a && x.Time < b + 3600000L), "CALC16: adjacent windows count every reading exactly once");
                Ok(w1.HoursWithData == 1 && w1.HoursTotal == 1, "CALC16: hours with data use the same boundary");
            }
            finally { Gl.Zone = keep; }
        }

        // ------------------------------------------------------------------ GW-CALC-17: calendar days and overnight windows

        static void AgpDaysWithin(Calc.AgpResult r, int dates, string what)
        {
            bool ok = true;
            for (int b = 0; b < Calc.AgpResult.Bins; b++) if (r.N[b] > 0 && (r.Days[b] > dates || r.Days[b] < 1)) ok = false;
            Ok(ok, "CALC17: " + what + ": no half hour shows more days than the dates selected");
        }

        /// <summary>Would fail if the AGP showed "2 of 1 days" for one selected day (its midnight half hours borrow readings
        /// from both ends of that day), or failed to flag a half hour resting on a single overnight observation, or called
        /// two dates "fewer than 2 days".</summary>
        static void Test_Calc17_AgpSeparatesDatesFromOvernightWindows()
        {
            var keep = Gl.Zone;
            try
            {
                Gl.Zone = EdmontonZone();
                // one full day, every 15 minutes
                long d0 = LocalMs(2026, 1, 14, 0, 0), d1 = LocalMs(2026, 1, 15, 0, 0);
                var full = Calc.Agp(Run(d0, d1, 15, 110), d0, d1);
                foreach (int b in new[] { 0, 47 })
                {
                    Ok(full.Days[b] == 1 && full.Windows[b] == 2, "CALC17: one day, bin " + b + ": 1 date, 2 partial windows (got " + full.Days[b] + ", " + full.Windows[b] + ")");
                    Ok(full.Limited[b] && full.LimitNote(b) == I18n.T(Calc.AgpResult.FewDatesNote), "CALC17: one day, bin " + b + ": limited, fewer than 2 days");
                }
                Ok(full.Days[20] == 1 && full.Limited[20], "CALC17: one day, a daytime half hour: 1 day, limited");
                AgpDaysWithin(full, 1, "one day");

                // six readings 23:57 to 00:02: two dates, one overnight observation
                long n0 = LocalMs(2026, 1, 13, 23, 57);
                var night = Run(n0, n0 + 6 * Min1, 1, 120);
                var nr = Calc.Agp(night, LocalMs(2026, 1, 13, 0, 0), d1);
                foreach (int b in new[] { 0, 47 })
                {
                    Ok(nr.N[b] == 6 && nr.Days[b] == 2 && nr.Windows[b] == 1, "CALC17: one night, bin " + b + ": 2 dates, 1 window (got " + nr.Days[b] + ", " + nr.Windows[b] + ")");
                    Ok(nr.Limited[b] && nr.LimitNote(b) == I18n.T(Calc.AgpResult.OneNightNote), "CALC17: one night, bin " + b + ": limited, one overnight observation");
                    Ok(Near(nr.P[b, 2], 120, 1e-9), "CALC17: one night, bin " + b + ": percentiles unchanged");
                }
                AgpDaysWithin(nr, 2, "one night");

                // the same six readings the next night: three dates, two windows, no warning
                var two = night.Concat(Run(n0 + 86400000L, n0 + 86400000L + 6 * Min1, 1, 130)).ToList();
                var tr = Calc.Agp(two, LocalMs(2026, 1, 13, 0, 0), LocalMs(2026, 1, 16, 0, 0));
                Ok(tr.Days[0] == 3 && tr.Windows[0] == 2 && !tr.Limited[0] && tr.LimitNote(0) == "", "CALC17: two nights: 3 dates, 2 windows, not limited (got " + tr.Days[0] + ", " + tr.Windows[0] + ")");
                AgpDaysWithin(tr, 3, "two nights");

                // fewer than six readings: missing, never limited
                var five = Calc.Agp(night.Skip(1).ToList(), LocalMs(2026, 1, 13, 0, 0), d1);
                Ok(double.IsNaN(five.P[0, 2]) && !five.Limited[0] && five.LimitNote(0) == "" && five.N[0] == 5, "CALC17: five readings: missing, not limited");

                // month, year and leap-day nights; duplicated timestamps
                var mo = Calc.Agp(Night(2026, 1, 31, 120), LocalMs(2026, 1, 31, 0, 0), LocalMs(2026, 2, 2, 0, 0));
                Ok(mo.Days[0] == 2 && mo.Windows[0] == 1 && mo.Limited[0], "CALC17: 31 January to 1 February: 2 dates, 1 night");
                var yr = Calc.Agp(Night(2025, 12, 31, 120), LocalMs(2025, 12, 31, 0, 0), LocalMs(2026, 1, 2, 0, 0));
                Ok(yr.Days[47] == 2 && yr.Windows[47] == 1 && yr.Limited[47], "CALC17: 31 December to 1 January: 2 dates, 1 night");
                var lp = Calc.Agp(Night(2028, 2, 28, 120).Concat(Night(2028, 2, 29, 125)).ToList(), LocalMs(2028, 2, 28, 0, 0), LocalMs(2028, 3, 2, 0, 0));
                Ok(lp.Days[0] == 3 && lp.Windows[0] == 2 && !lp.Limited[0], "CALC17: 28 February, 29 February (leap day), 1 March: 3 dates, 2 nights");
                var dup = Calc.Agp(night.Concat(night).ToList(), LocalMs(2026, 1, 13, 0, 0), d1);
                Ok(dup.N[0] == 6 && dup.Days[0] == 2 && dup.Windows[0] == 1, "CALC17: repeated readings: 6 readings, 2 dates, 1 night");
            }
            finally { Gl.Zone = keep; }

            // the repeated autumn hour (Denver, 1 November 2026): one date, one window
            try
            {
                Gl.Zone = DenverZone();
                long f0 = Gl.FromDate(new DateTime(2026, 11, 1, 0, 30, 0));
                var r = Calc.Agp(Run(f0, f0 + 4 * 60 * Min1, 5, 110), Gl.FromDate(new DateTime(2026, 11, 1)), Gl.FromDate(new DateTime(2026, 11, 2)));
                Ok(r.N[2] == 30 && r.Days[2] == 1 && r.Windows[2] == 1 && r.Limited[2], "CALC17: the repeated hour: 30 readings, 1 date, limited");
                AgpDaysWithin(r, 1, "the repeated hour");
            }
            finally { Gl.Zone = keep; }

            // the hover, CSV and PDF use the note, and the note is translated
            string rp = System.IO.File.ReadAllText(@"src\Reports.cs");
            Ok(!rp.Contains("I18n.T(\"Limitado: datos de menos de 2 días\")") && rp.Contains("agpRes.LimitNote(b)"), "CALC17: the hover and the export take the limitation from the result");
            foreach (var key in new[] { Calc.AgpResult.FewDatesNote, Calc.AgpResult.OneNightNote })
                foreach (var f in System.IO.Directory.GetFiles("lang", "*.txt").Where(f => !f.EndsWith("keys.txt")))
                {
                    var id = System.IO.File.ReadAllLines(@"lang\keys.txt").FirstOrDefault(l => l.EndsWith("|" + key));
                    Ok(id != null && System.IO.File.ReadAllLines(f).Any(l => l.StartsWith(id.Substring(0, id.IndexOf('|') + 1))), "CALC17: \"" + key + "\" is translated in " + System.IO.Path.GetFileName(f));
                }
        }

        // ------------------------------------------------------------------ GW-CALC-18: one snapshot per PDF

        /// <summary>Would fail if a report snapshot shared reading objects or settings with the live ones, missed a reading
        /// stored before it was taken, picked up one stored after it, or silently returned part of a range it doesn't hold.</summary>
        static void Test_Calc18_ReportSnapshotIsOneConsistentCopy()
        {
            var keepZone = Gl.Zone; var keepClock = Gl.Clock;
            try
            {
                Gl.Zone = EdmontonZone();
                long now = LocalMs(2026, 2, 20, 12, 0);
                Gl.Clock = () => now;
                var day = new DateTime(2026, 2, 20);
                var store = new DataStore();
                int[] four = { 100, 101, 100, 101 };
                for (int i = 0; i < 4; i++) store.Add(new[] { new GlucoseValue(LocalMs(2026, 2, 20, 6 + i, 0), four[i]) });
                var s = new AppSettings();
                long a = Gl.FromDate(day), b = Gl.FromDate(day.AddDays(1)) - 1;

                // taken before the fifth reading: four readings, mean 100.5, whatever happens to the store afterwards
                var early = ReportSnapshot.Capture(store, s, day, day, now, new DateTime(2026, 2, 20, 12, 0, 0), CultureInfo.GetCultureInfo("en-CA"), Gl.Zone);
                store.Add(new[] { new GlucoseValue(LocalMs(2026, 2, 20, 10, 0), 300) });
                var ev = early.Range(a, b);
                Ok(ev.Count == 4 && Near(ev.Average(x => x.Mgdl), 100.5, 1e-9), "CALC18: a snapshot taken before a backfill keeps 4 readings, mean 100.5");
                Ok(store.Range(a, b).Count == 5, "CALC18: the live store has the fifth reading");
                Ok(ReportCalc.Mean(ev.Average(x => x.Mgdl), false, CultureInfo.GetCultureInfo("en-CA")) == "100", "CALC18: shown as 100 mg/dL (whole-number rounding kept)");

                // taken after it: five readings, mean 140.4
                var late = ReportSnapshot.Capture(store, s, day, day, now, new DateTime(2026, 2, 20, 12, 0, 0), CultureInfo.GetCultureInfo("en-CA"), Gl.Zone);
                var lv = late.Range(a, b);
                Ok(lv.Count == 5 && Near(lv.Average(x => x.Mgdl), 140.4, 1e-9), "CALC18: the next snapshot has 5 readings, mean 140.4");
                Ok(early.Key != late.Key && early.Key != store.Key, "CALC18: each snapshot has its own cache key");

                // copies, not the live objects; settings copied
                var live = store.Range(a, b);
                Ok(!lv.Any(x => live.Any(y => object.ReferenceEquals(x, y))), "CALC18: the snapshot's readings are copies");
                int tmax = s.TargetMax; bool mm = s.UseMmol;
                s.TargetMax = tmax + 20; s.UseMmol = !mm;
                Ok(late.Settings.TargetMax == tmax && late.Settings.UseMmol == mm && !object.ReferenceEquals(late.Settings, s), "CALC18: targets and units changed afterwards don't reach the snapshot");
                s.TargetMax = tmax; s.UseMmol = mm;
                Ok(late.Now == now && late.Today == day && late.Zone == Gl.Zone && late.Culture.Name == "en-CA", "CALC18: one as-of instant, date, zone and culture");

                // what it holds: every view's span, and nothing outside it is silently cut
                Ok(late.From <= Calc.DayWindowStart(day) - Calc.ContextMs && late.To >= Gl.FromDate(day.AddDays(2)) + Calc.ContextMs,
                    "CALC18: it holds GMI by day's 14 days and the lows and highs report's extra days, with context");
                bool threw = false;
                try { late.Range(late.From - 1, b); } catch (InvalidOperationException) { threw = true; }
                Ok(threw, "CALC18: asking for readings it doesn't hold fails instead of returning part of them");

                late.Clear();
                threw = false;
                try { late.Range(a, b); } catch (InvalidOperationException) { threw = true; }
                Ok(threw, "CALC18: a cleared snapshot holds no readings");
            }
            finally { Gl.Zone = keepZone; Gl.Clock = keepClock; }
        }

        /// <summary>Would fail if a PDF could be written after the person, the history, the report or its dates changed while the
        /// Save dialog was open or the PDF was being built.</summary>
        static void Test_Calc18_ExportStopsWhenTheReportChanged()
        {
            var one = new DataStore(); var other = new DataStore();
            var d = new DateTime(2026, 2, 20);
            var r = new ReportRequest(5, d, d.AddDays(13), one, false, d.AddDays(13));
            Ok(ReportRequest.Changed(r, new ReportRequest(5, d, d.AddDays(13), one, false, d.AddDays(13))) == null, "CALC18: the same request is unchanged");
            Ok(ReportRequest.Changed(r, new ReportRequest(5, d, d.AddDays(13), other, false, d.AddDays(13))) != null, "CALC18: another person (store): changed");
            Ok(ReportRequest.Changed(r, new ReportRequest(6, d, d.AddDays(13), one, false, d.AddDays(13))) != null, "CALC18: another report: changed");
            Ok(ReportRequest.Changed(r, new ReportRequest(5, d.AddDays(1), d.AddDays(14), one, false, d.AddDays(14))) != null, "CALC18: other dates: changed");
            Ok(ReportRequest.Changed(r, new ReportRequest(5, d, d.AddDays(13), one, true, d.AddDays(14))) != null, "CALC18: dates that follow today, after midnight: changed");
            var cleared = new ReportRequest(5, d, d.AddDays(13), one, false, d.AddDays(13));
            cleared.Generation++;
            Ok(ReportRequest.Changed(r, cleared) != null, "CALC18: the history was deleted (new generation): changed");

            // the export path: the table comes from the snapshot after the dialog; checked again before writing
            string rp = System.IO.File.ReadAllText(@"src\Reports.cs");
            int dlg = rp.IndexOf("dlg.ShowDialog(owner)", StringComparison.Ordinal), cap = rp.IndexOf("ReportSnapshot.Capture(", StringComparison.Ordinal);
            int write = rp.IndexOf("SafeExport.Write(dlg.FileName, pdf)", StringComparison.Ordinal);
            int recheck = rp.LastIndexOf("ReportRequest.Changed(req, CurrentReportRequest())", write, StringComparison.Ordinal);
            Ok(dlg > 0 && cap > dlg && recheck > cap && write > recheck, "CALC18: snapshot after the dialog; the request checked again just before writing");
            int build = rp.IndexOf("internal byte[] BuildReportPdf(", StringComparison.Ordinal);
            Ok(build > 0 && rp.IndexOf("ReportTable(ci)", build, StringComparison.Ordinal) > build, "CALC18: the table is built inside BuildReportPdf, from the snapshot");
            // every report read goes through the snapshot-aware helpers
            string mf = System.IO.File.ReadAllText(@"src\MainForm.cs");
            foreach (var fn in new[] { "void ComputeEvents()", "void ComputeStackedTables()", "List<GlucoseValue> DayRangeValues()", "string DayDataKey()" })
            {
                int i = rp.IndexOf(fn, StringComparison.Ordinal), j = rp.IndexOf("\n        }", i, StringComparison.Ordinal);
                string body = i > 0 ? rp.Substring(i, j - i) : "Engine.Store";
                Ok(!body.Contains("Engine.Store") && !body.Contains("ViewStore") && !body.Contains("Gl.Now()"), "CALC18: " + fn + " reads through the snapshot");
            }
            foreach (var fn in new[] { "void ComputeHours()", "void PaintDayCardBody(Graphics g)", "void ComputeGmi()" })
            {
                int i = mf.IndexOf(fn, StringComparison.Ordinal), j = mf.IndexOf("\n        }", i, StringComparison.Ordinal);
                string body = i > 0 ? mf.Substring(i, j - i) : "Engine.Store";
                Ok(!body.Contains("Engine.Store") && !body.Contains("ViewStore") && !body.Contains("Gl.Now()") && !body.Contains("DateTime.Today"), "CALC18: " + fn + " reads through the snapshot");
            }
        }


        // ------------------------------------------------------------------ GW-CALC-19: exact graph averages

        static ChartMap ChartOf(List<GlucoseValue> v, long from, long to, int width)
        {
            var map = new ChartMap();
            using (var bmp = new System.Drawing.Bitmap(width + 20, 200))
            using (var g = System.Drawing.Graphics.FromImage(bmp))
            using (var f = new System.Drawing.Font("Segoe UI", 8f))
                Draw.Chart(g, new System.Drawing.RectangleF(0, 0, width, 180), v, from, to, new AppSettings(), false, f, System.Drawing.Color.Gray, System.Drawing.Color.Gray, map);
            return map;
        }

        /// <summary>Would fail if a long graph rounded its averaged points to whole mg/dL before converting them (a bucket of
        /// 100 and 101 mg/dL shown as 5.5 mmol/L instead of 5.6), lost their lowest and highest values, or misaligned them.</summary>
        static void Test_Calc19_GraphAveragesKeepTheirPrecision()
        {
            var keepCul = System.Threading.Thread.CurrentThread.CurrentCulture;
            try
            {
                System.Threading.Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("en-CA");
                long from = 1767250800000L; // a fixed instant; the graph works in real time
                // 300 px wide: about 100 points; 400 one-minute readings alternating 100 and 101 -> 4 per point
                var v = new List<GlucoseValue>();
                for (int i = 0; i < 400; i++) v.Add(new GlucoseValue(from + i * Min1, i % 2 == 0 ? 100 : 101));
                var m = ChartOf(v, from, from + 400 * Min1, 300);
                Ok(m.Means != null && m.Lo != null && m.Means.Count == m.Points.Count && m.Lo.Count == m.Points.Count, "CALC19: the long graph averaged its readings, exact means kept beside every point");
                if (m.Means != null && m.Means.Count > 0)
                {
                    Ok(Near(m.Means[0], 100.5, 1e-12), "CALC19: the first point's exact mean is 100.5 (got " + m.Means[0] + ")");
                    Ok(m.Lo[0].Mgdl == 100 && m.Hi[0].Mgdl == 101, "CALC19: its lowest 100 and highest 101");
                    Ok(m.ValueText(0, true) == "5.6", "CALC19: the hover in mmol/L reads 5.6 (got " + m.ValueText(0, true) + ")");
                    Ok(m.ValueText(0, false) == Gl.FmtAvg(100.5, false), "CALC19: the hover in mg/dL keeps the existing rounding (" + m.ValueText(0, false) + ")");
                    Ok(Near(m.YD(m.Means[0]), m.Bottom - (100.5 - m.YMin) / (double)(m.YMax - m.YMin) * (m.Bottom - m.Top), 1e-3), "CALC19: the point sits at 100.5 on the graph");
                    Ok(m.Points[0].Time >= from && m.Points[m.Points.Count - 1].Time < from + 400 * Min1, "CALC19: the first and last points map inside the range");
                    System.Threading.Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
                    Ok(m.ValueText(0, true) == "5,6", "CALC19: with a decimal comma: 5,6 (got " + m.ValueText(0, true) + ")");
                    System.Threading.Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("en-CA");
                }

                // uneven buckets, a gap and a one-reading bucket: every point keeps its own exact mean
                var u = new List<GlucoseValue>();
                for (int i = 0; i < 250; i++) u.Add(new GlucoseValue(from + i * Min1, 100 + i % 3));
                u.Add(new GlucoseValue(from + 600 * Min1, 133)); // alone after a long gap
                for (int i = 0; i < 150; i++) u.Add(new GlucoseValue(from + (700 + i) * Min1, 140 + i % 2));
                var um = ChartOf(u, from, from + 853 * Min1, 300);
                bool exact = um.Means != null;
                if (exact)
                    for (int k = 0; k < um.Points.Count; k++)
                    {
                        var inBucket = u.Where(x => x.Mgdl >= um.Lo[k].Mgdl && x.Mgdl <= um.Hi[k].Mgdl).ToList();
                        if (um.Means[k] < um.Lo[k].Mgdl || um.Means[k] > um.Hi[k].Mgdl || Math.Abs(um.Points[k].Mgdl - um.Means[k]) > 0.5 + 1e-9) exact = false;
                    }
                Ok(exact, "CALC19: uneven buckets: every exact mean lies between its lowest and highest, and the rounded value is within 0.5");
                Ok(um.Means != null && um.Means.Any(x => Near(x, 133, 1e-12)), "CALC19: a point made of one reading keeps it exactly (133)");

                // short graphs are not averaged: no means, the raw values are shown as before
                var raw = ChartOf(v.Take(150).ToList(), from, from + 150 * Min1, 300);
                Ok(raw.Means == null && raw.Lo == null && raw.ValueText(1, true) == Gl.Fmt(101, true), "CALC19: a short graph shows its raw readings, unchanged");
                // the same readings raw or averaged: equal values stay equal
                var flat = new List<GlucoseValue>();
                for (int i = 0; i < 400; i++) flat.Add(new GlucoseValue(from + i * Min1, 120));
                var fm = ChartOf(flat, from, from + 400 * Min1, 300);
                Ok(fm.Means != null && fm.Means.All(x => Near(x, 120, 1e-12)) && fm.ValueText(0, true) == Gl.Fmt(120, true), "CALC19: identical readings show the same value averaged or raw");

                // a year of five-minute readings stays quick
                var year = new List<GlucoseValue>(105200);
                for (long t = from; t < from + 365L * 86400000L; t += 5 * Min1) year.Add(new GlucoseValue(t, 80 + (int)((t / Min1) % 120)));
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var ym = ChartOf(year, from, from + 365L * 86400000L, 1000);
                sw.Stop();
                Ok(ym.Means != null && ym.Means.Count == ym.Points.Count && sw.ElapsedMilliseconds < 3000, "CALC19: a year of readings (" + year.Count + ") draws in " + sw.ElapsedMilliseconds + " ms");
            }
            finally { System.Threading.Thread.CurrentThread.CurrentCulture = keepCul; }

            string mf = System.IO.File.ReadAllText(@"src\MainForm.cs");
            Ok(mf.Contains("string val = m.ValueText(i, S.UseMmol)"), "CALC19: the hover takes its value from the graph's exact mean");
        }


        // ------------------------------------------------------------------ cross-report: Statistics and GMI by day agree

        /// <summary>Would fail if Statistics and GMI by day gave a different GMI, mean or eligibility for the same 14-day window,
        /// including a window across a clock change (Denver, 1 November 2026) and with a reading exactly at each cutoff.</summary>
        static void Test_CalcFinal_StatisticsMatchesGmiByDay()
        {
            var keep = Gl.Zone;
            try
            {
                foreach (var zone in new[] { EdmontonZone(), DenverZone() })
                {
                    Gl.Zone = zone;
                    foreach (var end in new[] { new DateTime(2026, 1, 15), new DateTime(2026, 11, 2), new DateTime(2026, 3, 16) })
                    {
                        var day = end.AddDays(-1);
                        long from = Calc.DayWindowStart(day), now = Calc.DayWindowEnd(day);
                        var v = new List<GlucoseValue>();
                        int k = 0;
                        for (long t = from; t < now; t += 15 * Min1, k++) v.Add(new GlucoseValue(t, 90 + (k * 37) % 120));
                        v.Add(new GlucoseValue(now, 333)); // at the cutoff: belongs to the next window
                        var st = ReportCalc.Statistics(v, from, now, 70, 180, ReportCalc.CoverageCadenceMs);
                        var g = ReportCalc.GmiByDay(v, day, 1, now, ReportCalc.CoverageCadenceMs);
                        string w = zone.Id + " to " + end.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                        Ok(st.GmiOk == g.Gmi[0].HasValue && g.Gmi[0].HasValue, "CROSS16: " + w + ": both say the GMI may be shown");
                        Ok(g.Gmi[0].HasValue && Near(st.Gmi, g.Gmi[0].Value, 1e-12) && Near(st.Avg, g.Mean[0], 1e-9), "CROSS16: " + w + ": identical GMI and mean");
                        Ok(st.Count == k, "CROSS16: " + w + ": " + k + " readings, the cutoff reading excluded (got " + st.Count + ")");
                    }
                }
            }
            finally { Gl.Zone = keep; }
        }



        // ------------------------------------------------------------------ GW-CALC-06: Medtrum confirmation required (owner decision 2026-12-24)

        /// <summary>Would fail if a new or switched Medtrum connection that wasn't confirmed still had its values accepted,
        /// if an existing unchecked connection stopped working, or if an unknown stored unit were read as mmol/L.</summary>
        static void Test_Calc06_MedtrumConfirmationRequired()
        {
            Eq("pending", MedtrumSource.Pending, "MEDCONF: the not-confirmed marker");
            Eq(90, MedtrumSource.ToMgdl(5, ""), "MEDCONF: an existing unchecked connection still reads 5 as mmol/L (90 mg/dL)");
            Ok(!Gl.Valid(MedtrumSource.ToMgdl(5, MedtrumSource.Pending)), "MEDCONF: not confirmed: no value is accepted");
            Ok(!Gl.Valid(MedtrumSource.ToMgdl(5.9, "something else")), "MEDCONF: an unknown stored unit is treated as not confirmed");
            Eq(106, MedtrumSource.ToMgdl(106, "mgdl"), "MEDCONF: confirmed mg/dL still works");
            Eq(106, MedtrumSource.ToMgdl(5.9, "mmol"), "MEDCONF: confirmed mmol/L still works");

            var m = new MedtrumSource();
            var r = MedParse(m, "5.9", MedtrumSource.Pending);
            Ok(r == null && m.UnitUnconfirmed && !m.UnitMismatch && !string.IsNullOrEmpty(m.LastError),
                "MEDCONF: a not-confirmed connection shows no reading and reports that the unit must be confirmed");
            r = MedParse(m, "5.9", "");
            Ok(r != null && r.Mgdl == 106 && !m.UnitUnconfirmed, "MEDCONF: an existing unchecked connection keeps working");
            r = MedParse(m, "5.9", "mmol");
            Ok(r != null && !m.UnitUnconfirmed, "MEDCONF: confirming clears the flag");
            var rows = Json.Arr(JsonOf("{\"data\":[[0,1767225600,0,106],[0,1767225900,0,5.9]]}"), "data");
            Eq(0, MedtrumSource.ParseGraph(rows, 0, MedtrumSource.Pending).Count, "MEDCONF: no history is stored while not confirmed");

            Ok(MedtrumSource.NeedsConfirm(true, "", ""), "MEDCONF: a new connection is checked");
            Ok(MedtrumSource.NeedsConfirm(true, "mmol", "mmol"), "MEDCONF: a switched account is checked again even with a unit already set");
            Ok(!MedtrumSource.NeedsConfirm(true, "", "mgdl"), "MEDCONF: a unit the user chose by hand in this edit counts as confirmed");
            Ok(MedtrumSource.NeedsConfirm(true, "mgdl", MedtrumSource.Pending), "MEDCONF: choosing 'not confirmed' by hand doesn't skip the check");
            Ok(!MedtrumSource.NeedsConfirm(false, "", ""), "MEDCONF: a password or option change on the same account asks nothing");

            string pg = System.IO.File.ReadAllText(@"src\Pages.cs");
            Ok(pg.Contains("draft.MedUnit = u ?? MedtrumSource.Pending;") && pg.Contains("dd.MedUnit = u ?? MedtrumSource.Pending;"),
                "MEDCONF: a declined or failed check saves the connection as not confirmed (main and other people)");
            Ok(pg.Contains("MedtrumSource.NeedsConfirm("), "MEDCONF: the Data source and People pages use the same rule");
            Ok(pg.Contains("var unset = cur == \"\" ? new UiItem(\"\", I18n.T(\"Sin comprobar (se leen en mmol/L)\")) : new UiItem(MedtrumSource.Pending,"), "MEDCONF: 'read as mmol/L' is offered only to an existing unchecked connection");
            string en = System.IO.File.ReadAllText(@"src\Engine.cs");
            Ok(en.Contains("UnitUnconfirmed = so.UnitUnconfirmed;") && en.Contains("so.UnitUnconfirmed = false;"), "MEDCONF: the engine passes the flag on and resets it each poll");
            string mf = System.IO.File.ReadAllText(@"src\MainForm.cs");
            Ok(mf.Contains("Engine.UnitUnconfirmed") && mf.Contains("S.MedLegacyAsked = true;"), "MEDCONF: the user is asked to confirm; existing connections are asked once");
            Ok(!new AppSettings().MedLegacyAsked, "MEDCONF: the one-time question has not been asked on a fresh settings file");
            string was = I18n.Lang;
            try
            {
            foreach (var k in new[] { "Sin confirmar (no se muestran lecturas)",
                "Medtrum: confirma la unidad de esta conexión para ver sus lecturas.",
                "Las lecturas de esta conexión de Medtrum no se muestran hasta que confirmes la unidad.\n\n¿Comprobarla ahora con tu app de Medtrum?",
                "Las lecturas de Medtrum de {0} no se muestran hasta que confirmes la unidad en Personas.",
                "GlucoWin ahora pide confirmar la unidad de Medtrum. Tu conexión sigue leyendo los valores en mmol/L mientras no la confirmes.\n\n¿Comprobarla ahora con tu app de Medtrum?",
                "GlucoWin ahora pide confirmar la unidad de Medtrum. Las conexiones de {0} siguen leyendo los valores en mmol/L mientras no la confirmes en Personas." })
                foreach (var lang in new[] { "en", "de", "fil", "fr", "it", "ja", "nl", "pl", "pt", "ru", "tr", "zh" })
                {
                    I18n.Init(lang);
                    Ok(I18n.T(k) != k, "MEDCONF: translated (" + lang + "): " + k.Substring(0, 30));
                }
            }
            finally { I18n.Init(was); }
        }

    }
}
