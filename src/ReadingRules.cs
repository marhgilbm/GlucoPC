// GW-14: one rule decides whether a reading may be stored and whether it may be shown, alarmed or sent as the current
// value. Pure: it takes the measurement time, the value, "now" (injected) and the history's deletion cutoff, and never
// changes anything. The engine, the history store and the alarm check all use it, so they cannot disagree.
using System;
using System.Collections.Generic;

namespace GlucoPC
{
    /// <summary>What a reading is, before anything is done with it.</summary>
    enum Verdict
    {
        /// <summary>Valid, measured after the deletion cutoff, and not in the future: it may become the current value.</summary>
        Eligible,
        /// <summary>The glucose value is outside what sensors report (Gl.Valid).</summary>
        InvalidValue,
        /// <summary>No measurement time, or one that cannot be a real time (0, negative, after the year 9999).</summary>
        InvalidTime,
        /// <summary>Measured at or before the moment the user deleted this history (GW-09, GW-17): never taken in again.</summary>
        Deleted,
        /// <summary>Measured up to FutureSkewMs after this PC's "now": kept in the history, shown once the clock reaches it.</summary>
        Future,
        /// <summary>Measured more than FutureSkewMs after "now": this PC's clock (or the provider's) looks wrong. Never current.</summary>
        FarFuture,
    }

    static class ReadingRules
    {
        /// <summary>A reading up to 2 minutes "in the future" is normal clock drift between this PC and the provider: it is
        /// kept and becomes current when this PC's clock reaches its time, never earlier (it is never described as fresh).
        /// The same 2 minutes GlucoWin already used for its clock warning.</summary>
        public const long FutureSkewMs = 2 * 60000L;

        /// <summary>The history keeps provider readings up to 24 hours ahead of this PC's clock (unchanged policy): a PC
        /// whose clock is behind still records them, and they become current when the clock is right. Further ahead
        /// than that, a reading is not stored.</summary>
        public const long StoreAheadMs = 24 * 3600000L;

        public static Verdict Classify(long time, int mgdl, long now, long deletedBefore)
        {
            if (!Gl.Valid(mgdl)) return Verdict.InvalidValue;
            if (!Gl.ValidTime(time)) return Verdict.InvalidTime;
            if (time <= deletedBefore) return Verdict.Deleted;
            if (time > now) return time - now <= FutureSkewMs ? Verdict.Future : Verdict.FarFuture; // both are valid times: no overflow
            return Verdict.Eligible;
        }

        /// <summary>Whether a reading with this verdict is written to the history (it may still not be current).</summary>
        public static bool Storable(Verdict v, long time, long now)
        {
            if (v == Verdict.Eligible || v == Verdict.Future) return true;
            return v == Verdict.FarFuture && time - now < StoreAheadMs;
        }

        /// <summary>The reading may be shown, alarmed or sent as the current value at "now".</summary>
        public static bool Live(Reading r, long now)
        {
            return r != null && Gl.Valid(r.Mgdl) && Gl.ValidTime(r.Time) && r.Time <= now;
        }
    }

    /// <summary>Repeated diagnostics are written to the log at most once per period and kind, without values (GW-14).</summary>
    class LimitedLog
    {
        readonly Dictionary<string, long> last = new Dictionary<string, long>(StringComparer.Ordinal);
        readonly long periodMs;
        public LimitedLog(long periodMs) { this.periodMs = periodMs; }

        /// <summary>Returns true when this kind may be logged now (and remembers it).</summary>
        public bool Allow(string kind)
        {
            long now = System.Diagnostics.Stopwatch.GetTimestamp(); // monotonic: a clock change does not unmute or mute it
            long per = periodMs * System.Diagnostics.Stopwatch.Frequency / 1000;
            lock (last)
            {
                long t;
                if (last.TryGetValue(kind, out t) && now - t < per) return false;
                last[kind] = now;
                return true;
            }
        }
    }
}
