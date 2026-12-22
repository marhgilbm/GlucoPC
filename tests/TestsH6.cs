// Regression tests for the v2.10.2 follow-up handoff: GW-14 (live readings follow the same rules as the history),
// GW-15 (connection changes are drafts, applied atomically; a new account never continues another's history),
// GW-16 (imported settings never rebind a history) and GW-17 (durable, truthful deletion).
// Each check names its scenario (GW14-T01 ... GW17-T13). Only synthetic readings, temporary folders and in-process fakes:
// no network, no real accounts. Test hooks are reset in finally blocks.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace GlucoPC.Tests
{
    static partial class Runner
    {
        // a fixed synthetic "now" (2026-01-01 00:00 UTC); tests move it explicitly
        const long H6Now = 1767225600000L;

        sealed class H6Src : Source
        {
            public Func<AppSettings, DataStore, Reading> F;
            public int Calls;
            public override string Name { get { return "h6"; } }
            public override Reading Fetch(AppSettings s, DataStore st) { Calls++; return F(s, st); }
        }

        static Reading Rd(long t, int mg) { return new Reading { Time = t, Mgdl = mg, Source = "h6" }; }

        static AppSettings H6Settings(string id)
        {
            var s = new AppSettings { MainHistoryId = id, Source = "demo" };
            s.EnsureDefaults();
            s.MainHistoryId = id;
            s.SaveHook = () => { }; // never written to disk by these tests
            return s;
        }

        static Engine H6Engine(string id, H6Src src)
        {
            var e = new Engine(H6Settings(id));
            e.SourceFactory = () => src;
            return e;
        }

        static void H6Reset()
        {
            Gl.Clock = null;
            HistoryIntegrity.ForceTombFailure = false;
            HistoryIntegrity.ForceListFailure = false;
            HistoryIntegrity.CrashAfterMarker = false;
            HistoryIntegrity.ForceWriteFailure = false;
            AppSettings.ForceSaveFailure = false;
            PhoneBox.SendHook = null;
        }

        static void H6Gone(params string[] ids) { foreach (var id in ids) try { HistoryIntegrity.DeleteHistory("history_" + id, true, true); } catch { } }

        static bool WaitFor(Func<bool> cond, int ms)
        {
            var until = DateTime.UtcNow.AddMilliseconds(ms);
            while (DateTime.UtcNow < until) { if (cond()) return true; Thread.Sleep(20); }
            return cond();
        }

        // ================================================================== GW-14

        static void Test_H6_GW14_T01_InvalidTimes()
        {
            long now = H6Now; Gl.Clock = () => now;
            var src = new H6Src();
            Engine e = null;
            try
            {
                var bad = new[] { 0L, -1L, long.MinValue, long.MaxValue, Gl.MaxTime + 1 };
                foreach (var t in bad)
                    Eq(Verdict.InvalidTime, ReadingRules.Classify(t, 120, now, 0), "GW14-T01: time " + t + " is not a measurement time");
                Ok(!ReadingRules.Live(Rd(0, 120), now) && !ReadingRules.Live(Rd(long.MaxValue, 120), now), "GW14-T01: never live");
                e = H6Engine("h6t01", src);
                int fired = 0; e.NewValue += r => fired++;
                foreach (var t in bad) { long tt = t; src.F = (a, b) => Rd(tt, 120); e.Poll(); }
                Eq(0, fired, "GW14-T01: no live output for an invalid time");
                Ok(e.Store.Current == null, "GW14-T01: no current value");
                Eq(0, Vals(e.Store).Count, "GW14-T01: nothing stored");
                Ok(e.LastError != "", "GW14-T01: the user is told the value was not shown");
            }
            finally { if (e != null) e.Stop(); H6Reset(); H6Gone("h6t01"); }
        }

        static void Test_H6_GW14_T02_FutureReadings()
        {
            long now = H6Now; Gl.Clock = () => now;
            var src = new H6Src();
            Engine e = null;
            var sent = new List<string>();
            try
            {
                Eq(Verdict.Future, ReadingRules.Classify(now + 1, 120, now, 0), "GW14-T02: +1 ms waits for the clock");
                Eq(Verdict.Future, ReadingRules.Classify(now + 60000, 120, now, 0), "GW14-T02: +1 min waits for the clock");
                Eq(Verdict.Future, ReadingRules.Classify(now + 120000, 120, now, 0), "GW14-T02: +2 min (the limit) waits for the clock");
                Eq(Verdict.FarFuture, ReadingRules.Classify(now + 120001, 120, now, 0), "GW14-T02: beyond 2 min is a clock problem");
                Eq(Verdict.FarFuture, ReadingRules.Classify(now + 24 * 3600000L, 120, now, 0), "GW14-T02: +24 h is a clock problem");
                Eq(Verdict.FarFuture, ReadingRules.Classify(Gl.MaxTime, 120, now, 0), "GW14-T02: extreme future is a clock problem");
                Ok(ReadingRules.Storable(Verdict.Future, now + 60000, now), "GW14-T02: a reading a minute ahead is stored");
                Ok(ReadingRules.Storable(Verdict.FarFuture, now + 3 * 3600000L, now), "GW14-T02: up to a day ahead is stored (explicit policy)");
                Ok(!ReadingRules.Storable(Verdict.FarFuture, now + 25 * 3600000L, now), "GW14-T02: more than a day ahead is not stored");
                Ok(!ReadingRules.Live(Rd(now + 1, 120), now), "GW14-T02: a reading ahead of the clock is never live");

                e = H6Engine("h6t02", src);
                int fired = 0; e.NewValue += r => fired++;
                src.F = (a, b) => Rd(now + 60000, 120);
                e.Poll();
                Eq(0, fired, "GW14-T02: +1 min is not published before its time");
                Ok(e.Store.Current == null, "GW14-T02: and not shown as current");
                now += 61000;
                e.PromotePending(e.Store.Generation);
                Eq(1, fired, "GW14-T02: published once the clock reaches it");
                Ok(e.Store.Current != null, "GW14-T02: then shown");
                src.F = (a, b) => Rd(now + 3 * 3600000L, 150);
                e.Poll();
                Eq(1, fired, "GW14-T02: a reading 3 h ahead is never published");
                Ok(e.ClockProblem, "GW14-T02: the clock problem is flagged");
                Ok(e.Store.Current == null || e.Store.Current.Mgdl != 150, "GW14-T02: never current");

                PhoneBox.SendHook = (p, j) => { lock (sent) sent.Add(p); };
                var ps = new AppSettings { PhoneBoxEnabled = true }; ps.EnsureDefaults(); ps.PhoneBoxEnabled = true;
                PhoneBox.PushReading(ps, Rd(now + 60000, 120), "glucosa", "", () => true);
                PhoneBox.PushReading(ps, Rd(now - 60000, 120), "glucosa", "", () => true); // control: a live one is sent
                Ok(WaitFor(() => { lock (sent) return sent.Count >= 1; }, 3000), "GW14-T02: control push arrives");
                Thread.Sleep(200);
                lock (sent) Eq(1, sent.Count, "GW14-T02: the future reading is never pushed to PhoneBox");
            }
            finally { if (e != null) e.Stop(); H6Reset(); H6Gone("h6t02"); }
        }

        static void Test_H6_GW14_T03_T04_DeletionFloor()
        {
            long now = H6Now; Gl.Clock = () => now;
            var src = new H6Src();
            Engine e = null;
            try
            {
                long floor = now - 1000;
                Eq(Verdict.Deleted, ReadingRules.Classify(floor, 120, now, floor), "GW14-T03: exactly at the floor is deleted");
                Eq(Verdict.Deleted, ReadingRules.Classify(floor - 1, 120, now, floor), "GW14-T03: 1 ms before is deleted");
                Eq(Verdict.Eligible, ReadingRules.Classify(floor + 1, 120, now, floor), "GW14-T04: 1 ms after is eligible");

                e = H6Engine("h6t03", src);
                src.F = (a, b) => Rd(now - 300000, 110);
                e.Poll();
                var before = e.Store.Current;
                Ok(before != null, "GW14-T04: a normal reading is current");
                e.Store.Clear(true);
                long cut = e.Store.DeletedBefore;
                Eq(now - 300000 + DataStore.SameReadingMs, cut, "GW14-T03: the floor is the newest deleted reading (provider time), plus the same-reading window");
                int fired = 0; e.NewValue += r => fired++;
                var old = Rd(cut, 130); old.Iob = 9f;
                src.F = (a, b) => old;
                e.Poll();
                Eq(0, fired, "GW14-T03: a reading at the floor is not published");
                Ok(e.Store.Current == null, "GW14-T03: nor selected as current");
                Eq(0, Vals(e.Store).Count, "GW14-T03: nor stored as new provider data");
                now += 300000;
                src.F = (a, b) => Rd(now - 1000, 140);
                e.Poll();
                Eq(1, fired, "GW14-T04: a valid reading after the floor is published");
                Ok(e.Store.Current != null && e.Store.Current.Mgdl == 140, "GW14-T04: and shown");
                Eq(1, Vals(e.Store).Count, "GW14-T04: and stored");
            }
            finally { if (e != null) e.Stop(); H6Reset(); H6Gone("h6t03"); }
        }

        static void Test_H6_GW14_T05_T06_DuplicatesAndOldValues()
        {
            long now = H6Now; Gl.Clock = () => now;
            var src = new H6Src();
            Engine e = null;
            try
            {
                e = H6Engine("h6t05", src);
                int fired = 0; e.NewValue += r => fired++;
                var first = Rd(now - 60000, 120);
                src.F = (a, b) => first;
                e.Poll();
                var again = Rd(now - 60000, 120); again.Iob = 1.5f;
                src.F = (a, b) => again;
                e.Poll();
                Eq(1, fired, "GW14-T05: the same reading polled twice is published once (no repeated alarm)");
                Eq(1, Vals(e.Store).Count, "GW14-T05: and stored once");
                Ok(Math.Abs(e.Store.Current.Iob - 1.5f) < 0.01f, "GW14-T05: a legitimate refresh updates IOB");
                // rejected readings (invalid value, too far in the future) are polled and cannot change IOB/COB of the current value
                var cur = e.Store.RawCurrent;
                var badValue = Rd(now - 30000, 5); badValue.Iob = 7f;
                Eq(Verdict.InvalidValue, ReadingRules.Classify(badValue.Time, badValue.Mgdl, now, e.Store.DeletedBefore), "GW14-T05: setup, an invalid value");
                src.F = (a, b) => badValue;
                e.Poll();
                var farAhead = Rd(now + 30 * 3600000L, 120); // beyond what is ever stored farAhead.Iob = 7f; farAhead.Cob = 40f;
                src.F = (a, b) => farAhead;
                e.Poll();
                Eq(1, fired, "GW14-T05: rejected readings are not published");
                Ok(e.Store.Current != null && Math.Abs(e.Store.Current.Iob - 1.5f) < 0.01f, "GW14-T05: nor change IOB of the current value");
                Ok(e.Store.Current != null && !(e.Store.Current.Cob > 39f), "GW14-T05: nor COB");
                Ok(e.Store.Current != null && e.Store.Current.Mgdl == 120 && e.Store.Current.Time == now - 60000, "GW14-T05: the current value stays the valid one");
                Eq(1, Vals(e.Store).Count, "GW14-T05: neither rejected reading is stored");
                var older = Rd(now - 30 * 60000, 200); older.Iob = 7f;
                src.F = (a, b) => older;
                e.Poll();
                Eq(1, fired, "GW14-T06: an older (backfilled) value is not published as new");
                Ok(e.Store.Current != null && e.Store.Current.Mgdl == 120, "GW14-T06: and cannot replace the newer current value");
                Ok(Math.Abs(e.Store.Current.Iob - 1.5f) < 0.01f, "GW14-T05: an older value cannot change IOB");
                Eq(2, Vals(e.Store).Count, "GW14-T06: it is kept in the history only");
                Ok(ReferenceEquals(cur, e.Store.RawCurrent), "GW14-T06: the current reading object is unchanged");
            }
            finally { if (e != null) e.Stop(); H6Reset(); H6Gone("h6t05"); }
        }

        static void Test_H6_GW14_T07_ClockChanges()
        {
            long now = H6Now; Gl.Clock = () => now;
            var src = new H6Src();
            Engine e = null, e2 = null;
            try
            {
                e = H6Engine("h6t07", src);
                var l = new List<GlucoseValue>();
                for (int i = 0; i < 50; i++) l.Add(new GlucoseValue(now - (50 - i) * 300000L, 100 + i));
                e.Store.Add(l);
                src.F = (a, b) => Rd(now - 1000, 130);
                e.Poll();
                Ok(e.Store.Current != null, "GW14-T07: setup, a current value");
                now -= 3 * 3600000L; // the PC clock is set back three hours
                Ok(e.Store.Current == null, "GW14-T07: a current value ahead of the clock is not shown");
                e.CheckClock(now);
                Ok(e.ClockProblem, "GW14-T07: and the clock problem is said");
                e.Store.Save();
                Eq(51, Vals(e.Store).Count, "GW14-T07: no reading is dropped while the clock is behind");
                now += 3 * 3600000L + 1000; // fixed again
                e.CheckClock(now);
                Ok(!e.ClockProblem && e.Store.Current != null, "GW14-T07: once fixed, the value shows again and the warning clears");
                now += 10L * 24 * 3600000; // the clock jumps ten days forward
                e.Store.Save();
                Eq(51, Vals(e.Store).Count, "GW14-T07: a wrong-forward clock does not prune stored readings");
                now -= 10L * 24 * 3600000;
                e.Stop(); e = null;
                // restart with a cached current value that is ahead of the clock
                now -= 2 * 3600000L;
                e2 = H6Engine("h6t07", src);
                Ok(e2.ClockProblem, "GW14-T07: after a restart with the clock behind, the problem is flagged");
                Ok(e2.Store.Current == null, "GW14-T07: and the cached value is not shown as current");
                Eq(51, Vals(e2.Store).Count, "GW14-T07: and nothing is lost");
                // DST and time-zone changes do not move UTC milliseconds: only the displayed local time changes
                Ok(Gl.Now() == now, "GW14-T07: times are UTC milliseconds (time-zone/DST independent)");
            }
            finally { if (e != null) e.Stop(); if (e2 != null) e2.Stop(); H6Reset(); H6Gone("h6t07"); }
        }

        static void Test_H6_GW14_T08_GenerationFencing()
        {
            long now = H6Now; Gl.Clock = () => now;
            var src = new H6Src();
            Engine e = null;
            var sent = new List<string>();
            try
            {
                e = H6Engine("h6t08", src);
                int fired = 0; Reading seen = null; e.NewValue += r => { fired++; seen = r; };
                // the source is switched while the poll is running
                src.F = (a, b) => { e.PollNow(true); return Rd(now - 1000, 120); };
                e.Poll();
                Eq(0, fired, "GW14-T08: a reading fetched before a source switch is not shown");
                Eq(0, Vals(e.Store).Count, "GW14-T08: nor stored");
                // the history is deleted while the poll is running
                src.F = (a, b) => { e.Store.Clear(true); return Rd(now - 1000, 120); };
                e.Poll();
                Eq(0, fired, "GW14-T08: a reading fetched before a deletion is not shown");
                Ok(e.Store.Current == null, "GW14-T08: nor current");
                // delivered to the UI, then the connection changes before the UI runs it
                now += 600000;
                src.F = (a, b) => Rd(now - 1000, 125);
                e.Poll();
                Ok(fired == 1 && e.IsLive(seen), "GW14-T08: setup, a live reading");
                e.PollNow(true);
                Ok(!e.IsLive(seen), "GW14-T08: a queued reading is no longer live after the change");
                // ... and before the PhoneBox send
                PhoneBox.SendHook = (p, j) => { lock (sent) sent.Add(p); };
                var ps = new AppSettings(); ps.EnsureDefaults(); ps.PhoneBoxEnabled = true;
                PhoneBox.PushReading(ps, seen, "glucosa", "", () => e.IsLive(seen));
                Thread.Sleep(300);
                lock (sent) Eq(0, sent.Count, "GW14-T08: a reading no longer live is not sent to PhoneBox");
            }
            finally { if (e != null) e.Stop(); H6Reset(); H6Gone("h6t08"); }
        }

        static void Test_H6_GW14_T09_T10_PeopleAndRecovery()
        {
            long now = H6Now; Gl.Clock = () => now;
            var a = new H6Src(); var b = new H6Src();
            Engine ea = null, eb = null;
            try
            {
                ea = H6Engine("h6t09a", a);
                eb = new Engine(H6Settings("h6main"), "history_h6t09b.csv", "P2"); eb.SourceFactory = () => b;
                a.F = (s, st) => Rd(now - 1000, 120);
                b.F = (s, st) => Rd(now + 3 * 3600000L, 300);
                ea.Poll(); eb.Poll();
                Ok(eb.Store.Current == null, "GW14-T09: a second person's rejected value is never current");
                Ok(!eb.IsLive(ea.Store.RawCurrent), "GW14-T09: one person's reading is never live for another person");
                var sa = H6Settings("h6alarm");
                var alarms = new AlarmManager(sa);
                alarms.Check(Rd(now + 3 * 3600000L, 50));
                Eq(0, alarms.Active.Count, "GW14-T09: a future reading raises no alarm");
                alarms.Check(Rd(0, 50));
                Eq(0, alarms.Active.Count, "GW14-T09: an invalid reading raises no alarm");
                alarms.Check(Rd(now - 1000, 50));
                Ok(alarms.Active.Count > 0, "GW14-T09: control, a live very low reading does");
                // GW14-T10: after the clock problem, fresh data resumes at once, without loss
                b.F = (s2, st) => Rd(now - 500, 140);
                int fired = 0; eb.NewValue += r => fired++;
                eb.Poll();
                Eq(1, fired, "GW14-T10: a fresh valid reading is published after the problem");
                Ok(!eb.ClockProblem, "GW14-T10: the clock warning ends once a valid reading arrives (it does not stick)");
                Eq(2, Vals(eb.Store).Count, "GW14-T10: the earlier (stored) reading is not lost");
                var lim = new LimitedLog(60000);
                Ok(lim.Allow("x") && !lim.Allow("x") && lim.Allow("y"), "GW14-T10: repeated diagnostics are rate-limited per kind");
            }
            finally { if (ea != null) ea.Stop(); if (eb != null) eb.Stop(); H6Reset(); H6Gone("h6t09a", "h6t09b"); }
        }

        // ================================================================== GW-15

        static PersonConfig H6Person(string source, string user, string pass)
        {
            var p = new PersonConfig { Id = PersonConfig.NewId(), Source = source };
            var s = new AppSettings(); p.CopyFrom(s); p.Source = source;
            switch (source)
            {
                case "libre": p.LibreUserEnc = Crypto.Protect(user); p.LibrePassEnc = Crypto.Protect(pass); break;
                case "dexcom": p.DexUserEnc = Crypto.Protect(user); p.DexPassEnc = Crypto.Protect(pass); break;
                case "medtrum": p.MedUserEnc = Crypto.Protect(user); p.MedPassEnc = Crypto.Protect(pass); break;
                case "nightscout": p.NsUrl = user; p.NsTokenEnc = Crypto.Protect(pass); break;
            }
            return p;
        }

        static AppSettings H6DiskSettings()
        {
            try { File.Delete(AppSettings.FilePath); } catch { }
            var s = new AppSettings(); s.EnsureDefaults();
            s.Source = "libre"; s.LibreUserEnc = Crypto.Protect("a@example.test"); s.LibrePassEnc = Crypto.Protect("pw-a");
            s.MainHistoryId = "h6disk";
            s.Save();
            return s;
        }

        static void Test_H6_GW15_T01_T02_T03_DraftsAndAtomicCommit()
        {
            try
            {
                var s = H6DiskSettings();
                var draft = SourceIdentity.MainOf(s);
                draft.LibreUserEnc = Crypto.Protect("b@example.test");
                draft.LibreTld = "ru";
                Ok(Crypto.Unprotect(s.LibreUserEnc) == "a@example.test" && s.LibreTld == "io", "GW15-T01: editing the draft leaves the committed connection unchanged");
                s.TargetMax = 200; s.Save(); // another preference is saved while the draft exists
                var disk = Json.De<AppSettings>(File.ReadAllText(AppSettings.FilePath));
                Ok(Crypto.Unprotect(disk.LibreUserEnc) == "a@example.test" && disk.TargetMax == 200, "GW15-T02: saving other settings never commits the draft");
                // the write fails: nothing changes, in memory or on disk
                AppSettings.ForceSaveFailure = true;
                bool ok = s.CommitSource(() => { draft.ApplyTo(s); s.MainHistoryId = "h6new"; });
                AppSettings.ForceSaveFailure = false;
                Ok(!ok, "GW15-T03: a failed commit says so");
                Ok(Crypto.Unprotect(s.LibreUserEnc) == "a@example.test" && s.MainHistoryId == "h6disk", "GW15-T03: and leaves the settings in memory as they were");
                disk = Json.De<AppSettings>(File.ReadAllText(AppSettings.FilePath));
                Ok(Crypto.Unprotect(disk.LibreUserEnc) == "a@example.test" && disk.MainHistoryId == "h6disk", "GW15-T03: and on disk");
                // a frozen settings object (an import is being written) cannot commit either
                s.Frozen = true;
                Ok(!s.CommitSource(() => { s.MainHistoryId = "h6x"; }) && s.MainHistoryId == "h6disk", "GW15-T03: no commit while frozen");
                s.Frozen = false;
                ok = s.CommitSource(() => { draft.ApplyTo(s); s.MainHistoryId = "h6new"; });
                disk = Json.De<AppSettings>(File.ReadAllText(AppSettings.FilePath));
                Ok(ok && Crypto.Unprotect(disk.LibreUserEnc) == "b@example.test" && disk.MainHistoryId == "h6new" && disk.LibreTld == "ru",
                    "GW15-T03: the connection and its history ID are written together in one file (never one without the other)");
                Throws(() => H6Settings("h6hook").CommitSource(() => { }), "GW15-T03: a person's temporary settings can never be committed as the main settings", "not the main settings");
            }
            finally { H6Reset(); try { File.Delete(AppSettings.FilePath); } catch { } }
        }

        static void Test_H6_GW15_T04_T05_IdentityClassification()
        {
            var a = H6Person("libre", "same@example.test", "pw1");
            var b = H6Person("libre", "other@example.test", "pw1");
            Eq(SourceChange.Identity, SourceIdentity.Compare(a, b), "GW15-T04: another account is a possible change of person");
            a.Name = "Same Name"; b.Name = "Same Name";
            Eq(SourceChange.Identity, SourceIdentity.Compare(a, b), "GW15-T04: the same display name proves nothing");
            var c = SourceIdentity.Clone(a); c.LibreTld = "ru";
            Eq(SourceChange.Identity, SourceIdentity.Compare(a, c), "GW15-T04: the same email in another region is another account");
            var d = SourceIdentity.Clone(a); d.LibrePatientId = "patient-2";
            Eq(SourceChange.Identity, SourceIdentity.Compare(a, d), "GW15-T04: another followed patient is another person");
            var n1 = H6Person("nightscout", "https://ns.example.test", "tok1");
            var n2 = SourceIdentity.Clone(n1); n2.NsTokenEnc = Crypto.Protect("tok2");
            Eq(SourceChange.Identity, SourceIdentity.Compare(n1, n2), "GW15-T04: the same address with a new token may be another person (isolation default)");
            var n4 = SourceIdentity.Clone(n1); n4.NsSecretEnc = Crypto.Protect("secret-2");
            Eq(SourceChange.Identity, SourceIdentity.Compare(n1, n4), "GW15-T04: a new API secret on the same address too");
            Ok(!SourceIdentity.Verified(n1, n2), "GW15-T04/GW16: an import with another token does not keep the history");
            var n5 = SourceIdentity.Clone(n1); n5.NsTokenEnc = ""; n5.NsSecretEnc = "";
            Ok(!SourceIdentity.Verified(n1, n5), "GW20-T01: a cleaned import (no secrets) of the same address no longer keeps the history (an address proves nothing)");
            Ok(SourceIdentity.Verified(n1, SourceIdentity.Clone(n1)), "GW16: the same address and token keep it");
            var n3 = SourceIdentity.Clone(n1); n3.NsUrl = "https://other.example.test";
            Eq(SourceChange.Identity, SourceIdentity.Compare(n1, n3), "GW15-T04: another address is another site");
            var e = SourceIdentity.Clone(a); e.LibrePassEnc = Crypto.Protect("pw2");
            Eq(SourceChange.Credentials, SourceIdentity.Compare(a, e), "GW15-T05: a password refresh keeps the person");
            Ok(SourceIdentity.Verified(a, e), "GW15-T05: verified the same account");
            var f = SourceIdentity.Clone(a); f.Name = "Renamed"; f.NsIobCob = !f.NsIobCob;
            Ok(SourceIdentity.Compare(a, f) != SourceChange.Identity, "GW15-T05: a rename or an option keeps the history");
            var blank = SourceIdentity.Clone(a); blank.LibreUserEnc = "";
            Ok(!SourceIdentity.Verified(a, blank), "GW15-T05: an unresolved connection is never 'verified'");
            Eq(SourceChange.Identity, SourceIdentity.Compare(a, H6Person("dexcom", "same@example.test", "pw1")), "GW15-T04: another service is another person");
        }

        static void Test_H6_GW15_T06_T07_SeparateAndDelete()
        {
            long now = H6Now; Gl.Clock = () => now;
            try
            {
                DataStore.Encrypt = true;
                var s = new AppSettings(); s.EnsureDefaults(); s.MainHistoryId = "h6old"; s.SaveHook = () => { };
                var old = Store("h6old"); old.Add(Synth(20)); old.Save();
                string newId = HistoryIds.NewUnused(s, null);
                Ok(newId != "h6old" && HistoryIds.Stem(newId) != "history_h6old", "GW15-T06: the new connection gets its own history ID");
                var fresh = Store(newId); fresh.Load();
                Eq(0, Vals(fresh).Count, "GW15-T06: the new history starts empty");
                var oldAgain = LoadNew("h6old");
                Eq(20, Vals(oldAgain).Count, "GW15-T06: the old history is kept on this PC");
                s.MainHistoryId = newId;
                Ok(HistoryIds.Inactive(s).Names.Contains("history_h6old"), "GW15-T06: and listed as an unused history (not shown under the new connection)");
                // explicit deletion, but the deletion record cannot be written: nothing is deleted, and it is said
                HistoryIntegrity.ForceTombFailure = true;
                var r = DataStore.DeleteFiles("history_h6old.csv", false);
                HistoryIntegrity.ForceTombFailure = false;
                Ok(r.MarkerFailed && !r.Complete, "GW15-T07: a failed deletion record is reported, never 'deleted'");
                Eq(20, Vals(LoadNew("h6old")).Count, "GW15-T07: and nothing was deleted");
                // a locked file: reported, the deletion stays pending, the history is not shown meanwhile
                using (new FileStream(Csv("h6old").Replace(".csv", File.Exists(Dat("h6old")) ? ".dat" : ".csv"), FileMode.Open, FileAccess.Read, FileShare.None))
                {
                    r = DataStore.DeleteFiles("history_h6old.csv", false);
                    Ok(!r.Complete && r.Pending, "GW15-T07: a locked file leaves the deletion pending, not 'done'");
                    Eq(0, Vals(LoadNew("h6old")).Count, "GW15-T07: and the half-deleted history is not shown");
                }
                Ok(HistoryIntegrity.Resume("history_h6old").Complete, "GW15-T07: once unlocked, it finishes");
            }
            finally { H6Reset(); H6Gone("h6old"); }
        }

        static void Test_H6_GW15_T08_T09_InFlightPollAcrossChange()
        {
            long now = H6Now; Gl.Clock = () => now;
            Engine e = null;
            try
            {
                try { File.Delete(AppSettings.FilePath); } catch { }
                var s = new AppSettings(); s.EnsureDefaults(); s.MainHistoryId = "h6t08m"; s.Source = "demo"; s.Save();
                var src = new H6Src();
                e = new Engine(s); e.SourceFactory = () => src;
                var go = new ManualResetEvent(false); var inside = new ManualResetEvent(false);
                src.F = (snap, st) => { snap.LibreStateEnc = Crypto.Protect("old-session"); inside.Set(); go.WaitOne(5000); return Rd(now - 1000, 120); };
                int fired = 0; e.NewValue += r => fired++;
                var t = new Thread(() => e.Poll()); t.Start();
                Ok(inside.WaitOne(5000), "GW15-T08: setup, the poll is inside the provider");
                // the connection is committed meanwhile, without stopping the engine first: the session is not taken back
                Ok(s.CommitSource(() => { s.Source = "demo"; s.LibreStateEnc = ""; }), "GW15-T08: commit while the poll runs");
                go.Set(); t.Join(5000);
                Eq("", s.LibreStateEnc ?? "", "GW15-T08: the old poll's session never overwrites the new connection");
                // now the usual path: the engine is stopped first (as ReplaceMainEngine does)
                go.Reset(); inside.Reset();
                var t2 = new Thread(() => e.Poll()); t2.Start();
                inside.WaitOne(5000);
                int before = Vals(e.Store).Count;
                e.Stop();
                go.Set(); t2.Join(5000);
                Eq(before, Vals(e.Store).Count, "GW15-T08: a poll released after the stop stores nothing");
                Ok(e.Store.Current == null || fired <= 1, "GW15-T08: and publishes nothing new");
                // GW15-T09: several saves and commits at once, with a poll: no deadlock, the file stays valid
                var e2 = new Engine(s); var src2 = new H6Src { F = (a, b) => Rd(Gl.Now() - 1000, 100) }; e2.SourceFactory = () => src2;
                var threads = new List<Thread>();
                for (int i = 0; i < 4; i++)
                {
                    int k = i;
                    threads.Add(new Thread(() => { for (int j = 0; j < 20; j++) { if (k % 2 == 0) s.Save(); else s.CommitSource(() => { s.TargetMax = 180 + j; }); } }));
                }
                threads.Add(new Thread(() => { for (int j = 0; j < 10; j++) e2.Poll(); }));
                foreach (var th in threads) th.Start();
                bool done = threads.All(th => th.Join(20000));
                e2.Stop();
                Ok(done, "GW15-T09: concurrent saves, commits and polls finish (no deadlock)");
                Ok(Json.De<AppSettings>(File.ReadAllText(AppSettings.FilePath)) != null, "GW15-T09: and settings.json is valid");
            }
            finally { if (e != null) e.Stop(); H6Reset(); H6Gone("h6t08m"); try { File.Delete(AppSettings.FilePath); } catch { } }
        }

        static void Test_H6_GW15_T10_PeopleBinding()
        {
            try
            {
                DataStore.Encrypt = true;
                var s = new AppSettings(); s.EnsureDefaults();
                var p1 = H6Person("libre", "p1@example.test", "x"); p1.Name = "One";
                var p2 = H6Person("dexcom", "p2@example.test", "y"); p2.Name = "Two";
                s.People = new List<PersonConfig> { p1, p2 };
                var st = new DataStore { FileName = p1.HistoryFile }; st.Add(Synth(5)); st.Save();
                s.People = new List<PersonConfig> { p2, p1 }; // reordered
                Eq("history_" + p1.Id + ".csv", s.People[1].HistoryFile, "GW15-T10: a history follows the person's ID, not their position");
                var edited = SourceIdentity.Clone(p1); edited.LibreUserEnc = Crypto.Protect("someone@example.test");
                Eq(SourceChange.Identity, SourceIdentity.Compare(p1, edited), "GW15-T10: a second person's account change is detected like the main person's");
                // removed, then added again: a new ID, never the removed person's history
                var r = DataStore.DeleteFiles(p1.HistoryFile, true);
                Ok(r.Complete, "GW15-T10: removal deletes the history");
                s.People = new List<PersonConfig> { p2 };
                var ids = new HashSet<string>();
                for (int i = 0; i < 50; i++) ids.Add(HistoryIds.NewUnused(s, null));
                Ok(!ids.Contains(p1.Id), "GW15-T10: a removed person's ID (its deletion record) is never reused");
                var disabled = SourceIdentity.Clone(p2); disabled.Enabled = false;
                Eq(SourceChange.None, SourceIdentity.Compare(p2, disabled), "GW15-T10: disabling keeps the binding");
            }
            finally { H6Reset(); }
        }

        static void Test_H6_GW15_T11_T12_ImportFreezeAndMigration()
        {
            try
            {
                try { File.Delete(AppSettings.FilePath); } catch { }
                var s = new AppSettings(); s.EnsureDefaults(); s.TargetMax = 180; s.Save();
                var imported = new AppSettings(); imported.EnsureDefaults(); imported.TargetMax = 222;
                Paths.WriteAtomic(AppSettings.FilePath, new System.Text.UTF8Encoding(false).GetBytes(Json.Ser(imported)), AppSettings.FilePath + ".bak");
                s.Frozen = true;
                s.TargetMax = 150; s.Save(); // what an exit or a late callback would do
                Eq(222, Json.De<AppSettings>(File.ReadAllText(AppSettings.FilePath)).TargetMax, "GW15-T11: after an import, the old settings can no longer be saved over it");
                // upgrade: settings from before 2.10.3 have no MainHistoryId: the main person keeps history.csv
                string legacy = "{\"Source\":\"demo\",\"People\":[{\"Id\":\"dupid\",\"Name\":\"A\"},{\"Id\":\"dupid\",\"Name\":\"B\"},{\"Id\":\"bad id!\",\"Name\":\"C\"}]}";
                var m = Json.De<AppSettings>(legacy); m.EnsureDefaults();
                Eq("", m.MainHistoryId, "GW15-T12: an upgraded main person keeps the original history");
                Eq("history.csv", m.MainHistoryFile, "GW15-T12: history.csv");
                Eq("dupid", m.People[0].Id, "GW15-T12: the first person keeps their history");
                Ok(m.People[1].Id != "dupid" && Safe.IsPersonId(m.People[1].Id), "GW15-T12: a duplicate ID gets a new, valid one (no shared history)");
                Ok(Safe.IsPersonId(m.People[2].Id), "GW15-T12: an invalid ID is replaced");
                string id1 = m.People[1].Id, id2 = m.People[2].Id;
                var again = Json.De<AppSettings>(Json.Ser(m)); again.EnsureDefaults();
                Ok(again.People[1].Id == id1 && again.People[2].Id == id2 && again.MainHistoryId == "", "GW15-T12: the migration is idempotent (a repeat after a crash changes nothing)");
            }
            finally { H6Reset(); try { File.Delete(AppSettings.FilePath); } catch { } }
        }

        // ================================================================== GW-16

        static void Test_H6_GW16_T01_T04_ImportBinding()
        {
            var cur = new AppSettings(); cur.EnsureDefaults();
            cur.Source = "libre"; cur.LibreUserEnc = Crypto.Protect("main@example.test"); cur.MainHistoryId = "h6main1";
            var p = H6Person("libre", "p@example.test", "x"); p.Id = "h6p1"; p.Name = "P";
            cur.People = new List<PersonConfig> { p };

            // GW16-T01: the same person ID, another account: no automatic inheritance
            var f = Json.De<AppSettings>(Json.Ser(cur));
            f.People[0].LibreUserEnc = Crypto.Protect("intruder@example.test");
            var plan = SettingsTransfer.Prepare(Json.Ser(f), cur, x => false);
            Ok(plan.Settings.People[0].Id != "h6p1", "GW16-T01: a person with another account never inherits the old history");
            // GW16-T02: main account changed: a new main history, the old one kept
            f = Json.De<AppSettings>(Json.Ser(cur)); f.LibreUserEnc = Crypto.Protect("new-main@example.test");
            plan = SettingsTransfer.Prepare(Json.Ser(f), cur, x => false);
            Ok(plan.NewMainHistory && plan.Settings.MainHistoryId != "h6main1", "GW16-T02: another main account gets a separate history");
            // GW16-T03: the same verified account, renamed: the history continues
            f = Json.De<AppSettings>(Json.Ser(cur)); f.MainName = "Renamed"; f.People[0].Name = "Renamed too"; f.UseMmol = true;
            plan = SettingsTransfer.Prepare(Json.Ser(f), cur, x => false);
            Ok(!plan.NewMainHistory && plan.Settings.MainHistoryId == "h6main1", "GW16-T03: the same account keeps the main history");
            Eq("h6p1", plan.Settings.People[0].Id, "GW16-T03: and the person's");
            Eq(2, plan.KeptBindings, "GW16-T03: both bindings are listed as kept");
            // GW16-T04: a sanitized export (no sign-in details) never reuses a binding silently
            var exported = SettingsTransfer.ForExport(cur);
            plan = SettingsTransfer.Prepare(exported, cur, x => false);
            Ok(plan.NewMainHistory && plan.Settings.MainHistoryId != "h6main1", "GW16-T04: an import without sign-in details starts a new main history");
            Ok(plan.Settings.People[0].Id != "h6p1", "GW16-T04: and a new history for the person");
            Eq(2, plan.Unresolved, "GW16-T04: both connections are listed as unresolved");
            // foreign protected values (another PC) are dropped and also leave the binding unresolved
            f = Json.De<AppSettings>(Json.Ser(cur)); f.LibreUserEnc = "AQAAANCMnd8BFdERjHoAwE/Cl+s=";
            plan = SettingsTransfer.Prepare(Json.Ser(f), cur, x => false);
            Ok(plan.NewMainHistory, "GW16-T04: foreign credentials never reuse the binding");
        }

        static void Test_H6_GW16_T05_T06_CollisionsAndPurity()
        {
            try
            {
                DataStore.Encrypt = true;
                var cur = new AppSettings(); cur.EnsureDefaults(); cur.MainHistoryId = "h6cmain";
                cur.People = new List<PersonConfig> { new PersonConfig { Id = "h6cact", Name = "Active" } };
                var orphan = Store("h6corph"); orphan.Add(Synth(3)); orphan.Save();
                var tomb = Store("h6ctomb"); tomb.Add(Synth(3)); tomb.Save(); tomb.Clear(true); // leaves a deletion record
                Ok(File.Exists(Path.Combine(Paths.Dir, HistoryIntegrity.TombName("history_h6ctomb"))), "GW16-T05: setup, a deletion record");
                var f = new AppSettings(); f.EnsureDefaults(); f.MainHistoryId = "h6corph"; f.Source = "demo";
                f.People = new List<PersonConfig> {
                    new PersonConfig { Id = "h6corph", Name = "Orphan", Source = "demo" },
                    new PersonConfig { Id = "h6ctomb", Name = "Deleted", Source = "demo" },
                    new PersonConfig { Id = "h6cmain", Name = "Main", Source = "demo" },
                    new PersonConfig { Id = "h6cfree", Name = "Pending", Source = "demo" } };
                string before = Json.Ser(cur);
                var files = Directory.GetFiles(Paths.Dir).Length;
                var plan = SettingsTransfer.Prepare(Json.Ser(f), cur, x => DataStore.HistoryExists(x));
                var ids = plan.Settings.People.Select(x => x.Id).Concat(new[] { plan.Settings.MainHistoryId }).ToList();
                Eq(ids.Count, ids.Distinct(StringComparer.OrdinalIgnoreCase).Count(), "GW16-T05: every imported binding is unique");
                Ok(!ids.Any(x => x == "h6corph" || x == "h6ctomb" || x == "h6cact"), "GW16-T05: no orphan, deleted or other person's history is taken over");
                Ok(plan.Settings.MainHistoryId != "h6corph", "GW16-T05: the file's main history ID is never taken");
                Eq(before, Json.Ser(cur), "GW16-T06: preparing an import changes nothing in the current settings");
                Eq(files, Directory.GetFiles(Paths.Dir).Length, "GW16-T06: and writes no file");
                // a failed settings write leaves the old file as it was (atomic swap)
                try { File.Delete(AppSettings.FilePath); } catch { }
                var s = new AppSettings(); s.EnsureDefaults(); s.TargetMax = 177; s.Save();
                bool threw = false;
                using (new FileStream(AppSettings.FilePath, FileMode.Open, FileAccess.Read, FileShare.None)) // the swap cannot happen
                    try { Paths.WriteAtomic(AppSettings.FilePath, new byte[] { 1, 2, 3 }, AppSettings.FilePath + ".bak"); } catch { threw = true; }
                Ok(threw, "GW16-T06: setup, the write fails");
                Eq(177, Json.De<AppSettings>(File.ReadAllText(AppSettings.FilePath)).TargetMax, "GW16-T06: a failed import write leaves the current settings");
            }
            finally { H6Reset(); H6Gone("h6corph", "h6ctomb"); try { File.Delete(AppSettings.FilePath); } catch { } }
        }

        static void Test_H6_GW16_T07_T08_T09_T10_ImportInputAndExport()
        {
            string dir = Path.Combine(Paths.Dir, "h6imp");
            Directory.CreateDirectory(dir);
            try
            {
                // GW16-T07: once the imported file is written, nothing writes the old settings back (Frozen); the poll's
                // session adoption goes through Save and is therefore blocked too
                var s = new AppSettings(); s.EnsureDefaults(); s.Frozen = true;
                var snap = s.PollCopy(); snap.LibreStateEnc = Crypto.Protect("late");
                s.AdoptSession(snap);
                Ok(!File.Exists(AppSettings.FilePath) || !File.ReadAllText(AppSettings.FilePath).Contains("late"), "GW16-T07: a late poll cannot write the old settings");

                // GW16-T08: bounded single read
                string big = Path.Combine(dir, "big.json");
                using (var fs = new FileStream(big, FileMode.Create)) fs.SetLength(Pages.MaxImportBytes + 1);
                Throws(() => Pages.ReadImport(big), "GW16-T08: a file over 5 MiB is refused", "grande");
                string ok = Path.Combine(dir, "ok.json");
                File.WriteAllText(ok, "\uFEFF{\"TargetMax\":190}", new System.Text.UTF8Encoding(true));
                Ok(Pages.ReadImport(ok).StartsWith("{"), "GW16-T08: a normal file is read once, BOM removed");
                var cur = new AppSettings(); cur.EnsureDefaults();
                string curJson = Json.Ser(cur);
                Throws(() => SettingsTransfer.Prepare("{not json", cur, x => false), "GW16-T08: invalid JSON is refused", "");
                Throws(() => SettingsTransfer.Prepare("{\"MainHistoryId\":\"..\\\\evil\"}", cur, x => false), "GW16-T08: an invalid main history ID is refused", "MainHistoryId");
                Throws(() => SettingsTransfer.Prepare("{\"People\":[{\"Id\":\"bad id\"}]}", cur, x => false), "GW16-T08: an invalid person ID is refused", "Id");
                Throws(() => SettingsTransfer.Prepare("{\"People\":[{\"Id\":\"dup\"},{\"Id\":\"DUP\"}]}", cur, x => false), "GW16-T08: duplicate IDs are refused", "duplicate");
                Eq(curJson, Json.Ser(cur), "GW16-T08: a refused import changes nothing");

                // GW16-T09: privacy-reducing choices still need confirmation; consent never comes from a file
                cur.EncryptHistory = true; cur.HideFromCapture = true;
                var f = new AppSettings(); f.EnsureDefaults(); f.EncryptHistory = false; f.HideFromCapture = false; f.LibreAcceptTerms = true; f.NsTrustAll = true;
                var plan = SettingsTransfer.Prepare(Json.Ser(f), cur, x => false);
                Ok(plan.Sensitive.Count >= 2, "GW16-T09: less-private choices are listed for confirmation");
                Ok(!plan.Settings.LibreAcceptTerms && !plan.Settings.NsTrustAll, "GW16-T09: consent and invalid certificates are never imported");

                // GW16-T10: an exported address never carries sign-in parts
                var e = new AppSettings(); e.EnsureDefaults();
                e.NsUrl = "https://user:s3cretpw@ns.example.test:8443/base/?token=tok-abc123&x=1#frag";
                e.People = new List<PersonConfig> { new PersonConfig { Id = "h6exp", NsUrl = "http://who:pw2@192.168.1.50:17580/?secret=zz" } };
                string text = SettingsTransfer.ForExport(e);
                Ok(!text.Contains("s3cretpw") && !text.Contains("tok-abc123") && !text.Contains("frag") && !text.Contains("user:"), "GW16-T10: no user info, token or fragment in the export");
                Ok(!text.Contains("pw2") && !text.Contains("secret=zz"), "GW16-T10: also for other people");
                var back = Json.De<AppSettings>(text);
                Eq("https://ns.example.test:8443/base/", back.NsUrl, "GW16-T10: scheme, host, port and path are kept");
                Eq("http://192.168.1.50:17580/", back.People[0].NsUrl, "GW16-T10: for other people too");
                Eq("https://ns.example.test/x", SettingsTransfer.CleanUrl("https://a@b@ns.example.test/x"), "GW16-T10: every user-info part is removed");
                Eq("ns.example.test/api", SettingsTransfer.CleanUrl("ns.example.test/api?token=1"), "GW16-T10: also without a scheme");
            }
            finally { H6Reset(); try { Directory.Delete(dir, true); } catch { } try { File.Delete(AppSettings.FilePath); } catch { } }
        }

        // ================================================================== GW-17

        static void Test_H6_GW17_T01_T02_MarkerAndCrash()
        {
            long now = H6Now; Gl.Clock = () => now;
            try
            {
                DataStore.Encrypt = true;
                var s = Store("h6d1"); s.Add(Synth(30)); s.Save();
                HistoryIntegrity.ForceTombFailure = true;
                var r = s.Clear(true);
                HistoryIntegrity.ForceTombFailure = false;
                Ok(r.MarkerFailed && !r.Complete, "GW17-T01: a deletion record that cannot be written is reported");
                Eq(30, Vals(s).Count, "GW17-T01: nothing is deleted before the record is durable (memory)");
                Eq(30, Vals(LoadNew("h6d1")).Count, "GW17-T01: nor on disk");
                Ok(!s.DeletionBlocked, "GW17-T01: the history keeps working");
                // a crash right after the record was written
                HistoryIntegrity.CrashAfterMarker = true;
                r = s.Clear(true);
                HistoryIntegrity.CrashAfterMarker = false;
                Ok(r.Pending && !r.Complete, "GW17-T02: an interrupted deletion is pending, not 'done'");
                Ok(HistoryIntegrity.DeletionPending("history_h6d1"), "GW17-T02: the pending record survives a restart");
                var after = LoadNew("h6d1"); // the restart finishes it before reading
                Eq(0, Vals(after).Count, "GW17-T02: after the restart, the deleted readings are not shown");
                Ok(!HistoryIntegrity.DeletionPending("history_h6d1"), "GW17-T02: and the deletion is finished (deterministic recovery)");
                Ok(!File.Exists(Csv("h6d1")) && !File.Exists(Dat("h6d1")), "GW17-T02: the files are gone");
                // a crash before the record: nothing happened
                var s2 = Store("h6d1b"); s2.Add(Synth(5)); s2.Save();
                HistoryIntegrity.ForceTombFailure = true; s2.Clear(true); HistoryIntegrity.ForceTombFailure = false;
                Eq(5, Vals(LoadNew("h6d1b")).Count, "GW17-T02: a crash before the record leaves everything");
            }
            finally { H6Reset(); H6Gone("h6d1", "h6d1b"); }
        }

        static void Test_H6_GW17_T03_T04_ListingAndLockedFiles()
        {
            try
            {
                DataStore.Encrypt = false;
                var s = Store("h6d3"); s.Add(Synth(10)); s.Save();
                HistoryIntegrity.ForceListFailure = true;
                var r = s.Clear(true);
                HistoryIntegrity.ForceListFailure = false;
                Ok(r.ListingIncomplete && r.Pending && !r.Complete, "GW17-T03: a folder that cannot be listed never gives 'all deleted'");
                Ok(s.DeletionBlocked, "GW17-T03: the history stays blocked until it is finished");
                var l = HistoryIntegrity.StemsWithFiles();
                Ok(l.Complete, "GW17-T03: control, the listing works again");
                HistoryIntegrity.ForceListFailure = true;
                Ok(!HistoryIntegrity.StemsWithFiles().Complete && !HistoryIntegrity.ArchivesChecked("history_h6d3").Complete, "GW17-T03: listing failures are reported as incomplete, never as 'none'");
                HistoryIntegrity.ForceListFailure = false;
                Ok(HistoryIntegrity.Resume("history_h6d3").Complete, "GW17-T03: the retry finishes it");

                var s2 = Store("h6d4"); s2.Add(Synth(10)); s2.Save();
                string csv = Csv("h6d4");
                DeleteResultCheck(s2, csv);
                var missing = HistoryIntegrity.DeleteDurably("history_h6none", false, 0, "clear");
                Ok(missing.Complete && missing.Deleted == 0, "GW17-T04: a history with no files is 'nothing to delete', not an error");
                Eq(HistoryIntegrity.Presence.Absent, HistoryIntegrity.Exists(Path.Combine(Paths.Dir, "nope-h6.csv")), "GW17-T04: absent is only 'not found'");
                var refused = HistoryIntegrity.DeleteDurably("..\\evil", false, 0, "clear");
                Ok(refused.MarkerFailed && !refused.Complete, "GW17-T04: an invalid history name is refused, never 'deleted'");
            }
            finally { H6Reset(); DataStore.Encrypt = true; H6Gone("h6d3", "h6d4"); }
        }

        static void DeleteResultCheck(DataStore s2, string csv)
        {
            HistoryIntegrity.DeleteResult r;
            using (new FileStream(csv, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                r = s2.Clear(true);
                Ok(r.Failed > 0 && r.Pending && !r.Complete, "GW17-T04: a locked file is counted as failed, the deletion stays pending");
            }
            Ok(s2.DeletionBlocked, "GW17-T04: meanwhile the history is neither shown nor saved");
            var again = HistoryIntegrity.Resume("history_h6d4");
            Ok(again != null && again.Complete, "GW17-T04: a safe retry finishes it");
        }

        static void Test_H6_GW17_T05_T06_T07_Cutoffs()
        {
            long now = H6Now; Gl.Clock = () => now;
            var src = new H6Src();
            Engine e = null;
            try
            {
                DataStore.Encrypt = true;
                e = H6Engine("h6d5", src);
                var l = new List<GlucoseValue>();
                for (int i = 0; i < 20; i++) l.Add(new GlucoseValue(now - (20 - i) * 300000L, 100 + i));
                e.Store.Add(l);
                src.F = (a, b) => Rd(now - 1000, 150);
                e.Poll();
                var cached = e.Store.RawCurrent;
                // an old poll that is still running when the history is deleted
                src.F = (a, b) => { e.Store.Clear(true); b.Add(l); return Rd(now - 1000, 150); };
                e.Poll();
                Eq(0, Vals(e.Store).Count, "GW17-T05: an in-flight poll cannot bring deleted readings back");
                Ok(e.Store.Current == null && !e.IsLive(cached), "GW17-T05: nor the old cached current value");
                e.Store.Add(l);
                Eq(0, Vals(e.Store).Count, "GW17-T05: a delayed backfill of deleted readings is refused");
                e.Stop(); e = null;
                var reloaded = LoadNew("h6d5");
                Eq(0, Vals(reloaded).Count, "GW17-T05: and after a restart nothing returns");
                reloaded.Add(new[] { new GlucoseValue(now + 60000 - 120000 + 300000, 130) });
                now += 600000;
                reloaded.Add(new[] { new GlucoseValue(now - 1000, 131) });
                Ok(Vals(reloaded).Any(v => v.Mgdl == 131), "GW17-T06: a new reading after the cutoff is accepted");
                var isolated = Store("h6d6"); isolated.Add(l);
                Eq(20, Vals(isolated).Count, "GW17-T06: a separate (new person's) history takes its legitimate backfill");

                // GW17-T07: clock back and repeated clear never lower the boundary; a far-future reading on disk never pushes it years ahead
                long cut1 = reloaded.DeletedBefore;
                now -= 2 * 3600000L;
                reloaded.Clear(true);
                Ok(reloaded.DeletedBefore >= cut1, "GW17-T07: a clear with the clock set back never lowers the boundary");
                bool unknown;
                Ok(HistoryIntegrity.CutoffOf("history_h6d5", out unknown) >= cut1 && !unknown, "GW17-T07: on disk too");
                var fut = Store("h6d7");
                fut.Merge(new[] { new GlucoseValue(now + 365L * 24 * 3600000, 120), new GlucoseValue(now - 60000, 110) });
                fut.Save();
                fut.Clear(true);
                Ok(fut.DeletedBefore <= now + ReadingRules.StoreAheadMs, "GW17-T07: an invalid future reading never sets the boundary (no indefinite suppression)");
            }
            finally { if (e != null) e.Stop(); H6Reset(); H6Gone("h6d5", "h6d6", "h6d7"); }
        }

        static void Test_H6_GW17_T08_T12_Scope()
        {
            try
            {
                DataStore.Encrypt = true;
                var a = Store("h6s1"); a.Add(Synth(5)); a.Save();
                var b = Store("h6s10"); b.Add(Synth(5)); b.Save(); // similarly named
                DataStore.Encrypt = false;
                var c = Store("h6s1x"); c.Add(Synth(5)); c.Save();
                DataStore.Encrypt = true;
                string unrelated = Path.Combine(Paths.Dir, "history_h6s1.csv.notes.txt");
                File.WriteAllText(unrelated, "keep");
                string arch = Path.Combine(Paths.Dir, HistoryIntegrity.CopyArchive(Csv("h6s1x"), "damaged"));
                Ok(arch != null, "GW17-T08: setup, a recovery copy");
                var r = DataStore.DeleteFiles("history_h6s1.csv", false);
                Ok(r.Complete, "GW17-T08: the selected history is deleted");
                Eq(5, Vals(LoadNew("h6s10")).Count, "GW17-T08: a similarly named history is untouched");
                Eq(5, Vals(LoadNew("h6s1x")).Count, "GW17-T08: another plain history is untouched");
                Ok(File.Exists(unrelated), "GW17-T08: an unrelated file is untouched");
                var s = new AppSettings(); s.EnsureDefaults(); s.MainHistoryId = "h6s10";
                var inactive = HistoryIds.Inactive(s);
                Ok(inactive.Complete && inactive.Names.Contains("history_h6s1x"), "GW17-T08: unused (orphan) histories are found for 'delete all history'");
                Ok(!inactive.Names.Contains("history_h6s10"), "GW17-T08: the active history is not listed as unused");
                // archive retention: deleting without archives keeps them and says how many
                r = DataStore.DeleteFiles("history_h6s1x.csv", false);
                Ok(r.ArchivesKept >= 1, "GW17-T08: recovery copies are kept unless selected, and counted");
                Ok(File.Exists(arch), "GW17-T08: the copy is still there");
                // GW17-T12: archive-only deletion leaves the key, the settings and other files
                string key = Path.Combine(Paths.Dir, "history.key");
                bool hadKey = File.Exists(key);
                var ar = HistoryIntegrity.DeleteArchives("history_h6s1x");
                Ok(ar.Complete && !File.Exists(arch), "GW17-T12: archive-only deletion removes only the copies");
                Ok(File.Exists(key) == hadKey, "GW17-T12: the shared history key is never deleted");
                Eq(5, Vals(LoadNew("h6s10")).Count, "GW17-T12: other histories untouched");
                Ok(File.Exists(unrelated), "GW17-T12: unrelated files untouched");
                File.Delete(unrelated);
            }
            finally { H6Reset(); DataStore.Encrypt = true; H6Gone("h6s1", "h6s10", "h6s1x"); }
        }

        static void Test_H6_GW17_T09_T10_CapsAndCorruption()
        {
            try
            {
                DataStore.Encrypt = true;
                // more deletions than integrity.json can hold: every history keeps its own boundary
                var stems = new List<string>();
                for (int i = 0; i < 70; i++) { string id = "h6cap" + i; stems.Add(id); var s = Store(id); s.Add(Synth(2)); s.Save(); s.Clear(false); }
                bool all = stems.All(id => { bool u; return HistoryIntegrity.CutoffOf("history_" + id, out u) > 0 && !u; });
                Ok(all, "GW17-T09: 70 deletions (more than the old cap of 64) all keep their boundary");
                var first = Store(stems[0]); first.Load();
                first.Add(Synth(2));
                Eq(0, Vals(first).Count, "GW17-T09: the oldest one still refuses a replay");
                foreach (var id in stems) H6Gone(id);

                // a corrupt deletion record: visible unknown state, nothing read, written or deleted silently
                var c = Store("h6corr"); c.Add(Synth(8)); c.Save();
                File.WriteAllText(Path.Combine(Paths.Dir, HistoryIntegrity.TombName("history_h6corr")), "{corrupt");
                var cl = LoadNew("h6corr");
                Ok(cl.DeletionRecordUnreadable && cl.DeletionBlocked, "GW17-T10: an unreadable deletion record is shown as unknown");
                Eq(0, Vals(cl).Count, "GW17-T10: the history is not shown meanwhile");
                Ok(File.Exists(Dat("h6corr")) || File.Exists(Csv("h6corr")), "GW17-T10: and its files are not deleted silently");
                cl.Add(Synth(3)); cl.Save();
                Ok(File.Exists(Dat("h6corr")) || File.Exists(Csv("h6corr")), "GW17-T10: nor overwritten by a save");
                var res = cl.ResolveUnknownDeletion(true);
                Ok(res != null && !cl.DeletionBlocked, "GW17-T10: the user can keep it");
                Eq(8, Vals(cl).Count, "GW17-T10: and every stored reading is back");
                Ok(Directory.GetFiles(Paths.Dir, "history_h6corr.deleted.json.bad-*").Length == 1, "GW17-T10: the unreadable record is kept aside, not erased");
                var c2 = Store("h6corr2"); c2.Add(Synth(4)); c2.Save();
                File.WriteAllText(Path.Combine(Paths.Dir, HistoryIntegrity.TombName("history_h6corr2")), "garbage");
                var c2l = LoadNew("h6corr2");
                var del = c2l.ResolveUnknownDeletion(false);
                Ok(del != null && !File.Exists(Dat("h6corr2")) && !File.Exists(Csv("h6corr2")), "GW17-T10: or delete it");
            }
            finally { H6Reset(); H6Gone("h6corr", "h6corr2"); foreach (var f in Directory.GetFiles(Paths.Dir, "history_h6corr*")) try { File.Delete(f); } catch { } }
        }

        static void Test_H6_GW17_T11_T13_RestoreAndStress()
        {
            long now = H6Now; Gl.Clock = () => now;
            try
            {
                DataStore.Encrypt = true;
                var s = Store("h6r1");
                var old = new List<GlucoseValue>();
                for (int i = 0; i < 100; i++) old.Add(new GlucoseValue(now - (100 - i) * 300000L, 90 + i % 50));
                s.Add(old); s.Save();
                s.Clear(true);
                Eq(100, s.Merge(old), "GW17-T11: an explicit restore of the user's backup is taken in");
                s.Save();
                Eq(100, Vals(LoadNew("h6r1")).Count, "GW17-T11: and kept after a restart");
                var replay = LoadNew("h6r1");
                replay.Add(new[] { new GlucoseValue(now - 7 * 300000L + 1000, 77) });
                Ok(!Vals(replay).Any(v => v.Mgdl == 77), "GW17-T11: an ordinary provider replay from before the deletion is still refused");

                // GW17-T13: saves, deletions, listings and reloads at the same time
                var stress = Store("h6st");
                stress.Add(Synth(50)); stress.Save();
                var errors = new List<string>();
                var threads = new List<Thread>
                {
                    new Thread(() => { for (int i = 0; i < 30; i++) try { stress.Add(new[] { new GlucoseValue(Gl.Now() + i, 100) }); stress.Save(); } catch (Exception ex) { lock (errors) errors.Add(ex.GetType().Name); } }),
                    new Thread(() => { for (int i = 0; i < 5; i++) try { stress.Clear(i % 2 == 0); } catch (Exception ex) { lock (errors) errors.Add(ex.GetType().Name); } }),
                    new Thread(() => { for (int i = 0; i < 30; i++) try { HistoryIntegrity.HistoryStems(); HistoryIds.Inactive(new AppSettings()); } catch (Exception ex) { lock (errors) errors.Add(ex.GetType().Name); } }),
                    new Thread(() => { for (int i = 0; i < 10; i++) try { LoadNew("h6st"); } catch (Exception ex) { lock (errors) errors.Add(ex.GetType().Name); } }),
                };
                foreach (var t in threads) t.Start();
                bool done = threads.All(t => t.Join(30000));
                Ok(done, "GW17-T13: no deadlock");
                lock (errors) Eq(0, errors.Count, "GW17-T13: no exception (" + string.Join(",", errors) + ")");
                var final = stress.Clear(true);
                Ok(final.Complete, "GW17-T13: a final deletion completes");
                var after = LoadNew("h6st");
                Eq(0, Vals(after).Count, "GW17-T13: and nothing is resurrected after a restart");
                Ok(!HistoryIntegrity.DeletionPending("history_h6st"), "GW17-T13: no false 'pending' left");
            }
            finally { H6Reset(); H6Gone("h6r1", "h6st"); }
        }
    }
}
