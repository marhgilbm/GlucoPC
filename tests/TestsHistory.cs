// SEC-04: encrypted history, automatic conversion, and history backup / restore. Synthetic readings only, in the
// temporary data folder (GLUCOWIN_DATA) set by the runner; the history key used here is made for this run only.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace GlucoPC.Tests
{
    static partial class Runner
    {
        static List<GlucoseValue> Synth(int n, int start = 0)
        {
            long now = Gl.Now();
            var l = new List<GlucoseValue>();
            for (int i = 0; i < n; i++) l.Add(new GlucoseValue(now - (n + start - i) * 300000L, 80 + (i * 7) % 150));
            return l;
        }
        static string Dat(string id) { return Path.Combine(Paths.Dir, "history_" + id + ".dat"); }
        static string Csv(string id) { return Path.Combine(Paths.Dir, "history_" + id + ".csv"); }
        static DataStore Store(string id) { return new DataStore { FileName = "history_" + id + ".csv" }; }
        static List<GlucoseValue> Vals(DataStore s) { return s.Range(0, long.MaxValue); }
        static bool SameValues(List<GlucoseValue> a, List<GlucoseValue> b)
        {
            return a.Count == b.Count && a.Zip(b, (x, y) => x.Time == y.Time && x.Mgdl == y.Mgdl).All(x => x);
        }
        static void WritePlain(string id, List<GlucoseValue> l)
        {
            File.WriteAllText(Csv(id), string.Concat(l.Select(v => v.Time + ";" + v.Mgdl + "\n")));
        }

        static void Test_SEC04_EncryptedRoundTrip()
        {
            DataStore.Encrypt = true;
            var s = Store("enc1");
            var a = Synth(300, 10);
            s.Add(a); s.Save();
            Ok(File.Exists(Dat("enc1")) && !File.Exists(Csv("enc1")), "new history is written encrypted only");
            string raw = File.ReadAllText(Dat("enc1"));
            Ok(raw.StartsWith(HistoryCrypto.Header + ";"), "encrypted file header");
            Ok(!raw.Contains(a[0].Time + ";" + a[0].Mgdl), "no reading in clear text in the file");
            Ok(SameValues(a, Vals(LoadNew("enc1"))), "encrypted history reads back exactly");

            var b = Synth(5); // newer readings: appended as one more encrypted line
            int linesBefore = File.ReadAllLines(Dat("enc1")).Length;
            s.Add(b); s.Save();
            Eq(linesBefore + 1, File.ReadAllLines(Dat("enc1")).Length, "append adds one encrypted line");
            Ok(SameValues(a.Concat(b).ToList(), Vals(LoadNew("enc1"))), "appended readings read back");
        }
        static DataStore LoadNew(string id) { var s = Store(id); s.Load(); return s; }

        static void Test_SEC04_AutomaticConversion()
        {
            DataStore.Encrypt = true;
            DataStore.ConvertedToEncrypted = false;
            var a = Synth(500);
            WritePlain("mig1", a);
            var s = LoadNew("mig1");
            Ok(File.Exists(Dat("mig1")), "existing plain history converted to encrypted");
            Ok(!File.Exists(Csv("mig1")), "plain file removed after the check");
            Ok(DataStore.ConvertedToEncrypted, "conversion reported for the one-time notice");
            Ok(SameValues(a, Vals(s)) && SameValues(a, Vals(LoadNew("mig1"))), "no reading lost or changed by the conversion");
        }

        static void Test_SEC04_ConversionFailureKeepsPlain()
        {
            DataStore.Encrypt = true;
            var a = Synth(50);
            WritePlain("fail1", a);
            Directory.CreateDirectory(Dat("fail1")); // the encrypted file cannot be written
            try
            {
                var s = LoadNew("fail1");
                Ok(File.Exists(Csv("fail1")), "plain history kept when conversion fails");
                Ok(SameValues(a, Vals(s)), "readings still loaded");
                Ok(SameValues(a, ReadPlainFile(Csv("fail1"))), "plain file unchanged");
            }
            finally { Directory.Delete(Dat("fail1")); }
            var again = LoadNew("fail1"); // next start: tried again
            Ok(File.Exists(Dat("fail1")) && !File.Exists(Csv("fail1")) && SameValues(a, Vals(again)), "conversion retried at the next start");
        }
        static List<GlucoseValue> ReadPlainFile(string f) { var l = new List<GlucoseValue>(); DataStore.ParsePlain(File.ReadAllText(f), l); return l; }

        static void Test_SEC04_DowngradeMerge()
        {
            // an older version wrote new readings to plain text next to the encrypted file: both are merged
            DataStore.Encrypt = true;
            var a = Synth(100, 50);
            var s = Store("dg1"); s.Add(a); s.Save();
            var b = Synth(40);
            WritePlain("dg1", b);
            var m = LoadNew("dg1");
            Ok(SameValues(a.Concat(b).OrderBy(v => v.Time).ToList(), Vals(m)), "encrypted and plain readings merged");
            Ok(!File.Exists(Csv("dg1")), "merged into the encrypted file");
        }

        static void Test_SEC04_TurnOff()
        {
            DataStore.Encrypt = true;
            var a = Synth(80);
            var s = Store("off1"); s.Add(a); s.Save();
            try
            {
                DataStore.Encrypt = false;
                Ok(s.Convert(), "turning encryption off converts back");
                Ok(File.Exists(Csv("off1")) && !File.Exists(Dat("off1")), "plain file only");
                Ok(SameValues(a, ReadPlainFile(Csv("off1"))), "same readings in plain text");
            }
            finally { DataStore.Encrypt = true; }
        }

        static void Test_SEC04_DamagedAndTampered()
        {
            DataStore.Encrypt = true;
            var a = Synth(30, 20);
            var s = Store("dmg1"); s.Add(a); s.Save();
            var b = Synth(10);
            s.Add(b); s.Save(); // second line
            var lines = File.ReadAllLines(Dat("dmg1"));
            int last = lines.Length - 1; // the block with b (header, context block (A04), a, b)
            var chars = lines[last].ToCharArray(); chars[30] = chars[30] == 'A' ? 'B' : 'A';
            File.WriteAllText(Dat("dmg1"), string.Join("\n", lines.Take(last)) + "\n" + new string(chars) + "\n" + "cut-short-li");
            var m = LoadNew("dmg1");
            Ok(SameValues(a, Vals(m)), "changed or cut-short blocks are skipped, the rest is read");
        }

        static void Test_SEC04_UnreadableKeptAside()
        {
            DataStore.Encrypt = true;
            var a = Synth(20);
            var s = Store("key1"); s.Add(a); s.Save();
            byte[] original = File.ReadAllBytes(Dat("key1"));
            string keyFile = HistoryCrypto.KeyPath, saved = keyFile + ".testsave";
            File.Copy(keyFile, saved, true);
            try
            {
                // another key (as on another Windows account or PC)
                var k = new byte[64]; new Random(7).NextBytes(k);
                File.WriteAllBytes(keyFile, ProtectedData.Protect(k, Encoding.UTF8.GetBytes("GlucoWin-history-v1"), DataProtectionScope.CurrentUser));
                HistoryCrypto.Reset();
                var m = LoadNew("key1");
                Eq(0, Vals(m).Count, "history encrypted with another key is not read");
                var aside = Directory.GetFiles(Paths.Dir, "history_key1.dat.unreadable-*");
                Ok(aside.Length == 1 && File.ReadAllBytes(aside[0]).SequenceEqual(original), "unreadable file kept aside, unchanged");
                Ok(!File.Exists(Dat("key1")) || !File.ReadAllBytes(Dat("key1")).SequenceEqual(original), "unreadable file never overwritten in place");
                foreach (var f in aside) File.Delete(f);
            }
            finally
            {
                File.Copy(saved, keyFile, true); File.Delete(saved);
                HistoryCrypto.Reset();
            }
        }

        static void Test_SEC04_ClearAndDelete()
        {
            DataStore.Encrypt = true;
            var s = Store("clr1"); s.Add(Synth(10)); s.Save();
            WritePlain("clr1", Synth(5));
            s.Clear(true);
            Ok(!File.Exists(Csv("clr1")), "clearing removes the plain file too");
            Eq(0, Vals(LoadNew("clr1")).Count, "cleared history stays empty");
            var t = Store("del1"); t.Add(Synth(10)); t.Save(); WritePlain("del1", Synth(3));
            DataStore.DeleteFiles("history_del1.csv", true);
            Ok(!File.Exists(Dat("del1")) && !File.Exists(Csv("del1")), "removing a person deletes both files");
        }

        static void Test_SEC04_SettingDefaults()
        {
            Ok(new AppSettings().EncryptHistory, "new installs encrypt the history");
            var old = Json.De<AppSettings>("{\"HistoryKeep\":8,\"HistoryUnit\":\"d\"}");
            Ok(old.EncryptHistory, "settings saved before this option get encryption on (automatic conversion)");
            var off = Json.De<AppSettings>("{\"EncryptHistory\":false}");
            Ok(!off.EncryptHistory, "a user's choice to turn it off is kept");
        }

        // ---------- backup and restore ----------

        static void Test_SEC04_BackupRoundTrip()
        {
            var a = Synth(20); var b = Synth(7);
            string text = HistoryBackup.Build(new[]
            {
                Tuple.Create("*", "Me", a),
                Tuple.Create("p1a2", "=HYPERLINK(\"x\")", b),
            });
            Ok(text.StartsWith(HistoryBackup.Header), "backup header");
            Ok(!text.Contains(";=HYPERLINK"), "formula-like names are escaped in the backup");
            var p = HistoryBackup.Parse(text);
            Ok(p.IsBackup && p.HasPerson, "recognised as a backup");
            Eq(27, p.Rows.Count, "every reading read back");
            Eq(0, p.Invalid, "no invalid rows");
            Ok(SameValues(a, p.Rows.Where(r => r.Id == "*").Select(r => r.V).ToList()), "main person's readings exact (UTC times)");
            Ok(p.Rows.Where(r => r.Id == "p1a2").All(r => r.Name == "=HYPERLINK(\"x\")"), "names come back as written");
        }

        static void Test_SEC04_RestoreValidation()
        {
            string ok = HistoryBackup.Header + "\r\ntime_utc;person_id;person;mg/dL\r\n";
            string now = DateTime.UtcNow.AddHours(-1).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'");
            var p = HistoryBackup.Parse(ok
                + now + ";*;Me;120\r\n"
                + "2026-13-45T99:00:00Z;*;Me;120\r\n"          // impossible date
                + now + ";*;Me;5000\r\n"                       // impossible value
                + DateTime.UtcNow.AddDays(3).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'") + ";*;Me;120\r\n" // future
                + "1990-01-01T00:00:00Z;*;Me;120\r\n"          // too old
                + now + ";../../evil;Me;120\r\n"               // bad person ID
                + now + ";*;Me\r\n");                          // missing column
            Eq(1, p.Rows.Count, "only the valid row is imported");
            Eq(6, p.Invalid, "invalid rows are skipped and counted");
            Throws(() => HistoryBackup.Parse("hello\nworld"), "unrelated file refused", "not a GlucoWin history or export file");
            Throws(() => HistoryBackup.Parse(""), "empty file refused", "empty file");
            Throws(() => HistoryBackup.Parse(HistoryBackup.Header + "\nno header"), "backup without column header refused", "not a GlucoWin history backup");
        }

        static void Test_SEC04_RestoreFromExport()
        {
            // GlucoWin's own CSV exports (local time, regional separator), with and without a person column
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            string t = DateTime.Now.AddHours(-2).ToString("yyyy-MM-dd HH:mm:ss", inv);
            var p1 = HistoryBackup.Parse("\"Date and time\";mg/dL;mmol/L\r\n" + t + ";110;\"6,1\"\r\n");
            Ok(!p1.IsBackup && !p1.HasPerson && p1.Rows.Count == 1 && p1.Rows[0].V.Mgdl == 110, "export without person column");
            Eq(Gl.FromDate(DateTime.ParseExact(t, "yyyy-MM-dd HH:mm:ss", inv)), p1.Rows[0].V.Time, "local time read exactly");
            var p2 = HistoryBackup.Parse("Date and time,Person,mg/dL,mmol/L\r\n" + t + ",'=Anna,95,5.3\r\n" + t + ",Bob,x,5.3\r\n");
            Ok(p2.HasPerson && p2.Rows.Count == 1 && p2.Rows[0].Name == "=Anna", "export with person column, escaped name restored");
            Eq(1, p2.Invalid, "bad export row counted");
        }

        static void Test_SEC04_MergeNeverChanges()
        {
            DataStore.Encrypt = true;
            var a = Synth(30);
            var s = Store("mrg1"); s.Add(a); s.Save();
            Eq(0, s.Merge(a), "restoring the same readings again adds nothing");
            var conflicting = a.Select(v => new GlucoseValue(v.Time, v.Mgdl + 10)).ToList();
            Eq(0, s.Merge(conflicting), "a reading at the same time is not replaced");
            Ok(SameValues(a, Vals(LoadNew("mrg1"))), "existing readings unchanged");
            var older = Synth(5, 40);
            Eq(5, s.Merge(older), "missing readings are added");
            Eq(35, Vals(LoadNew("mrg1")).Count, "added readings are saved");
        }
    }
}
