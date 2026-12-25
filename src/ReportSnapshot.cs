using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;

namespace GlucoPC
{
    /// <summary>GW-CALC-18: what a PDF export was asked for: the report, its dates, the person's history (by store identity
    /// and generation) and whether the dates follow today. Taken when the export starts and again before anything is
    /// written: if they differ, nothing is exported, so a PDF never shows another person, report or day under the name the
    /// user chose.</summary>
    sealed class ReportRequest
    {
        public readonly int View;
        public readonly DateTime Start, End, Today;
        public readonly bool FollowsToday;
        public readonly DataStore Store;
        public readonly long StoreId;
        public int Generation;

        public ReportRequest(int view, DateTime start, DateTime end, DataStore store, bool followsToday, DateTime today)
        {
            View = view; Start = start.Date; End = end.Date; Store = store; FollowsToday = followsToday; Today = today.Date;
            StoreId = store != null ? store.Id : 0; Generation = store != null ? store.Generation : 0;
        }

        /// <summary>Null when b asks for the same report as a; otherwise why not (for the log, never shown with data).</summary>
        public static string Changed(ReportRequest a, ReportRequest b)
        {
            if (a == null || b == null) return "missing";
            if (!ReferenceEquals(a.Store, b.Store) || a.StoreId != b.StoreId) return "person";
            if (a.Generation != b.Generation) return "history";
            if (a.View != b.View) return "report";
            if (a.Start != b.Start || a.End != b.End) return "dates";
            if (b.FollowsToday && b.End != b.Today) return "midnight"; // the dates are about to move on with today
            return null;
        }
    }

    /// <summary>GW-CALC-18: one fixed copy of everything a report reads, taken once after the user chose where to save a PDF:
    /// the readings it can use (new objects, read with their store key under the store's lock), the as-of instant, today's
    /// date, the local time for the footer, the time zone, the culture and a copy of the settings. Page 1 (the graph) and
    /// the data pages are both built from it, so a reading or setting that changes meanwhile reaches neither. Kept in
    /// memory only; Clear drops the readings when the export ends.</summary>
    sealed class ReportSnapshot
    {
        static int seq;
        public readonly long Now, From, To;
        public readonly DateTime Today, LocalNow;
        public readonly string Key;
        public readonly TimeZoneInfo Zone;
        public readonly CultureInfo Culture;
        public readonly AppSettings Settings;
        /// <summary>The name of the person whose history this is, for the PDF header ("" = none shown).</summary>
        public string PersonName = "";
        List<GlucoseValue> vals;

        ReportSnapshot(List<GlucoseValue> v, string storeKey, long from, long to, long now, DateTime localNow, CultureInfo ci, TimeZoneInfo zone, AppSettings s)
        {
            vals = v; From = from; To = to; Now = now; LocalNow = localNow; Today = localNow.Date; Culture = ci; Zone = zone; Settings = s;
            Key = "report#" + Interlocked.Increment(ref seq) + "|" + storeKey;
        }

        /// <summary>Copies what the report for start..end can read: from 14 days before start (GMI by day's window) to 2 days
        /// after end (lows and highs), each with Calc.ContextMs more for the spans at the edges.</summary>
        public static ReportSnapshot Capture(DataStore store, AppSettings s, DateTime start, DateTime end, long now, DateTime localNow, CultureInfo ci, TimeZoneInfo zone)
        {
            var keep = Gl.Zone;
            long from, to;
            try
            {
                Gl.Zone = zone; // the bounds in the zone the report is built in
                from = Calc.DayWindowStart(start.Date.AddDays(-1)) - Calc.ContextMs;
                to = Gl.FromDate(end.Date.AddDays(3)) + Calc.ContextMs;
            }
            finally { Gl.Zone = keep; }
            string key;
            var v = store.CopyRange(from, to, out key);
            return new ReportSnapshot(v, key, from, to, now, localNow, ci, zone, s.CopyForReport());
        }

        /// <summary>The readings with a &lt;= Time &lt;= b, like DataStore.Range, as new objects. Asking for anything outside
        /// [From, To] throws: a report must never get part of a range without knowing.</summary>
        public List<GlucoseValue> Range(long a, long b)
        {
            var v = vals;
            if (v == null) throw new InvalidOperationException("report snapshot cleared");
            if (a < From || b > To) throw new InvalidOperationException("outside the report snapshot");
            var r = new List<GlucoseValue>();
            foreach (var x in ReportCalc.Between(v, a, b)) r.Add(new GlucoseValue(x.Time, x.Mgdl));
            return r;
        }

        public void Clear() { vals = null; }
    }
}
