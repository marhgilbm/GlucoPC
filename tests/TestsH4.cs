using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;

namespace GlucoPC.Tests
{
    // v2.10.1 comprehensive hardening (hardening 4): regression tests for the fixes made in this round.
    // Synthetic readings, fake sign-in values and temporary folders only; no network, no real accounts.
    partial class Runner
    {
        // ---------- D01: one person's readings are never shown as another's ----------

        static void Test_H4_D01_PatientIsNeverGuessed()
        {
            var one = new Dictionary<string, string> { { "p-1", "A" } };
            var two = new Dictionary<string, string> { { "p-1", "A" }, { "p-2", "B" } };
            Eq("p-1", Source.PickPatient("", one), "the account's only patient is used when none is chosen");
            Eq("p-2", Source.PickPatient("p-2", two), "the chosen patient is used");
            Eq(null, Source.PickPatient("", two), "several patients and none chosen: none, never the first one");
            Eq(null, Source.PickPatient("p-9", two), "the chosen patient is gone: none, never another one");
            Eq(null, Source.PickPatient("p-1", new Dictionary<string, string>()), "no patients: none");
            Eq(null, Source.PickPatient(null, null), "no list: none");
        }

        // ---------- C06: values from a server are checked before they are used in a request ----------

        static void Test_H4_C06_ServerValuesAreChecked()
        {
            foreach (var v in new[] { "4.17.0", "4.7", "10.0.1.2" }) Ok(LibreSource.VersionOk(v), "app version accepted: " + v);
            foreach (var v in new[] { "", null, "4", "4.17.0-beta", "4.17.0\r\nX-Evil: 1", "1.2.3.4.5", "1234.1" })
                Ok(!LibreSource.VersionOk(v), "app version refused: " + (v == null ? "null" : v.Replace("\r\n", "\\r\\n")));
            foreach (var v in new[] { "a1b2-c3", "0123456789abcdef" }) Ok(LibreSource.PatientIdOk(v), "patient ID accepted: " + v);
            foreach (var v in new[] { "", null, "../connections", "a/b", "a?x=1", "a b", new string('a', 65) })
                Ok(!LibreSource.PatientIdOk(v), "patient ID refused: " + (v == null ? "null" : v.Length > 20 ? "65 characters" : v));
        }

        // ---------- D03: Nightscout values outside what a sensor reports are not shown ----------

        static void Test_H4_D03_NightscoutEntryRange()
        {
            Eq(39, NightscoutSource.EntryMg(39), "lowest sensor value kept");
            Eq(120, NightscoutSource.EntryMg(119.6), "value rounded");
            Eq(1000, NightscoutSource.EntryMg(1000), "highest accepted value kept");
            Eq(0, NightscoutSource.EntryMg(38.9), "below the sensor range: not a reading");
            Eq(0, NightscoutSource.EntryMg(-5), "negative: not a reading");
            Eq(0, NightscoutSource.EntryMg(1001), "above the range: not a reading");
            Eq(0, NightscoutSource.EntryMg(double.NaN), "not a number: not a reading");
        }

        // ---------- C08: refusals slow the next attempts down ----------

        static void Test_H4_C08_Backoff()
        {
            Eq(0L, Engine.BackoffMs(0, false), "no refusal: normal interval");
            Eq(5 * 60000L, Engine.BackoffMs(1, false), "first refused sign-in: 5 minutes");
            Eq(10 * 60000L, Engine.BackoffMs(2, false), "second: 10 minutes");
            Eq(40 * 60000L, Engine.BackoffMs(4, false), "fourth: 40 minutes");
            Eq(60 * 60000L, Engine.BackoffMs(5, false), "fifth: one hour");
            Eq(60 * 60000L, Engine.BackoffMs(50, false), "never more than one hour");
            Eq(15 * 60000L, Engine.BackoffMs(0, true), "too many requests (429): at least 15 minutes");
            Eq(20 * 60000L, Engine.BackoffMs(3, true), "the longer wait wins");
        }

        // ---------- E08: every log message is one line ----------

        static void Test_H4_E08_LogMessagesAreOneLine()
        {
            string forged = "Error from server\r\n2026-12-21 10:00:00 [I] Fake line\u2028more\u0085end\u0007";
            string one = Log.OneLine(forged);
            Ok(one.IndexOf('\n') < 0 && one.IndexOf('\r') < 0, "no line break survives");
            Ok(!one.Contains("\u2028") && !one.Contains("\u0085") && !one.Contains("\u0007"), "other line separators and control characters become spaces");
            Ok(one.Contains("Error from server | 2026-12-21"), "the parts stay readable, separated by \" | \"");
            Eq(8000, Log.OneLine(new string('x', 20000)).Length, "a very long message is cut");
            Eq("", Log.OneLine(null), "nothing: empty");
        }

        // ---------- A12: only a real header line is skipped without counting ----------

        static void Test_H4_A12_HeaderRule()
        {
            long t = Gl.Now() - 600000;
            var l = new List<GlucoseValue>();
            Eq(0, DataStore.ParsePlainCounted("time;mg/dL\n" + t + ";120\n", l), "a header line is not damage");
            Eq(1, l.Count, "the reading after it is read");
            l.Clear();
            Eq(1, DataStore.ParsePlainCounted(t + ";120\ntime;mg/dL\n", l), "a header-like line later in the file is counted");
            l.Clear();
            Eq(1, DataStore.ParsePlainCounted("12345;abc\n" + t + ";120\n", l), "a broken first line is counted, not taken for a header");
            l.Clear();
            Eq(2, DataStore.ParsePlainCounted(t + ";5000\n0;120\n", l), "an impossible value and a missing time are counted");
            Eq(0, l.Count, "and neither is read");
        }

        // ---------- A04: an encrypted file copied under another person's name is not read as theirs ----------

        static void Test_H4_A04_HistoryContext()
        {
            DataStore.Encrypt = true;
            var a = Store("h4ctxa");
            a.Add(Synth(20)); a.Save();
            File.Copy(Dat("h4ctxa"), Dat("h4ctxb"), true);
            var b = LoadNew("h4ctxb");
            Eq(0, Vals(b).Count, "readings in another person's file are not shown as this person's");
            Ok(b.FilesUnread, "the history says a file could not be read");
            Ok(HistoryIntegrity.All("history_h4ctxb").Any(e => e.Reason == "context" || e.Reason == "unreadable"), "the problem is recorded");
            Eq(20, Vals(LoadNew("h4ctxa")).Count, "the owner still reads their own file");
            HistoryIntegrity.DeleteHistory("history_h4ctxb", true, true);
            HistoryIntegrity.DeleteHistory("history_h4ctxa", true, true);
        }

        // ---------- D02 / poll generation: a poll started before the history was cleared adds nothing ----------

        static void Test_H4_PollGenerationDiscard()
        {
            DataStore.Encrypt = true;
            var s = Store("h4gen");
            int gen = s.Generation;
            s.NewGeneration(); // the history was cleared (or the source changed) while the poll was running
            DataStore.BeginPoll(s, gen);
            try { s.Add(Synth(3)); }
            finally { DataStore.EndPoll(); }
            Eq(0, Vals(s).Count, "readings of a poll that started before the change are dropped");
            DataStore.BeginPoll(s, s.Generation);
            try { s.Add(Synth(3)); }
            finally { DataStore.EndPoll(); }
            Eq(3, Vals(s).Count, "a poll of the current generation adds its readings");
            s.Clear(true);
        }

        static void Test_H4_ClearKeepOut()
        {
            DataStore.Encrypt = true;
            var s = Store("h4keep");
            s.Add(Synth(10)); s.Save();
            s.Clear(true);
            s.Add(Synth(10));
            Eq(0, Vals(s).Count, "after the user deletes the history, the same readings are not downloaded again");
            // a source change now starts a separate history (GW-15), which has no deletion boundary of its own
            var r = Store("h4keep2");
            r.Add(Synth(10));
            Eq(10, Vals(r).Count, "after a source change, the new account's recent readings are taken in (in its own history)");
            s.Clear(true); r.Clear(true);
            HistoryIntegrity.DeleteHistory("history_h4keep", true, true);
            HistoryIntegrity.DeleteHistory("history_h4keep2", true, true);
        }

        // ---------- review findings: stored readings are never dropped at load ----------

        static void Test_H4_Review_ClockBehindKeepsHistory()
        {
            DataStore.Encrypt = true;
            var s = Store("h4clock");
            long ahead = Gl.Now() + 2L * 24 * 3600000; // the PC clock is two days behind these readings
            var l = new List<GlucoseValue>();
            for (int i = 0; i < 1000; i++) l.Add(new GlucoseValue(ahead - (1000 - i) * 300000L, 90 + i % 80));
            s.Merge(l); s.Save();
            Eq(1000, Vals(LoadNew("h4clock")).Count, "readings stored with a later clock are all loaded");
            var again = LoadNew("h4clock");
            long t0 = Gl.Now() - 150000; // new readings, between the stored ones
            again.Add(new[] { new GlucoseValue(t0, 101), new GlucoseValue(t0 - 300000, 102), new GlucoseValue(t0 - 600000, 103) }); again.Save();
            Eq(1003, Vals(LoadNew("h4clock")).Count, "and a save with the clock behind never erases them");
            HistoryIntegrity.DeleteHistory("history_h4clock", true, true);
        }

        static void Test_H4_Review_RestoreAfterDeleteSurvivesRestart()
        {
            DataStore.Encrypt = true;
            var s = Store("h4restore");
            var old = Synth(1000, 50);
            s.Add(old); s.Save();
            s.Clear(true); // the user deletes the history
            s.Merge(old); s.Save(); // ... and then restores a backup on purpose
            Eq(1000, Vals(s).Count, "the restore is taken in");
            var after = LoadNew("h4restore");
            Eq(1000, Vals(after).Count, "after a restart the restored readings are still there");
            long t1 = Gl.Now() + 60000; // readings measured after the deletion
            after.Add(new[] { new GlucoseValue(t1, 120), new GlucoseValue(t1 + 300000, 125) }); after.Save();
            Eq(1002, Vals(LoadNew("h4restore")).Count, "and the next save keeps them");
            after.Add(Synth(5, 2000)); // a download of readings from before the deletion
            Eq(1002, Vals(after).Count, "while old readings from a download are still kept out");
            HistoryIntegrity.DeleteHistory("history_h4restore", true, true);
        }

        // ---------- GW-08: recovery copies, known gaps, review and deletion ----------

        static void Test_H4_GW08_OpenProblemsAndReview()
        {
            DataStore.Encrypt = true;
            const string id = "h4rev", stem = "history_h4rev";
            var s = Store(id);
            s.Add(Synth(30)); s.Save();
            string arch = HistoryIntegrity.CopyArchive(Dat(id), "damaged");
            Ok(arch != null && File.Exists(Path.Combine(Paths.Dir, arch)), "a recovery copy is made");
            Ok(HistoryIntegrity.Record(stem, "damaged", 2, arch), "the problem is recorded");
            Ok(HistoryIntegrity.OpenProblems().ContainsKey(stem), "it is listed as an open problem");

            var set = new AppSettings { People = new List<PersonConfig> { new PersonConfig { Id = id, Name = "Test" } } };
            var r = HistoryReader.ReadAll(set);
            Ok(r.KnownGaps >= 1 && !r.Complete, "a copy of the history says part of it is missing");
            Ok(HistoryExport.Missing(r).Length > 0, "and says what");

            Ok(DataStore.HistoryExists("history_h4rev.csv"), "the history is found by its file name");
            var d = HistoryIntegrity.DeleteArchives(stem);
            Eq(1, d.Deleted, "the recovery copy is deleted");
            Ok(d.Complete, "nothing failed");
            Ok(File.Exists(Dat(id)), "the history itself is never touched");
            Eq(30, Vals(LoadNew(id)).Count, "and still reads back whole");
            Ok(HistoryIntegrity.Acknowledge(stem), "the user marks the rest reviewed");
            Eq(0, HistoryIntegrity.Open(stem).Count, "nothing is open any more");
            Ok(!HistoryIntegrity.OpenProblems().ContainsKey(stem), "and it leaves the open-problem list");
            Ok(HistoryIntegrity.All(stem).Count >= 1, "but the event is still on record");
            var r2 = HistoryReader.ReadAll(set);
            Ok(r2.KnownGaps < r.KnownGaps, "reviewed problems no longer count as gaps");
            HistoryIntegrity.DeleteHistory(stem, true, true);
            Ok(!DataStore.HistoryExists("history_h4rev.csv"), "a deleted history is not found");
        }

        static void Test_H4_GW08_NoCopyNoRewrite()
        {
            DataStore.Encrypt = true;
            var s = Store("h4nocopy"); s.Add(Synth(20, 10)); s.Save(); s.Add(Synth(5)); s.Save();
            var lines = File.ReadAllLines(Dat("h4nocopy"));
            int last = lines.Length - 1;
            var ch = lines[last].ToCharArray(); ch[40] = ch[40] == 'A' ? 'B' : 'A';
            lines[last] = new string(ch);
            File.WriteAllText(Dat("h4nocopy"), string.Join("\n", lines) + "\n");
            byte[] damaged = File.ReadAllBytes(Dat("h4nocopy"));
            HistoryIntegrity.ForceWriteFailure = true;
            try
            {
                var m = LoadNew("h4nocopy");
                m.Add(Synth(2)); m.Save();
                Ok(File.ReadAllBytes(Dat("h4nocopy")).SequenceEqual(damaged), "when no recovery copy can be made, the damaged file is never rewritten");
                Eq(0, HistoryIntegrity.Archives("history_h4nocopy").Count, "no half-made copy is left");
                Ok(!HistoryIntegrity.Record("history_h4nocopy", "damaged", 1, null), "a record that cannot be saved is reported as not saved");
            }
            finally { HistoryIntegrity.ForceWriteFailure = false; }
            var again = LoadNew("h4nocopy");
            again.Save();
            Eq(1, HistoryIntegrity.Archives("history_h4nocopy").Count, "once copies work again, the copy is made first");
            HistoryIntegrity.DeleteHistory("history_h4nocopy", true, true);
        }

        static void Test_H4_A14_DamagedRecordNeverHidesCopies()
        {
            const string stem = "history_h4tamper";
            string name = stem + ".csv.malformed-20261202-121212";
            File.WriteAllText(Path.Combine(Paths.Dir, name), "synthetic");
            string rec = Path.Combine(Paths.Dir, "integrity.json");
            string before = File.Exists(rec) ? File.ReadAllText(rec) : null;
            try
            {
                foreach (var bad in new[] { "{ not json", "{\"schemaVersion\": 99, \"histories\": []}", "{\"schemaVersion\": 1, \"histories\": \"x\"}", "" })
                {
                    File.WriteAllText(rec, bad);
                    HistoryIntegrity.Invalidate();
                    Ok(HistoryIntegrity.OpenProblems().ContainsKey(stem), "a damaged or edited record never hides a recovery copy (" + (bad.Length > 12 ? bad.Substring(0, 12) : bad == "" ? "empty" : bad) + ")");
                }
                Ok(HistoryIntegrity.Acknowledge(stem), "the record is replaced by a valid one on the next change");
                Eq(0, HistoryIntegrity.Open(stem).Count, "and works again");
            }
            finally
            {
                HistoryIntegrity.DeleteHistory(stem, true, true);
                if (before != null) File.WriteAllText(rec, before); else try { File.Delete(rec); } catch { }
                HistoryIntegrity.Invalidate();
            }
        }

        static void Test_H4_GW08_UnnamedRecoveryCopyIsOpen()
        {
            const string stem = "history_h4orph";
            string name = stem + ".dat.unreadable-20261201-101010";
            File.WriteAllText(Path.Combine(Paths.Dir, name), "synthetic");
            HistoryIntegrity.Invalidate();
            Ok(HistoryIntegrity.Open(stem).Any(e => e.Archive == name && e.Inferred), "a recovery copy the record does not mention is still shown");
            Ok(HistoryIntegrity.OpenProblems().ContainsKey(stem), "and counts as an open problem");
            Ok(DataStore.HistoryExists(stem + ".csv"), "a history with only a recovery copy left is still taken (B04)");
            Ok(HistoryIntegrity.Acknowledge(stem), "it can be marked reviewed");
            Eq(0, HistoryIntegrity.Open(stem).Count, "then it is no longer open");
            Ok(File.Exists(Path.Combine(Paths.Dir, name)), "reviewing deletes nothing");
            HistoryIntegrity.DeleteArchives(stem);
            Ok(!File.Exists(Path.Combine(Paths.Dir, name)), "deleting the copies removes it");
            HistoryIntegrity.DeleteHistory(stem, true, true);
        }

        // ---------- GW-10: export destinations ----------

        static void Test_H4_GW10_ReservedNamesAndLinkTags()
        {
            string dir = Path.Combine(Path.GetTempPath(), "GlucoWin-h4exp-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(dir);
            try
            {
                foreach (var n in new[] { "CONIN$.csv", "conout$.csv", "COM\u00B9.csv", "LPT\u00B3.csv", "NUL.csv", "aux" })
                    Throws(() => SafeExport.Check(Path.Combine(dir, n)), "device name refused: " + n, "reserved");
                Throws(() => SafeExport.Check(Path.Combine(dir, "a.csv:hidden")), "alternate data stream refused", "ExportRefused");
                Throws(() => SafeExport.Check(Path.Combine(dir, "a.csv ")), "trailing space refused", "name");
                Throws(() => SafeExport.Check(@"\\?\" + Path.Combine(dir, "a.csv")), "device path refused", "device-path");
                Throws(() => SafeExport.Check(Path.Combine(Paths.Dir, "export.csv")), "GlucoWin's own folder refused", "own-folder");
                Eq(Path.Combine(dir, "COM10.csv"), SafeExport.Check(Path.Combine(dir, "COM10.csv")), "an ordinary name that only starts like a device is fine");

                Ok(SafeExport.IsLinkTag(0xA000000Cu), "symbolic link tag");
                Ok(SafeExport.IsLinkTag(0xA0000003u), "junction tag");
                Ok(SafeExport.IsLinkTag(0x2000001Fu), "any other name-surrogate tag is treated as a link");
                Ok(!SafeExport.IsLinkTag(0x9000001Au), "a cloud placeholder (OneDrive) is not a link");

                string target = Path.Combine(dir, "out.csv");
                SafeExport.WriteText(target, "a;b\n");
                Eq("a;b\n", File.ReadAllText(target), "a normal export is written");
                SafeExport.WriteText(target, "c;d\n");
                Eq("c;d\n", File.ReadAllText(target), "and replaced whole");
                Eq(1, Directory.GetFiles(dir).Length, "no temporary file is left behind");
            }
            finally { try { Directory.Delete(dir, true); } catch { } }
        }

        // ---------- GW-11 / B11 / B13 / B16: pictures and sounds ----------

        static byte[] Png(int w, int h)
        {
            using (var bmp = new Bitmap(w, h))
            using (var ms = new MemoryStream()) { bmp.Save(ms, ImageFormat.Png); return ms.ToArray(); }
        }

        static byte[] Wav()
        {
            var b = new byte[48];
            Encoding.ASCII.GetBytes("RIFF").CopyTo(b, 0);
            BitConverter.GetBytes(40).CopyTo(b, 4);
            Encoding.ASCII.GetBytes("WAVEfmt ").CopyTo(b, 8);
            return b;
        }

        static void Test_H4_GW11_KindsAndPaths()
        {
            Eq(".png", Media.ImageKind(Png(2, 2)), "PNG recognised by its content");
            Eq(null, Media.ImageKind(Encoding.ASCII.GetBytes("<html>not a picture</html>")), "text named .png is not a picture");
            Eq(".wav", Media.SoundKind(Wav()), "WAV recognised by its content");
            Eq(".mp3", Media.SoundKind(Encoding.ASCII.GetBytes("ID3\u0004\0\0\0\0\0\0padding-bytes")), "MP3 with a tag");
            Eq(null, Media.SoundKind(Encoding.ASCII.GetBytes("open \"x\" alias a wait")), "a player command is not a sound");

            string tmp = Path.Combine(Path.GetTempPath(), "x.png");
            Ok(Media.IsLocalPath(tmp), "a file on this PC");
            foreach (var p in new[] { @"\\server\share\x.wav", @"\\?\C:\x.wav", @"C:\a\..\b\x.wav", @"C:\x.wav:stream", "C:\\x\".wav", "x.wav", @"C:x.wav", "", null })
                Ok(!Media.IsLocalPath(p), "not used: " + (p ?? "null"));
            Eq(null, Media.LoadImage(@"\\server\share\background.png"), "a network picture is never opened");
            Ok(!Media.PlayableSound(@"\\server\share\alarm.wav"), "a network sound is never played");
        }

        static void Test_H4_GW11_ImportCopiesCheckedBytes()
        {
            string dir = Path.Combine(Path.GetTempPath(), "GlucoWin-h4media-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(dir);
            try
            {
                string pic = Path.Combine(dir, "picked.png");
                var bytes = Png(8, 6);
                File.WriteAllBytes(pic, bytes);
                string saved = Media.ImportImage(pic);
                Ok(Media.IsOwned(saved, Media.ImageFolder), "the picture is copied into GlucoWin's own folder");
                Ok(Path.GetFileName(saved).Length == 36 && saved.EndsWith(".png"), "under a new random name with the real type");
                Ok(bytes.SequenceEqual(File.ReadAllBytes(saved)), "exactly the checked bytes");
                File.WriteAllText(pic, "changed afterwards");
                using (var img = Media.LoadImage(saved)) Ok(img != null && img.Width == 8 && img.Height == 6, "later changes to the original never reach GlucoWin");

                string fake = Path.Combine(dir, "fake.png");
                File.WriteAllText(fake, "<script>not a picture</script>");
                Throws(() => Media.ImportImage(fake), "a file that is not a picture is refused", "imagen");
                string wide = Path.Combine(dir, "wide.png");
                File.WriteAllBytes(wide, Png(Media.MaxSide + 1, 2));
                Throws(() => Media.ImportImage(wide), "a picture too wide to draw safely is refused", "grande");

                string snd = Path.Combine(dir, "alarm.wav");
                File.WriteAllBytes(snd, Wav());
                string savedSnd = Media.ImportSound(snd);
                Ok(Media.IsOwned(savedSnd, Media.SoundFolder) && savedSnd.EndsWith(".wav"), "the sound is copied into GlucoWin's own folder");
                Ok(Media.PlayableSound(savedSnd), "and can be played");
                string txt = Path.Combine(dir, "alarm2.wav");
                File.WriteAllText(txt, "this is not a sound at all, just text");
                Throws(() => Media.ImportSound(txt), "a file that is not a sound is refused", "sonido");
                Ok(!Media.PlayableSound(txt), "and is never handed to the player");

                Media.DeleteOwned(pic, Media.ImageFolder);
                Ok(File.Exists(pic), "a file outside GlucoWin's folder is never deleted");
                Media.DeleteOwned(saved, Media.ImageFolder);
                Media.DeleteOwned(savedSnd, Media.SoundFolder);
                Ok(!File.Exists(saved) && !File.Exists(savedSnd), "GlucoWin's own copies are deleted when replaced");
            }
            finally { try { Directory.Delete(dir, true); } catch { } }
        }

        // ---------- B02 / B03 / B04 / B11 / B15 / E06: settings export and import ----------

        static AppSettings WithAccess()
        {
            var s = new AppSettings();
            s.LibreUserEnc = Crypto.Protect("synthetic-user@example.invalid"); s.LibrePassEnc = Crypto.Protect("synthetic-pass");
            s.LibreStateEnc = Crypto.Protect("synthetic-session"); s.LibrePatientId = "patient-1";
            s.DexPassEnc = Crypto.Protect("synthetic-dex"); s.MedPatientId = "med-1"; s.NsTokenEnc = Crypto.Protect("synthetic-token");
            s.People = new List<PersonConfig> { new PersonConfig { Id = "h4p1", Name = "Synthetic", LibrePassEnc = Crypto.Protect("p"), LibrePatientId = "patient-2" } };
            return s;
        }

        static void Test_H4_E06_ExportHasNoAccess()
        {
            string text = SettingsTransfer.ForExport(WithAccess());
            var back = Json.De<AppSettings>(text);
            Ok(back.LibreUserEnc == "" && back.LibrePassEnc == "" && back.LibreStateEnc == "" && back.DexPassEnc == "" && back.NsTokenEnc == "",
                "no sign-in details or sessions in an exported file");
            Ok(back.LibrePatientId == "" && back.MedPatientId == "", "no patient IDs");
            Ok(back.People[0].LibrePassEnc == "" && back.People[0].LibrePatientId == "", "also for the other people followed");
            Eq("Synthetic", back.People[0].Name, "the rest of the settings are kept");
            Ok(text.IndexOf("patient-1", StringComparison.Ordinal) < 0, "the ID text is not anywhere in the file");
        }

        static void Test_H4_B02_ImportIsMadeSafe()
        {
            var cur = new AppSettings { EncryptHistory = true, HideFromCapture = true, PhoneBoxEnabled = false, StartWithWindows = false };
            var f = WithAccess();
            f.LibreAcceptTerms = true; f.NsTrustAll = true; f.LibreVersion = "4.17.0\r\nX: 1";
            f.LibreUserEnc = Convert.ToBase64String(Encoding.ASCII.GetBytes("made on another PC"));
            f.UiBgImage = @"\\server\share\bg.png"; f.OvBgImage = @"C:\Windows\x.png";
            f.EncryptHistory = false; f.HideFromCapture = false; f.PhoneBoxEnabled = true; f.StartWithWindows = true;
            f.People[0].LibreAcceptTerms = true;
            var plan = SettingsTransfer.Prepare(Json.Ser(f), cur, x => false);
            var s = plan.Settings;
            Ok(!s.LibreAcceptTerms && !s.NsTrustAll && !s.People[0].LibreAcceptTerms, "consent and invalid certificates are never taken from a file");
            Eq("4.17.0", s.LibreVersion, "a bad app version is replaced");
            Ok(s.LibreUserEnc == "" && s.LibrePassEnc == "", "another PC's protected values are cleared, not kept");
            Ok(s.UiBgImage == "" && s.OvBgImage == "", "pictures outside GlucoWin's folder are not taken");
            Ok(plan.Dropped.Count >= 4, "what was not taken over is listed");
            Eq(4, plan.Sensitive.Count, "the four less-private changes are listed for the user to confirm");
            Ok(plan.Sensitive.All(x => !x.Contains("synthetic")), "the lists hold no values");

            var mine = WithAccess();
            var plan2 = SettingsTransfer.Prepare(Json.Ser(mine), cur, x => false);
            Ok(Crypto.Unprotect(plan2.Settings.LibrePassEnc) == "synthetic-pass", "this PC's own protected values are kept");

            Throws(() => SettingsTransfer.Prepare("null", cur, x => false), "an empty file is refused", "vac");
        }

        static void Test_H4_B04_ImportNeverTakesAnotherHistory()
        {
            var cur = new AppSettings { People = new List<PersonConfig> { new PersonConfig { Id = "h4same", Name = "Same" } } };
            var f = new AppSettings { People = new List<PersonConfig> {
                new PersonConfig { Id = "h4same", Name = "Same" },
                new PersonConfig { Id = "h4other", Name = "Someone else" },
                new PersonConfig { Id = "h4free", Name = "New" } } };
            var taken = new HashSet<string> { "history_h4same.csv", "history_h4other.csv" };
            var plan = SettingsTransfer.Prepare(Json.Ser(f), cur, x => taken.Contains(x));
            var p = plan.Settings.People;
            Eq("h4same", p[0].Id, "the same person keeps their history");
            Ok(p[1].Id != "h4other", "a person whose ID belongs to another history on this PC gets a new one");
            // GW-16: an ID in a file is only a hint; a person not in these settings never takes it over, even if unused here
            Ok(p[2].Id != "h4free", "a person not in these settings gets a new ID, even when the file's ID is unused");
            Eq(2, plan.NewIds, "two new IDs");

            var renamed = new AppSettings { People = new List<PersonConfig> { new PersonConfig { Id = "h4same", Name = "Renamed since" } } };
            var plan2 = SettingsTransfer.Prepare(Json.Ser(renamed), cur, x => taken.Contains(x));
            Eq("h4same", plan2.Settings.People[0].Id, "a person already in these settings keeps their history, also when renamed");
            Eq(0, plan2.NewIds, "no new ID then");
        }

        // ---------- A10 / F08: one copy per data folder, also across Windows sessions ----------

        static void Test_H4_A10_OneCopyPerDataFolder()
        {
            FileStream first, second;
            Ok(Paths.LockData(0, out first) && first != null, "the first copy holds the data folder");
            try
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                Ok(!Paths.LockData(600, out second) && second == null, "a second copy is refused while the first one runs");
                Ok(sw.ElapsedMilliseconds >= 500, "after waiting a little, for a copy that is closing");
            }
            finally { first.Dispose(); }
            Ok(Paths.LockData(0, out second) && second != null, "once the first copy has closed, the next one starts");
            second.Dispose();
            Ok(File.Exists(Path.Combine(Paths.Dir, "instance.lock")), "the lock is a file in the data folder");
        }

        // ---------- F04 / F05: installing and updating ----------

        static void Test_H4_F05_OnlyTheUpdaterCopyAutoUpdates()
        {
            string tmp = Path.GetTempPath();
            string ok = Path.Combine(tmp, "GlucoWin-update-" + Guid.NewGuid().ToString("N"), "GlucoWin.exe");
            Ok(Installer.IsUpdaterCopy(ok), "the updater's own downloaded copy");
            Ok(!Installer.IsUpdaterCopy(Path.Combine(tmp, "GlucoWin-update-xyz", "GlucoWin.exe")), "a folder named differently");
            Ok(!Installer.IsUpdaterCopy(Path.Combine(tmp, "GlucoWin-update-" + Guid.NewGuid().ToString("N"), "sub", "GlucoWin.exe")), "a deeper folder");
            Ok(!Installer.IsUpdaterCopy(Path.Combine(@"C:\Users\Public\Downloads", "GlucoWin-update-" + Guid.NewGuid().ToString("N"), "GlucoWin.exe")), "outside the temp folder");
            Ok(!Installer.IsUpdaterCopy(Path.Combine(tmp, "GlucoWin-update-" + Guid.NewGuid().ToString("N"), "Other.exe")), "another program name");
        }

        static void Test_H4_F04_StagedInstall()
        {
            string dir = Path.Combine(Path.GetTempPath(), "GlucoWin-h4stage-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(dir);
            try
            {
                string src = Path.Combine(dir, "new.bin"), dest = Path.Combine(dir, "GlucoWin.exe");
                File.WriteAllBytes(src, Encoding.ASCII.GetBytes("version two"));
                Installer.Stage(src, dest);
                Eq("version two", File.ReadAllText(dest), "first install copied");
                File.WriteAllBytes(src, Encoding.ASCII.GetBytes("version three, longer"));
                Installer.Stage(src, dest);
                Eq("version three, longer", File.ReadAllText(dest), "an update replaces the program whole");
                Eq(2, Directory.GetFiles(dir).Length, "no staging or old copy left behind");
            }
            finally { try { Directory.Delete(dir, true); } catch { } }
        }

        // ---------- F09: removing GlucoWin's data never follows a link out of the folder ----------

        static void Test_H4_F09_PurgeNeverFollowsLinks()
        {
            var dirProp = typeof(Paths).GetProperty("Dir", BindingFlags.Public | BindingFlags.Static);
            var linkProp = typeof(Paths).GetProperty("DirIsLink", BindingFlags.Public | BindingFlags.Static);
            string saved = Paths.Dir;
            bool savedLink = Paths.DirIsLink;
            string root = Path.Combine(Path.GetTempPath(), "GlucoWin-h4purge-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            string data = Path.Combine(root, "data"), outside = Path.Combine(root, "outside");
            Directory.CreateDirectory(Path.Combine(data, "fondos"));
            Directory.CreateDirectory(outside);
            File.WriteAllText(Path.Combine(data, "settings.json"), "{}");
            File.WriteAllText(Path.Combine(data, "history_h4p.dat.damaged-20261201-101010"), "x");
            File.WriteAllText(Path.Combine(data, "fondos", "x.png"), "x");
            File.WriteAllText(Path.Combine(outside, "keep.txt"), "must survive");
            bool linked = Junction(Path.Combine(data, "fondos", "link"), outside);
            try
            {
                dirProp.GetSetMethod(true).Invoke(null, new object[] { data });
                linkProp.GetSetMethod(true).Invoke(null, new object[] { true });
                Eq(1, Installer.PurgeData(), "a data folder that is itself a link is not emptied");
                Ok(File.Exists(Path.Combine(data, "settings.json")), "nothing deleted then");
                linkProp.GetSetMethod(true).Invoke(null, new object[] { false });
                FileStream other;
                Ok(Paths.LockData(0, out other) && other != null, "(another copy holds the data folder)");
                try { Eq(1, Installer.PurgeData(), "nothing is deleted while another copy of GlucoWin uses the folder"); }
                finally { other.Dispose(); }
                Ok(File.Exists(Path.Combine(data, "settings.json")), "everything is still there");
                Eq(0, Installer.PurgeData(), "GlucoWin's data is removed");
                Ok(!Directory.Exists(data), "and the folder too, when nothing else is in it");
                Ok(File.Exists(Path.Combine(outside, "keep.txt")), linked ? "a link inside it is removed, never what it points to" : "files elsewhere are untouched");
                if (!linked) Console.WriteLine("BLOCKED  junction could not be created (mklink /J)");

                Directory.CreateDirectory(data);
                File.WriteAllText(Path.Combine(data, "settings.json"), "{}");
                File.WriteAllText(Path.Combine(data, "log.txt"), "x");
                File.WriteAllText(Path.Combine(data, "my-own-notes.docx"), "someone else's file");
                Directory.CreateDirectory(Path.Combine(data, "Photos"));
                Eq(0, Installer.PurgeData(), "in a folder shared with other files (GLUCOWIN_DATA) ...");
                Ok(!File.Exists(Path.Combine(data, "settings.json")) && !File.Exists(Path.Combine(data, "log.txt")), "... GlucoWin's files are removed");
                Ok(File.Exists(Path.Combine(data, "my-own-notes.docx")) && Directory.Exists(Path.Combine(data, "Photos")), "... and nothing else is touched");
            }
            finally
            {
                dirProp.GetSetMethod(true).Invoke(null, new object[] { saved });
                linkProp.GetSetMethod(true).Invoke(null, new object[] { savedLink });
                try { Directory.Delete(root, true); } catch { }
            }
        }
    }
}
