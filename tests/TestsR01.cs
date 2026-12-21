// R-01: the history's real status is known and shown; while encryption is on, nothing is written as plain text unless
// the user allowed it; files that could not be read are never overwritten or deleted; recovery merges everything back.
// Synthetic readings and a temporary data folder only.
using System;
using System.IO;
using System.Linq;

namespace GlucoPC.Tests
{
    static partial class Runner
    {
        static int consentAsks;
        static void CountAsk() { System.Threading.Interlocked.Increment(ref consentAsks); }

        /// <summary>Runs with the key unusable (as after a Windows password reset), then makes it work again.</summary>
        static void WithBrokenKey(string reason, Action body)
        {
            DataStore.ResetRun(); consentAsks = 0;
            DataStore.NeedPlainConsent += CountAsk;
            long every = DataStore.RecoverEveryMs;
            DataStore.RecoverEveryMs = 0;
            try
            {
                HistoryCrypto.Reset(); HistoryCrypto.ForceFailure = reason;
                body();
            }
            finally
            {
                HistoryCrypto.ForceFailure = null; HistoryCrypto.Reset();
                DataStore.NeedPlainConsent -= CountAsk;
                DataStore.RecoverEveryMs = every;
                DataStore.Encrypt = true;
            }
        }

        static void WaitAsks(int n) { for (int i = 0; i < 50 && consentAsks < n; i++) System.Threading.Thread.Sleep(20); }

        static void Test_R01_NoSilentPlainTextWithoutConsent()
        {
            DataStore.Encrypt = true; DataStore.ResetRun();
            var a = Synth(30);
            var s = Store("r1a"); s.Add(a); s.Save();
            byte[] original = File.ReadAllBytes(Dat("r1a"));
            Eq(HistoryState.Encrypted, s.Status.State, "working: status Encrypted");
            WithBrokenKey("key", () =>
            {
                var m = LoadNew("r1a");
                Eq(HistoryState.Holding, m.Status.State, "key unusable: status says not working");
                Eq("key", m.Status.Reason, "reason: key");
                m.Add(new[] { new GlucoseValue(Gl.Now() - 120000, 140) }); m.Save();
                m.Add(new[] { new GlucoseValue(Gl.Now() - 60000, 141) }); m.Save();
                var other = Store("r1b"); other.Add(Synth(3)); other.Save();
                WaitAsks(1); System.Threading.Thread.Sleep(100);
                Ok(!File.Exists(Csv("r1a")) && !File.Exists(Csv("r1b")), "no plain-text file written without consent");
                Ok(File.ReadAllBytes(Dat("r1a")).SequenceEqual(original), "encrypted file untouched");
                Eq(1, consentAsks, "the user is asked once per run, not per reading or per person");
                Ok(!m.Saved && m.Status.UnsavedSince > 0, "status says readings are only in memory, since when");
                Eq(a.Count + 2, Vals(m).Count + a.Count, "new readings kept in memory (the unreadable file's are not loaded)");
                DataStore.PlainFallback = 2; // declined
                m.Save();
                Ok(!File.Exists(Csv("r1a")), "declined: still nothing written as plain text");
            });
            // the key works again: the next save reads the encrypted file, merges the waiting readings and writes it encrypted

            var back = LoadNew("r1a");
            Eq(a.Count, Vals(back).Count, "after recovery the original readings are all there");
        }

        static void Test_R01_RecoveryMergesWaitingReadings()
        {
            DataStore.Encrypt = true; DataStore.ResetRun();
            var a = Synth(20);
            var s = Store("r1c"); s.Add(a); s.Save();
            DataStore m = null;
            WithBrokenKey("key", () =>
            {
                m = LoadNew("r1c");
                m.Add(new[] { new GlucoseValue(Gl.Now() - 1000, 150) }); m.Save();
                Ok(!m.Saved, "waiting in memory");
                // fixed while GlucoWin keeps running
                HistoryCrypto.ForceFailure = null; HistoryCrypto.Reset();
                m.Save();
                Ok(m.Saved, "saved as soon as the key works");
                Eq(HistoryState.Encrypted, m.Status.State, "status back to Encrypted");
                Eq(0L, m.Status.UnsavedSince, "nothing waiting any more");
            });
            Ok(!File.Exists(Csv("r1c")), "no plain file at any point");
            Eq(a.Count + 1, Vals(LoadNew("r1c")).Count, "old and new readings in the encrypted file");
        }

        static void Test_R01_AllowedFallbackThenRecovery()
        {
            DataStore.Encrypt = true; DataStore.ResetRun();
            var a = Synth(15);
            var s = Store("r1d"); s.Add(a); s.Save();
            WithBrokenKey("unavailable", () =>
            {
                var m = LoadNew("r1d");
                DataStore.PlainFallback = 1; // allowed
                m.Add(new[] { new GlucoseValue(Gl.Now() - 120000, 160) }); m.Save();
                Ok(File.Exists(Csv("r1d")), "allowed: new readings saved as plain text");
                Eq(HistoryState.PlainFallback, m.Status.State, "status says saved unencrypted");
                HistoryCrypto.ForceFailure = null; HistoryCrypto.Reset();
                m.Add(new[] { new GlucoseValue(Gl.Now() - 60000, 161) }); m.Save();
                Ok(!File.Exists(Csv("r1d")), "recovered: plain file merged into the encrypted one and removed");
                Eq(HistoryState.Encrypted, m.Status.State, "status back to Encrypted");
            });
            Eq(a.Count + 2, Vals(LoadNew("r1d")).Count, "every reading in the encrypted file");
        }

        static void Test_R01_KeyCreationFailureReported()
        {
            WithBrokenKey("unavailable", () =>
            {
                var m = LoadNew("r1e");
                Eq(HistoryState.Holding, m.Status.State, "key cannot be created: status says not working");
                Eq("unavailable", m.Status.Reason, "reason: unavailable");
                Ok(HistoryCrypto.Problem != null, "problem recorded for the window");
            });
        }

        static void Test_R01_ConversionNeverReportsSuccessWithoutEncryption()
        {
            // plain history from an older version, encryption on, key unusable: nothing converted, nothing lost, no question
            DataStore.Encrypt = false; DataStore.ResetRun();
            var p = Store("r1f"); p.Add(Synth(25)); p.Save();
            byte[] plain = File.ReadAllBytes(Csv("r1f"));
            DataStore.Encrypt = true;
            WithBrokenKey("key", () =>
            {
                var m = LoadNew("r1f");
                Ok(!m.Convert(), "conversion reports failure when encryption could not be done");
                Ok(File.ReadAllBytes(Csv("r1f")).SequenceEqual(plain), "plain file untouched");
                Ok(!File.Exists(Dat("r1f")), "no encrypted file pretended");
                Eq(HistoryState.Holding, m.Status.State, "status: waiting for encryption");
                Eq(25, Vals(m).Count, "readings readable meanwhile");
                Eq(0, consentAsks, "no question when nothing new needs saving");
            });
            var done = LoadNew("r1f");
            Ok(File.Exists(Dat("r1f")) && !File.Exists(Csv("r1f")), "converted once the key works");
            Eq(25, Vals(done).Count, "all readings kept");
        }

        static void Test_R01_WriteFailureKeepsReadings()
        {
            DataStore.Encrypt = true; DataStore.ResetRun();
            var s = Store("r1g"); s.Add(Synth(10)); s.Save();
            File.SetAttributes(Dat("r1g"), FileAttributes.ReadOnly);
            try
            {
                s.Add(new[] { new GlucoseValue(Gl.Now() - 1000, 170) }); s.Save();
                Eq(HistoryState.Failing, s.Status.State, "write failure: status says so");
                Eq("write", s.Status.Reason, "reason: write");
                Ok(!s.Saved, "the reading is waiting in memory");
            }
            finally { File.SetAttributes(Dat("r1g"), FileAttributes.Normal); }
            s.Save();
            Ok(s.Saved, "written once the disk works again");
            Eq(HistoryState.Encrypted, s.Status.State, "status back to Encrypted");
            Eq(11, Vals(LoadNew("r1g")).Count, "nothing lost");
        }

        static void Test_R01_UnreadablePlainFileNeverDeleted()
        {
            DataStore.Encrypt = false; DataStore.ResetRun();
            var p = Store("r1h"); p.Add(Synth(12)); p.Save();
            byte[] plain = File.ReadAllBytes(Csv("r1h"));
            DataStore.Encrypt = true;
            long every = DataStore.RecoverEveryMs;
            DataStore.RecoverEveryMs = 0;
            try
            {
                DataStore m;
                using (new FileStream(Csv("r1h"), FileMode.Open, FileAccess.Read, FileShare.None)) // locked by another program
                {
                    m = LoadNew("r1h");
                    Eq(HistoryState.Failing, m.Status.State, "unreadable plain file: status says so");
                    m.Add(new[] { new GlucoseValue(Gl.Now() - 1000, 180) }); m.Save();
                }
                Ok(File.ReadAllBytes(Csv("r1h")).SequenceEqual(plain), "the unreadable file was not overwritten or deleted");
                m.Save(); // readable again: merged, encrypted, then removed
                Ok(!File.Exists(Csv("r1h")), "merged into the encrypted file once readable");
                Eq(HistoryState.Encrypted, m.Status.State, "status back to Encrypted");
                Eq(13, Vals(LoadNew("r1h")).Count, "old and new readings kept");
            }
            finally { DataStore.RecoverEveryMs = every; }
        }

        static void Test_R01_TurnedOffIsNotAProblem()
        {
            DataStore.ResetRun(); consentAsks = 0;
            DataStore.NeedPlainConsent += CountAsk;
            try
            {
                DataStore.Encrypt = true;
                var s = Store("r1i"); s.Add(Synth(8)); s.Save();
                DataStore.Encrypt = false;
                var m = LoadNew("r1i");
                Eq(HistoryState.Unencrypted, m.Status.State, "turned off by the user: status Unencrypted");
                Ok(!m.Status.Problem, "not shown as a problem");
                m.Add(new[] { new GlucoseValue(Gl.Now() - 1000, 120) }); m.Save();
                Ok(File.Exists(Csv("r1i")) && !File.Exists(Dat("r1i")), "saved as plain text, as asked");
                DataStore.Encrypt = true;
                var e = LoadNew("r1i");
                Ok(File.Exists(Dat("r1i")) && !File.Exists(Csv("r1i")), "turned on again: encrypted");
                Eq(9, Vals(e).Count, "all readings kept both ways");
                System.Threading.Thread.Sleep(100);
                Eq(0, consentAsks, "never asked for a deliberate choice");
            }
            finally { DataStore.NeedPlainConsent -= CountAsk; DataStore.Encrypt = true; }
        }

        static void Test_R01_ExistingEncryptedHistoryStillReadable()
        {
            // a v2.9.0 file: same header and block format
            DataStore.Encrypt = true; DataStore.ResetRun();
            var s = Store("r1j"); s.Add(Synth(2000)); s.Save();
            Ok(File.ReadAllLines(Dat("r1j"))[0].StartsWith(HistoryCrypto.Header + ";"), "file format unchanged (v1 header)");
            Eq(2000, Vals(LoadNew("r1j")).Count, "read back completely");
        }
    }
}
