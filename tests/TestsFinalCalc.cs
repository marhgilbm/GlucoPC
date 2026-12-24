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
    }
}
