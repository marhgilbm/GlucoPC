using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace GlucoPC.Tests
{
    // Terms and Conditions acceptance (LEG-01..LEG-05, LEG-09, LEG-10). Synthetic documents and records only.
    partial class Runner
    {
        static LegalDoc TermsDoc(string version, string text, bool approved = false)
        {
            var b = new UTF8Encoding(false).GetBytes(text);
            var d = new LegalDoc { Kind = "terms", Version = version, Language = "en", Status = approved ? "approved" : "draft", EffectiveDate = approved ? "2027-01-01" : "", Sha256 = LegalDoc.Hash(b), Bytes = b };
            d.Verify();
            return d;
        }

        static string LegalFile { get { return Path.Combine(Paths.Dir, TermsRecord.FileName); } }

        static void CleanLegal()
        {
            foreach (var f in Directory.GetFiles(Paths.Dir, "legal-agreements*")) File.Delete(f);
            if (Directory.Exists(LegalFile)) { if (Paths.IsLink(LegalFile)) Directory.Delete(LegalFile); else Directory.Delete(LegalFile, true); }
            TermsGate.ShowHook = null; TermsGate.MessageHook = null; TermsGate.AskHook = q => false;
            HistoryExport.PickHook = n => null; HistoryExport.AskHook = q => false; HistoryExport.MessageHook = m => { };
            Legal.Reset();
        }

        static int Events() { List<TermsAcceptance> l; TermsRecord.Load(out l); return l.Count; }

        /// <summary>The decrypted event list of the record on disk.</summary>
        static string Inner() { return TermsRecord.OpenForTest(File.ReadAllBytes(LegalFile)); }
        /// <summary>Writes this exact event list as a protected record.</summary>
        static void WriteInner(string inner) { File.WriteAllBytes(LegalFile, TermsRecord.SealText(inner)); }

        static LegalDoc PrivacyDoc(bool approved = false)
        {
            var b = new UTF8Encoding(false).GetBytes("## 1. Privacy\n");
            var d = new LegalDoc { Kind = "privacy", Version = "1.0", Language = "en", Status = approved ? "approved" : "draft", EffectiveDate = approved ? "2027-01-01" : "", Sha256 = LegalDoc.Hash(b), Bytes = b };
            d.Verify();
            return d;
        }

        static void Test_Terms_BuiltInDocumentsMatchManifestAndSource()
        {
            CleanLegal();
            var t = Legal.Terms; var p = Legal.Privacy;
            Ok(t.Valid, "the built-in Terms verify against the built-in manifest (" + t.Problem + ")");
            Ok(p.Valid, "the built-in Privacy Policy verifies (" + p.Problem + ")");
            Eq(LegalDoc.Hash(File.ReadAllBytes(@"legal\terms\v1.0\en.md")), t.Sha256, "the built-in Terms are byte for byte the canonical file");
            Eq(LegalDoc.Hash(File.ReadAllBytes(@"legal\privacy\v1.0\en.md")), p.Sha256, "the built-in Privacy Policy is byte for byte the canonical file");
            for (int n = 1; n <= 18; n++) Ok(Regex.IsMatch(t.Text, "(?m)^## " + n + @"\. "), "Terms section " + n + " is built in");
            Ok(!t.Text.Contains("Maintainer-only") && !t.Text.Contains("legal review notes"), "no internal maintainer notes are built in");
            Ok(!t.Text.Contains("\r") && !(t.Bytes[0] == 0xEF), "canonical form: LF line endings, no BOM");
            Eq(!(t.Approved && p.Approved), Legal.Preview, "a build with draft documents is marked as a preview");
        }

        static void Test_Terms_ChangedBytesAreNotTheSameDocument()
        {
            var d = TermsDoc("1.0", "## 1. Text\n");
            Ok(d.Valid, "a matching document verifies");
            var bad = TermsDoc("1.0", "## 1. Text\n"); bad.Bytes = new UTF8Encoding(false).GetBytes("## 1. Text!\n"); bad.Verify();
            Eq("hash", bad.Problem, "a document whose bytes differ from its hash is invalid");
            var crlf = TermsDoc("1.0", "## 1. Text\r\n");
            Eq("format", crlf.Problem, "CRLF line endings are refused (the hash convention is LF)");
            var undated = TermsDoc("1.0", "## 1. Text\n", true); undated.EffectiveDate = ""; undated.Verify();
            Eq("manifest", undated.Problem, "an approved document needs an effective date");
        }

        static void Test_Terms_FirstRunNeedsExplicitAcceptance()
        {
            CleanLegal();
            var d = TermsDoc("1.0", "## 1. Terms v1\n");
            Eq(TermsGate.Result.FirstAcceptance, TermsGate.Evaluate(d), "no record: acceptance needed");
            Throws(() => TermsRecord.Record(d, true, false), "safety notice not acknowledged", "both acknowledgements");
            Throws(() => TermsRecord.Record(d, false, true), "Terms not agreed", "both acknowledgements");
            Throws(() => TermsRecord.Record(d, false, false), "nothing checked", "both acknowledgements");
            Ok(!File.Exists(LegalFile), "nothing is recorded without both boxes");
            Eq(TermsGate.Result.FirstAcceptance, TermsGate.Evaluate(d), "still not accepted");
        }

        static void Test_Terms_AcceptedOnceThenNoPrompt()
        {
            CleanLegal();
            var d = TermsDoc("1.0", "## 1. Terms v1\n");
            var a = TermsRecord.Record(d, true, true);
            Eq(1, Events(), "one acceptance recorded");
            Eq(TermsGate.Result.Accepted, TermsGate.Evaluate(d), "accepted: no prompt");
            Eq(TermsGate.Result.Accepted, TermsGate.Evaluate(d), "after a restart: still no prompt");
            Eq(d.Sha256, a.DocumentSha256, "the record names the exact text");
            Ok(Regex.IsMatch(a.AcceptedAtUtc, @"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}\.\d{3}Z$"), "UTC time in ISO 8601");
            // an app update with the same Terms: no new acceptance
            WriteInner(Inner().Replace("\"appVersion\": \"" + Program.Version + "\"", "\"appVersion\": \"2.8.0\""));
            Eq(TermsGate.Result.Accepted, TermsGate.Evaluate(d), "another app version with the same Terms: no prompt");
            CleanLegal();
        }

        static void Test_Terms_ChangedTextOrVersionNeedsNewAcceptance()
        {
            CleanLegal();
            var v1 = TermsDoc("1.0", "## 1. Terms v1\n");
            var first = TermsRecord.Record(v1, true, true);
            string before = Inner();
            var sameVersionNewText = TermsDoc("1.0", "## 1. Terms v1, changed\n");
            Eq(TermsGate.Result.Reacceptance, TermsGate.Evaluate(sameVersionNewText), "same version, different text: never reused");
            var v11 = TermsDoc("1.1", "## 1. Terms v1.1\n");
            Eq(TermsGate.Result.Reacceptance, TermsGate.Evaluate(v11), "new version: acceptance needed again");
            TermsRecord.Record(v11, true, true);
            List<TermsAcceptance> l; TermsRecord.Load(out l);
            Eq(2, l.Count, "the earlier acceptance is kept");
            Eq(first.AcceptedAtUtc, l[0].AcceptedAtUtc, "the earlier acceptance keeps its own time");
            Eq(v1.Sha256, l[0].DocumentSha256, "the earlier acceptance still names the earlier text");
            Ok(Inner().StartsWith(before.Substring(0, before.LastIndexOf("    }", StringComparison.Ordinal))), "the earlier entry is unchanged byte for byte");
            Eq(TermsGate.Result.Accepted, TermsGate.Evaluate(v11), "the new version is accepted");
            Eq(TermsGate.Result.Reacceptance, TermsGate.Evaluate(sameVersionNewText), "accepting v1.1 does not accept other text");
            CleanLegal();
        }

        static void Test_Terms_UnreadableRecordFailsClosed()
        {
            var d = TermsDoc("1.0", "## 1. Terms v1\n");
            CleanLegal();
            TermsRecord.Record(d, true, true);
            string good = Inner();
            var bad = new Dictionary<string, string>
            {
                { "not JSON", "this is not json" },
                { "empty object", "{}" },
                { "other schema", good.Replace("\"schemaVersion\": 2", "\"schemaVersion\": 3") },
                { "schema 1 inside the protected file", good.Replace("\"schemaVersion\": 2", "\"schemaVersion\": 1") },
                { "terms not agreed", good.Replace("\"acceptedTerms\": true", "\"acceptedTerms\": false") },
                { "safety not acknowledged", good.Replace("\"acknowledgedSafetyNotice\": true", "\"acknowledgedSafetyNotice\": false") },
                { "other method", good.Replace("explicit_in_app_acceptance", "imported") },
                { "malformed hash", good.Replace(d.Sha256, d.Sha256.Substring(0, 60)) },
                { "extra personal field", good.Replace("\"method\":", "\"user\": \"someone\",\n      \"method\":") },
                { "extra top-level field", good.Replace("\"schemaVersion\": 2,", "\"schemaVersion\": 2, \"note\": \"x\",") },
                { "unknown document status", good.Replace("\"documentStatus\": \"draft\"", "\"documentStatus\": \"final\"") },
                { "impossible effective date", good.Replace("\"effectiveDate\": \"\"", "\"effectiveDate\": \"2026-02-30\"") },
                { "flag as text", good.Replace("\"acceptedTerms\": true", "\"acceptedTerms\": \"true\"") },
                { "bad time", good.Replace("Z\"", "\"") },
            };
            foreach (var kv in bad)
            {
                Ok(kv.Key == "not JSON" || kv.Key == "empty object" || kv.Value != good, "the variant (" + kv.Key + ") really changes the record");
                WriteInner(kv.Value);
                Eq(TermsGate.Result.RecordUnreadable, TermsGate.Evaluate(d), "unreadable record (" + kv.Key + ") is never accepted");
                File.WriteAllText(LegalFile, kv.Value, new UTF8Encoding(false));
                Ok(TermsGate.Evaluate(d) != TermsGate.Result.Accepted, "unprotected (" + kv.Key + ") is never accepted");
            }
            // too many events
            var many = new List<TermsAcceptance>();
            List<TermsAcceptance> one; WriteInner(good); TermsRecord.Load(out one);
            for (int i = 0; i < TermsRecord.MaxEvents + 1; i++) many.Add(one[0]);
            WriteInner(TermsRecord.Serialize(many));
            Eq(TermsGate.Result.RecordUnreadable, TermsGate.Evaluate(d), "more events than GlucoWin keeps: unreadable");
            // accepting again sets the unreadable record aside, untouched
            File.WriteAllText(LegalFile, "this is not json", new UTF8Encoding(false));
            TermsRecord.Record(d, true, true);
            var aside = Directory.GetFiles(Paths.Dir, "legal-agreements.unreadable-*.json");
            Eq(1, aside.Length, "the unreadable record is kept aside for recovery");
            Eq("this is not json", aside.Length == 1 ? File.ReadAllText(aside[0]) : null, "it is kept unchanged");
            Eq(TermsGate.Result.Accepted, TermsGate.Evaluate(d), "a new valid record after accepting again");
            Eq(1, Events(), "nothing from the unreadable record was carried over");
            CleanLegal();
        }

        static void Test_Terms_SaveFailureIsNotAcceptance()
        {
            CleanLegal();
            var d = TermsDoc("1.0", "## 1. Terms v1\n");
            // the record's name is taken by a folder: it cannot be written
            Directory.CreateDirectory(LegalFile);
            Throws(() => TermsRecord.Record(d, true, true), "record cannot be written", "");
            Ok(TermsGate.Evaluate(d) != TermsGate.Result.Accepted, "a failed save is not acceptance");
            Directory.Delete(LegalFile);
            // a link at the record's name is never followed
            string target = Path.GetDirectoryName(Outside("x"));
            if (Junction(LegalFile, target))
            {
                Throws(() => TermsRecord.Record(d, true, true), "record path is a link", "link");
                Ok(TermsGate.Evaluate(d) != TermsGate.Result.Accepted, "a link is not acceptance");
                Eq(0, Directory.GetFiles(target).Length, "nothing was written through the link");
                Directory.Delete(LegalFile);
            }
            else Console.WriteLine("BLOCKED  junction could not be created (mklink /J)");
            try { Directory.Delete(target, true); } catch { }
            CleanLegal();
        }

        static void Test_Terms_RecordHoldsNoPersonalData()
        {
            CleanLegal();
            TermsRecord.Record(TermsDoc("1.0", "## 1. Terms v1\n"), true, true);
            string disk = File.ReadAllText(LegalFile);
            Eq("payload,protection,schemaVersion", string.Join(",", Regex.Matches(disk, "\"([A-Za-z0-9_]+)\":").Cast<Match>().Select(m => m.Groups[1].Value).OrderBy(x => x)),
                "on disk: only the protected envelope");
            string json = Inner();
            var keys = Regex.Matches(json, "\"([A-Za-z0-9_]+)\":").Cast<Match>().Select(m => m.Groups[1].Value).Distinct().OrderBy(x => x).ToArray();
            Eq("acceptances,acceptedAtUtc,acceptedTerms,acknowledgedSafetyNotice,agreementVersion,appVersion,documentSha256,documentStatus,effectiveDate,event,language,method,schemaVersion",
                string.Join(",", keys), "only the evidence fields are stored");
            foreach (var s in new[] { Environment.UserName, Environment.MachineName, Environment.UserDomainName, System.Security.Principal.WindowsIdentity.GetCurrent().User.Value })
                if (!string.IsNullOrEmpty(s) && s.Length > 2) Ok(json.IndexOf(s, StringComparison.OrdinalIgnoreCase) < 0, "no Windows user, computer, domain or account identifier in the record");
            Ok(!Regex.IsMatch(json, @"\d+\.\d+\.\d+\.\d+"), "no IP address in the record");
            string receipt = TermsRecord.Receipt(TermsRecord.For(TermsDoc("1.0", "## 1. Terms v1\n")));
            Ok(receipt.Contains("Agreement version: 1.0") && receipt.Contains("not proof of identity") && receipt.Contains("not a digital signature")
                && receipt.Contains("cannot be used to accept") && receipt.Contains("Document status: draft"), "the receipt holds the evidence fields and its limits");
            CleanLegal();
        }

        static void Test_Terms_HistoryOfAcceptancesIsBounded()
        {
            CleanLegal();
            for (int i = 0; i < TermsRecord.MaxEvents + 10; i++) TermsRecord.Record(TermsDoc("1." + (i % 2), "## 1. Terms " + (i % 2) + "\n"), true, true);
            Eq(TermsRecord.MaxEvents, Events(), "at most MaxEvents acceptances are kept");
            Eq(TermsGate.Result.Accepted, TermsGate.Evaluate(TermsDoc("1.1", "## 1. Terms 1\n")), "the latest acceptance is kept");
            CleanLegal();
        }

        static void Test_Terms_SettingsCannotCarryAcceptance()
        {
            CleanLegal();
            var d = TermsDoc("1.0", "## 1. Terms v1\n");
            TermsRecord.Record(d, true, true);
            string forged = Inner();
            CleanLegal();
            // a settings file (e.g. imported from another PC) with an acceptance inside it
            var s = new AppSettings();
            s.Save();
            string sf = Path.Combine(Paths.Dir, "settings.json");
            string st = File.ReadAllText(sf);
            File.WriteAllText(sf, st.Substring(0, st.LastIndexOf('}')) + ",\"acceptances\":" + forged.Substring(forged.IndexOf('[')).TrimEnd().TrimEnd('}') + "}", new UTF8Encoding(false));
            AppSettings.Load();
            Eq(TermsGate.Result.FirstAcceptance, TermsGate.Evaluate(d), "an acceptance inside settings is never used");
            Ok(!typeof(AppSettings).GetProperties().Any(p => p.Name.IndexOf("Accept", StringComparison.OrdinalIgnoreCase) >= 0 && p.Name != "LibreAcceptTerms"), "settings have no acceptance field");
            Ok(!HistoryBackup.Build(new[] { Tuple.Create("*", "x", Synth(2)) }).Contains("terms_accepted"), "history backups carry no acceptance");
            File.Delete(sf);
            CleanLegal();
        }

        static AppSettings DialogSettings()
        {
            var s = new AppSettings();
            Theme.Apply(s);
            return s;
        }

        static void Test_Terms_DialogNeedsBothBoxes()
        {
            CleanLegal();
            var d = TermsDoc("1.0", "# Terms\n\n**Important**\n\n## 1. One\n\nText.\n");
            var s = DialogSettings();
            string msg = null; TermsGate.MessageHook = m => msg = m;
            using (var dlg = new TermsDialog(d, d, TermsGate.Result.FirstAcceptance, s, false))
            {
                Ok(!dlg.AgreeBox.Checked && !dlg.SafetyBox.Checked, "both boxes start unchecked");
                Ok(!dlg.AgreeButton.Enabled, "Agree is disabled at first");
                Ok(dlg.AcceptButton == null, "Enter has no default button: it never accepts by itself");
                Ok(dlg.CancelButton == dlg.DeclineButton, "Escape declines");
                dlg.AgreeBox.Checked = true;
                Ok(!dlg.AgreeButton.Enabled, "one box: still disabled");
                Ok(!dlg.TryAccept(), "one box: not accepted");
                dlg.SafetyBox.Checked = true;
                Ok(dlg.AgreeButton.Enabled, "both boxes: Agree enabled");
                dlg.AgreeBox.Checked = false;
                Ok(!dlg.AgreeButton.Enabled, "unchecking disables again");
                Ok(!File.Exists(LegalFile), "nothing recorded so far");
                dlg.AgreeBox.Checked = true;
                Ok(dlg.TryAccept(), "both boxes and Agree: accepted");
                Ok(dlg.Accepted, "the dialog reports acceptance");
            }
            Eq(1, Events(), "recorded exactly once");
            Eq(TermsGate.Result.Accepted, TermsGate.Evaluate(d), "accepted");
            Eq(Beta.NoticeRevision, s.PublicBetaNoticeSeen, "the Public Beta notice on the screen counts as seen");
            Ok(msg == null, "no error message");
            CleanLegal();
        }

        static void Test_Terms_DialogSaveFailureKeepsUserOut()
        {
            CleanLegal();
            var d = TermsDoc("1.0", "## 1. One\n");
            var s = DialogSettings();
            string msg = null; TermsGate.MessageHook = m => msg = m;
            Directory.CreateDirectory(LegalFile);
            using (var dlg = new TermsDialog(d, d, TermsGate.Result.FirstAcceptance, s, false))
            {
                dlg.AgreeBox.Checked = dlg.SafetyBox.Checked = true;
                Ok(!dlg.TryAccept(), "a failed save is not acceptance");
                Ok(!dlg.Accepted, "the dialog stays unaccepted (retry or exit)");
            }
            Ok(msg != null, "the user is told it could not be saved");
            Eq(0, s.PublicBetaNoticeSeen, "the notice is not marked as seen");
            CleanLegal();
        }

        static void Test_Terms_DeclineStartsNothing()
        {
            CleanLegal();
            var d = TermsDoc("1.0", "## 1. One\n");
            Legal.SetForTest(d, PrivacyDoc());
            var s = DialogSettings();
            int net = Net.Attempts;
            bool shown = false; string msg = null;
            TermsGate.ShowHook = dlg => { shown = true; return false; };
            TermsGate.MessageHook = m => msg = m;
            Ok(!TermsGate.Run(s, false), "declined: GlucoWin does not run");
            Ok(!TermsGate.Run(s, true), "declined at a start with Windows: GlucoWin does not run");
            Ok(shown, "the agreement is shown, also at a start with Windows");
            Eq(net, Net.Attempts, "no provider, PhoneBox or update connection before acceptance");
            Ok(!File.Exists(LegalFile), "nothing recorded");
            Eq(0, s.PublicBetaNoticeSeen, "the notice is not marked as seen");
            // accepted: runs, and the next start does not ask again
            TermsGate.ShowHook = dlg => { dlg.AgreeBox.Checked = dlg.SafetyBox.Checked = true; return dlg.TryAccept(); };
            Ok(TermsGate.Run(s, false), "accepted: GlucoWin runs");
            shown = false; TermsGate.ShowHook = dlg => { shown = true; return false; };
            Ok(TermsGate.Run(s, true) && !shown, "already accepted: no prompt");
            Eq(net, Net.Attempts, "the gate itself never connects");
            CleanLegal();
        }

        static void Test_Terms_DamagedDocumentBlocks()
        {
            CleanLegal();
            var d = TermsDoc("1.0", "## 1. One\n");
            d.Bytes = new UTF8Encoding(false).GetBytes("## 1. Changed\n"); d.Verify();
            Legal.SetForTest(d, d);
            bool shown = false; string msg = null;
            TermsGate.ShowHook = dlg => { shown = true; return true; };
            TermsGate.MessageHook = m => msg = m;
            Ok(!TermsGate.Run(DialogSettings(), false), "Terms that do not match their hash: GlucoWin does not run");
            Ok(!shown, "unverified Terms are never shown for acceptance");
            Ok(msg != null, "the user is told the copy is damaged");
            CleanLegal();
        }

        static void Test_Terms_GateComesFirstAtStartup()
        {
            string p = File.ReadAllText(@"src\Program.cs");
            int gate = p.IndexOf("TermsGate.Run(", StringComparison.Ordinal);
            Ok(gate > 0, "Program starts the Terms gate");
            Ok(gate < p.IndexOf("new MainForm(", StringComparison.Ordinal), "the gate runs before the main window, engines, alarms and PhoneBox exist");
            Ok(gate < p.IndexOf("OfferInstall(settings)", StringComparison.Ordinal), "the gate runs before the install offer");
            Ok(gate > p.IndexOf("I18n.Init(", StringComparison.Ordinal), "the gate runs in the user's language");
            Ok(p.IndexOf("Installer.RunUninstall()", StringComparison.Ordinal) < gate, "uninstalling never needs the Terms");
            Ok(gate > p.IndexOf("new Mutex(", StringComparison.Ordinal), "only one copy can be waiting for acceptance");
            Ok(Regex.IsMatch(p, @"if \(!TermsGate\.Run\(settings, minimized\)\) return;"), "not accepted: nothing else runs");
        }

        static void Test_Terms_ExportWithoutAcceptanceChangesNothing()
        {
            bool enc = DataStore.Encrypt;
            string dir = Paths.Dir;
            try
            {
                // plain history for the main person, encrypted for a followed person, one damaged file
                DataStore.Encrypt = false;
                var main = new DataStore { FileName = "history.csv" }; main.Merge(Synth(20)); main.Save(); main.Closed = true;
                DataStore.Encrypt = true;
                var s = new AppSettings();
                var pc = new PersonConfig(); s.People.Add(pc);
                var other = new DataStore { FileName = pc.HistoryFile }; other.Merge(Synth(15, 100)); other.Save(); other.Closed = true;
                var broken = new PersonConfig(); s.People.Add(broken);
                File.WriteAllText(Path.Combine(dir, Path.ChangeExtension(broken.HistoryFile, ".dat")), "not a GlucoWin file\n");
                var before = Directory.GetFiles(dir).ToDictionary(f => f, f => LegalDoc.Hash(File.ReadAllBytes(f)));
                var times = Directory.GetFiles(dir).ToDictionary(f => f, f => File.GetLastWriteTimeUtc(f));
                int net = Net.Attempts;
                Ok(HistoryReader.Any(s), "history is found");
                var r = HistoryReader.ReadAll(s);
                Eq(35, r.Count, "every reading is exported");
                Eq(1, r.Unreadable, "the unreadable file is reported, not guessed");
                var after = Directory.GetFiles(dir).ToDictionary(f => f, f => LegalDoc.Hash(File.ReadAllBytes(f)));
                Eq(string.Join("|", before.Keys.OrderBy(x => x)), string.Join("|", after.Keys.OrderBy(x => x)), "no file was created or deleted");
                Ok(before.Where(kv => !Path.GetFileName(kv.Key).StartsWith("log", StringComparison.OrdinalIgnoreCase)).All(kv => after[kv.Key] == kv.Value && File.GetLastWriteTimeUtc(kv.Key) == times[kv.Key]), "no data file was changed (no conversion, repair or rewrite; only the log gets a line)");
                Eq(net, Net.Attempts, "no connection");
                var parsed = HistoryBackup.Parse(HistoryBackup.Build(r.People));
                Eq(35, parsed.Rows.Count, "the export is a normal GlucoWin backup");
                foreach (var f in Directory.GetFiles(dir, "history*")) File.Delete(f);
            }
            finally { DataStore.Encrypt = enc; DataStore.ResetRun(); }
        }

        static void Test_Terms_LogNamesVersionOnly()
        {
            CleanLegal();
            var d = TermsDoc("1.0", "## 1. A distinctive legal sentence\n");
            TermsRecord.Record(d, true, true);
            string log = File.ReadAllText(Path.Combine(Paths.Dir, "log.txt"));
            Ok(log.Contains("Terms: accepted version 1.0 (en)"), "the log says which version was accepted");
            Ok(!log.Contains(d.Sha256) && !log.Contains("distinctive legal sentence"), "the log holds no hash or text of the Terms");
            CleanLegal();
        }

        static void Test_Terms_RenderingKeepsEveryWord()
        {
            CleanLegal();
            var t = Legal.Terms;
            DialogSettings();
            using (var box = new RichTextBox())
            {
                TermsDialog.Render(box, t.Text);
                Func<string, string> norm = x => Regex.Replace(x, @"\s+", " ").Trim();
                string expected = string.Join("\n", t.Text.Split('\n').Select(l =>
                {
                    l = l.TrimEnd();
                    if (l == "---") return "";
                    if (l.StartsWith("# ")) l = l.Substring(2); else if (l.StartsWith("## ")) l = l.Substring(3); else if (l.StartsWith("- ")) l = "• " + l.Substring(2);
                    return l.Replace("**", "").Replace("`", "");
                }));
                Eq(norm(expected), norm(box.Text), "the dialog shows every word of the Terms, only without Markdown marks");
                Ok(box.Text.Contains("11. Limitation of liability") && box.Text.Contains("10. Disclaimer of warranties"), "warranty and liability sections are shown");
            }
        }

        static void Test_Terms_ProductionBuildRefusesDrafts()
        {
            Func<string, int> run = a =>
            {
                var psi = new ProcessStartInfo("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -File tools\\check-legal.ps1 " + a) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
                psi.EnvironmentVariables["GLUCOWIN_LEGAL_PREVIEW"] = "";
                using (var p = Process.Start(psi)) { p.StandardOutput.ReadToEnd(); p.StandardError.ReadToEnd(); p.WaitForExit(60000); return p.ExitCode; }
            };
            bool drafts = Legal.Preview;
            Eq(drafts ? 1 : 0, run(""), "a production build " + (drafts ? "refuses the draft documents" : "accepts the approved documents"));
            Eq(0, run("-Preview"), "a preview build accepts them");
        }

        // a checkout on another PC (GitHub's Windows machines) must give the same bytes, or the hashes stop matching
        static void Test_Terms_LegalFilesKeepTheirBytesInGit()
        {
            var rules = File.ReadAllLines(".gitattributes").Select(l => Regex.Replace(l.Trim(), @"\s+", " ")).ToList();
            foreach (var rule in new[] { "legal/** -text", "docs/terms/** -text", "docs/privacy/** -text" })
                Ok(rules.Contains(rule), ".gitattributes keeps line endings unchanged: " + rule);
        }

        static void Test_Terms_PublicBetaLabelIsDisplayOnly()
        {
            Eq("v2.9.0 • " + Beta.Label, Beta.VersionLabel("2.9.0"), "the update prompt names the release status");
            Ok(Regex.IsMatch(Program.Version, @"^\d+\.\d+\.\d+$"), "the program version stays numeric");
            Eq(new Version(2, 9, 0), Updater.TagVersion("v2.9.0"), "update comparison ignores the label");
            Ok(Beta.Notice.Length > 40, "the short notice exists");
        }

        // the dialog as shown: the Terms keep their headings and bold text, and the safety notice fits inside its border
        static void Test_Terms_DialogShowsFormattingAndWholeNotice()
        {
            CleanLegal();
            string lang = I18n.Lang;
            try
            {
                I18n.Init("es"); // the longest safety notice among the tested languages
                var d = TermsDoc("1.0", "# Terms heading\n\n**Bold line**\n\n## 1. Section\n\nPlain text.\n");
                var s = DialogSettings();
                using (var dlg = new TermsDialog(d, d, TermsGate.Result.FirstAcceptance, s, false))
                {
                    dlg.StartPosition = FormStartPosition.Manual;
                    dlg.Location = new Point(-30000, -30000); // off screen
                    dlg.ShowInTaskbar = false;
                    dlg.Show();
                    Application.DoEvents();
                    var boxes = Descendants(dlg).OfType<RichTextBox>().ToList();
                    Eq(1, boxes.Count, "one text box for the Terms");
                    var rtb = boxes[0];
                    rtb.Select(0, 4);
                    Ok(rtb.SelectionFont != null && rtb.SelectionFont.Bold, "the main heading is bold");
                    Ok(rtb.SelectionFont != null && rtb.SelectionFont.Size > rtb.Font.Size, "the main heading is larger than the text");
                    int b = rtb.Text.IndexOf("Bold line"), p = rtb.Text.IndexOf("Plain text");
                    rtb.Select(b, 4);
                    Ok(rtb.SelectionFont != null && rtb.SelectionFont.Bold, "**bold** text is bold");
                    rtb.Select(p, 4);
                    Ok(rtb.SelectionFont != null && !rtb.SelectionFont.Bold, "plain text stays plain");

                    string notice = I18n.T("GlucoWin es solo una pantalla complementaria de glucosa. Las lecturas y las alertas pueden ser inexactas, llegar tarde, faltar o no estar disponibles. No dependas de GlucoWin para decisiones médicas, para vigilancia de emergencias ni como tu único monitor o alarma de glucosa. Usa siempre tu dispositivo de glucosa oficial y su app, y sigue las indicaciones de tu profesional de la salud.");
                    foreach (int width in new[] { 820, 640, 1100 })
                    {
                        dlg.Width = Theme.S(width);
                        Application.DoEvents();
                        var label = Descendants(dlg).OfType<Label>().FirstOrDefault(l => l.Text == notice);
                        Ok(label != null, "the safety notice is shown");
                        if (label == null) break;
                        Ok(label.Right <= label.Parent.ClientSize.Width, "the safety notice fits its panel at width " + width + " (" + label.Right + " <= " + label.Parent.ClientSize.Width + ")");
                    }
                    dlg.Close();
                }
            }
            finally { I18n.Init(lang); }
        }

        static IEnumerable<Control> Descendants(Control c)
        {
            foreach (Control k in c.Controls) { yield return k; foreach (var g in Descendants(k)) yield return g; }
        }
    }
}
