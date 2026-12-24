// Regression tests for the final planned hardening cycle (v2.10.4 candidate): GW-18 the old connection is fenced before a
// new one is committed, GW-19 a deletion whose last step failed never eats readings taken in afterwards, GW-20 the patient a
// provider actually follows is bound and never silently swapped, GW-21 every history (unused ones too) is converted, backed up
// and deleted truthfully, GW-22 every PhoneBox message passes one check when it is sent. Test names carry the handoff's
// scenario IDs. Synthetic values, fake providers and a temporary data folder only; no network except loopback.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using System.Threading;

namespace GlucoPC.Tests
{
    static partial class Runner
    {
        static void H8Reset()
        {
            H6Reset();
            HistoryIntegrity.ForceFinalTombFailure = false;
            HistoryIntegrity.ForceTombReadbackFailure = false;
            HistoryIntegrity.CrashAfterRecordCopy = false;
            DataStore.RecoverEveryMs = 60000;
            PhoneBox.BeforeDispatch = null;
            DataStore.Encrypt = true;
        }

        /// <summary>Main settings on disk (no save hook): the connection can be committed like GlucoWin does.</summary>
        static AppSettings H8Disk(string historyId, string user)
        {
            try { File.Delete(AppSettings.FilePath); } catch { }
            var s = new AppSettings(); s.EnsureDefaults();
            s.Source = "libre"; s.LibreUserEnc = Crypto.Protect(user); s.LibrePassEnc = Crypto.Protect("pw");
            s.MainHistoryId = historyId;
            s.Save();
            return s;
        }

        // ================================================================== GW-18

        static void Test_H8_GW18_T01_T02_OldEngineNeverFetchesTheNewConnection()
        {
            long now = H6Now; Gl.Clock = () => now;
            Engine e = null, e2 = null;
            try
            {
                var s = H8Disk("h8a1", "a@example.test");
                var src = new H6Src();
                string seenUser = null;
                src.F = (snap, st) => { seenUser = Crypto.Unprotect(snap.LibreUserEnc); st.Add(new[] { new GlucoseValue(now - 600000, 101) }); return Rd(now - 60000, 120); };
                e = new Engine(s); e.SourceFactory = () => src;
                Ok(e.Bound, "GW18-T01: setup, a new engine is bound to the committed connection");
                var inCommit = new ManualResetEvent(false); var release = new ManualResetEvent(false);
                var ct = new Thread(() => s.CommitSource(() => { inCommit.Set(); release.WaitOne(5000); s.LibreUserEnc = Crypto.Protect("b@example.test"); s.MainHistoryId = "h8a1b"; }));
                ct.Start();
                Ok(inCommit.WaitOne(5000), "GW18-T01: barrier, the commit has begun");
                // the old engine starts a poll in the middle of the commit (the worst case: it was not stopped first)
                var pt = new Thread(() => e.Poll()); pt.Start();
                Thread.Sleep(150);
                release.Set();
                ct.Join(5000); pt.Join(5000);
                Eq(0, src.Calls, "GW18-T01: the old engine never fetched with the new connection's settings");
                Eq(0, Vals(e.Store).Count, "GW18-T01: nothing was written into the old history");
                Ok(!File.Exists(Dat("h8a1b")) && !File.Exists(Csv("h8a1b")), "GW18-T01: nor into the new one by the old engine");
                Ok(!e.Bound, "GW18-T02: the old engine knows it is no longer bound");
                // GW18-T02: a poll that took its copy before the commit, and a poll after it, both refuse the mismatch
                e.Poll();
                Eq(0, src.Calls, "GW18-T02: a later poll of the old engine fetches nothing either");
                // control: a new engine made for the new connection polls it, into the new history
                e2 = new Engine(s); e2.SourceFactory = () => src;
                e2.Poll();
                Eq(1, src.Calls, "GW18-T01 control: the new engine fetches");
                Eq("b@example.test", seenUser, "GW18-T02: with the new connection's settings");
                Ok(e2.Store.FileName == "history_h8a1b.csv" && Vals(e2.Store).Count == 2, "GW18-T02: into the history committed with it");
                Ok(e2.Store.Current != null && e2.IsLive(e2.Store.Current), "GW18-T01 control: and shows it");
            }
            finally { if (e != null) e.Stop(); if (e2 != null) e2.Stop(); H8Reset(); try { File.Delete(AppSettings.FilePath); } catch { } H6Gone("h8a1", "h8a1b"); }
        }

        static void Test_H8_GW18_T03_InFlightOldPollIsRejected()
        {
            long now = H6Now; Gl.Clock = () => now;
            Engine e = null;
            try
            {
                var s = H8Disk("h8a3", "a@example.test");
                var src = new H6Src();
                var inside = new ManualResetEvent(false); var go = new ManualResetEvent(false);
                src.F = (snap, st) =>
                {
                    inside.Set(); go.WaitOne(5000);
                    st.Add(new[] { new GlucoseValue(now - 600000, 101), new GlucoseValue(now - 300000, 105) }); // backfill after the commit
                    snap.LibreStateEnc = Crypto.Protect("old-session"); snap.Save();
                    return Rd(now - 60000, 120);
                };
                e = new Engine(s); e.SourceFactory = () => src;
                int fired = 0; e.NewValue += r => fired++;
                var pt = new Thread(() => e.Poll()); pt.Start();
                Ok(inside.WaitOne(5000), "GW18-T03: setup, the old poll is inside the provider");
                Ok(s.CommitSource(() => { s.LibreUserEnc = Crypto.Protect("b@example.test"); s.MainHistoryId = "h8a3b"; s.LibreStateEnc = ""; }), "GW18-T03: setup, a new connection is committed meanwhile");
                go.Set(); pt.Join(5000);
                Eq(0, Vals(e.Store).Count, "GW18-T03: the backfill the old poll returned after the commit is not stored");
                Ok(e.Store.Current == null && fired == 0, "GW18-T03: its current value is neither shown nor published");
                Eq("", s.LibreStateEnc ?? "", "GW18-T03: its session is not written into the new connection");
                Ok(!File.Exists(Dat("h8a3")) && !File.Exists(Csv("h8a3")), "GW18-T03: nothing reached the disk");
            }
            finally { if (e != null) e.Stop(); H8Reset(); try { File.Delete(AppSettings.FilePath); } catch { } H6Gone("h8a3", "h8a3b"); }
        }

        static void Test_H8_GW18_T04_T05_T08_SwitchAndFailedCommit()
        {
            long now = H6Now; Gl.Clock = () => now;
            Engine e1 = null, e2 = null, e3 = null;
            FileStream lk = null;
            try
            {
                var s = H8Disk("h8a4", "a@example.test");
                var src = new H6Src();
                src.F = (snap, st) => Rd(now - 60000, Crypto.Unprotect(snap.LibreUserEnc) == "a@example.test" ? 111 : 222);
                e1 = new Engine(s); e1.SourceFactory = () => src;
                e1.Poll(); e1.Store.Save();
                // GW18-T05: the commit fails (a full disk): the engine was stopped first, as GlucoWin does; a new engine on
                // the old committed connection takes over, and the draft is never activated
                e1.Stop();
                int v0 = s.MainVersion;
                AppSettings.ForceSaveFailure = true;
                Ok(!s.CommitSource(() => { s.LibreUserEnc = Crypto.Protect("b@example.test"); s.MainHistoryId = "h8a4b"; }), "GW18-T05: setup, the commit fails");
                AppSettings.ForceSaveFailure = false;
                Eq(v0, s.MainVersion, "GW18-T05: a failed commit is not a new connection");
                Ok(Crypto.Unprotect(s.LibreUserEnc) == "a@example.test" && s.MainHistoryId == "h8a4", "GW18-T05: the last committed pair is intact in memory");
                var disk = Json.De<AppSettings>(File.ReadAllText(AppSettings.FilePath));
                Ok(Crypto.Unprotect(disk.LibreUserEnc) == "a@example.test" && disk.MainHistoryId == "h8a4", "GW18-T05/T06: and on disk (old pair or new pair, never a mix)");
                e2 = new Engine(s); e2.SourceFactory = () => src;
                now += 300000;
                e2.Poll();
                Ok(e2.Bound && e2.Store.FileName == "history_h8a4.csv", "GW18-T05: the restarted engine polls the old connection again");
                Eq(111, e2.Store.Current.Mgdl, "GW18-T05: with the old account's readings");
                // GW18-T08: a reading only in memory (its file is locked) when the connection changes stays with its history
                e2.Store.Save();
                lk = new FileStream(Dat("h8a4"), FileMode.Open, FileAccess.Read, FileShare.None);
                now += 300000;
                e2.Poll();
                e2.Stop();
                Ok(DataStore.CarriedCount("history_h8a4") >= 1, "GW18-T08: setup, a reading is kept in memory for the old history");
                // GW18-T04: the switch to another account writes only into the new history
                Ok(s.CommitSource(() => { s.LibreUserEnc = Crypto.Protect("b@example.test"); s.MainHistoryId = "h8a4b"; }), "GW18-T04: setup, the new connection is committed");
                e3 = new Engine(s); e3.SourceFactory = () => src;
                now += 300000;
                e3.Poll(); e3.Store.Save();
                Ok(Vals(e3.Store).All(x => x.Mgdl == 222), "GW18-T04: the new history holds only the new account's readings");
                Ok(DataStore.CarriedCount("history_h8a4") >= 1, "GW18-T08: the old history's unsaved reading is not taken into the new one");
                lk.Dispose(); lk = null;
                var back = LoadNew("h8a4");
                Ok(Vals(back).Count == 3 && Vals(back).All(x => x.Mgdl == 111), "GW18-T08/T04: it goes back to its own history, which holds only the old account's readings");
                back.Close();
            }
            finally { if (lk != null) lk.Dispose(); foreach (var x in new[] { e1, e2, e3 }) if (x != null) x.Stop(); H8Reset(); try { File.Delete(AppSettings.FilePath); } catch { } H6Gone("h8a4", "h8a4b"); }
        }

        static void Test_H8_GW18_T07_ConcurrentSavesCommitsAndPolls()
        {
            long now = H6Now; Gl.Clock = () => now;
            Engine e = null;
            try
            {
                var s = H8Disk("h8a7", "a@example.test");
                var src = new H6Src();
                src.F = (snap, st) => Rd(now - 60000, 120);
                e = new Engine(s); e.SourceFactory = () => src;
                var errors = new List<Exception>();
                var threads = new List<Thread>();
                for (int i = 0; i < 3; i++)
                {
                    int k = i;
                    threads.Add(new Thread(() =>
                    {
                        try
                        {
                            for (int j = 0; j < 15; j++)
                            {
                                if (k == 0) s.Save();
                                else if (k == 1) s.CommitSource(() => { s.People = new List<PersonConfig>(); s.TargetMax = 180 + j; });
                                else e.Poll();
                            }
                        }
                        catch (Exception ex) { lock (errors) errors.Add(ex); }
                    }));
                }
                foreach (var t in threads) t.Start();
                bool joined = threads.All(t => t.Join(20000));
                Ok(joined, "GW18-T07: saves, commits of other settings and polls at once never deadlock (bounded: 15 rounds each, 20 s)");
                Eq(0, errors.Count, "GW18-T07: and never throw");
                Ok(e.Bound, "GW18-T07: commits that do not change the main connection keep the engine bound (no needless restart)");
                Ok(s.CommitSource(() => { s.LibreUserEnc = Crypto.Protect("b@example.test"); s.MainHistoryId = "h8a7b"; }), "GW18-T07: setup, the main connection changes");
                Ok(!e.Bound, "GW18-T07: then the engine is no longer bound");
                var cur = e.Store.Current;
                Ok(cur == null || !e.IsLive(cur), "GW18-T07: and its value is not live any more (queued UI or PhoneBox work drops it)");
            }
            finally { if (e != null) e.Stop(); H8Reset(); try { File.Delete(AppSettings.FilePath); } catch { } H6Gone("h8a7", "h8a7b"); }
        }

        // ================================================================== GW-19

        static void Test_H8_GW19_T01_T02_FinalRecordFailureKeepsHistoryBlocked()
        {
            long now = H6Now; Gl.Clock = () => now;
            try
            {
                // T01: the first record cannot be written: nothing is deleted
                var a = Store("h8b1"); a.Add(new[] { new GlucoseValue(now - 600000, 100), new GlucoseValue(now - 300000, 110) }); a.Save();
                HistoryIntegrity.ForceTombFailure = true;
                var r1 = a.Clear(false);
                HistoryIntegrity.ForceTombFailure = false;
                Ok(r1.MarkerFailed && !r1.Complete, "GW19-T01: a failed first record is reported");
                Eq(2, Vals(a).Count, "GW19-T01: the readings in memory are kept");
                Eq(2, Vals(LoadNew("h8b1")).Count, "GW19-T01: and on disk");
                Ok(!a.DeletionBlocked, "GW19-T01: the history keeps working");

                // T02: only the final record fails, after every file was deleted
                var s = Store("h8b2"); s.Add(new[] { new GlucoseValue(now - 600000, 100), new GlucoseValue(now - 300000, 110) }); s.Save();
                HistoryIntegrity.ForceFinalTombFailure = true;
                var r = s.Clear(false);
                HistoryIntegrity.ForceFinalTombFailure = false;
                Ok(r.FinalizeFailed && r.Pending && !r.Complete, "GW19-T02: a failed final record is reported as pending, not finished");
                Ok(!File.Exists(Dat("h8b2")) && !File.Exists(Csv("h8b2")), "GW19-T02: setup, the files are gone");
                HistoryIntegrity.TombState st;
                var t = HistoryIntegrity.ReadTomb("history_h8b2", out st);
                Ok(st == HistoryIntegrity.TombState.Ok && t.Pending, "GW19-T02: setup, the record on disk still says pending");
                Ok(s.DeletionBlocked, "GW19-T02: the history stays blocked");
                now += 600000;
                Eq(DataStore.AddOutcome.Rejected, s.AddOne(new GlucoseValue(now - 1000, 120), s.Generation), "GW19-T02: no new reading is taken in while the deletion is pending");
                s.Save();
                Ok(!File.Exists(Dat("h8b2")) && !File.Exists(Csv("h8b2")), "GW19-T02: nothing is written into the pending deletion's scope");
                // the retry finishes it, then new readings are kept, also across a restart
                DataStore.RecoverEveryMs = 0;
                s.RetryPendingDeletion();
                Ok(!s.DeletionBlocked, "GW19-T02: a retry finishes the deletion and unblocks the history");
                t = HistoryIntegrity.ReadTomb("history_h8b2", out st);
                Ok(st == HistoryIntegrity.TombState.Ok && !t.Pending, "GW19-T02: the record now says finished");
                Eq(DataStore.AddOutcome.Inserted, s.AddOne(new GlucoseValue(now - 1000, 120), s.Generation), "GW19-T02: new readings are taken in again");
                s.Save();
                Ok(File.Exists(Dat("h8b2")), "GW19-T02: and written");
                HistoryIntegrity.ResumeAll(); // as at the next start
                Eq(1, Vals(LoadNew("h8b2")).Count, "GW19-T02: a reading saved after the deletion finished is never deleted by a restart");
            }
            finally { H8Reset(); H6Gone("h8b1", "h8b2"); }
        }

        static void Test_H8_GW19_T03_T04_ReadBackFailureAndRestart()
        {
            long now = H6Now; Gl.Clock = () => now;
            try
            {
                // T03: the final record was written, but could not be read back
                var s = Store("h8b3"); s.Add(new[] { new GlucoseValue(now - 600000, 100) }); s.Save();
                HistoryIntegrity.ForceTombReadbackFailure = true;
                var r = s.Clear(false);
                HistoryIntegrity.ForceTombReadbackFailure = false;
                Ok(r.FinalizeFailed && !r.Complete && s.DeletionBlocked, "GW19-T03: an unconfirmed final record keeps the history blocked");
                HistoryIntegrity.TombState st;
                var t = HistoryIntegrity.ReadTomb("history_h8b3", out st);
                Ok(st == HistoryIntegrity.TombState.Ok && !t.Pending, "GW19-T03: setup, the record on disk does say finished");
                DataStore.RecoverEveryMs = 0;
                s.RetryPendingDeletion();
                Ok(!s.DeletionBlocked, "GW19-T03: the retry reads the finished record and unblocks, without deleting again");
                now += 600000;
                s.AddOne(new GlucoseValue(now - 1000, 120), s.Generation); s.Save();
                HistoryIntegrity.ResumeAll();
                Eq(1, Vals(LoadNew("h8b3")).Count, "GW19-T03: readings saved after it are never deleted");

                // T04: GlucoWin closes while the final record is pending; the next start finishes it before reading
                var p = Store("h8b4"); p.Add(new[] { new GlucoseValue(now - 600000, 100) }); p.Save();
                HistoryIntegrity.ForceFinalTombFailure = true;
                p.Clear(false); p.Close();
                HistoryIntegrity.ForceFinalTombFailure = false;
                var q = LoadNew("h8b4");
                Ok(!q.DeletionBlocked && Vals(q).Count == 0, "GW19-T04: after a restart the pending deletion is finished first");
                q.AddOne(new GlucoseValue(now - 500, 130), q.Generation); q.Save();
                HistoryIntegrity.ResumeAll();
                Eq(1, Vals(LoadNew("h8b4")).Count, "GW19-T04: a reading saved after that survives the next start");
                // T04: a crash right after the first record (existing hook): the next start finishes it, nothing old comes back
                var c = Store("h8b4c"); c.Add(new[] { new GlucoseValue(now - 600000, 100) }); c.Save(); c.Close();
                HistoryIntegrity.CrashAfterMarker = true;
                HistoryIntegrity.DeleteDurably("history_h8b4c", false, now, "clear");
                HistoryIntegrity.CrashAfterMarker = false;
                Ok(File.Exists(Dat("h8b4c")), "GW19-T04: setup, the crash left the file");
                Eq(0, Vals(LoadNew("h8b4c")).Count, "GW19-T04: the next start finishes the deletion before reading");
            }
            finally { H8Reset(); H6Gone("h8b3", "h8b4", "h8b4c"); }
        }

        static void Test_H8_GW19_T08_RestoreAfterAndDuringDeletion()
        {
            long now = H6Now; Gl.Clock = () => now;
            try
            {
                var old = Enumerable.Range(0, 10).Select(i => new GlucoseValue(now - (20 - i) * 300000L, 100 + i)).ToList();
                // complete deletion, then an explicit restore of the user's backup: kept, also after a restart
                var s = Store("h8b8"); s.Add(old); s.Save();
                s.Clear(false);
                Eq(10, s.Merge(old), "GW19-T08: an explicit restore after a finished deletion is taken in");
                Ok(s.Saved, "GW19-T08: and saved");
                HistoryIntegrity.ResumeAll();
                Eq(10, Vals(LoadNew("h8b8")).Count, "GW19-T08: it survives a restart");
                s.Add(new[] { new GlucoseValue(old[0].Time - 150000, 150) }); // measured before the deletion, not near a kept reading
                Ok(Vals(s).All(x => x.Mgdl != 150), "GW19-T08: while a provider's replay of deleted readings is still refused");
                // pending deletion: a restore does not get in, and the restore says so
                var p = Store("h8b8p"); p.Add(old); p.Save();
                HistoryIntegrity.ForceFinalTombFailure = true;
                p.Clear(false);
                HistoryIntegrity.ForceFinalTombFailure = false;
                Ok(p.DeletionBlocked, "GW19-T08: setup, the deletion is pending");
                Eq(0, p.Merge(old), "GW19-T08: a restore cannot bypass a pending deletion");
                Eq(0, Vals(p).Count, "GW19-T08: nothing is taken in");
                Ok(!File.Exists(Dat("h8b8p")) && !File.Exists(Csv("h8b8p")), "GW19-T08: nor written");
                string pages = File.ReadAllText(@"src\Pages.cs");
                Ok(pages.Contains("if (a == 0 && st.DeletionBlocked) { notSaved += g.Value.Count; continue; }"), "GW19-T08/GW21-T08: the restore counts those readings as not saved, never as already there");
                DataStore.RecoverEveryMs = 0;
                p.RetryPendingDeletion();
                Eq(10, p.Merge(old), "GW19-T08: once the deletion has finished, the same restore is taken in");
            }
            finally { H8Reset(); H6Gone("h8b8", "h8b8p"); }
        }

        static void Test_H8_GW19_T05_ConcurrentSaveAndClear()
        {
            long now = H6Now; Gl.Clock = () => now;
            try
            {
                var a = Store("h8b5"); a.Add(Enumerable.Range(0, 20).Select(i => new GlucoseValue(now - (40 - i) * 300000L, 100 + i))); a.Save();
                var b = LoadNew("h8b5"); // a second copy of the same history (the window, an export)
                var errors = new List<Exception>();
                var stop = false;
                var saver = new Thread(() =>
                {
                    try { int i = 0; while (!Volatile.Read(ref stop)) { a.Add(new[] { new GlucoseValue(now - 290000 + (i++ % 50) * 1000, 120) }); a.Save(); a.Convert(); } }
                    catch (Exception ex) { lock (errors) errors.Add(ex); }
                });
                saver.Start();
                Thread.Sleep(50);
                var r = b.Clear(false);
                b.Clear(false); // repeated
                Thread.Sleep(50);
                Volatile.Write(ref stop, true);
                Ok(saver.Join(10000), "GW19-T05: concurrent save, convert and clear never deadlock");
                Eq(0, errors.Count, "GW19-T05: and never throw");
                long cut = b.DeletedBefore;
                Ok(r.Complete && cut > 0, "GW19-T05: setup, the deletion finished");
                a.Close();
                var after = Vals(LoadNew("h8b5"));
                Ok(after.All(x => x.Time > cut), "GW19-T05: no deleted reading came back (" + after.Count + " readings after the cutoff)");
            }
            finally { H8Reset(); H6Gone("h8b5"); }
        }

        static void Test_H8_GW19_T06_RetryWhileEveryReadingIsRefused()
        {
            long now = H6Now; Gl.Clock = () => now;
            Engine e = null;
            try
            {
                var src = new H6Src();
                e = H6Engine("h8b6", src);
                src.F = (a, b) => Rd(now - 60000, 120);
                e.Poll(); e.Store.Save();
                HistoryIntegrity.ForceFinalTombFailure = true; // e.g. the record was locked by a scanner
                e.Store.Clear(false);
                HistoryIntegrity.ForceFinalTombFailure = false; // the lock is gone
                Ok(e.Store.DeletionBlocked, "GW19-T06: setup, the history is blocked");
                DataStore.RecoverEveryMs = 0;
                now += 300000;
                src.F = (a, b) => Rd(now - 30000, 125);
                e.Poll(); // no Save is ever reached while blocked: the poll itself retries
                Ok(!e.Store.DeletionBlocked, "GW19-T06: the next poll finishes the deletion without a restart");
                Ok(e.Store.Current != null && e.Store.Current.Mgdl == 125, "GW19-T06: and new readings are shown again");
            }
            finally { if (e != null) e.Stop(); H8Reset(); H6Gone("h8b6"); }
        }

        static void Test_H8_GW19_T07_CutoffNeverLowered()
        {
            long now = H6Now; Gl.Clock = () => now;
            try
            {
                var s = Store("h8b7"); s.Add(new[] { new GlucoseValue(now - 60000, 100) }); s.Save();
                s.Clear(false);
                long c1 = s.DeletedBefore;
                now -= 48 * 3600000L; // the clock is set back two days
                s.Clear(false); // repeated deletion of an empty history
                Ok(s.DeletedBefore >= c1, "GW19-T07: a later deletion with the clock set back never lowers the boundary");
                HistoryIntegrity.TombState st;
                var t = HistoryIntegrity.ReadTomb("history_h8b7", out st);
                Ok(st == HistoryIntegrity.TombState.Ok && t.Cutoff >= c1 && !t.Pending, "GW19-T07: nor on disk");
                Eq(DataStore.AddOutcome.Rejected, s.AddOne(new GlucoseValue(c1 - 1000, 99), s.Generation), "GW19-T07: a replayed deleted reading is still refused");
            }
            finally { H8Reset(); H6Gone("h8b7"); }
        }

        // ================================================================== GW-20

        /// <summary>A provider that follows the patient GlucoWin binds, like LibreLinkUp and Medtrum.</summary>
        sealed class H8PatSrc : Source
        {
            public Dictionary<string, string> Patients = new Dictionary<string, string>();
            public bool Med;
            public long Now;
            public override string Name { get { return "h8pat"; } }
            public override Reading Fetch(AppSettings s, DataStore st)
            {
                string pid = Med
                    ? ResolvePatient(s.MedPatientId, s.MedBoundEnc, Patients, b => { s.MedBoundEnc = b; s.Save(); })
                    : ResolvePatient(s.LibrePatientId, s.LibreBoundEnc, Patients, b => { s.LibreBoundEnc = b; s.Save(); });
                if (BoundNow) return null;
                if (pid == null) { LastError = "no patient"; return null; }
                int mg = pid == "A" ? 111 : 222;
                st.Add(new[] { new GlucoseValue(Now - 600000, mg), new GlucoseValue(Now - 300000, mg) });
                return new Reading { Time = Now - 60000, Mgdl = mg, Source = Name };
            }
        }

        static void H8PatientScenario(bool med, string id)
        {
            long now = H6Now; Gl.Clock = () => now;
            Engine e = null;
            string tag = med ? "GW20-T04 (Medtrum)" : "GW20-T03 (LibreLinkUp)";
            try
            {
                var src = new H8PatSrc { Med = med, Now = now };
                src.Patients["A"] = "Patient A";
                e = H6Engine(id, null); e.SourceFactory = () => src;
                // the existing history of this connection (written before 2.10.4, with no binding: GW20-T08)
                e.Store.Add(new[] { new GlucoseValue(now - 3600000, 99) }); e.Store.Save();
                e.Poll();
                Eq(1, Vals(e.Store).Count, tag + ": the first poll binds the only patient and takes nothing in yet");
                Ok(!string.IsNullOrEmpty(med ? e.S.MedBoundEnc : e.S.LibreBoundEnc), tag + ": the binding is kept in the settings");
                Ok(Crypto.Unprotect(med ? e.S.MedBoundEnc : e.S.LibreBoundEnc) == "A", tag + ": protected, and it is patient A");
                Ok(!(med ? e.S.MedBoundEnc : e.S.LibreBoundEnc).Contains("A\""), tag + ": not stored as plain text");
                e.Poll();
                Ok(Vals(e.Store).Count == 4 && e.Store.Current != null && e.Store.Current.Mgdl == 111, tag + ": then A's readings are taken in (" + Vals(e.Store).Count + ")");
                Ok(Vals(e.Store).Any(x => x.Mgdl == 99), "GW20-T08: the readings stored before the binding are kept");
                // the account's only patient is now B
                src.Patients.Clear(); src.Patients["B"] = "Patient B";
                now += 600000; src.Now = now;
                e.Poll();
                Ok(Vals(e.Store).All(x => x.Mgdl != 222), tag + ": B's readings never go into A's history");
                Ok(e.Store.Current == null || e.Store.Current.Mgdl == 111, tag + ": and are never shown as A's");
                Ok(e.LastError != "", tag + ": the user is told to pick the patient again");
                // GW20-T05: A comes back next to B (several patients): A, the bound one, is followed, never B
                src.Patients["A"] = "Patient A";
                e.Poll();
                Ok(Vals(e.Store).All(x => x.Mgdl != 222), "GW20-T05: with several patients only the bound one is followed");
            }
            finally { if (e != null) e.Stop(); H8Reset(); H6Gone(id); }
        }

        static void Test_H8_GW20_T03_LibreSolePatientChange() { H8PatientScenario(false, "h8c3"); }
        static void Test_H8_GW20_T04_MedtrumSolePatientChange() { H8PatientScenario(true, "h8c4"); }

        static void Test_H8_GW20_T05_T06_PatientResolution()
        {
            var src = new H8PatSrc();
            string bound = "";
            var two = new Dictionary<string, string> { { "A", "x" }, { "B", "x" } };
            Ok(src.ResolvePatient("", "", two, b => bound = b) == null && !src.BoundNow && bound == "", "GW20-T05: several patients and none chosen: nothing is bound or fetched");
            Ok(src.ResolvePatient("B", "", two, b => bound = b) == "B", "GW20-T05: an explicitly chosen patient is followed");
            Ok(src.ResolvePatient("C", "", two, b => bound = b) == null, "GW20-T05: a chosen patient that is gone: none");
            Ok(src.ResolvePatient("", Crypto.Protect("A"), two, b => bound = b) == "A", "GW20-T05: duplicate names do not matter, the bound ID does");
            Ok(src.ResolvePatient("", "not-a-protected-value", new Dictionary<string, string> { { "A", "x" } }, b => bound = b) == null && src.BoundNow,
                "GW20-T07: a binding this PC cannot read (another PC or account) is bound again, never trusted");
            // GW20-T06: a new password on the same account keeps the person and its binding
            var a = H6Person("libre", "a@example.test", "pw1");
            a.LibreBoundEnc = Crypto.Protect("A");
            var c = SourceIdentity.Clone(a); c.LibrePassEnc = Crypto.Protect("pw2");
            Eq(SourceChange.Credentials, SourceIdentity.Compare(a, c), "GW20-T06: a password refresh is not a change of person");
            var s = new AppSettings(); s.EnsureDefaults(); s.SaveHook = () => { };
            s.LibreBoundEnc = Crypto.Protect("A");
            var copy = s.PollCopy(); copy.LibreBoundEnc = Crypto.Protect("B"); copy.LibreStateEnc = Crypto.Protect("new-session"); copy.Save();
            Ok(s.AdoptSession(copy), "GW20-T06: a renewed session is taken back");
            Eq("A", Crypto.Unprotect(s.LibreBoundEnc), "GW20-T06: but never a different binding over an existing one");
        }

        static void Test_H8_GW20_T01_T02_T07_NightscoutAndImports()
        {
            try
            {
                var cur = new AppSettings(); cur.EnsureDefaults();
                cur.Source = "nightscout"; cur.NsUrl = "http://127.0.0.1:17580"; cur.NsTokenEnc = Crypto.Protect("tok-a"); cur.MainHistoryId = "h8c1";
                // T01: a cleaned export (no token) imported again: the address alone is not the same person
                var plan = SettingsTransfer.Prepare(SettingsTransfer.ForExport(cur), cur, x => false);
                Ok(plan.NewMainHistory && plan.Settings.MainHistoryId != "h8c1", "GW20-T01: a cleaned Nightscout import never keeps the history");
                // T02: the same local address, now with another token, or with none, or the same
                var other = Json.De<AppSettings>(Json.Ser(cur)); other.NsTokenEnc = Crypto.Protect("tok-b");
                Ok(SettingsTransfer.Prepare(Json.Ser(other), cur, x => false).NewMainHistory, "GW20-T02: another token on the same address: a new history");
                var none = Json.De<AppSettings>(Json.Ser(cur)); none.NsTokenEnc = ""; none.NsSecretEnc = "";
                var openCur = Json.De<AppSettings>(Json.Ser(none)); // a site that never had a token
                Ok(!SourceIdentity.Verified(SourceIdentity.MainOf(openCur), SourceIdentity.MainOf(none)), "GW20-T02: an address without any secret is never 'verified'");
                var same = Json.De<AppSettings>(Json.Ser(cur));
                Ok(!SettingsTransfer.Prepare(Json.Ser(same), cur, x => false).NewMainHistory, "GW20-T02 control: the same address and token keep the history");
                // T07: an import whose bound patient or session was made on another PC: cleared, not trusted
                var lib = new AppSettings(); lib.EnsureDefaults();
                lib.Source = "libre"; lib.LibreUserEnc = Crypto.Protect("a@example.test"); lib.LibrePassEnc = Crypto.Protect("pw"); lib.MainHistoryId = "h8c7";
                lib.LibreBoundEnc = Crypto.Protect("A");
                var foreign = Json.De<AppSettings>(Json.Ser(lib)); foreign.LibreBoundEnc = "AQAAANCMnd8BFdERjHoAwE/Cl+sBAAAA-foreign";
                var p7 = SettingsTransfer.Prepare(Json.Ser(foreign), lib, x => false);
                Ok(p7.Settings.LibreBoundEnc == "" && p7.Dropped.Count > 0, "GW20-T07: a binding from another PC is dropped and said");
                Ok(p7.NewMainHistory, "GW20-T07: and the first reconnection cannot reuse this PC's history");
                Ok(!SettingsTransfer.ForExport(lib).Contains(lib.LibreBoundEnc) && Json.De<AppSettings>(SettingsTransfer.ForExport(lib)).LibreBoundEnc == "", "GW20-T07: exports never contain the binding");
                var newHist = SettingsTransfer.Prepare(Json.Ser(lib), cur, x => false);
                Ok(newHist.NewMainHistory && newHist.Settings.LibreBoundEnc == "", "GW20-T07: a new history after an import binds its patient again");
            }
            finally { H8Reset(); }
        }

        // ================================================================== GW-21

        static DataStore H8ReadAll(string id) { var d = new DataStore { FileName = "history_" + id + ".csv", ReadOnly = true, NoRetention = true }; d.Load(); return d; }

        static void Test_H8_GW21_T01_T10_InactiveHistoryConversion()
        {
            var cut = DataStore.Cutoff;
            try
            {
                long now = Gl.Now();
                DataStore.Encrypt = false;
                DataStore.Cutoff = n => 0; // written while the history was kept without a limit
                var s = Store("h8d1"); s.Add(Enumerable.Range(0, 30).Select(i => new GlucoseValue(now - (i + 1) * 24L * 3600000, 100 + i))); s.Save(); s.Close();
                Ok(File.Exists(Csv("h8d1")) && !File.Exists(Dat("h8d1")) && Vals(H8ReadAll("h8d1")).Count == 30, "GW21-T01: setup, an unused history of 30 days kept in plain text");
                var settings = new AppSettings(); settings.EnsureDefaults(); settings.MainHistoryId = "h8d1other";
                Ok(HistoryIds.Inactive(settings).Names.Contains("history_h8d1"), "GW21-T01: it is found as a history no connection uses");
                DataStore.Encrypt = true;
                DataStore.Cutoff = n => n - 8L * 24 * 3600000; // keep 8 days
                Ok(DataStore.ConvertIdle("history_h8d1.csv", true), "GW21-T01: it is converted when encryption is on (the same call GlucoWin makes at start and from the switch)");
                Ok(File.Exists(Dat("h8d1")) && !File.Exists(Csv("h8d1")), "GW21-T01: no plain copy is left");
                DataStore.Cutoff = cut;
                Eq(30, Vals(H8ReadAll("h8d1")).Count, "GW21-T01/T10: every reading is there, the retention setting was not applied to it");
                // control (T10): the same read with retention applies it in memory
                DataStore.Cutoff = n => n - 8L * 24 * 3600000;
                var ret = new DataStore { FileName = "history_h8d1.csv", ReadOnly = true }; ret.Load();
                Ok(Vals(ret).Count < 30, "GW21-T10 control: retention does apply to a history in use");
            }
            finally { DataStore.Cutoff = cut; H8Reset(); H6Gone("h8d1"); }
        }

        static void Test_H8_GW21_T02_UnreadableInactiveKept()
        {
            try
            {
                DataStore.Encrypt = true;
                byte[] junk = System.Text.Encoding.UTF8.GetBytes("not a GlucoWin file\n");
                File.WriteAllBytes(Dat("h8d2"), junk);
                DataStore.ResetRun();
                bool converted = DataStore.ConvertIdle("history_h8d2.csv", true);
                Ok(!converted || HistoryIntegrity.Open("history_h8d2").Count > 0, "GW21-T02: an unreadable unused history is never a silent success (not converted, or an open problem the user sees)");
                bool kept = File.Exists(Dat("h8d2")) && File.ReadAllBytes(Dat("h8d2")).SequenceEqual(junk)
                    || HistoryIntegrity.Archives("history_h8d2").Any(n => File.ReadAllBytes(Path.Combine(Paths.Dir, n)).SequenceEqual(junk));
                Ok(kept, "GW21-T02: its bytes are kept exactly (in place or as a recovery copy)");
                Ok(!File.Exists(Csv("h8d2")), "GW21-T02: and nothing is written in plain text instead");
            }
            finally { H8Reset(); DataStore.ResetRun(); H6Gone("h8d2"); }
        }

        static void Test_H8_GW21_T03_T04_BackupAndListingTruth()
        {
            long now = H6Now; Gl.Clock = () => now;
            try
            {
                var s = Store("h8d3"); s.Add(new[] { new GlucoseValue(now - 60000, 100) }); s.Save(); s.Close();
                HistoryIntegrity.CrashAfterMarker = true;
                HistoryIntegrity.DeleteDurably("history_h8d3", false, now, "clear");
                HistoryIntegrity.CrashAfterMarker = false;
                // a copy for a backup sees the deletion is unfinished and holds nothing of it
                var ro = new DataStore { FileName = "history_h8d3.csv", ReadOnly = true, NoRetention = true }; ro.Load();
                Ok(ro.DeletionBlocked && Vals(ro).Count == 0, "GW21-T03: a history with an unfinished deletion is not read for a backup");
                string pages = File.ReadAllText(@"src\Pages.cs");
                Ok(pages.Contains("x.Item3.FilesUnread || x.Item3.DeletionBlocked) + (inactive.Complete ? 0 : 1)"), "GW21-T03/T04: the backup counts it, and an incomplete folder listing, as missing (partial)");
                // T04: a folder that cannot be listed is unknown, never empty
                HistoryIntegrity.ForceListFailure = true;
                var settings = new AppSettings(); settings.EnsureDefaults();
                Ok(!HistoryIds.Inactive(settings).Complete && !HistoryIntegrity.HistoryStems().Complete, "GW21-T04: a listing failure is reported as incomplete");
                var del = DataStore.DeleteFiles("history_h8d4.csv", false);
                Ok(!del.Complete && del.ListingIncomplete, "GW21-T04: a deletion while the folder cannot be listed is not called complete");
                HistoryIntegrity.ForceListFailure = false;
                Eq(HistoryIntegrity.Presence.Absent, HistoryIntegrity.Exists(Path.Combine(Paths.Dir, "nothing-here", "x.csv")), "GW21-T04 control: only 'not found' proves absence");
            }
            finally { H8Reset(); HistoryIntegrity.ResumeAll(); H6Gone("h8d3", "h8d4"); }
        }

        static void Test_H8_GW21_T05_DamagedRecordRepairHasNoGap()
        {
            long now = H6Now; Gl.Clock = () => now;
            try
            {
                var s = Store("h8d5"); s.Add(new[] { new GlucoseValue(now - 60000, 100) }); s.Save(); s.Close();
                string tomb = Path.Combine(Paths.Dir, HistoryIntegrity.TombName("history_h8d5"));
                byte[] bad = System.Text.Encoding.UTF8.GetBytes("{ damaged");
                File.WriteAllBytes(tomb, bad);
                var b = LoadNew("h8d5");
                Ok(b.DeletionBlocked && b.DeletionRecordUnreadable, "GW21-T05: setup, a damaged record blocks the history");
                // the repair is interrupted after the copy was kept and before the record is replaced
                HistoryIntegrity.CrashAfterRecordCopy = true;
                Ok(b.ResolveUnknownDeletion(true) == null, "GW21-T05: the interrupted repair reports nothing done");
                HistoryIntegrity.CrashAfterRecordCopy = false;
                Ok(File.Exists(tomb) && File.ReadAllBytes(tomb).SequenceEqual(bad), "GW21-T05: the damaged record is still in place (never a moment without one)");
                var copies = Directory.GetFiles(Paths.Dir, HistoryIntegrity.TombName("history_h8d5") + ".bad-*");
                Ok(copies.Length >= 1 && File.ReadAllBytes(copies[0]).SequenceEqual(bad), "GW21-T05: and a byte-exact copy is kept");
                var c = LoadNew("h8d5");
                Ok(c.DeletionBlocked && c.DeletionRecordUnreadable, "GW21-T05: after a restart the history is still treated as possibly deleted");
                // the repair completes
                Ok(c.ResolveUnknownDeletion(true) != null && !c.DeletionBlocked, "GW21-T05: a completed repair unblocks the history");
                Eq(1, Vals(c).Count, "GW21-T05: its readings are kept");
                HistoryIntegrity.TombState st;
                HistoryIntegrity.ReadTomb("history_h8d5", out st);
                Eq(HistoryIntegrity.TombState.Ok, st, "GW21-T05: with a readable record");
                foreach (var f in copies) try { File.Delete(f); } catch { }
            }
            finally { H8Reset(); foreach (var f in Directory.GetFiles(Paths.Dir, "history_h8d5*")) try { File.Delete(f); } catch { } }
        }

        static void Test_H8_GW21_T06_StaleCopyNeverResurrects()
        {
            long now = H6Now; Gl.Clock = () => now;
            try
            {
                var s = Store("h8d6"); s.Add(new[] { new GlucoseValue(now - 600000, 100), new GlucoseValue(now - 300000, 110) }); s.Save(); s.Close();
                var conv = new DataStore { FileName = "history_h8d6.csv", NoRetention = true }; conv.Load(); // a background conversion read it
                Eq(2, Vals(conv).Count, "GW21-T06: setup, the background copy holds the readings");
                var r = DataStore.DeleteFiles("history_h8d6.csv", false);
                Ok(r.Complete, "GW21-T06: setup, the history is deleted meanwhile");
                Ok(!conv.Convert(), "GW21-T06: the background copy does not convert it back");
                conv.Save();
                Ok(!File.Exists(Dat("h8d6")) && !File.Exists(Csv("h8d6")), "GW21-T06: nor write it back");
                conv.Close();
                Eq(0, DataStore.CarriedCount("history_h8d6"), "GW21-T06: nor carry its readings to the next copy");
                Eq(0, Vals(LoadNew("h8d6")).Count, "GW21-T06: nothing deleted comes back");
            }
            finally { H8Reset(); H6Gone("h8d6"); }
        }

        static void Test_H8_GW21_T07_T09_ExactDeletionScope()
        {
            long now = H6Now; Gl.Clock = () => now;
            var made = new List<string>();
            try
            {
                var s = Store("h8d7"); s.Add(new[] { new GlucoseValue(now - 60000, 100) }); s.Save(); s.Close();
                foreach (var n in new[] { "history_h8d7x.csv", "history_h8d7.csv.bak", "notes-history_h8d7.csv", "history_h8d7.txt" })
                {
                    string p = Path.Combine(Paths.Dir, n); File.WriteAllText(p, "keep"); made.Add(p);
                }
                var r = DataStore.DeleteFiles("history_h8d7.csv", false);
                Ok(r.Complete && !File.Exists(Dat("h8d7")), "GW21-T07: the history is deleted");
                Ok(made.All(File.Exists), "GW21-T07: similar names of other files are never touched");
                // T09: the history's own file with other letter case (copied in by hand): Windows reads it as the history
                DataStore.Encrypt = false;
                var c = Store("h8d9"); c.Add(new[] { new GlucoseValue(now - 60000, 100) }); c.Save(); c.Close();
                string upper = Path.Combine(Paths.Dir, "history_h8d9.CSV");
                File.Move(Csv("h8d9"), upper + ".tmpname"); File.Move(upper + ".tmpname", upper);
                Ok(Directory.GetFiles(Paths.Dir, "history_h8d9.*").Any(f => f.EndsWith(".CSV", StringComparison.Ordinal)), "GW21-T09: setup, the file is listed as history_h8d9.CSV");
                var r9 = DataStore.DeleteFiles("history_h8d9.csv", false);
                Ok(!File.Exists(Csv("h8d9")) && !File.Exists(upper), "GW21-T09: it is deleted too, never left for GlucoWin to read again");
                Ok(r9.Complete, "GW21-T09: and the result is true about it");
                Eq(0, Vals(LoadNew("h8d9")).Count, "GW21-T09: nothing comes back");
            }
            finally { DataStore.Encrypt = true; foreach (var f in made) try { File.Delete(f); } catch { } H8Reset(); H6Gone("h8d7", "h8d9"); }
        }

        // ================================================================== GW-22

        static void Test_H8_GW22_T01_T04_DispatchTimeChecks()
        {
            long now = H6Now; Gl.Clock = () => now;
            var sent = new List<string>();
            try
            {
                PhoneBox.SendHook = (p, j) => { lock (sent) sent.Add(p + " " + j); };
                var ps = new AppSettings(); ps.EnsureDefaults(); ps.PhoneBoxEnabled = true; ps.ObsoleteMin = 15;
                // T01: queued when PhoneBox was turned on, PhoneBox turned off before the worker runs
                PhoneBox.BeforeDispatch = () => { ps.PhoneBoxEnabled = false; };
                PhoneBox.PushReading(ps, Rd(now - 60000, 120), "glucosa", "", () => true);
                Thread.Sleep(300);
                lock (sent) Eq(0, sent.Count, "GW22-T01: turned off while queued: nothing is sent");
                // T02: an alarm queued, then the patient or history changes before it is sent
                ps.PhoneBoxEnabled = true;
                bool live = true;
                PhoneBox.BeforeDispatch = () => { live = false; };
                PhoneBox.Notify(ps, AlarmTypes.Low, Rd(now - 60000, 60), "", () => live);
                Thread.Sleep(300);
                lock (sent) Eq(0, sent.Count, "GW22-T02: an alarm of an older connection or history is never sent");
                // T04: the reading expires while queued; its time to live is computed when it is sent
                PhoneBox.BeforeDispatch = () => { now += 20 * 60000L; };
                PhoneBox.PushReading(ps, Rd(now - 60000, 120), "glucosa", "", () => true);
                Thread.Sleep(300);
                lock (sent) Eq(0, sent.Count, "GW22-T04: a value that expired while queued is not pushed as fresh");
                PhoneBox.BeforeDispatch = () => { now += 120000; };
                long queuedAt = now;
                PhoneBox.PushReading(ps, Rd(queuedAt - 60000, 120), "glucosa", "", () => true);
                Ok(WaitFor(() => { lock (sent) return sent.Count == 1; }, 3000), "GW22-T04 control: a value still valid is sent");
                long ttl;
                lock (sent) ttl = Convert.ToInt64(((Dictionary<string, object>)Json.Parse(sent[0].Substring(sent[0].IndexOf(' ') + 1)))["ttl"]);
                Eq(15 * 60L - 180, ttl, "GW22-T04: with the time to live left when it is sent (not when queued)");
                // no way to send without the check
                Ok(typeof(PhoneBox).GetMethods().Where(m => m.Name == "PushReading" || m.Name == "Notify").All(m => m.GetParameters().Any(x => x.ParameterType == typeof(Func<bool>))),
                    "GW22: every public send takes the dispatch-time check (no unchecked overload)");
                PhoneBox.BeforeDispatch = null;
                int before; lock (sent) before = sent.Count;
                PhoneBox.PushReading(ps, Rd(now - 60000, 120), "glucosa", "", null);
                Thread.Sleep(200);
                lock (sent) Eq(before, sent.Count, "GW22: a send without a check is refused");
            }
            finally { H8Reset(); }
        }

        static void Test_H8_GW22_T03_T05_QueueBoundAndStoppedPeople()
        {
            long now = H6Now; Gl.Clock = () => now;
            var gate = new ManualResetEvent(false);
            int sent = 0;
            Engine e = null;
            try
            {
                var ps = new AppSettings(); ps.EnsureDefaults(); ps.PhoneBoxEnabled = true;
                PhoneBox.SendHook = (p, j) => { gate.WaitOne(5000); Interlocked.Increment(ref sent); };
                for (int i = 0; i < PhoneBox.MaxQueued + 6; i++) PhoneBox.PushReading(ps, Rd(now - 60000, 120), "glucosa", "", () => true);
                Ok(PhoneBox.Queued <= PhoneBox.MaxQueued, "GW22-T05: at most " + PhoneBox.MaxQueued + " messages wait at once (no backlog flood)");
                ps.PhoneBoxEnabled = false; // turned off with messages in flight
                gate.Set();
                Ok(WaitFor(() => PhoneBox.Queued == 0, 5000), "GW22-T05: the queue drains (bounded work)");
                Ok(sent <= PhoneBox.MaxQueued, "GW22-T05: nothing beyond the bound was ever sent");
                int after = sent;
                PhoneBox.PushReading(ps, Rd(now - 60000, 120), "glucosa", "", () => true);
                Thread.Sleep(200);
                Eq(after, sent, "GW22-T05: once off, nothing more is sent");
                // T03: a person removed or reordered: their engine is stopped, so their queued push is dropped
                ps.PhoneBoxEnabled = true;
                var src = new H6Src(); src.F = (a, b) => Rd(now - 60000, 140);
                e = H6Engine("h8e3", src);
                Reading got = null; e.NewValue += r => got = r;
                e.Poll();
                Ok(got != null && e.IsLive(got), "GW22-T03: setup, a person's live value");
                var en = e;
                PhoneBox.BeforeDispatch = () => en.Stop();
                PhoneBox.PushReading(ps, got, "glucosa-2", "Someone", () => en.IsLive(got));
                Thread.Sleep(300);
                Eq(after, sent, "GW22-T03: a removed or reordered person's queued value is never sent under any slot");
            }
            finally { gate.Set(); if (e != null) e.Stop(); H8Reset(); H6Gone("h8e3"); }
        }

        static void Test_H8_GW22_T06_TestAlarmNeverSent()
        {
            string mf = File.ReadAllText(@"src\MainForm.cs");
            Ok(mf.Contains("OnAlarm(type, r, null, true);") && mf.Contains("if (!test)"), "GW22-T06: the Test alarm button never sends to PhoneBox");
            string pages = File.ReadAllText(@"src\Pages.cs");
            var calls = System.Text.RegularExpressions.Regex.Matches(pages + mf, @"PhoneBox\.(PushReading|Notify)\(([^;]*)\);").Cast<System.Text.RegularExpressions.Match>().ToList();
            Ok(calls.Count >= 5 && calls.All(m => m.Groups[2].Value.Contains("=>")), "GW22-T06: every PhoneBox call in the app passes a live check (" + calls.Count + " calls)");
        }

        // ================================================================== FA02 (closes the D02-c deferral)

        static void Test_H8_FA02_OldValuesMarkedOnEverySurface()
        {
            string mf = File.ReadAllText(@"src\MainForm.cs"), qp = File.ReadAllText(@"src\QuickPanel.cs"), ov = File.ReadAllText(@"src\Overlay.cs");
            Ok(mf.Contains("\"GlucoWin \" + mark(r) + Gl.Fmt(") && mf.Contains("mark(c) + Gl.Fmt(c.Mgdl"), "FA02: the tray tooltip marks an old value, the main one and each person's");
            Ok(mf.Contains("old ? Draw.C(S.ColorObsolete) : Draw.ValueColor(S, r.Mgdl)"), "FA02: the tray icon greys an old value");
            Ok(qp.Contains("old ? Draw.C(S.ColorObsolete) : Draw.ValueColor(S, r.Mgdl)") && qp.Contains("Strike(old)"), "FA02: the quick panel greys and strikes through an old value");
            Ok(ov.Contains("now - r.Time >= S.ObsoleteMin * 60000L"), "FA02: the overlay uses the same 'Old value after' rule");
            Ok(qp.Contains("if (r == null) { Strike(false); value.Text = I18n.T(\"Sin datos\")"), "FA01: no reading shows 'No data', never a number");
            Ok(MainForm.OldMark.Length == 1 && MainForm.OldMark[0] == '\u231B', "FA02: the tooltip sign is one character (the tooltip holds 63)");
            // FA01: no reading yet, or none any more: no glucose alarm (owner decision D04-a); an old reading gives only the
            // "no recent data" alarm, never a low or high one (thresholds unchanged)
            long now = H6Now; Gl.Clock = () => now;
            try
            {
                var al = new AlarmManager(H6Settings("h8fa1"));
                al.Check(null);
                Eq(0, al.Active.Count, "FA01: no reading has arrived: no alarm");
                al.Check(Rd(now - 120 * 60000L, 50));
                Ok(al.Active.Count > 0 && al.Active.All(a => a == AlarmTypes.Obsolete), "FA01/FA02: an old very low reading gives only the 'no recent data' alarm (" + string.Join(",", al.Active) + ")");
                al.Check(Rd(now - 60000, 50));
                Ok(al.Active.Contains(AlarmTypes.VeryLow), "FA01 control: a live very low reading does alarm");
            }
            finally { H8Reset(); }
        }

        // ================================================================== FD01 / FC06

        /// <summary>JSON text with every object's keys in name order. The serializer writes properties in reflection order,
        /// which .NET does not guarantee: its cache of a type's members can be dropped in a garbage collection and rebuilt in
        /// another order. Comparing raw text then reports a change that is only an order change (seen as a rare FD01 failure
        /// with identical values).</summary>
        static string Canon(object o)
        {
            var d = o as Dictionary<string, object>;
            if (d != null) return "{" + string.Join(",", d.Keys.OrderBy(k => k, StringComparer.Ordinal).Select(k => Json.Ser(k) + ":" + Canon(d[k]))) + "}";
            var a = o as object[];
            if (a == null && o is System.Collections.ArrayList) a = ((System.Collections.ArrayList)o).ToArray();
            if (a != null) return "[" + string.Join(",", a.Select(Canon)) + "]";
            return Json.Ser(o);
        }

        // Settings.CommitSource compares the people settings before and after a failed save with Json.SameValues, so an
        // order-only difference in the serializer's output is not taken for a change (the FD01 flake, in the app).
        static void Test_Calc_SameValuesIgnoresOnlyOrder()
        {
            Ok(Json.SameValues("{\"b\":1,\"a\":[{\"y\":2,\"x\":3}]}", "{\"a\":[{\"x\":3,\"y\":2}],\"b\":1}"), "SameValues: the same values in another order are the same");
            Ok(!Json.SameValues("{\"a\":[{\"x\":3}]}", "{\"a\":[{\"x\":4}]}"), "SameValues: a changed value is different");
            Ok(!Json.SameValues("{\"a\":[1,2]}", "{\"a\":[2,1]}"), "SameValues: list order still matters");
            Ok(!Json.SameValues("{\"a\":1}", "{\"a\":1,\"b\":null}"), "SameValues: an added key is different");
            Ok(!Json.SameValues("{\"a\":\"1\"}", "{\"a\":1}"), "SameValues: text and number are different");
            Ok(Json.SameValues("[]", "[]") && !Json.SameValues(null, "[]") && !Json.SameValues("[", "["), "SameValues: empty lists match; missing or broken text never matches");
        }

        static void Test_H8_FD01_CanonIgnoresOnlyOrder()
        {
            Eq(Canon(Json.Parse("{\"b\":1,\"a\":[{\"y\":2,\"x\":3}]}")), Canon(Json.Parse("{\"a\":[{\"x\":3,\"y\":2}],\"b\":1}")), "FD01 helper: the same values in another order compare equal");
            Ok(Canon(Json.Parse("{\"a\":[{\"x\":3}]}")) != Canon(Json.Parse("{\"a\":[{\"x\":4}]}")), "FD01 helper: a changed value still compares different");
            Ok(Canon(Json.Parse("{\"a\":[1,2]}")) != Canon(Json.Parse("{\"a\":[2,1]}")), "FD01 helper: list order still matters");
        }

        static void Test_H8_FD01_CraftedSettingsFiles()
        {
            var cur = new AppSettings(); cur.EnsureDefaults();
            cur.Source = "libre"; cur.LibreUserEnc = Crypto.Protect("a@example.test"); cur.LibrePassEnc = Crypto.Protect("pw"); cur.MainHistoryId = "h8fd1";
            string before = Json.Ser(cur);
            Func<string, string> tryPrep = t =>
            {
                try { var p = SettingsTransfer.Prepare(t, cur, x => x == "history_h8fd1.csv"); return "ok:" + p.NewMainHistory + ":" + p.Settings.MainHistoryId; }
                catch (Exception ex) { return "refused:" + ex.GetType().Name; }
            };
            // duplicate keys: the reader's real behaviour decides, and the rules then apply to the value it kept
            string dup = "{\"Source\":\"libre\",\"MainHistoryId\":\"h8fd1\",\"LibreUserEnc\":\"\",\"MainHistoryId\":\"h8fd1\",\"TargetMax\":180}";
            string r1 = tryPrep(dup);
            Ok(r1.StartsWith("refused:") || r1.StartsWith("ok:True:"), "FD01: duplicate keys naming this PC's history never keep it without the same account (" + r1 + ")");
            // forged binding: a file claiming this PC's history for another account
            var forged = Json.De<AppSettings>(before); forged.LibreUserEnc = Crypto.Protect("b@example.test");
            string r2 = tryPrep(Json.Ser(forged));
            Ok(r2.StartsWith("ok:True:") && !r2.EndsWith(":h8fd1"), "FD01: a forged history binding gets a new history (" + r2 + ")");
            // extreme nesting: refused, bounded
            string deep = "{\"x\":" + new string('[', 5000) + new string(']', 5000) + "}";
            var sw = System.Diagnostics.Stopwatch.StartNew();
            string r3 = tryPrep(deep);
            Ok(r3.StartsWith("refused:") && sw.ElapsedMilliseconds < 5000, "FD01: extreme nesting is refused quickly (" + r3 + ", " + sw.ElapsedMilliseconds + " ms)");
            // invalid types and values
            Ok(tryPrep("{\"TargetMax\":\"lots\"}").StartsWith("refused:"), "FD01: a wrong type is refused");
            Ok(tryPrep("{\"TargetMax\":99999}").StartsWith("refused:"), "FD01: an out-of-range value is refused");
            string shape = tryPrep("{\"People\":{\"a\":1}}");
            Ok(shape.StartsWith("refused:") || shape.StartsWith("ok:"), "FD01: a wrong shape is refused or read as no people, never as an invented person (" + shape + ")");
            if (shape.StartsWith("ok:"))
            {
                var pp = SettingsTransfer.Prepare("{\"People\":{\"a\":1}}", cur, x => false).Settings.People;
                Ok(pp == null || pp.Count == 0, "FD01: read as an empty list, like an export with no people (the preview lists any removal)");
            }
            Ok(tryPrep("{\"Alarms\":[{\"Type\":\"low\",\"Threshold\":1,\"RepeatMin\":15,\"SoundSec\":30}]}").StartsWith("refused:"), "FD01: an alarm threshold no setting allows is refused");
            Ok(tryPrep("{\"ObsoleteMin\":100000}").StartsWith("refused:"), "FD01: an 'old value' time no setting allows is refused (old values would look fresh)");
            Ok(tryPrep(Json.Ser(cur)).StartsWith("ok:"), "FD01 control: the current settings themselves are accepted");
            var full = new AppSettings(); full.EnsureDefaults();
            foreach (var t in new[] { AlarmTypes.VeryLow, AlarmTypes.Low, AlarmTypes.High, AlarmTypes.VeryHigh, AlarmTypes.Obsolete, AlarmTypes.Rising, AlarmTypes.Falling }) full.Alarm(t);
            Eq(0, Safe.SettingsProblems(full).Count, "FD01 control: default settings with every alarm pass the range checks");
            Ok(tryPrep("[1,2,3]").StartsWith("refused:") && tryPrep("").StartsWith("refused:"), "FD01: not a settings object: refused");
            var b0 = (Dictionary<string, object>)Json.Parse(before);
            var b1 = (Dictionary<string, object>)Json.Parse(Json.Ser(cur));
            var changed = b0.Keys.Union(b1.Keys).Where(k => !b0.ContainsKey(k) || !b1.ContainsKey(k) || Canon(b0[k]) != Canon(b1[k])).ToList(); // order-independent: see Canon
            Ok(changed.Count == 0, "FD01: nothing in the current settings changed, whatever the file (changed: " + string.Join(", ", changed) + ")");
            Ok(Pages.MaxImportBytes > 0 && Pages.MaxImportBytes <= 5 * 1024 * 1024, "FD01: the file read is bounded (" + Pages.MaxImportBytes + " bytes)");
        }

        static void Test_H8_FC06_SecretsInsideAnAddress()
        {
            var s = new AppSettings(); s.EnsureDefaults();
            s.Source = "nightscout"; s.NsUrl = "https://user:hunter2@ns.example.test/api/?token=tok-secret-1#frag-secret"; s.NsTokenEnc = Crypto.Protect("tok-2");
            string exp = SettingsTransfer.ForExport(s);
            Ok(!exp.Contains("hunter2") && !exp.Contains("tok-secret-1") && !exp.Contains("frag-secret") && !exp.Contains("tok-2"), "FC06: an exported address loses its password, query and fragment");
            Ok(exp.Contains("ns.example.test"), "FC06 control: the server itself is kept");
            string red = Safe.Redact("GET https://user:hunter2@ns.example.test/api/v1/entries?token=tok-secret-1");
            Ok(!red.Contains("hunter2") && !red.Contains("tok-secret-1"), "FC06: the log never keeps them either (" + red + ")");
        }

        static void Test_H8_GW22_T07_T08_AgentHangsOrAnswers()
        {
            var l = new TcpListener(IPAddress.Loopback, 0);
            l.Start();
            int port = ((IPEndPoint)l.LocalEndpoint).Port;
            var hold = new List<TcpClient>();
            var acc = new Thread(() => { try { while (true) { var c = l.AcceptTcpClient(); lock (hold) hold.Add(c); } } catch { } }) { IsBackground = true };
            acc.Start();
            try
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                bool ok = PhoneBox.Send("http://127.0.0.1:" + port, "/api/push/glucosa", "{}");
                sw.Stop();
                Ok(!ok, "GW22-T07: an agent that accepts and never answers is a failure");
                Ok(sw.ElapsedMilliseconds < 8000, "GW22-T07: bounded in time (" + sw.ElapsedMilliseconds + " ms)");
                Ok(!PhoneBox.Send("http://127.0.0.1:" + port, "/api/evil", "{}"), "GW22-T07: any other API path is refused before connecting");
            }
            finally { l.Stop(); lock (hold) foreach (var c in hold) try { c.Close(); } catch { } }
            // T08: a valid push reaches only the local mock receiver, on the push path
            var h = new HttpListener();
            int p2 = 0;
            for (int i = 0; i < 20 && !h.IsListening; i++)
            {
                p2 = 18800 + new Random().Next(900);
                try { h.Prefixes.Clear(); h.Prefixes.Add("http://127.0.0.1:" + p2 + "/"); h.Start(); } catch { h = new HttpListener(); }
            }
            if (!h.IsListening) { Ok(true, "GW22-T08: skipped, no free loopback port"); return; }
            string path = null, body = null;
            var srv = new Thread(() =>
            {
                try
                {
                    var ctx = h.GetContext();
                    path = ctx.Request.Url.AbsolutePath;
                    using (var rd = new StreamReader(ctx.Request.InputStream)) body = rd.ReadToEnd();
                    ctx.Response.StatusCode = 200; ctx.Response.Close();
                }
                catch { }
            }) { IsBackground = true };
            srv.Start();
            try
            {
                Ok(PhoneBox.Send("http://127.0.0.1:" + p2, "/api/push/glucosa", "{\"value\":\"120\"}"), "GW22-T08: a valid push is accepted by the local receiver");
                srv.Join(3000);
                Ok(path == "/api/push/glucosa" && body == "{\"value\":\"120\"}", "GW22-T08: on the push path, with exactly the message");
            }
            finally { try { h.Stop(); } catch { } }
        }

        // ================================================================== found in the Windows Sandbox run (WM08)

        static void Test_H8_WM08_HistoryProblemLogSaysWhat()
        {
            H8Reset();
            DataStore.Encrypt = true;
            const string id = "h8wmlog", stem = "history_h8wmlog";
            var s = Store(id);
            s.Add(Synth(10)); s.Save();
            string arch = HistoryIntegrity.CopyArchive(Dat(id), "damaged");
            Ok(HistoryIntegrity.Record(stem, "damaged", 1, arch), "WM08-F1: a recovery copy waiting for review");
            string d = MainForm.HistoryProblemDetail();
            Ok(d.Contains(stem), "WM08-F1: the history-problem log line names the history with a copy to review (was empty)");
            Ok(d.Trim().Length > stem.Length, "WM08-F1: and says what the problem is");
            Ok(!d.Contains("SoakSecret") && !Regex.IsMatch(d, @"\b\d{2,3}\s*mg"), "WM08-F1: no readings or secrets in it");
            HistoryIntegrity.DeleteArchives(stem);
            HistoryIntegrity.Acknowledge(stem);
            HistoryIntegrity.DeleteHistory(stem, true, true);
        }

        static void Test_H8_WM04_TranslatedLabelsKeepTheirSpace()
        {
            string lang = I18n.Lang;
            try
            {
                foreach (var code in new[] { "en", "de", "fil", "zh" })
                {
                    I18n.Init(code);
                    string t = I18n.T("Archivo no válido: ") + I18n.T("valores no válidos: ") + "People[1].Id";
                    Ok(t.StartsWith(I18n.T("Archivo no válido: ")) && !Regex.IsMatch(t, @"\S:\S"), "WM04-O3: a translated label keeps the space before its value (" + code + "): " + t);
                }
                I18n.Init("en");
                Eq("No new data.", I18n.T("Sin datos nuevos."), "WM04-O3: a text without a trailing space gets none");
            }
            finally { I18n.Init(lang); }
        }
    }
}
