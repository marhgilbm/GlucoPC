using System;
using System.Collections.Generic;
using System.Linq;

namespace GlucoPC
{
    /// <summary>Report calculations shared by the cards, charts, tooltips and CSV exports (GW-CALC-01 ... 09). Pure
    /// functions over readings: no settings, no drawing, no clock of their own (the caller passes "now").</summary>
    static class Calc
    {
        public const long MinuteMs = 60000L;
        /// <summary>The longest spacing treated as a source's normal rhythm (LibreLinkUp history: 15 minutes).</summary>
        public const long MaxCadenceMs = 15 * MinuteMs;
        /// <summary>The rhythm assumed for a reading with no nearby readings to judge from (the usual CGM rhythm).</summary>
        public const long DefaultCadenceMs = 5 * MinuteMs;
        const int CadenceNeighbours = 6;
        /// <summary>Shortest low or high episode that counts (unchanged from earlier versions).</summary>
        public const long EpisodeMinMs = 15 * MinuteMs;

        /// <summary>The stretch of time one reading stands for: [Start, End).</summary>
        public struct Span { public long Start, End; public int Mg; }

        /// <summary>Valid readings in time order, one per timestamp (the first one kept), so repeated or out-of-order
        /// input is counted once.</summary>
        public static List<GlucoseValue> Clean(IEnumerable<GlucoseValue> v)
        {
            var sorted = (v ?? Enumerable.Empty<GlucoseValue>()).Where(x => x != null && Gl.Valid(x.Mgdl) && Gl.ValidTime(x.Time))
                .OrderBy(x => x.Time).ToList(); // a stable sort: the first of equal times stays first
            var o = new List<GlucoseValue>(sorted.Count);
            foreach (var x in sorted) if (o.Count == 0 || o[o.Count - 1].Time != x.Time) o.Add(x);
            return o;
        }

        /// <summary>The rhythm around reading i: the median of up to 12 nearby spacings of at most MaxCadenceMs (longer
        /// spacings are gaps, not rhythm); DefaultCadenceMs when there are none.</summary>
        public static long LocalCadence(List<GlucoseValue> v, int i)
        {
            var d = new List<long>(2 * CadenceNeighbours);
            for (int k = i - CadenceNeighbours; k < i + CadenceNeighbours; k++)
            {
                if (k < 0 || k + 1 >= v.Count) continue;
                long g = v[k + 1].Time - v[k].Time;
                if (g > 0 && g <= MaxCadenceMs) d.Add(g);
            }
            if (d.Count == 0) return DefaultCadenceMs;
            d.Sort();
            int n = d.Count;
            return n % 2 == 1 ? d[n / 2] : (d[n / 2 - 1] + d[n / 2]) / 2;
        }

        /// <summary>The time each reading stands for (GW-CALC-01/03). A reading covers the time up to the next reading when
        /// that comes within twice the rhythm (at most one missed reading); otherwise only one rhythm after it, and the rest
        /// is unknown time. Never past <paramref name="end"/> (the report end or now). <paramref name="clean"/> comes from
        /// Clean. cadenceMs &gt; 0: a rhythm known for the source; 0: judged from the nearby readings.</summary>
        public static List<Span> Intervals(List<GlucoseValue> clean, long end, long cadenceMs)
        {
            var o = new List<Span>(clean.Count);
            for (int i = 0; i < clean.Count; i++)
            {
                long t = clean[i].Time;
                if (t >= end) break;
                long cad = cadenceMs > 0 ? cadenceMs : LocalCadence(clean, i);
                long e = t + cad;
                if (i + 1 < clean.Count)
                {
                    long next = clean[i + 1].Time;
                    e = next - t <= 2 * cad ? next : Math.Min(e, next);
                }
                if (e > end) e = end;
                if (e > t) o.Add(new Span { Start = t, End = e, Mg = clean[i].Mgdl });
            }
            return o;
        }

        // ------------------------------------------------------------------ GW-CALC-03/05: time, not sample counts

        /// <summary>Time spent in each band over a window. Times are real elapsed milliseconds (UTC), so a clock change
        /// neither adds nor removes time. Samples: readings inside [from, end); a reading exactly at the end may close the
        /// last span but is not one of the window's samples.</summary>
        public class TimeBands
        {
            /// <summary>Time in each band, very low first (index = Stats.Band + 2); all zero when the targets are invalid.</summary>
            public long[] BandMs = new long[5];
            public long CoveredMs, WindowMs;
            public int Samples;
            public bool TargetsOk;
            /// <summary>GW-CALC-10: the time each reading stands for was judged from the spacing of the stored readings (no
            /// verified interval was given), so CoveredMs and the shares are estimates.</summary>
            public bool Estimated;
            /// <summary>Time in the window with no reading to stand for it.</summary>
            public long UnknownMs { get { return Math.Max(0, WindowMs - CoveredMs); } }
            /// <summary>Share of the covered time in a band (-2 ... 2), in %; NaN with no covered time or invalid targets.</summary>
            public double Pct(int band)
            {
                return TargetsOk && CoveredMs > 0 ? BandMs[band + 2] * 100.0 / CoveredMs : double.NaN;
            }
        }

        /// <summary>Readings around a window that can change its result: a reading up to 2 rhythms before the start can stand
        /// for time inside it, one after the end can close the last span, and the rhythm of a reading is judged from up to 6
        /// neighbours on each side. With this much context on both sides, a window gives exactly the same spans whether it
        /// is computed alone (Statistics) or inside a longer range (GMI by day). Callers fetch this much around a window.</summary>
        public const long ContextMs = (2 + CadenceNeighbours) * MaxCadenceMs;

        static List<GlucoseValue> ForWindow(IEnumerable<GlucoseValue> v, long from, long end, long now)
        {
            long last = Math.Min(end + ContextMs, now);
            return Clean((v ?? Enumerable.Empty<GlucoseValue>()).Where(x => x != null && x.Time >= from - ContextMs && x.Time <= last));
        }

        /// <summary>Covered time per band over [from, min(to, now)) (GW-CALC-03).</summary>
        public static TimeBands TimeInBands(IEnumerable<GlucoseValue> v, long from, long to, long now, int min, int max, long cadenceMs)
        {
            return Slice(v, from, to, now, min, max, cadenceMs, 1, t => 0, t => long.MaxValue)[0];
        }

        /// <summary>Like TimeInBands, split by local hour of day (0-23): each span is cut where the local hour changes, so a
        /// repeated hour at a clock change gets both of its real hours, and a skipped one none.</summary>
        public static TimeBands[] TimeByLocalHour(IEnumerable<GlucoseValue> v, long from, long to, long now, int min, int max, long cadenceMs)
        {
            return Slice(v, from, to, now, min, max, cadenceMs, 24, t => Gl.Local(t).Hour, NextLocalHour);
        }

        /// <summary>Like TimeInBands, one per local day from <paramref name="first"/> (spans cut at local midnight).</summary>
        public static TimeBands[] TimeByLocalDay(IEnumerable<GlucoseValue> v, DateTime first, int days, long now, int min, int max, long cadenceMs)
        {
            DateTime d0 = first.Date;
            long from = Gl.FromDate(d0), to = Gl.FromDate(d0.AddDays(days));
            return Slice(v, from, to, now, min, max, cadenceMs, days, t => (int)(Gl.Local(t).Date - d0).TotalDays, NextLocalMidnight);
        }

        /// <summary>Like TimeInBands, one per day of the week (index = (int)DayOfWeek), spans cut at local midnight.</summary>
        public static TimeBands[] TimeByWeekday(IEnumerable<GlucoseValue> v, long from, long to, long now, int min, int max, long cadenceMs)
        {
            return Slice(v, from, to, now, min, max, cadenceMs, 7, t => (int)Gl.Local(t).DayOfWeek, NextLocalMidnight);
        }

        /// <summary>Local wall-clock offset at instant t, in milliseconds.</summary>
        static long OffsetAt(long t)
        {
            return (Gl.Local(t) - DateTimeOffset.FromUnixTimeMilliseconds(t).UtcDateTime).Ticks / TimeSpan.TicksPerMillisecond;
        }

        /// <summary>The first instant after t where the local hour changes; a clock change is such an instant.</summary>
        public static long NextLocalHour(long t)
        {
            long off = OffsetAt(t), hour = 3600000L;
            long local = t + off;
            long b = (local - Mod(local, hour)) + hour - off;
            if (OffsetAt(b) == off && OffsetAt(b - 1) == off) return b;
            // the offset changes before b: find the first minute with the new offset (clock changes fall on whole minutes)
            long lo = t / MinuteMs, hi = b / MinuteMs + 1;
            while (lo + 1 < hi) { long mid = (lo + hi) / 2; if (OffsetAt(mid * MinuteMs) == off) lo = mid; else hi = mid; }
            long c = hi * MinuteMs;
            return c > t ? Math.Min(c, b) : b;
        }

        static long Mod(long a, long m) { long r = a % m; return r < 0 ? r + m : r; }

        /// <summary>The next local midnight after t (real instant; a day can be 23 or 25 hours long).</summary>
        public static long NextLocalMidnight(long t)
        {
            long b = Gl.FromDate(Gl.Local(t).Date.AddDays(1));
            return b > t ? b : t + 3600000L;
        }

        /// <summary>Time per band over [from, min(to, now)), split into n slots: key(t) is the slot of instant t (outside
        /// 0..n-1 = ignored) and next(t) the instant after t where the slot can change.</summary>
        static TimeBands[] Slice(IEnumerable<GlucoseValue> v, long from, long to, long now, int min, int max, long cadenceMs,
            int n, Func<long, int> key, Func<long, long> next)
        {
            var r = new TimeBands[n];
            bool ok = Stats.TargetsValid(min, max);
            for (int i = 0; i < n; i++) r[i] = new TimeBands { TargetsOk = ok, Estimated = cadenceMs <= 0 };
            long end = Math.Min(to, now);
            if (end <= from) return r;
            // the window itself, slot by slot
            for (long c = from; c < end; )
            {
                long e = Math.Min(end, next(c));
                int k = key(c);
                if (k >= 0 && k < n) r[k].WindowMs += e - c;
                c = e;
            }
            var clean = ForWindow(v, from, end, now);
            foreach (var x in clean)
                if (x.Time >= from && x.Time < end) { int k = key(x.Time); if (k >= 0 && k < n) r[k].Samples++; }
            int band = 0;
            foreach (var s in Intervals(clean, end, cadenceMs))
            {
                long a = Math.Max(s.Start, from), b = Math.Min(s.End, end);
                if (ok) band = Stats.Band(s.Mg, min, max) + 2;
                while (a < b)
                {
                    long e = Math.Min(b, next(a));
                    int k = key(a);
                    if (k >= 0 && k < n)
                    {
                        r[k].CoveredMs += e - a;
                        if (ok) r[k].BandMs[band] += e - a;
                    }
                    a = e;
                }
            }
            return r;
        }

        // ------------------------------------------------------------------ GW-CALC-04: one GMI rule

        /// <summary>The GMI of a window and whether it may be shown. Ok needs readings, a window of at least 14 calendar
        /// days (Stats.GmiMinDays; for a window ending today, 13 full days plus today so far) and readings standing for at
        /// least 70 % of the window's real elapsed time (Stats.GmiMinCoverage). The GMI itself comes from the mean of the
        /// window's readings (3.31 + 0.02392 × mean mg/dL), unchanged.</summary>
        public class GmiResult
        {
            public bool Ok, LongEnough, CoverageOk;
            /// <summary>The window runs past now (today so far): shown labelled as partial.</summary>
            public bool Partial;
            public double Gmi, Mean, Coverage;
            public long CoveredMs, WindowMs;
            public int Samples;
            /// <summary>GW-CALC-10: coverage judged from the spacing of the stored readings, not from a verified interval.</summary>
            public bool Estimated;
        }

        /// <summary>The single GMI rule used by Statistics, GMI by day, their hover texts and the CSV export. The window is
        /// [from, min(to, now)): the start is never moved to the first reading, so time before it is uncovered; readings
        /// after now are never included.</summary>
        public static GmiResult Gmi(IEnumerable<GlucoseValue> v, long from, long to, long now, long cadenceMs)
        {
            var r = new GmiResult { Estimated = cadenceMs <= 0 };
            long end = Math.Min(to, now);
            r.Partial = to > now;
            if (from <= 0 || end <= from) return r;
            r.WindowMs = end - from;
            var clean = ForWindow(v, from, end, now);
            foreach (var s in Intervals(clean, end, cadenceMs))
            {
                long a = Math.Max(s.Start, from), b = Math.Min(s.End, end);
                if (b > a) r.CoveredMs += b - a;
            }
            r.Coverage = r.CoveredMs / (double)r.WindowMs;
            double sum = 0;
            foreach (var x in clean) if (x.Time >= from && x.Time < end) { sum += x.Mgdl; r.Samples++; }
            if (r.Samples > 0) { r.Mean = sum / r.Samples; r.Gmi = 3.31 + 0.02392 * r.Mean; }
            r.LongEnough = from <= Gl.FromDate(Gl.Local(end - 1).Date.AddDays(-(Stats.GmiMinDays - 1)));
            r.CoverageOk = CoverageEnough(r.CoveredMs, r.WindowMs);
            r.Ok = r.Samples > 0 && r.LongEnough && r.CoverageOk;
            return r;
        }

        /// <summary>At least 70 % of the window covered, compared in whole milliseconds (no rounding at the edge).</summary>
        public static bool CoverageEnough(long covered, long window)
        {
            return window > 0 && covered * 100 >= (long)Math.Round(Stats.GmiMinCoverage * 100) * window;
        }

        /// <summary>Start of the Statistics window: the chosen number of hours before now, or for "All" (hours &lt;= 0)
        /// local midnight of the day of the first stored reading (now when there is none).</summary>
        public static long StatsWindowStart(int hours, long now, long firstReading)
        {
            if (hours > 0) return now - hours * 3600000L;
            return firstReading > 0 ? Gl.FromDate(Gl.Local(firstReading).Date) : now;
        }

        /// <summary>The GMI by day window of a day: local midnight 13 days before it ...</summary>
        public static long DayWindowStart(DateTime day) { return Gl.FromDate(day.Date.AddDays(-(Stats.GmiMinDays - 1))); }
        /// <summary>... to the next local midnight (exclusive), each converted to a real instant on its own (GW-CALC-05).</summary>
        public static long DayWindowEnd(DateTime day) { return Gl.FromDate(day.Date.AddDays(1)); }

        // ------------------------------------------------------------------ GW-CALC-01: episodes

        /// <summary>A stretch below (Dir -1) or above (Dir 1) the target. Exposure: the time actually below or above (the
        /// sum of its readings' spans); End: the end of its last span. Ongoing: it reaches "now".</summary>
        public class Episode
        {
            public int Dir;
            public long Start, End, Exposure;
            public bool Ongoing;
            public List<Span> Parts = new List<Span>();
        }

        /// <summary>Episodes of at least EpisodeMinMs. An episode is a run of readings on the same side of the target whose
        /// spans follow each other without unknown time; it ends at the first reading in range or on the other side (a jump
        /// from low to high never counts as in range), or where the data stops being continuous.</summary>
        public static List<Episode> Episodes(List<Span> spans, int min, int max, long now)
        {
            var all = new List<Episode>();
            Episode cur = null;
            long lastEnd = long.MinValue;
            foreach (var s in spans)
            {
                int dir = s.Mg < min ? -1 : s.Mg > max ? 1 : 0;
                if (cur != null && (dir != cur.Dir || s.Start != lastEnd)) { all.Add(cur); cur = null; }
                if (dir != 0)
                {
                    if (cur == null) cur = new Episode { Dir = dir, Start = s.Start };
                    cur.Parts.Add(s);
                    cur.End = s.End;
                    cur.Exposure += s.End - s.Start;
                }
                lastEnd = s.End;
            }
            if (cur != null) all.Add(cur);
            foreach (var e in all) e.Ongoing = e.End >= now;
            return all.Where(e => e.Exposure >= EpisodeMinMs).ToList();
        }

        /// <summary>Episodes per day for a report of <paramref name="days"/> days from <paramref name="first"/>.</summary>
        public class DayEpisodes
        {
            public int[] LowN, HighN;
            public long[] LowMs, HighMs;
            /// <summary>Clipped: an episode of that day continues after the report's end (only its part inside is counted).
            /// Ongoing: an episode of that day is still going on now.</summary>
            public bool[] Clipped, Ongoing;
        }

        /// <summary>Episodes counted on the day they start (local time), as before. <paramref name="v"/> should include
        /// readings from about a day before and after the report, so an episode already going on at the report's start is
        /// recognised (and not counted again) and one running past its end is judged on its full length; the time counted
        /// never goes past the report's end or now.</summary>
        public static DayEpisodes EpisodesByDay(IEnumerable<GlucoseValue> v, DateTime first, int days, int min, int max, long now, long cadenceMs)
        {
            var r = new DayEpisodes { LowN = new int[days], HighN = new int[days], LowMs = new long[days], HighMs = new long[days],
                Clipped = new bool[days], Ongoing = new bool[days] };
            long winStart = Gl.FromDate(first.Date), winEnd = Gl.FromDate(first.Date.AddDays(days));
            foreach (var e in Episodes(Intervals(Clean(v), now, cadenceMs), min, max, now))
            {
                if (e.Start < winStart || e.Start >= winEnd) continue;
                int d = (int)(Gl.Local(e.Start).Date - first.Date).TotalDays;
                if (d < 0 || d >= days) continue;
                long exp = 0;
                foreach (var p in e.Parts) exp += Math.Max(0, Math.Min(p.End, winEnd) - p.Start);
                if (e.Dir < 0) { r.LowN[d]++; r.LowMs[d] += exp; } else { r.HighN[d]++; r.HighMs[d] += exp; }
                if (e.End > winEnd) r.Clipped[d] = true;
                else if (e.Ongoing) r.Ongoing[d] = true;
            }
            return r;
        }

        // ------------------------------------------------------------------ GW-CALC-08: histogram bins

        /// <summary>Readings counted in value bins that include their lower edge and exclude their upper one: 10 mg/dL wide,
        /// or 0.5 mmol/L with mmol/L. Edges are exact multiples of the width in the display unit (never rounded values), and
        /// a reading's bin comes from its exact value, so 72 mg/dL (3.996 mmol/L, shown as 4.0) is in [3.5, 4.0).</summary>
        public class Histogram
        {
            public int[] N;
            public int Total;
            public bool Mmol;
            /// <summary>First edge and width in the display unit.</summary>
            public double StartU, WidthU;
            public double Lower(int b) { return StartU + b * WidthU; }
            public double Upper(int b) { return StartU + (b + 1) * WidthU; }
            public double LowerMg(int b) { return Mmol ? Lower(b) * Gl.Factor : Lower(b); }
            public double UpperMg(int b) { return Mmol ? Upper(b) * Gl.Factor : Upper(b); }
        }

        /// <summary>The bins from 40 mg/dL (2.0 mmol/L), or lower when lower readings need room, to at least 250 mg/dL and the
        /// highest reading. startU: a fixed first edge (to compare bins of two histograms); NaN = from the readings.</summary>
        public static Histogram Distribution(IEnumerable<GlucoseValue> v, bool mmol, double startU = double.NaN)
        {
            var vals = (v ?? Enumerable.Empty<GlucoseValue>()).Where(x => x != null && Gl.Valid(x.Mgdl)).ToList();
            var h = new Histogram { Mmol = mmol, WidthU = mmol ? 0.5 : 10 };
            Func<int, double> u = mg => mmol ? mg / Gl.Factor : mg;
            // the index of the bin holding a value: floor(value / width), from the exact value (mmol/L: mg / 18.0182 × 2)
            Func<int, long> idx = mg => mmol ? (long)Math.Floor(mg * 2 / Gl.Factor) : mg / 10;
            long first = (long)Math.Floor(u(40) / h.WidthU);
            if (vals.Count > 0) first = Math.Min(first, vals.Min(x => idx(x.Mgdl)));
            if (!double.IsNaN(startU)) first = (long)Math.Round(startU / h.WidthU);
            long last = idx(250);
            if (vals.Count > 0) last = Math.Max(last, vals.Max(x => idx(x.Mgdl)));
            h.StartU = first * h.WidthU;
            h.N = new int[Math.Max(1, (int)(last - first + 1))];
            foreach (var x in vals)
            {
                long b = idx(x.Mgdl) - first;
                if (b >= 0 && b < h.N.Length) { h.N[b]++; h.Total++; }
            }
            return h;
        }

        // ------------------------------------------------------------------ GW-CALC-09: AGP

        /// <summary>Linear-interpolation percentile of a sorted list (unchanged method): [50, 100, 150, 200] gives P25 87.5,
        /// P50 125, P75 162.5.</summary>
        public static double Percentile(List<int> sorted, double p)
        {
            double pos = (sorted.Count - 1) * p / 100;
            int i = (int)Math.Floor(pos);
            if (i >= sorted.Count - 1) return sorted[sorted.Count - 1];
            return sorted[i] + (sorted[i + 1] - sorted[i]) * (pos - i);
        }

        /// <summary>The glucose profile of [from, to): for each local half hour, the 5/25/50/75/95th percentiles of the
        /// readings in it and the half hours on either side (wrapping round midnight; unchanged smoothing), how many readings
        /// and how many distinct days fed them, and whether that is limited (fewer than 2 days: one day is not a typical
        /// day). A half hour with fewer than 6 readings has no percentiles (NaN, never 0).</summary>
        public class AgpResult
        {
            public const int Bins = 48, MinReadings = 6, MinDays = 2;
            public static readonly double[] Pct = { 5, 25, 50, 75, 95 };
            public double[,] P = new double[Bins, 5];
            public int[] Days = new int[Bins], N = new int[Bins];
            /// <summary>GW-CALC-17: Days = the calendar dates the half hour's readings come from (what is shown: "1 of 1 days");
            /// Windows = the separate observations of that time of day, where a night across midnight is one (GW-CALC-12).</summary>
            public int[] Windows = new int[Bins];
            public const string FewDatesNote = "Limitado: datos de menos de 2 días", OneNightNote = "Limitado: una sola observación nocturna";
            /// <summary>Why a half hour is limited, translated: fewer than 2 dates, or 2 dates that are one overnight observation;
            /// empty when it isn't.</summary>
            public string LimitNote(int b) { return !Limited[b] ? "" : I18n.T(Days[b] < MinDays ? FewDatesNote : OneNightNote); }
            public bool[] Limited = new bool[Bins];
            /// <summary>Any reading in the range at all.</summary>
            public bool Any;
        }

        public static AgpResult Agp(IEnumerable<GlucoseValue> v, long from, long to)
        {
            var r = new AgpResult();
            int B = AgpResult.Bins;
            var bins = new List<int>[B];
            var days = new HashSet<DateTime>[B];
            for (int b = 0; b < B; b++) { bins[b] = new List<int>(); days[b] = new HashSet<DateTime>(); }
            foreach (var x in Clean((v ?? Enumerable.Empty<GlucoseValue>()).Where(x => x != null && x.Time >= from && x.Time < to)))
            {
                var t = Gl.Local(x.Time);
                int b = (t.Hour * 60 + t.Minute) / 30;
                bins[b].Add(x.Mgdl);
                days[b].Add(t.Date);
                r.Any = true;
            }
            for (int b = 0; b < B; b++)
            {
                int p = (b + B - 1) % B, n = (b + 1) % B;
                var all = new List<int>(bins[p]); all.AddRange(bins[b]); all.AddRange(bins[n]);
                all.Sort();
                // GW-CALC-17: the dates shown are the real calendar dates of the readings used, so one selected day is never
                // "2 of 1 days".
                var dates = new HashSet<DateTime>(days[b]); dates.UnionWith(days[p]); dates.UnionWith(days[n]);
                // GW-CALC-12: recurrence counts nights, not dates. The window of 00:00 reaches back to 23:30, and that 23:30
                // belongs to the same night as the 00:00 after it; the window of 23:30 reaches forward to 00:00 of the next date.
                // A neighbour across midnight counts under the central half hour's date.
                var d = new HashSet<DateTime>(days[b]);
                d.UnionWith(b == 0 ? days[p].Select(x => x.AddDays(1)) : days[p]);
                d.UnionWith(b == B - 1 ? days[n].Select(x => x.AddDays(-1)) : days[n]);
                r.N[b] = all.Count; r.Days[b] = dates.Count; r.Windows[b] = d.Count;
                bool ok = all.Count >= AgpResult.MinReadings;
                for (int k = 0; k < AgpResult.Pct.Length; k++) r.P[b, k] = ok ? Percentile(all, AgpResult.Pct[k]) : double.NaN;
                // limited when either count is below 2: one date, or one overnight observation spread over two dates
                r.Limited[b] = ok && (dates.Count < AgpResult.MinDays || d.Count < AgpResult.MinDays);
            }
            return r;
        }
    }
}
