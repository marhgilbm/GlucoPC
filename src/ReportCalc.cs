using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace GlucoPC
{
    /// <summary>GW-CALC-10: what a coverage figure rests on. Verified: a sampling interval known for that stored stream.
    /// Estimated: the interval was judged from the spacing of the stored readings, so regular gaps can make coverage look
    /// higher than it was. None: no reading stands for any time in the window.</summary>
    enum CoverageBasis { None, Estimated, Verified }

    /// <summary>The one path from stored readings to the figures of the Statistics card, GMI by day and the stacked reports,
    /// shared by the screen, the hover texts and the CSV export, so they can't disagree (GW-CALC-10). Pure functions: the
    /// caller passes the readings, "now", the targets and the interval.</summary>
    static class ReportCalc
    {
        /// <summary>The sampling interval GlucoWin can vouch for in a stored history: none, so 0 (estimate it from the
        /// spacing of the readings, and say so). No source documents the interval of the history it returns: sensors,
        /// follower services, polling and backfills each have their own rhythm, and one history can mix them (live
        /// values every minute between history points every 15 minutes, for example). The stored history keeps no record
        /// of which source or interval each stretch came from. A verified interval would need that per-stretch record and
        /// provider evidence for it; until then nothing is passed as verified. Part of every report cache key.</summary>
        public const long CoverageCadenceMs = 0;

        public static CoverageBasis BasisOf(bool estimated, long coveredMs)
        {
            return coveredMs <= 0 ? CoverageBasis.None : estimated ? CoverageBasis.Estimated : CoverageBasis.Verified;
        }

        /// <summary>The machine-readable word for the CSV export (never translated).</summary>
        public static string Tag(CoverageBasis b)
        {
            return b == CoverageBasis.Verified ? "verified" : b == CoverageBasis.Estimated ? "estimated" : "none";
        }

        /// <summary>The hover text for a coverage figure: "Coverage: 92 %" for a verified interval, "Estimated coverage:
        /// 92 %" otherwise.</summary>
        public static string CoverageLabel(double fraction, CoverageBasis b)
        {
            string pct = (fraction * 100).ToString("0") + " %";
            return b == CoverageBasis.Verified ? I18n.T("Cobertura: {0}", pct) : I18n.T("Cobertura estimada: {0}", pct);
        }

        // ------------------------------------------------------------------ Statistics card

        /// <summary>The Statistics card over [from, now): mean, SD, CV, the reading count and the GMI from one set of readings, the
        /// window's (each timestamp once; a reading exactly at now belongs to the next window, GW-CALC-16), band shares of covered
        /// time, and the GMI rule shared with GMI by day. <paramref
        /// name="ctx"/> includes the readings from Calc.ContextMs before the window.</summary>
        public static Stats Statistics(IEnumerable<GlucoseValue> ctx, long from, long now, int min, int max, long cadenceMs)
        {
            var clean = Calc.Clean(ctx);
            var vals = clean.Where(x => x.Time >= from && x.Time < now).ToList();
            var st = Stats.Compute(vals, min, max);
            st.ApplyTime(Calc.TimeInBands(clean, from, now, now, min, max, cadenceMs));
            // the GMI shown and whether it may be shown come from the same rule and readings as GMI by day (Calc.Gmi counts
            // [from, now) too, so its readings are exactly vals)
            var g = Calc.Gmi(clean, from, now, now, cadenceMs);
            st.GmiOk = g.Ok;
            if (g.Samples > 0) st.Gmi = g.Gmi;
            // how many days of the period have readings ("80 of 90 days"): 24-hour blocks back from now, so a 90-day period is
            // 90 days rather than 91 calendar dates; a partial block (the "All" range from a first day's midnight) counts
            st.DaysWithData = Blocks(vals, from, now, 86400000L, out st.DaysTotal);
            st.HoursWithData = Blocks(vals, from, now, 3600000L, out st.HoursTotal); // "3 of 24 h" for short periods
            return st;
        }

        /// <summary>How many blocks of the period (block k: [now - (k+1) blocks, now - k blocks)) hold at least one of the window's
        /// readings; total = the blocks in the period, a partial one included.</summary>
        static int Blocks(List<GlucoseValue> vals, long from, long now, long blockMs, out int total)
        {
            total = now > from ? (int)((now - from + blockMs - 1) / blockMs) : 0;
            var hit = new HashSet<long>();
            foreach (var x in vals) { if (x.Time >= now) continue; long k = (now - x.Time - 1) / blockMs; if (k >= 0 && k < total) hit.Add(k); }
            return hit.Count;
        }

        /// <summary>"80 of 90 days": days with readings first, then days in the period, in the given (translated) format.</summary>
        public static string DaysText(int withData, int total, string format)
        {
            return string.Format(CultureInfo.CurrentCulture, format, withData, total);
        }

        // ------------------------------------------------------------------ GMI by day

        public class GmiDays
        {
            /// <summary>Per day of the range: the GMI when the day's 14-day window qualifies (else null), the mean of that
            /// window in mg/dL, the share of it readings cover, whether it runs past now, and what the coverage rests on.</summary>
            public double?[] Gmi;
            public double[] Mean, Coverage;
            public bool[] Partial;
            public CoverageBasis[] Basis;
        }

        /// <summary>Each day of <paramref name="days"/> from <paramref name="first"/>: Calc.Gmi over its own 14 calendar
        /// days (GW-CALC-04/05). <paramref name="all"/> holds the readings from Calc.ContextMs before the first window to
        /// Calc.ContextMs after the last.</summary>
        public static GmiDays GmiByDay(List<GlucoseValue> all, DateTime first, int days, long now, long cadenceMs)
        {
            var sorted = Sorted(all);
            var d = new GmiDays { Gmi = new double?[days], Mean = new double[days], Coverage = new double[days], Partial = new bool[days], Basis = new CoverageBasis[days] };
            for (int k = 0; k < days; k++)
            {
                DateTime day = first.Date.AddDays(k);
                long from = Calc.DayWindowStart(day), to = Calc.DayWindowEnd(day);
                var r = Calc.Gmi(Between(sorted, from - Calc.ContextMs, to + Calc.ContextMs), from, to, now, cadenceMs);
                d.Coverage[k] = r.Coverage;
                d.Partial[k] = r.Partial;
                d.Basis[k] = BasisOf(r.Estimated, r.CoveredMs);
                if (r.Ok) { d.Mean[k] = r.Mean; d.Gmi[k] = r.Gmi; }
            }
            return d;
        }

        /// <summary>The GMI by day export: every day of the range, with the coverage of its 14 days and what that rests on;
        /// a day without enough data says so, and today is marked as partial.</summary>
        public static List<string[]> GmiRows(GmiDays d, DateTime first, bool mmol, CultureInfo ci)
        {
            var inv = CultureInfo.InvariantCulture;
            string u = " (" + Gl.Unit(mmol) + ")";
            var t = new List<string[]> { new[] { I18n.T("Fecha"), "GMI (%)", "GMI (mmol/mol)", I18n.T("Media de 14 días") + u, I18n.T("Cobertura (%)"),
                I18n.T("Base de la cobertura"), I18n.T("Nota") } };
            for (int k = 0; k < d.Gmi.Length; k++)
            {
                string day = first.Date.AddDays(k).ToString("yyyy-MM-dd", inv);
                string cov = Pct(d.Coverage[k] * 100, ci), basis = Tag(d.Basis[k]), note = d.Partial[k] ? I18n.T("(hoy, parcial)") : "";
                if (d.Gmi[k].HasValue)
                    t.Add(new[] { day, Pct(d.Gmi[k].Value, ci), Math.Round((d.Gmi[k].Value - 2.15) * 10.929).ToString(inv), Mean(d.Mean[k], mmol, ci), cov, basis, note });
                else
                    t.Add(new[] { day, "", "", "", cov, basis, (I18n.T("Datos insuficientes") + " " + note).Trim() });
            }
            return t;
        }

        // ------------------------------------------------------------------ In range by hour, By day of the week

        /// <summary>The stacked reports' export: shares of covered time per slot, the slot's mean (meanMg null: no mean
        /// column), the exact number of readings, the slot's coverage and what it rests on. Slots without covered time
        /// are left out.</summary>
        public static List<string[]> StackedRows(string firstHeader, Calc.TimeBands[] slots, Func<int, string> label, Func<int, double> meanMg, bool mmol, CultureInfo ci)
        {
            var inv = CultureInfo.InvariantCulture;
            string u = " (" + Gl.Unit(mmol) + ")";
            var head = new List<string> { firstHeader, I18n.T("Bajo") + " (%)", I18n.T("En rango") + " (%)", I18n.T("Alto") + " (%)" };
            if (meanMg != null) head.Add(I18n.T("Media") + u);
            head.Add(I18n.T("Lecturas"));
            head.Add(I18n.T("Cobertura (%)"));
            head.Add(I18n.T("Base de la cobertura"));
            var t = new List<string[]> { head.ToArray() };
            for (int k = 0; k < slots.Length; k++)
            {
                var b = slots[k];
                double tot = b.CoveredMs;
                if (tot == 0) continue;
                var row = new List<string> { label(k), Pct((b.BandMs[0] + b.BandMs[1]) * 100.0 / tot, ci), Pct(b.BandMs[2] * 100.0 / tot, ci), Pct((b.BandMs[3] + b.BandMs[4]) * 100.0 / tot, ci) };
                if (meanMg != null) row.Add(Mean(meanMg(k), mmol, ci));
                row.Add(b.Samples.ToString(inv));
                row.Add(Pct(b.WindowMs > 0 ? b.CoveredMs * 100.0 / b.WindowMs : 0, ci));
                row.Add(Tag(BasisOf(b.Estimated, b.CoveredMs)));
                t.Add(row.ToArray());
            }
            return t;
        }

        // ------------------------------------------------------------------ formatting and CSV

        /// <summary>A mean or other aggregate in the unit shown: mmol/L to one decimal from the unrounded value, mg/dL as a
        /// whole number; "" when there is none (NaN).</summary>
        public static string Mean(double mg, bool mmol, CultureInfo ci)
        {
            if (double.IsNaN(mg)) return "";
            return mmol ? (mg / Gl.Factor).ToString("0.0", ci) : Math.Round(mg).ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>A percentage to one decimal, with the culture's decimal mark.</summary>
        public static string Pct(double p, CultureInfo ci) { return p.ToString("0.0", ci); }

        /// <summary>The CSV text of a table: the region's list separator (another one when it equals the decimal mark),
        /// every cell quoted as needed and kept from running as a formula.</summary>
        public static string Csv(List<string[]> table, CultureInfo ci)
        {
            string sep = ci.TextInfo.ListSeparator;
            if (string.IsNullOrEmpty(sep) || sep == ci.NumberFormat.NumberDecimalSeparator) sep = sep == "," || string.IsNullOrEmpty(sep) ? ";" : ",";
            var sb = new System.Text.StringBuilder();
            foreach (var row in table) sb.Append(string.Join(sep, row.Select(s => Safe.CsvCell(s, ci, sep)))).Append("\r\n");
            return sb.ToString();
        }

        // ------------------------------------------------------------------ helpers

        static List<GlucoseValue> Sorted(List<GlucoseValue> v)
        {
            if (v == null) return new List<GlucoseValue>();
            for (int i = 1; i < v.Count; i++) if (v[i] == null || v[i - 1] == null || v[i].Time < v[i - 1].Time) return v.Where(x => x != null).OrderBy(x => x.Time).ToList();
            return v;
        }

        /// <summary>The readings of a time-ordered list with a &lt;= Time &lt;= b, found by binary search.</summary>
        public static List<GlucoseValue> Between(List<GlucoseValue> v, long a, long b)
        {
            int lo = 0, hi = v.Count;
            while (lo < hi) { int m = (lo + hi) / 2; if (v[m].Time < a) lo = m + 1; else hi = m; }
            int start = lo;
            hi = v.Count;
            while (lo < hi) { int m = (lo + hi) / 2; if (v[m].Time <= b) lo = m + 1; else hi = m; }
            return v.GetRange(start, Math.Max(0, lo - start));
        }
    }
}
