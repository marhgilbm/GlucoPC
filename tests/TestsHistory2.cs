// SEC-04 follow-ups from the independent review: key problems never rotate the key or move history, damaged files are
// copied before a rewrite, stopped stores do not write, and restoring a large backup is fast.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace GlucoPC.Tests
{
    static partial class Runner
    {
        static void WithKeyFile(Action<string> body)
        {
            string keyFile = HistoryCrypto.KeyPath, saved = keyFile + ".testsave2";
            File.Copy(keyFile, saved, true);
            try { body(keyFile); }
            finally
            {
                File.Copy(saved, keyFile, true); File.Delete(saved);
                HistoryCrypto.Reset();
            }
        }

        static void Test_SEC04_KeyUnusableKeepsEverything()
        {
            DataStore.Encrypt = true;
            var a = Synth(40);
            var s = Store("ku1"); s.Add(a); s.Save();
            byte[] original = File.ReadAllBytes(Dat("ku1"));
            WithKeyFile(keyFile =>
            {
                byte[] keyBefore = new byte[] { 1, 2, 3, 4, 5 }; // not something this account can open (as after a password reset)
                File.WriteAllBytes(keyFile, keyBefore);
                HistoryCrypto.Reset();
                var m = LoadNew("ku1");
                Ok(File.Exists(Dat("ku1")) && File.ReadAllBytes(Dat("ku1")).SequenceEqual(original), "unopenable key: encrypted history left exactly as it was");
                Ok(File.ReadAllBytes(keyFile).SequenceEqual(keyBefore), "unopenable key is never replaced");
                Eq(0, Directory.GetFiles(Paths.Dir, "history_ku1.dat.unreadable-*").Length, "nothing set aside for a key problem");
                Ok(HistoryCrypto.Problem != null, "the problem is reported for the user");
                DataStore.ResetRun(); DataStore.PlainFallback = 1; // the user allowed plain text meanwhile (R-01)
                m.Add(new[] { new GlucoseValue(Gl.Now() - 1000, 123) }); m.Save();
                Ok(File.Exists(Csv("ku1")), "allowed: new readings are kept as plain text meanwhile");
                Eq(HistoryState.PlainFallback, m.Status.State, "status says unencrypted fallback");
                Ok(File.ReadAllBytes(Dat("ku1")).SequenceEqual(original), "encrypted file still untouched after saving");
            });
            DataStore.ResetRun();
            // key works again (e.g. password problem fixed): everything is merged back into the encrypted file
            var back = LoadNew("ku1");
            Eq(a.Count + 1, Vals(back).Count, "with the key back, old and new readings are all there");
            Ok(!File.Exists(Csv("ku1")), "plain readings merged back into the encrypted file");
        }

        static void Test_SEC04_KeyMissingWithHistoryNotRecreated()
        {
            DataStore.Encrypt = true;
            var s = Store("km1"); s.Add(Synth(10)); s.Save();
            byte[] original = File.ReadAllBytes(Dat("km1"));
            WithKeyFile(keyFile =>
            {
                File.Delete(keyFile);
                HistoryCrypto.Reset();
                LoadNew("km1");
                Ok(!File.Exists(keyFile), "no new key is made while encrypted history exists (it would make it unreadable for good)");
                Ok(File.ReadAllBytes(Dat("km1")).SequenceEqual(original), "encrypted history left as it was");
                Ok(!HistoryCrypto.Available(), "encryption reported as unavailable");
            });
        }

        static void Test_SEC04_DamagedFileCopiedBeforeRewrite()
        {
            DataStore.Encrypt = true;
            var s = Store("dc1"); s.Add(Synth(20, 10)); s.Save(); s.Add(Synth(5)); s.Save();
            var lines = File.ReadAllLines(Dat("dc1"));
            var ch = lines[1].ToCharArray(); ch[40] = ch[40] == 'A' ? 'B' : 'A';
            File.WriteAllText(Dat("dc1"), lines[0] + "\n" + new string(ch) + "\n" + lines[2] + "\n");
            byte[] damaged = File.ReadAllBytes(Dat("dc1"));
            var m = LoadNew("dc1");
            m.Save(); // rewrites without the damaged block
            var copies = Directory.GetFiles(Paths.Dir, "history_dc1.dat.damaged-*");
            Ok(copies.Length == 1 && File.ReadAllBytes(copies[0]).SequenceEqual(damaged), "the damaged file is copied before it is rewritten");
            foreach (var f in copies) File.Delete(f);
        }

        static void Test_SEC04_StoppedStoreDoesNotWrite()
        {
            DataStore.Encrypt = true;
            var s = Store("st1"); s.Add(Synth(10)); s.Save();
            s.Closed = true;
            s.Add(new[] { new GlucoseValue(Gl.Now() - 500, 150) }); s.Save();
            Eq(10, Vals(LoadNew("st1")).Count, "a stopped store does not add or save readings");
            DataStore.DeleteFiles("history_st1.csv", true);
            s.Save();
            Ok(!File.Exists(Dat("st1")) && !File.Exists(Csv("st1")), "a removed person's files are not recreated by a late save");
        }

        static void Test_SEC04_LargeRestoreIsFast()
        {
            DataStore.Encrypt = false; // speed of the merge itself
            try
            {
                long saved;
                var cut = DataStore.Cutoff;
                DataStore.Cutoff = now => 0; // unlimited history
                try
                {
                    long now = Gl.Now();
                    var have = new List<GlucoseValue>(); var add = new List<GlucoseValue>();
                    for (int i = 0; i < 200000; i++) have.Add(new GlucoseValue(now - (400000L - 2 * i) * 60000, 100 + i % 50));      // every 2 min
                    for (int i = 0; i < 200000; i++) add.Add(new GlucoseValue(now - (400000L - 2 * i - 1) * 60000, 120 + i % 50));   // in between
                    var s = Store("big1"); s.Add(have); s.Save();
                    var sw = Stopwatch.StartNew();
                    int added = s.Merge(add);
                    sw.Stop();
                    saved = sw.ElapsedMilliseconds;
                    Eq(200000, added, "all interleaved readings restored");
                    Eq(400000, Vals(s).Count, "both sets kept");
                    Ok(Vals(s).Zip(Vals(s).Skip(1), (x, y) => x.Time < y.Time).All(x => x), "history stays in time order");
                    Ok(saved < 5000, "restoring 200,000 readings into 200,000 takes seconds, not minutes (" + saved + " ms)");
                    Eq(400000, Vals(LoadNew("big1")).Count, "restored readings are saved");
                    DataStore.DeleteFiles("history_big1.csv", true);
                }
                finally { DataStore.Cutoff = cut; }
            }
            finally { DataStore.Encrypt = true; }
        }
    }
}
