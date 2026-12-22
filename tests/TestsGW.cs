using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace GlucoPC.Tests
{
    // v2.10.0 security handoff: GW-01 (protected acceptance record), GW-02 (honest history copies, safe export writer),
    // GW-05 (strict legal documents). Synthetic documents, records and readings only; nothing outside the test data
    // folder and temporary folders is touched.
    partial class Runner
    {
        // ---------- GW-01: the acceptance record is protected with the Windows account ----------

        static void Test_GW01_RecordIsProtectedOnDisk()
        {
            CleanLegal();
            var d = TermsDoc("1.0", "## 1. Protected\n");
            TermsRecord.Record(d, true, true);
            string disk = File.ReadAllText(LegalFile);
            Ok(disk.Contains("\"schemaVersion\": 2") && disk.Contains("\"protection\": \"dpapi-current-user\""), "the file is a schema 2, DPAPI-protected record");
            foreach (var plain in new[] { d.Sha256, "acceptedTerms", "explicit_in_app_acceptance", "agreementVersion", "acceptances" })
                Ok(disk.IndexOf(plain, StringComparison.Ordinal) < 0, "nothing of the record is readable on disk (" + plain.Substring(0, Math.Min(12, plain.Length)) + ")");
            List<TermsAcceptance> l;
            Eq(TermsRecord.State.Valid, TermsRecord.Load(out l), "it opens with this Windows account");
            Eq(1, l.Count, "one acceptance");
            Ok(Inner().Contains(d.Sha256), "inside, it names the exact text");
            Eq(TermsGate.Result.Accepted, TermsGate.Evaluate(d), "accepted");
            CleanLegal();
        }

        static void Test_GW01_TamperedRecordIsNeverAccepted()
        {
            CleanLegal();
            var d = TermsDoc("1.0", "## 1. Tamper\n");
            TermsRecord.Record(d, true, true);
            string good = File.ReadAllText(LegalFile);
            string payload = Regex.Match(good, "\"payload\": \"([^\"]+)\"").Groups[1].Value;
            Ok(payload.Length > 100, "the payload is found");
            string inner = Inner();
            Func<byte[], string> b64 = Convert.ToBase64String;
            char mid = payload[payload.Length / 2];
            var variants = new Dictionary<string, string>
            {
                { "one character changed", good.Replace(payload, payload.Substring(0, payload.Length / 2) + (mid == 'A' ? 'B' : 'A') + payload.Substring(payload.Length / 2 + 1)) },
                { "payload cut short", good.Replace(payload, payload.Substring(0, payload.Length - 8)) },
                { "payload not Base64", good.Replace(payload, "!!!!" + payload.Substring(4)) },
                { "payload length not a multiple of 4", good.Replace(payload, payload + "A") },
                { "empty payload", good.Replace(payload, "") },
                { "other protection", good.Replace("dpapi-current-user", "dpapi-local-machine") },
                { "other schema", good.Replace("\"schemaVersion\": 2", "\"schemaVersion\": 3") },
                { "duplicate payload key", good.Replace("\"payload\":", "\"payload\": \"AAAA\",\n  \"payload\":") },
                { "duplicate schema key", good.Replace("\"protection\":", "\"schemaVersion\": 2,\n  \"protection\":") },
                { "extra envelope field", good.Replace("\"payload\":", "\"note\": \"x\",\n  \"payload\":") },
                { "missing payload", "{\n  \"schemaVersion\": 2,\n  \"protection\": \"dpapi-current-user\"\n}\n" },
                { "protected for another purpose", good.Replace(payload, b64(ProtectedData.Protect(Encoding.UTF8.GetBytes(inner), Encoding.UTF8.GetBytes("GlucoWin/something-else/v2"), DataProtectionScope.CurrentUser))) },
                { "protected without the purpose", good.Replace(payload, b64(ProtectedData.Protect(Encoding.UTF8.GetBytes(inner), null, DataProtectionScope.CurrentUser))) },
                { "the history key's purpose", good.Replace(payload, b64(ProtectedData.Protect(Encoding.UTF8.GetBytes(inner), Encoding.UTF8.GetBytes("GlucoWin-history-v1"), DataProtectionScope.CurrentUser))) },
                { "the acceptance receipt", TermsRecord.Receipt(TermsRecord.For(d)) },
                { "plain text of the record", inner },
            };
            foreach (var kv in variants)
            {
                Ok(kv.Value != good, "the variant (" + kv.Key + ") changes the file");
                File.WriteAllText(LegalFile, kv.Value, new UTF8Encoding(false));
                var r = TermsGate.Evaluate(d);
                Ok(r != TermsGate.Result.Accepted, "a tampered record (" + kv.Key + ") is never accepted (got " + r + ")");
                if (kv.Key != "plain text of the record") Eq(TermsGate.Result.RecordUnreadable, r, "it is unreadable (" + kv.Key + ")");
            }
            // too large to be a GlucoWin record: refused before it is decoded
            File.WriteAllText(LegalFile, good.Replace("\"payload\":", "\"pad\": \"" + new string('A', 300 * 1024) + "\",\n  \"payload\":"), new UTF8Encoding(false));
            Eq(TermsGate.Result.RecordUnreadable, TermsGate.Evaluate(d), "an oversized record is unreadable");
            // not UTF-8
            var bytes = new List<byte> { 0xFF, 0xFE }; bytes.AddRange(Encoding.UTF8.GetBytes(good));
            File.WriteAllBytes(LegalFile, bytes.ToArray());
            Eq(TermsGate.Result.RecordUnreadable, TermsGate.Evaluate(d), "a record that is not UTF-8 is unreadable");
            // a protected list with more events than GlucoWin keeps
            List<TermsAcceptance> one; File.WriteAllText(LegalFile, good, new UTF8Encoding(false)); TermsRecord.Load(out one);
            var many = Enumerable.Repeat(one[0], TermsRecord.MaxEvents + 1).ToList();
            WriteInner(TermsRecord.Serialize(many));
            Eq(TermsGate.Result.RecordUnreadable, TermsGate.Evaluate(d), "too many events: unreadable");
            // the log names no crypto details
            string log = File.ReadAllText(Path.Combine(Paths.Dir, "log.txt"));
            Ok(!log.Contains(payload.Substring(0, 24)) && !log.Contains(d.Sha256), "the log holds no part of the record");
            CleanLegal();
        }

        static void Test_GW01_LegacyRecordNeedsFreshAcceptance()
        {
            CleanLegal();
            var d = TermsDoc("1.0", "## 1. Legacy\n");
            TermsRecord.Record(d, true, true);
            List<TermsAcceptance> l; TermsRecord.Load(out l);
            CleanLegal();
            // the unprotected 2.10.0 record, matching these Terms exactly
            string legacy = TermsRecord.Serialize(l, 1);
            File.WriteAllText(LegalFile, legacy, new UTF8Encoding(false));
            byte[] legacyBytes = File.ReadAllBytes(LegalFile);
            List<TermsAcceptance> ll;
            Eq(TermsRecord.State.Legacy, TermsRecord.Load(out ll), "a 2.10.0 record is recognised as the earlier format");
            Eq(TermsGate.Result.LegacyRecord, TermsGate.Evaluate(d), "it never accepts, even when it matches the Terms");
            Ok(TermsRecord.For(d) == null, "and it gives no current acceptance");
            // the gate shows the explanation
            string text = null;
            Legal.SetForTest(d, PrivacyDoc());
            TermsGate.ShowHook = dlg => { text = string.Join("\n", Descendants(dlg).Select(c => c.Text)); return false; };
            Ok(!TermsGate.Run(DialogSettings(), false), "not accepted: GlucoWin does not run");
            Ok(text != null && text.Contains(I18n.T("GlucoWin ahora protege el registro de tu aceptación con tu cuenta de Windows. Revisa y acepta los Términos de nuevo en este PC. Tu historial de glucosa y tu configuración no cambian.")),
                "the dialog says why the Terms are asked again");
            Eq(legacyBytes.Length, File.ReadAllBytes(LegalFile).Length, "declining changes nothing");
            // accepting again: the earlier file is archived as it was; the new record is protected and holds only the new event
            TermsRecord.Record(d, true, true);
            string arch = Path.Combine(Paths.Dir, TermsRecord.LegacyArchiveName);
            Ok(File.Exists(arch) && File.ReadAllBytes(arch).SequenceEqual(legacyBytes), "the 2.10.0 record is kept once, byte for byte");
            Ok(File.ReadAllText(LegalFile).Contains("dpapi-current-user"), "the new record is protected");
            Eq(1, Events(), "nothing was carried over from the unprotected record");
            Eq(TermsGate.Result.Accepted, TermsGate.Evaluate(d), "accepted on this PC now");
            TermsRecord.Record(d, true, true);
            Ok(File.ReadAllBytes(arch).SequenceEqual(legacyBytes), "a later acceptance leaves the archive alone");
            // deleting removes the archive too
            TermsRecord.Delete();
            Ok(!File.Exists(LegalFile) && !File.Exists(arch), "deleting removes the record and its archive");
            // a 2.10.0 record that was not even valid then is unreadable
            File.WriteAllText(LegalFile, legacy.Replace("\"acceptedTerms\": true", "\"acceptedTerms\": false"), new UTF8Encoding(false));
            Eq(TermsGate.Result.RecordUnreadable, TermsGate.Evaluate(d), "an invalid earlier record is unreadable");
            CleanLegal();
        }

        static void Test_GW01_RecordsSetAsideAreBounded()
        {
            CleanLegal();
            var d = TermsDoc("1.0", "## 1. Aside\n");
            for (int i = 0; i < 12; i++)
            {
                File.WriteAllText(LegalFile, "damaged " + i, new UTF8Encoding(false));
                TermsRecord.Record(d, true, true);
            }
            var aside = Directory.GetFiles(Paths.Dir, "legal-agreements.unreadable-*.json").OrderBy(x => x, StringComparer.Ordinal).ToList();
            Eq(TermsRecord.MaxAside, aside.Count, "at most MaxAside unreadable records are kept");
            Eq("damaged 11", aside.Count > 0 ? File.ReadAllText(aside[aside.Count - 1]) : null, "the newest is kept (even when the clock repeats)");
            Eq("damaged 9", aside.Count > 0 ? File.ReadAllText(aside[0]) : null, "the oldest kept is the third newest");
            TermsRecord.Delete();
            Eq(0, Directory.GetFiles(Paths.Dir, "legal-agreements*").Length, "deleting removes the records set aside");
            CleanLegal();
        }

        static void Test_GW01_StatusAndDateMustMatch()
        {
            CleanLegal();
            var draft = TermsDoc("1.0", "## 1. Same bytes\n");
            TermsRecord.Record(draft, true, true);
            var approved = TermsDoc("1.0", "## 1. Same bytes\n", true);
            Eq(draft.Sha256, approved.Sha256, "same text");
            Eq(TermsGate.Result.Reacceptance, TermsGate.Evaluate(approved), "accepting a draft does not accept the approved version of the same text");
            TermsRecord.Record(approved, true, true);
            Eq(TermsGate.Result.Accepted, TermsGate.Evaluate(approved), "the approved version, once accepted");
            var otherDate = TermsDoc("1.0", "## 1. Same bytes\n", true); otherDate.EffectiveDate = "2027-02-01"; otherDate.Verify();
            Eq(TermsGate.Result.Reacceptance, TermsGate.Evaluate(otherDate), "another effective date is another agreement");
            Ok(!TermsRecord.ValidDate("2026-02-30", true) && !TermsRecord.ValidDate("2026-2-3", true) && !TermsRecord.ValidDate("", true), "only real calendar dates");
            Ok(TermsRecord.ValidDate("2026-12-21", true) && TermsRecord.ValidDate("", false), "a draft may have none");
            CleanLegal();
        }

        static void Test_GW01_ProtectionFailureSavesNothing()
        {
            // the dialog's message for a Windows protection failure exists in every language
            foreach (var lang in new[] { "en", "de", "fr", "it", "pt", "nl", "pl", "ru", "tr", "ja", "zh", "fil" })
                Ok(Regex.IsMatch(File.ReadAllText(@"lang\" + lang + ".txt"), "(?m)^698\\|"), "the protection-failure message is translated (" + lang + ")");
            string src = File.ReadAllText(@"src\TermsDialog.cs");
            Ok(src.IndexOf("catch (System.Security.Cryptography.CryptographicException)", StringComparison.Ordinal) > 0, "the dialog handles a protection failure on its own");
            string legal = File.ReadAllText(@"src\Legal.cs");
            Ok(!Regex.IsMatch(legal, @"WriteAtomic\(f, [^)]*Serialize"), "the record is never written unprotected");
        }

        // ---------- GW-05: the built-in documents ----------

        static void Test_GW05_PrivacyPolicyMustVerifyToo()
        {
            CleanLegal();
            var d = TermsDoc("1.0", "## 1. Terms\n");
            Eq(TermsGate.Result.FirstAcceptance, TermsGate.Evaluate(d, PrivacyDoc()), "both verify: acceptance asked");
            var bad = PrivacyDoc(); bad.Bytes = Encoding.UTF8.GetBytes("## 1. Changed privacy\n"); bad.Verify();
            Eq(TermsGate.Result.DocumentInvalid, TermsGate.Evaluate(d, bad), "a damaged Privacy Policy blocks acceptance");
            Eq(TermsGate.Result.DocumentInvalid, TermsGate.Evaluate(d, d), "a Terms document is not a Privacy Policy");
            Eq(TermsGate.Result.DocumentInvalid, TermsGate.Evaluate(d, PrivacyDoc(true)), "an approved Policy with draft Terms is not a matching pair");
            Eq(TermsGate.Result.DocumentInvalid, TermsGate.Evaluate(PrivacyDoc(), PrivacyDoc()), "a Privacy Policy is not Terms");
            CleanLegal();
        }

        static void Test_GW05_DamagedDocumentsStillAllowAHistoryCopy()
        {
            CleanHistory();
            CleanLegal();
            bool enc = DataStore.Encrypt;
            string outFile = Outside("copy.csv");
            try
            {
                DataStore.Encrypt = false;
                var main = new DataStore { FileName = "history.csv" }; main.Merge(Synth(12)); main.Save(); main.Closed = true;
                var t = TermsDoc("1.0", "## 1. One\n"); t.Bytes = Encoding.UTF8.GetBytes("## 1. Changed\n"); t.Verify();
                Legal.SetForTest(t, PrivacyDoc());
                bool shown = false, asked = false; string msg = null;
                TermsGate.ShowHook = dlg => { shown = true; return true; };
                TermsGate.MessageHook = m => msg = m;
                TermsGate.AskHook = q => { asked = true; return true; };
                HistoryExport.PickHook = n => outFile;
                Ok(!TermsGate.Run(DialogSettings(), false), "damaged documents: GlucoWin does not run");
                Ok(!shown, "nothing is offered for acceptance");
                Ok(msg != null, "the user is told the copy is damaged");
                Ok(asked, "a copy of the history is offered");
                Ok(File.Exists(outFile) && HistoryBackup.Parse(File.ReadAllText(outFile)).Rows.Count == 12, "the copy holds the history");
                // declined: nothing saved
                File.Delete(outFile);
                TermsGate.AskHook = q => false;
                TermsGate.Run(DialogSettings(), false);
                Ok(!File.Exists(outFile), "declining the copy saves nothing");
            }
            finally
            {
                DataStore.Encrypt = enc; DataStore.ResetRun();
                CleanHistory();
                try { Directory.Delete(Path.GetDirectoryName(outFile), true); } catch { }
                CleanLegal();
            }
        }

        static byte[] Manifest(params string[] entries)
        {
            return Encoding.UTF8.GetBytes("{ \"schemaVersion\": 1, \"documents\": [" + string.Join(",", entries) + "] }");
        }

        static string Entry(string kind, string version, string status, string date, string sha, bool current = true)
        {
            return "{ \"kind\": \"" + kind + "\", \"version\": \"" + version + "\", \"language\": \"en\", \"status\": \"" + status + "\", \"effectiveDate\": \""
                + date + "\", \"current\": " + (current ? "true" : "false") + ", \"sha256\": \"" + sha + "\" }";
        }

        static void Test_GW05_ManifestIsReadStrictly()
        {
            var tb = Encoding.UTF8.GetBytes("## 1. T\n"); var pb = Encoding.UTF8.GetBytes("## 1. P\n");
            string th = LegalDoc.Hash(tb), ph = LegalDoc.Hash(pb);
            var res = new Dictionary<string, byte[]> { { "GlucoPC.legal.terms.1.0.en.md", tb }, { "GlucoPC.legal.privacy.1.0.en.md", pb } };
            Func<string, byte[]> get = n => res.ContainsKey(n) ? res[n] : null;
            LegalDoc t, p;
            string T = Entry("terms", "1.0", "approved", "2026-12-21", th), P = Entry("privacy", "1.0", "approved", "2026-12-21", ph);
            Legal.Parse(Manifest(T, P), get, out t, out p);
            Ok(t.Valid && p.Valid, "a well-formed manifest gives both documents");
            Legal.Parse(Manifest(T, P, Entry("terms", "0.9", "approved", "2026-01-01", th, false)), get, out t, out p);
            Ok(t.Valid && p.Valid, "earlier versions that are not current are fine");

            var broken = new Dictionary<string, byte[]>
            {
                { "two current Terms", Manifest(T, P, Entry("terms", "1.0", "approved", "2026-12-21", th)) },
                { "two current Privacy Policies", Manifest(T, P, P) },
                { "unknown kind", Manifest(T, P, Entry("eula", "1.0", "approved", "2026-12-21", th)) },
                { "other schema", Encoding.UTF8.GetBytes("{ \"schemaVersion\": 2, \"documents\": [" + T + "," + P + "] }") },
                { "no documents", Encoding.UTF8.GetBytes("{ \"schemaVersion\": 1 }") },
                { "current not a flag", Manifest(T.Replace("\"current\": true", "\"current\": \"true\""), P) },
                { "not UTF-8", new byte[] { 0x7B, 0xFF, 0x7D } },
                { "not JSON", Encoding.UTF8.GetBytes("nonsense") },
            };
            foreach (var kv in broken)
            {
                Legal.Parse(kv.Value, get, out t, out p);
                Ok(!t.Valid && !p.Valid && t.Problem == "manifest" && p.Problem == "manifest", "a broken manifest (" + kv.Key + ") makes both documents invalid");
            }
            Legal.Parse(null, get, out t, out p);
            Ok(!t.Valid && !p.Valid, "no manifest: no documents");

            var bad = new Dictionary<string, string>
            {
                { "impossible effective date", Entry("terms", "1.0", "approved", "2026-02-30", th) },
                { "approved without a date", Entry("terms", "1.0", "approved", "", th) },
                { "unknown status", Entry("terms", "1.0", "final", "2026-12-21", th) },
                { "path in the version", Entry("terms", "../1.0", "approved", "2026-12-21", th) },
                { "wrong hash", Entry("terms", "1.0", "approved", "2026-12-21", ph) },
            };
            foreach (var kv in bad)
            {
                Legal.Parse(Manifest(kv.Value, P), get, out t, out p);
                Ok(!t.Valid, "a bad entry (" + kv.Key + ") is not valid");
            }
            // a document that is not UTF-8 even though its hash matches
            var nb = new byte[] { 0x23, 0x20, 0xFF, 0x0A };
            res["GlucoPC.legal.terms.1.0.en.md"] = nb;
            Legal.Parse(Manifest(Entry("terms", "1.0", "approved", "2026-12-21", LegalDoc.Hash(nb)), P), get, out t, out p);
            Eq("format", t.Problem, "a document that is not UTF-8 is refused");
            // the real manifest still passes
            Legal.Reset();
            Ok(Legal.Terms.Valid && Legal.Privacy.Valid, "the built-in documents still verify");
        }

        static void Test_GW05_ReleaseCheckPinsApprovedHashes()
        {
            string s = File.ReadAllText(@"tools\check-legal.ps1");
            Ok(s.Contains("789aba180854a0ab263f4fc14266b1555fdd39c3d5e1b98ff33eeb6b49347e17"), "the release check pins Terms 1.0");
            Ok(s.Contains("01f962d5675c3e44779f37cb26933f151525dddcc03f9f935cdecfe1c87e8c5a"), "the release check pins the Privacy Policy 1.0");
            Eq("789aba180854a0ab263f4fc14266b1555fdd39c3d5e1b98ff33eeb6b49347e17", LegalDoc.Hash(File.ReadAllBytes(@"legal\terms\v1.0\en.md")), "the approved Terms text is unchanged");
            Eq("01f962d5675c3e44779f37cb26933f151525dddcc03f9f935cdecfe1c87e8c5a", LegalDoc.Hash(File.ReadAllBytes(@"legal\privacy\v1.0\en.md")), "the approved Privacy Policy 1.0 text is unchanged");
            Ok(s.Contains("23f28b6dff07554f6f47ee8b177e1b721c4dd00eea831be66ffb41d3119a4cb5"), "the release check pins the Privacy Policy 1.1");
            Eq("23f28b6dff07554f6f47ee8b177e1b721c4dd00eea831be66ffb41d3119a4cb5", LegalDoc.Hash(File.ReadAllBytes(@"legal\privacy\v1.1\en.md")), "the approved Privacy Policy 1.1 text is unchanged");
            Ok(s.Contains("184019b00dde2cac09ded99897bc94b403c049ea9dc6ce75eaa318240e68fe2b"), "the release check pins the Privacy Policy 1.2");
            Eq("184019b00dde2cac09ded99897bc94b403c049ea9dc6ce75eaa318240e68fe2b", LegalDoc.Hash(File.ReadAllBytes(@"legal\privacy\v1.2\en.md")), "the approved Privacy Policy 1.2 text is unchanged");
            Ok(s.Contains("d76767c6ee35c17a99bc8d5b89db617c92703f3202e447170f0bf943e0c6a832"), "the release check pins the Privacy Policy 1.3");
            Eq("d76767c6ee35c17a99bc8d5b89db617c92703f3202e447170f0bf943e0c6a832", LegalDoc.Hash(File.ReadAllBytes(@"legal\privacy\v1.3\en.md")), "the approved Privacy Policy 1.3 text is unchanged");
            Eq("1.3", Legal.Privacy.Version, "the app shows the Privacy Policy 1.3");
        }

        // ---------- GW-02: copies of the history say when they are incomplete ----------

        /// <summary>The same encrypted block with one character changed (always a different character).</summary>
        static string Corrupt(string line)
        {
            int i = line.Length / 2;
            return line.Substring(0, i) + (line[i] == 'A' ? 'B' : 'A') + line.Substring(i + 1);
        }

        /// <summary>Removes history files left by a test; never the history key (history.key), which other tests rely on.</summary>
        static void CleanHistory()
        {
            foreach (var f in Directory.GetFiles(Paths.Dir, "history*").Where(x => !Path.GetFileName(x).Equals("history.key", StringComparison.OrdinalIgnoreCase))) File.Delete(f);
            DataStore.ResetRun();
        }

        class ExportRun { public string Picked; public bool Asked; public string Message; public bool Saved; }

        static ExportRun RunExport(AppSettings s, string target, bool acceptPartial)
        {
            var r = new ExportRun();
            HistoryExport.PickHook = n => { r.Picked = n; return target; };
            HistoryExport.AskHook = q => { r.Asked = true; return acceptPartial; };
            HistoryExport.MessageHook = m => r.Message = m;
            r.Saved = HistoryExport.Run(null, s);
            return r;
        }

        static Dictionary<string, string> DataHashes()
        {
            return Directory.GetFiles(Paths.Dir).Where(f => !Path.GetFileName(f).StartsWith("log", StringComparison.OrdinalIgnoreCase))
                .ToDictionary(f => f, f => LegalDoc.Hash(File.ReadAllBytes(f)));
        }

        static void Test_GW02_CompleteHistoryCopy()
        {
            CleanHistory();
            CleanLegal();
            bool enc = DataStore.Encrypt;
            string target = Outside("full.csv");
            try
            {
                // the same readings in both of the main person's files (an older version wrote both): not damage
                DataStore.Encrypt = true;
                var ten = Synth(10);
                var encd = new DataStore { FileName = "history.csv" }; encd.Merge(ten); encd.Save(); encd.Closed = true;
                // the plain copy an older version left next to it (saving converts and removes it, so it is written here)
                File.WriteAllText(Path.Combine(Paths.Dir, "history.csv"), string.Join("\n", ten.Select(v => v.Time + ";" + v.Mgdl)) + "\n");
                var s = new AppSettings();
                var r = HistoryReader.ReadAll(s);
                Ok(File.Exists(Path.Combine(Paths.Dir, "history.dat")) && File.Exists(Path.Combine(Paths.Dir, "history.csv")), "both files exist");
                Eq(10, r.Count, "each reading once");
                Ok(r.Complete, "readings in both files are not damage");
                Ok(r.Duplicates >= 10, "the duplicates are counted (" + r.Duplicates + ")");
                var before = DataHashes();
                var run = RunExport(s, target, false);
                Ok(run.Saved && !run.Asked, "a complete copy is saved without a warning");
                Ok(run.Picked != null && !run.Picked.Contains("-partial"), "it is not named partial");
                Ok(run.Message != null && run.Message.Contains(I18n.T("Copia guardada: {0} lecturas.", 10)), "it says how many readings were saved");
                Ok(File.ReadAllBytes(target).Take(3).SequenceEqual(new byte[] { 0xEF, 0xBB, 0xBF }), "the file keeps its UTF-8 marker");
                Eq(10, HistoryBackup.Parse(File.ReadAllText(target)).Rows.Count, "every reading is in the copy");
                var after = DataHashes();
                Ok(before.Count == after.Count && before.All(kv => after.ContainsKey(kv.Key) && after[kv.Key] == kv.Value), "no history file was changed");
            }
            finally
            {
                DataStore.Encrypt = enc; DataStore.ResetRun();
                CleanHistory();
                try { Directory.Delete(Path.GetDirectoryName(target), true); } catch { }
                CleanLegal();
            }
        }

        static void Test_GW02_PartialHistoryIsNeverCalledComplete()
        {
            CleanHistory();
            CleanLegal();
            bool enc = DataStore.Encrypt;
            string target = Outside("partial.csv");
            try
            {
                DataStore.Encrypt = true;
                var s = new AppSettings();
                var good = new DataStore { FileName = "history.csv" }; good.Merge(Synth(20)); good.Save(); good.Closed = true;
                // a followed person whose encrypted file has a damaged block
                var pc = new PersonConfig(); s.People.Add(pc);
                var other = new DataStore { FileName = pc.HistoryFile }; other.Merge(Synth(8, 100)); other.Save(); other.Closed = true;
                string dat = Path.Combine(Paths.Dir, Path.ChangeExtension(pc.HistoryFile, ".dat"));
                var lines = File.ReadAllLines(dat).ToList();
                Ok(lines.Count >= 2, "the encrypted file has a data block");
                lines.Add(Corrupt(lines[1]));
                File.WriteAllLines(dat, lines);
                // a followed person with a plain file that has a header, a bad row and an impossible value
                var pp = new PersonConfig(); s.People.Add(pp);
                long t0 = Synth(1, 300)[0].Time;
                File.WriteAllText(Path.Combine(Paths.Dir, pp.HistoryFile), "time;mgdl\n" + t0 + ";120\nnot a reading\n" + (t0 + 300000) + ";5000\n" + (t0 + 600000) + ";130\n");
                // a followed person whose file cannot be read at all
                var pb = new PersonConfig(); s.People.Add(pb);
                File.WriteAllText(Path.Combine(Paths.Dir, Path.ChangeExtension(pb.HistoryFile, ".dat")), "not a GlucoWin file\n");

                var r = HistoryReader.ReadAll(s);
                Ok(!r.Complete, "the copy is not complete");
                Eq(1, r.Unreadable, "the unreadable file is counted");
                Eq(1, r.DamagedLines, "the damaged block is counted");
                Eq(2, r.MalformedRows, "the bad row and the impossible value are counted, the header is not");
                Eq(30, r.Count, "every reading that could be read is kept (20 + 8 + 2)");
                string missing = HistoryExport.Missing(r);
                Ok(missing.Contains("1") && missing.Split(',').Length == 3, "the warning names what is missing (" + missing + ")");

                var before = DataHashes();
                var no = RunExport(s, target, false);
                Ok(no.Asked && !no.Saved && no.Picked == null && !File.Exists(target), "declining the warning saves nothing");
                var yes = RunExport(s, target, true);
                Ok(yes.Saved && yes.Picked != null && yes.Picked.EndsWith("-partial.csv"), "a partial copy is named -partial");
                Ok(yes.Message != null && yes.Message.Contains(I18n.T("Copia PARCIAL guardada: {0} lecturas. Faltan las partes del historial que no se pudieron leer.", 30)), "it is reported as PARTIAL");
                Ok(yes.Message != null && !yes.Message.Contains(I18n.T("Copia guardada: {0} lecturas.", 30)), "it is never reported as a full copy");
                Eq(30, HistoryBackup.Parse(File.ReadAllText(target)).Rows.Count, "the partial copy holds what could be read");
                var after = DataHashes();
                Ok(before.Count == after.Count && before.All(kv => after.ContainsKey(kv.Key) && after[kv.Key] == kv.Value), "no history file was changed, repaired or removed");
            }
            finally
            {
                DataStore.Encrypt = enc; DataStore.ResetRun();
                CleanHistory();
                try { Directory.Delete(Path.GetDirectoryName(target), true); } catch { }
                CleanLegal();
            }
        }

        static void Test_GW02_NothingReadableMeansNoCopy()
        {
            CleanHistory();
            CleanLegal();
            string target = Outside("none.csv");
            try
            {
                var s = new AppSettings();
                var none = RunExport(s, target, true);
                Ok(!none.Saved && none.Picked == null && none.Message == I18n.T("No hay lecturas para exportar."), "no history: nothing to export");
                File.WriteAllText(Path.Combine(Paths.Dir, "history.dat"), "not a GlucoWin file\n");
                var bad = RunExport(s, target, true);
                Ok(!bad.Saved && bad.Picked == null && !File.Exists(target), "only unreadable history: no copy is saved");
                Eq(I18n.T("No se pudo leer ninguna lectura del historial en este PC, así que no se ha guardado ninguna copia. Los archivos del historial no se han modificado."), bad.Message, "the user is told nothing could be read");
                Eq("not a GlucoWin file\n", File.ReadAllText(Path.Combine(Paths.Dir, "history.dat")), "the file is left as it was");
            }
            finally
            {
                CleanHistory();
                try { Directory.Delete(Path.GetDirectoryName(target), true); } catch { }
                CleanLegal();
            }
        }

        static void Test_GW02_PlainRowsAreCountedNotGuessed()
        {
            var l = new List<GlucoseValue>();
            Eq(0, DataStore.ParsePlainCounted("time;mgdl\r\n1700000000000;100\r\n\r\n", l), "a header line is not damage");
            Eq(1, l.Count, "the reading is read");
            l.Clear();
            Eq(2, DataStore.ParsePlainCounted("1700000000000;100\nheader-looking line later\n1700000300000;x\n", l), "anything else that is not a reading counts");
            Eq(1, l.Count, "only real readings are kept");
        }

        static void Test_GW02_StoreSaysWhenHistoryIsIncomplete()
        {
            CleanHistory();
            bool enc = DataStore.Encrypt;
            try
            {
                DataStore.Encrypt = true;
                var a = Store("gw02a"); a.Merge(Synth(6)); a.Save(); a.Closed = true;
                string dat = Path.Combine(Paths.Dir, "history_gw02a.dat");
                var lines = File.ReadAllLines(dat).ToList();
                lines.Add(Corrupt(lines[1]));
                File.WriteAllLines(dat, lines);
                DataStore.ResetRun();
                var b = LoadNew("gw02a");
                Eq(1, b.DamagedAtLoad, "the store knows a damaged block was skipped");
                b.Closed = true;
                File.WriteAllText(Path.Combine(Paths.Dir, "history_gw02b.dat"), "not a GlucoWin file\n");
                DataStore.ResetRun();
                var c = LoadNew("gw02b");
                Ok(c.FilesUnread, "the store knows a file could not be read");
                c.Closed = true;
                var d = LoadNew("gw02c");
                Ok(!d.FilesUnread && d.DamagedAtLoad == 0, "a store without problems says so");
                d.Closed = true;
                string pages = File.ReadAllText(@"src\Pages.cs");
                Ok(Regex.IsMatch(pages, @"FilesUnread \|\| x\.Item3\.DeletionBlocked\)") && pages.Contains("DamagedAtLoad") && pages.Contains("-partial"), "the full backup warns about an incomplete history");
            }
            finally
            {
                DataStore.Encrypt = enc; DataStore.ResetRun();
                foreach (var f in Directory.GetFiles(Paths.Dir, "history_gw02*")) File.Delete(f);
            }
        }

        // ---------- GW-02: the safe export writer ----------

        static void Test_GW02_SafeExportWritesAndReplacesSafely()
        {
            string f = Outside("export.csv");
            string dir = Path.GetDirectoryName(f);
            try
            {
                SafeExport.WriteText(f, "a;b\r\n1;2\r\n");
                Ok(File.ReadAllBytes(f).SequenceEqual(new byte[] { 0xEF, 0xBB, 0xBF }.Concat(Encoding.UTF8.GetBytes("a;b\r\n1;2\r\n"))), "written exactly, with the UTF-8 marker");
                SafeExport.Write(f, new byte[] { 1, 2, 3 });
                Eq("1,2,3", string.Join(",", File.ReadAllBytes(f)), "an earlier file is replaced");
                Eq(1, Directory.GetFiles(dir).Length, "no temporary file is left");
                // a failed replace leaves the earlier file as it was
                File.SetAttributes(f, FileAttributes.ReadOnly);
                Exception err = null;
                try { SafeExport.Write(f, new byte[] { 9, 9 }); } catch (Exception ex) { err = ex; }
                File.SetAttributes(f, FileAttributes.Normal);
                Ok(err != null && !(err is ExportRefusedException), "a file that cannot be replaced fails (" + (err == null ? "no error" : err.GetType().Name) + ")");
                Eq("1,2,3", string.Join(",", File.ReadAllBytes(f)), "and the earlier file is unchanged");
                Eq(1, Directory.GetFiles(dir).Length, "no temporary file is left after a failure");
                // a folder inside the user's own files with a name like the data folder is fine
                string near = Path.Combine(dir, "GlucoWin-exports");
                Directory.CreateDirectory(near);
                SafeExport.Write(Path.Combine(near, "x.csv"), new byte[] { 7 });
                Ok(File.Exists(Path.Combine(near, "x.csv")), "a normal folder named like GlucoWin is allowed");
            }
            finally { try { File.SetAttributes(f, FileAttributes.Normal); Directory.Delete(dir, true); } catch { } }
        }

        static void Test_GW02_SafeExportRefusesUnsafePlaces()
        {
            string data = Paths.Dir;
            var before = DataHashes();
            Action<string, string, bool> refused = (target, why, own) =>
            {
                ExportRefusedException e = null;
                try { SafeExport.Write(target, new byte[] { 1 }); } catch (ExportRefusedException ex) { e = ex; } catch (Exception ex) { Fail("refused for the wrong reason (" + why + "): " + ex.GetType().Name); return; }
                Ok(e != null, "refused: " + why);
                if (e != null) Eq(own, e.OwnFolder, "the right message for: " + why);
            };
            refused(Path.Combine(data, "export.csv"), "the data folder", true);
            refused(Path.Combine(data, "history.csv"), "a history file", true);
            refused(Path.Combine(data, TermsRecord.FileName), "the acceptance record", true);
            refused(Path.Combine(data, "settings.json"), "the settings file", true);
            refused(Path.Combine(Path.Combine(data, ".."), Path.GetFileName(data), "export.csv"), "the data folder through ..", true);
            refused(data.ToUpperInvariant() + @"\export.csv", "the data folder in other letter case", true);
            Directory.CreateDirectory(Path.Combine(data, "sub"));
            refused(Path.Combine(data, "sub", "export.csv"), "a folder inside the data folder", true);
            Directory.Delete(Path.Combine(data, "sub"), true);
            refused(typeof(Runner).Assembly.Location, "the running program", true);

            string f = Outside("x.csv");
            string dir = Path.GetDirectoryName(f);
            try
            {
                refused(f + ":hidden", "an alternate data stream", false);
                refused(Path.Combine(dir, "CON.csv"), "a reserved device name", false);
                refused(Path.Combine(dir, "nul"), "NUL", false);
                refused(Path.Combine(dir, "COM1.txt"), "COM1", false);
                refused(f + ".", "a trailing dot", false);
                refused(f + " ", "a trailing space", false);
                refused(@"\\.\" + f, "a device path", false);
                refused(@"\\?\" + f, "a raw Windows path", false);
                refused(Path.Combine(dir, "missing", "x.csv"), "a folder that does not exist", false);
                refused(dir, "a folder instead of a file", false);
                refused("", "an empty name", false);

                // a junction to the data folder, and to a harmless folder: never written through
                string j1 = Path.Combine(dir, "to-data"), j2 = Path.Combine(dir, "to-other");
                string other = Path.Combine(dir, "real");
                Directory.CreateDirectory(other);
                if (Junction(j1, data) && Junction(j2, other))
                {
                    refused(Path.Combine(j1, "export.csv"), "a junction to the data folder", false);
                    refused(Path.Combine(j2, "export.csv"), "a junction to another folder", false);
                    Eq(0, Directory.GetFiles(other).Length, "nothing was written through the junction");
                    Directory.Delete(j1); Directory.Delete(j2);
                }
                else Console.WriteLine("BLOCKED  junction could not be created (mklink /J)");

                // a file with a second name (hard link): replacing it would change the other name too
                string orig = Path.Combine(other, "orig.csv"), alias = Path.Combine(dir, "alias.csv");
                File.WriteAllText(orig, "keep");
                if (CreateHardLink(alias, orig, IntPtr.Zero))
                {
                    refused(alias, "a hard-linked file", false);
                    Eq("keep", File.ReadAllText(orig), "the linked file is unchanged");
                }
                else Console.WriteLine("BLOCKED  hard link could not be created");
            }
            finally { try { Directory.Delete(dir, true); } catch { } }
            var after = DataHashes();
            Ok(before.Count == after.Count && before.All(kv => after.ContainsKey(kv.Key) && after[kv.Key] == kv.Value), "nothing in the data folder was created or changed");
            Ok(SafeExport.Inside(@"C:\Data", @"C:\Data") && SafeExport.Inside(@"c:\data\x", @"C:\Data") && !SafeExport.Inside(@"C:\Data-other\x", @"C:\Data"), "folders are compared by whole names");
        }

        static void Test_GW02_EveryExportUsesTheSafeWriter()
        {
            foreach (var file in Directory.GetFiles("src", "*.cs"))
            {
                string s = File.ReadAllText(file);
                Ok(!Regex.IsMatch(s, @"File\.(WriteAllText|WriteAllBytes)\(dlg\.FileName") && !Regex.IsMatch(s, @"File\.Copy\([^,]+,\s*dlg\.FileName"),
                    "no export writes straight to the chosen file (" + Path.GetFileName(file) + ")");
            }
            Ok(File.ReadAllText(@"src\Pages.cs").Split(new[] { "SafeExport.Write" }, StringSplitOptions.None).Length - 1 >= 3, "backup, receipt and settings exports use the safe writer");
            Ok(File.ReadAllText(@"src\MainForm.cs").Contains("SafeExport.WriteText"), "the History CSV export uses the safe writer");
            Ok(File.ReadAllText(@"src\Reports.cs").Contains("SafeExport.WriteText"), "the report CSV export uses the safe writer");
            Ok(File.ReadAllText(@"src\Legal.cs").Contains("SafeExport.WriteText"), "the copy without accepting the Terms uses the safe writer");
            foreach (var file in new[] { @"src\MainForm.cs", @"src\Reports.cs" })
                Ok(!Regex.IsMatch(File.ReadAllText(file), @"Log\.E\(""Export[^""]*"" \+ ex\.Message"), "export errors are logged without their text, which can hold a path (" + Path.GetFileName(file) + ")");
        }
    }
}
