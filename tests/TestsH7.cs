// Regression tests for the findings of the independent review of the GW-14..GW-17 change (v2.10.3 candidate):
// F1 readings only in memory survive a connection change, F2 a deletion while the PC clock is ahead does not hide new
// readings, F3 a Nightscout token change is a possible change of person (in TestsH6, GW15-T04), F4 integrity.json does not
// fill up with deletion boundaries, F5 the PhoneBox send check never crashes GlucoWin, F6 a failed connection commit keeps
// the running people attached to the settings. Synthetic values and a temporary data folder only.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace GlucoPC.Tests
{
    static partial class Runner
    {
        static void Test_H7_F1_UnsavedReadingsSurviveClose()
        {
            DataStore.Encrypt = true;
            FileStream lk = null;
            try
            {
                // a history whose newest reading could not be written (the file is locked: a full disk or an antivirus scan)
                var s = Store("h7f1"); s.Add(Synth(2)); s.Save();
                Ok(File.Exists(Dat("h7f1")), "F1: setup, two readings on disk");
                lk = new FileStream(Dat("h7f1"), FileMode.Open, FileAccess.Read, FileShare.None);
                s.Add(Synth(1, -1));
                s.Save();
                Ok(s.Status.UnsavedSince > 0, "F1: setup, the new reading is only in memory");
                s.Close();
                Ok(DataStore.CarriedCount("history_h7f1") >= 1, "F1: closing the history keeps the unwritten reading for this run");
                Ok(DataStore.Statuses().Any(x => x.File == "history_h7f1" && x.UnsavedSince > 0), "F1: closing still warns about it (exit question)");
                lk.Dispose(); lk = null;
                var ro = new DataStore { FileName = "history_h7f1.csv", ReadOnly = true }; ro.Load();
                Eq(3, Vals(ro).Count, "F1: a read-only copy (export, backup) includes it");
                Ok(DataStore.CarriedCount("history_h7f1") >= 1, "F1: and leaves it for the copy that writes");
                var n = LoadNew("h7f1");
                Eq(3, Vals(n).Count, "F1: the next copy of the same history takes it over (connection change, people rebuilt)");
                Eq(0, DataStore.CarriedCount("history_h7f1"), "F1: taken over once");
                Ok(n.Current != null && n.Current.Time == Vals(n).Last().Time, "F1: and it is the current value again");
                n.Save();
                Eq(3, Vals(LoadNew("h7f1")).Count, "F1: its first save writes it to disk");
                Ok(!DataStore.Statuses().Any(x => x.File == "history_h7f1" && x.UnsavedSince > 0), "F1: and the warning ends");

                // the same through the engine, as GlucoWin does when the main connection is applied (ReplaceMainEngine)
                long now = H6Now; Gl.Clock = () => now;
                var src = new H6Src();
                var e = H6Engine("h7f1e", src);
                src.F = (a, b) => Rd(now - 120000, 120);
                e.Poll(); e.Store.Save();
                lk = new FileStream(Dat("h7f1e"), FileMode.Open, FileAccess.Read, FileShare.None);
                now += 60000;
                src.F = (a, b) => Rd(now - 30000, 125);
                e.Poll();
                e.Stop();
                lk.Dispose(); lk = null;
                var e2 = new Engine(H6Settings("h7f1e"));
                Eq(2, Vals(e2.Store).Count, "F1: a connection change on the same history loses no reading");
                e2.Stop();
                Eq(2, Vals(LoadNew("h7f1e")).Count, "F1: and the new engine wrote it");

                // a deleted history drops what was carried for it
                var d = Store("h7f1d"); d.Add(Synth(2)); d.Save();
                lk = new FileStream(Dat("h7f1d"), FileMode.Open, FileAccess.Read, FileShare.None);
                d.Add(Synth(1, -1)); d.Save(); d.Close();
                lk.Dispose(); lk = null;
                Ok(DataStore.CarriedCount("history_h7f1d") >= 1, "F1: setup, a reading carried for a history");
                var del = DataStore.DeleteFiles("history_h7f1d.csv", false);
                Ok(del.Complete, "F1: setup, the history is deleted");
                Eq(0, DataStore.CarriedCount("history_h7f1d"), "F1: deleting a history drops its carried readings too");
                Eq(0, Vals(LoadNew("h7f1d")).Count, "F1: nothing deleted comes back");
            }
            finally { if (lk != null) lk.Dispose(); H6Reset(); DataStore.Encrypt = true; H6Gone("h7f1", "h7f1e", "h7f1d"); }
        }

        static void Test_H7_F2_DeletionWithClockAhead()
        {
            long trueNow = H6Now, pc = H6Now + 3 * 3600000L; // Windows' clock (or time zone) is 3 h ahead of the provider
            Gl.Clock = () => pc;
            var src = new H6Src();
            Engine e = null;
            try
            {
                e = H6Engine("h7f2", src);
                src.F = (a, b) => Rd(trueNow - 60000, 120);
                e.Poll();
                Ok(e.Store.Current != null, "F2: setup, a reading");
                e.Store.Clear(true);
                Eq(trueNow - 60000 + DataStore.SameReadingMs, e.Store.DeletedBefore, "F2: the deletion cutoff is the newest deleted reading, in the provider's time");
                int fired = 0; e.NewValue += r => fired++;
                src.F = (a, b) => Rd(trueNow - 60000, 120);
                e.Poll();
                src.F = (a, b) => Rd(trueNow - 60000 + 10000, 120);
                e.Poll();
                Eq(0, fired, "F2: the deleted reading is not taken in again, nor with a slightly later time");
                Eq(0, Vals(e.Store).Count, "F2: nor stored");
                for (int i = 1; i <= 6; i++)
                {
                    trueNow += 300000; pc += 300000;
                    long t = trueNow - 30000;
                    src.F = (a, b) => Rd(t, 100 + i);
                    e.Poll();
                }
                Eq(6, fired, "F2: new readings after the deletion are published at once, although the clock is 3 h ahead");
                Eq(6, Vals(e.Store).Count, "F2: and stored (no hours-long gap)");
                Ok(e.Store.Current != null && e.Store.Current.Mgdl == 106, "F2: the newest one is current");
                long before = e.Store.DeletedBefore;
                e.Store.Clear(false);
                Ok(e.Store.DeletedBefore >= before, "F2: a later deletion never lowers the boundary");

                // nothing stored: the boundary is "now" (nothing to compare with), as before
                var empty = Store("h7f2b");
                empty.Clear(false);
                Ok(empty.DeletedBefore >= pc, "F2: deleting an empty history uses this PC's time");

                // an unreadable deletion record, kept by the user: the boundary is the newest kept reading, not the clock
                Gl.Clock = () => trueNow;
                var c = Store("h7f2c"); c.Add(Synth(4)); c.Save();
                long newest = Vals(c).Last().Time;
                File.WriteAllText(Path.Combine(Paths.Dir, HistoryIntegrity.TombName("history_h7f2c")), "{corrupt");
                pc = trueNow + 3 * 3600000L; Gl.Clock = () => pc;
                var cl = LoadNew("h7f2c");
                Ok(cl.DeletionRecordUnreadable, "F2: setup, the record cannot be read");
                Ok(cl.ResolveUnknownDeletion(true) != null, "F2: setup, the user keeps the files");
                Eq(newest + DataStore.SameReadingMs, cl.DeletedBefore, "F2: the new boundary is the newest kept reading, not the clock 3 h ahead");
                bool u;
                Eq(newest + DataStore.SameReadingMs, HistoryIntegrity.CutoffOf("history_h7f2c", out u), "F2: and that is what is recorded");
                Eq(4, Vals(cl).Count, "F2: every kept reading is shown");
                cl.Add(new List<GlucoseValue> { new GlucoseValue(trueNow + 60000, 130) });
                Eq(5, Vals(cl).Count, "F2: and a new reading is taken in at once");
            }
            finally { if (e != null) e.Stop(); H6Reset(); H6Gone("h7f2", "h7f2b", "h7f2c"); }
        }

        static void Test_H7_F4_IntegrityCapEvictsMirroredBoundaries()
        {
            var stems = new List<string>();
            try
            {
                DataStore.Encrypt = true;
                for (int i = 0; i < 70; i++) { string id = "h7cap" + i; stems.Add(id); var s = Store(id); s.Add(Synth(2)); s.Save(); s.Clear(false); }
                Ok(HistoryIntegrity.Record("history_h7capnew", "damaged", 1, null), "F4: after 70 deletions a new problem can still be recorded");
                Ok(HistoryIntegrity.OpenProblems().ContainsKey("history_h7capnew"), "F4: and it is listed as open");
                bool all = stems.All(id => { bool u; return HistoryIntegrity.CutoffOf("history_" + id, out u) > 0 && !u; });
                Ok(all, "F4: every deletion keeps its boundary (in its own deletion record)");
                var first = Store(stems[0]); first.Load();
                first.Add(Synth(2));
                Eq(0, Vals(first).Count, "F4: the oldest one still refuses a replay");
                Ok(HistoryIntegrity.Acknowledge("history_h7capnew"), "F4: the problem can be acknowledged");
            }
            finally { foreach (var id in stems) H6Gone(id); H6Gone("h7capnew"); H6Reset(); }
        }

        static void Test_H7_F5_SendCheckNeverCrashes()
        {
            var sent = new List<string>();
            try
            {
                PhoneBox.SendHook = (p, j) => { lock (sent) sent.Add(p); };
                var ps = new AppSettings(); ps.EnsureDefaults(); ps.PhoneBoxEnabled = true;
                long now = Gl.Now();
                PhoneBox.PushReading(ps, Rd(now - 60000, 120), "glucosa", "", () => { throw new InvalidOperationException("list changed"); });
                PhoneBox.PushReading(ps, Rd(now - 60000, 120), "glucosa-2", "", () => false);
                PhoneBox.PushReading(ps, Rd(now - 60000, 120), "glucosa-3", "", () => true); // control
                Ok(WaitFor(() => { lock (sent) return sent.Count >= 1; }, 3000), "F5: the control push arrives");
                Thread.Sleep(200);
                lock (sent) Eq(1, sent.Count, "F5: a send check that throws counts as 'no longer current' (nothing sent, no crash)");
            }
            finally { H6Reset(); }
        }

        static void Test_H7_PrivacyPolicy13()
        {
            const string h13 = "d76767c6ee35c17a99bc8d5b89db617c92703f3202e447170f0bf943e0c6a832";
            Eq(h13, LegalDoc.Hash(File.ReadAllBytes(@"legal\privacy\v1.3\en.md")), "the approved Privacy Policy 1.3 text");
            string m = File.ReadAllText(@"legal\manifest.json");
            Ok(System.Text.RegularExpressions.Regex.IsMatch(m, "\"version\": \"1.3\", \"language\": \"en\", \"status\": \"approved\", \"effectiveDate\": \"2026-12-21\", \"current\": true"), "1.3 is approved and current");
            Eq(1, System.Text.RegularExpressions.Regex.Matches(m, "\"kind\": \"privacy\"[^}]*\"current\": true").Count, "exactly one current Privacy Policy");
            Eq(h13, Legal.Privacy.Sha256, "the app has 1.3 built in");
            Eq(h13, LegalDoc.Hash(File.ReadAllBytes(@"docs\privacy\v1.3\en.md")), "the website's exact text of Privacy 1.3");
            Ok(File.ReadAllText(@"docs\privacy\index.html").Contains("data-sha256=\"" + h13 + "\""), "the Privacy page shows version 1.3");
            foreach (var v in new[] { "1.0", "1.1", "1.2" }) Ok(File.Exists(@"docs\privacy\v" + v + @"\index.html"), "earlier version " + v + " keeps its page");
            string t = File.ReadAllText(@"legal\privacy\v1.3\en.md");
            Ok(!t.Contains("DRAFT") && !t.Contains("(draft)") && !t.Contains("to be set on approval") && !t.Contains("\r"), "no draft markers, canonical line endings");
        }

        static void Test_H7_F6_FailedCommitKeepsPeopleObjects()
        {
            try
            {
                var s = new AppSettings(); s.EnsureDefaults();
                s.People = new List<PersonConfig> { H6Person("libre", "a@example.test", "pw1"), H6Person("dexcom", "b@example.test", "pw2") };
                var orig = s.People; var p0 = orig[0];
                AppSettings.ForceSaveFailure = true;
                Ok(!s.CommitSource(() => { s.People = new List<PersonConfig> { p0 }; }), "F6: setup, the commit fails");
                Ok(ReferenceEquals(orig, s.People) && ReferenceEquals(p0, s.People[0]) && s.People.Count == 2,
                    "F6: the running people stay attached to the same settings objects");
                string name = p0.Name;
                Ok(!s.CommitSource(() => { p0.Name = "changed in place"; }), "F6: setup, a failed commit that changed an object in place");
                Eq(name, s.People[0].Name, "F6: the saved values are put back");
                Ok(!ReferenceEquals(p0, s.People[0]), "F6: then fresh copies are used (the changed object is not kept)");
            }
            finally { H6Reset(); }
        }
    }
}
