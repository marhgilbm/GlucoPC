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
    }
}
