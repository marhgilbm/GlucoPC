using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace GlucoPC
{
    /// <summary>A legal document built into GlucoWin.exe (Terms or Privacy Policy), from legal\manifest.json.</summary>
    class LegalDoc
    {
        public string Kind, Version, Language, Status, EffectiveDate, Sha256;
        public byte[] Bytes;
        /// <summary>Why the built-in copy cannot be used (null = it can): missing, or not the text the manifest names.</summary>
        public string Problem;
        public bool Approved { get { return Status == "approved"; } }
        public bool Valid { get { return Problem == null && Bytes != null; } }
        public string Text { get { return Bytes == null ? "" : new UTF8Encoding(false).GetString(Bytes); } }
        /// <summary>Its permanent page on the official website (exists only once the version is approved and published).</summary>
        public string Url { get { return Legal.Site + Kind + "/v" + Version + "/"; } }
        public string LanguageName
        {
            get
            {
                try { return CultureInfo.GetCultureInfo(Language).NativeName; }
                catch { return Language; }
            }
        }

        /// <summary>SHA-256 (lower-case hex) of the exact bytes.</summary>
        public static string Hash(byte[] b)
        {
            using (var h = SHA256.Create()) return string.Concat(h.ComputeHash(b).Select(x => x.ToString("x2")));
        }

        /// <summary>Checks the bytes against the manifest: the same text, UTF-8 without BOM, LF line endings.</summary>
        public void Verify()
        {
            if (Bytes == null) { Problem = "missing"; return; }
            if (Bytes.Length >= 3 && Bytes[0] == 0xEF && Bytes[1] == 0xBB && Bytes[2] == 0xBF) { Problem = "format"; return; }
            if (Array.IndexOf(Bytes, (byte)13) >= 0) { Problem = "format"; return; }
            if (!Regex.IsMatch(Sha256 ?? "", "^[0-9a-f]{64}$") || Hash(Bytes) != Sha256) { Problem = "hash"; return; }
            if (!Regex.IsMatch(Version ?? "", @"^\d+\.\d+$") || !Regex.IsMatch(Language ?? "", "^[a-z]{2,3}$")) { Problem = "manifest"; return; }
            if (Approved && !Regex.IsMatch(EffectiveDate ?? "", @"^\d{4}-\d{2}-\d{2}$")) { Problem = "manifest"; return; }
            Problem = null;
        }
    }

    /// <summary>The Terms and Privacy Policy built into this copy (LEG-01). They are read from the program itself, so
    /// they can always be read offline, and are checked against the hashes in the built-in manifest.</summary>
    static class Legal
    {
        public const string Site = "https://glucowin.macuha.com/";
        static LegalDoc terms, privacy;

        public static LegalDoc Terms { get { if (terms == null) Load(); return terms; } }
        public static LegalDoc Privacy { get { if (privacy == null) Load(); return privacy; } }

        /// <summary>A preview build: draft legal text is built in (never a release; the dialog says so).</summary>
        public static bool Preview { get { return !Terms.Approved || !Privacy.Approved; } }

        static void Load()
        {
            LegalDoc t = null, p = null;
            try
            {
                var asm = typeof(Legal).Assembly;
                var mf = Read(asm, "GlucoPC.legal.manifest.json");
                var docs = mf == null ? null : Json.Arr(Json.Parse(new UTF8Encoding(false).GetString(mf)), "documents");
                foreach (var o in docs ?? new object[0])
                {
                    if (!(Json.Get(o, "current") is bool) || !(bool)Json.Get(o, "current")) continue;
                    var d = new LegalDoc
                    {
                        Kind = Json.Str(o, "kind", ""), Version = Json.Str(o, "version", ""), Language = Json.Str(o, "language", ""),
                        Status = Json.Str(o, "status", ""), EffectiveDate = Json.Str(o, "effectiveDate", ""), Sha256 = Json.Str(o, "sha256", "")
                    };
                    d.Bytes = Read(asm, "GlucoPC.legal." + d.Kind + "." + d.Version + "." + d.Language + ".md");
                    d.Verify();
                    if (d.Kind == "terms" && t == null) t = d;
                    else if (d.Kind == "privacy" && p == null) p = d;
                }
            }
            catch (Exception ex) { Log.E("Legal: " + ex.GetType().Name); }
            terms = t ?? new LegalDoc { Kind = "terms", Problem = "missing" };
            privacy = p ?? new LegalDoc { Kind = "privacy", Problem = "missing" };
        }

        static byte[] Read(System.Reflection.Assembly asm, string name)
        {
            using (var s = asm.GetManifestResourceStream(name))
            {
                if (s == null) return null;
                using (var ms = new MemoryStream()) { s.CopyTo(ms); return ms.ToArray(); }
            }
        }

        /// <summary>Tests only: use these documents instead of the built-in ones.</summary>
        internal static void SetForTest(LegalDoc t, LegalDoc p) { terms = t; privacy = p; }
        internal static void Reset() { terms = privacy = null; }
    }

    /// <summary>One affirmative acceptance of the Terms, as saved in legal-agreements.json (LEG-04). Only what is needed
    /// to show which text was accepted, and when: no names, accounts, identifiers or health data.</summary>
    class TermsAcceptance
    {
        public string Event = "terms_accepted", AgreementVersion, DocumentSha256, Language, EffectiveDate, AcceptedAtUtc, AppVersion, DocumentStatus;
        public bool AcceptedTerms, AcknowledgedSafetyNotice;
        public string Method = "explicit_in_app_acceptance";

        public bool Matches(LegalDoc d)
        {
            return d != null && AgreementVersion == d.Version && DocumentSha256 == d.Sha256 && Language == d.Language
                && AcceptedTerms && AcknowledgedSafetyNotice;
        }
    }

    /// <summary>The local record of Terms acceptances (legal-agreements.json in the data folder). It is never sent anywhere,
    /// never part of settings exports, imports or history backups, and cannot be imported from another PC or account.
    /// Anything unexpected in it counts as no acceptance (fail closed); earlier acceptances are never rewritten.</summary>
    static class TermsRecord
    {
        public const string FileName = "legal-agreements.json";
        public const int MaxEvents = 50;
        const int MaxBytes = 1024 * 1024;
        static readonly object lk = new object();

        public enum State { Missing, Valid, Unreadable }

        public static string FilePath { get { return Paths.Checked(Path.Combine(Paths.Dir, FileName)); } }

        static readonly string[] Keys = { "event", "agreementVersion", "documentSha256", "language", "effectiveDate", "acceptedAtUtc",
            "appVersion", "documentStatus", "acceptedTerms", "acknowledgedSafetyNotice", "method" };

        /// <summary>Reads the record. Unreadable when it is not exactly what GlucoWin writes; nothing is changed.</summary>
        public static State Load(out List<TermsAcceptance> list)
        {
            list = new List<TermsAcceptance>();
            lock (lk)
            {
                try
                {
                    string f = FilePath;
                    if (!File.Exists(f)) return State.Missing;
                    if (new FileInfo(f).Length > MaxBytes) return State.Unreadable;
                    var root = Json.Parse(File.ReadAllText(f, new UTF8Encoding(false))) as Dictionary<string, object>;
                    if (root == null || !(Json.Get(root, "schemaVersion") is int) || (int)Json.Get(root, "schemaVersion") != 1) return State.Unreadable;
                    if (root.Keys.Any(k => k != "schemaVersion" && k != "acceptances")) return State.Unreadable;
                    var arr = Json.Arr(root, "acceptances");
                    if (arr == null || arr.Length > MaxEvents) return State.Unreadable;
                    foreach (var o in arr)
                    {
                        var a = Parse(o as Dictionary<string, object>);
                        if (a == null) { list.Clear(); return State.Unreadable; }
                        list.Add(a);
                    }
                    return State.Valid;
                }
                catch (Exception ex)
                {
                    Log.E("Terms: the acceptance record cannot be read (" + ex.GetType().Name + ")");
                    list.Clear();
                    return State.Unreadable;
                }
            }
        }

        static TermsAcceptance Parse(Dictionary<string, object> d)
        {
            if (d == null || d.Count != Keys.Length || Keys.Any(k => !d.ContainsKey(k))) return null;
            foreach (var k in Keys)
            {
                bool flag = k == "acceptedTerms" || k == "acknowledgedSafetyNotice";
                if (flag ? !(d[k] is bool) : !(d[k] is string)) return null;
            }
            var a = new TermsAcceptance
            {
                Event = (string)d["event"], AgreementVersion = (string)d["agreementVersion"], DocumentSha256 = (string)d["documentSha256"],
                Language = (string)d["language"], EffectiveDate = (string)d["effectiveDate"], AcceptedAtUtc = (string)d["acceptedAtUtc"],
                AppVersion = (string)d["appVersion"], DocumentStatus = (string)d["documentStatus"], Method = (string)d["method"],
                AcceptedTerms = (bool)d["acceptedTerms"], AcknowledgedSafetyNotice = (bool)d["acknowledgedSafetyNotice"]
            };
            DateTime when;
            if (a.Event != "terms_accepted" || a.Method != "explicit_in_app_acceptance" || !a.AcceptedTerms || !a.AcknowledgedSafetyNotice
                || !Regex.IsMatch(a.AgreementVersion, @"^\d+\.\d+$") || !Regex.IsMatch(a.DocumentSha256, "^[0-9a-f]{64}$")
                || !Regex.IsMatch(a.Language, "^[a-z]{2,3}$") || !Regex.IsMatch(a.EffectiveDate, @"^(\d{4}-\d{2}-\d{2})?$")
                || !Regex.IsMatch(a.AppVersion, @"^\d+\.\d+\.\d+$") || (a.DocumentStatus != "approved" && a.DocumentStatus != "draft")
                || !DateTime.TryParseExact(a.AcceptedAtUtc, "yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture,
                       DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out when)) return null;
            return a;
        }

        /// <summary>The acceptance of exactly this text, if any.</summary>
        public static TermsAcceptance For(LegalDoc d)
        {
            List<TermsAcceptance> l;
            return Load(out l) == State.Valid ? l.LastOrDefault(a => a.Matches(d)) : null;
        }

        /// <summary>Saves an acceptance of exactly this text, only when both boxes were checked, and reads it back.
        /// Earlier acceptances are kept as they are (up to MaxEvents). An unreadable record is set aside, not overwritten.
        /// Throws when it cannot be saved: then nothing was accepted.</summary>
        public static TermsAcceptance Record(LegalDoc d, bool acceptedTerms, bool acknowledgedSafety)
        {
            if (!acceptedTerms || !acknowledgedSafety) throw new InvalidOperationException("both acknowledgements are required");
            if (d == null || !d.Valid) throw new InvalidOperationException("the Terms built into this copy could not be verified");
            lock (lk)
            {
                List<TermsAcceptance> list;
                var st = Load(out list);
                string f = FilePath;
                if (st == State.Unreadable && File.Exists(f))
                {
                    // kept for recovery, never read into the new record
                    string aside = Paths.Checked(Path.Combine(Paths.Dir, "legal-agreements.unreadable-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".json"));
                    File.Move(f, aside);
                    Log.I("Terms: unreadable acceptance record set aside");
                    list = new List<TermsAcceptance>();
                }
                var a = new TermsAcceptance
                {
                    AgreementVersion = d.Version, DocumentSha256 = d.Sha256, Language = d.Language, EffectiveDate = d.EffectiveDate ?? "",
                    AcceptedAtUtc = DateTimeOffset.UtcNow.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture),
                    AppVersion = Program.Version, DocumentStatus = d.Approved ? "approved" : "draft",
                    AcceptedTerms = true, AcknowledgedSafetyNotice = true
                };
                list.Add(a);
                while (list.Count > MaxEvents) list.RemoveAt(0);
                Paths.WriteAtomic(f, new UTF8Encoding(false).GetBytes(Serialize(list)));
                if (For(d) == null) throw new IOException("the acceptance record could not be read back");
                Log.I("Terms: accepted version " + d.Version + " (" + d.Language + ")");
                return a;
            }
        }

        /// <summary>Deletes the record (General > About). The Terms are asked again before monitoring starts; settings
        /// and history are not touched.</summary>
        public static void Delete()
        {
            lock (lk)
            {
                string f = FilePath;
                if (File.Exists(f)) File.Delete(f);
                Log.I("Terms: acceptance record deleted");
            }
        }

        static string Q(string s) { return Json.Ser(s ?? ""); }

        public static string Serialize(List<TermsAcceptance> list)
        {
            var sb = new StringBuilder("{\n  \"schemaVersion\": 1,\n  \"acceptances\": [");
            for (int i = 0; i < list.Count; i++)
            {
                var a = list[i];
                sb.Append(i == 0 ? "\n" : ",\n").Append("    {\n")
                  .Append("      \"event\": ").Append(Q(a.Event)).Append(",\n")
                  .Append("      \"agreementVersion\": ").Append(Q(a.AgreementVersion)).Append(",\n")
                  .Append("      \"documentSha256\": ").Append(Q(a.DocumentSha256)).Append(",\n")
                  .Append("      \"language\": ").Append(Q(a.Language)).Append(",\n")
                  .Append("      \"effectiveDate\": ").Append(Q(a.EffectiveDate)).Append(",\n")
                  .Append("      \"acceptedAtUtc\": ").Append(Q(a.AcceptedAtUtc)).Append(",\n")
                  .Append("      \"appVersion\": ").Append(Q(a.AppVersion)).Append(",\n")
                  .Append("      \"documentStatus\": ").Append(Q(a.DocumentStatus)).Append(",\n")
                  .Append("      \"acceptedTerms\": ").Append(a.AcceptedTerms ? "true" : "false").Append(",\n")
                  .Append("      \"acknowledgedSafetyNotice\": ").Append(a.AcknowledgedSafetyNotice ? "true" : "false").Append(",\n")
                  .Append("      \"method\": ").Append(Q(a.Method)).Append("\n    }");
            }
            sb.Append(list.Count == 0 ? "]\n}\n" : "\n  ]\n}\n");
            return sb.ToString();
        }

        /// <summary>A receipt for the user to keep: the evidence fields only, no health data.</summary>
        public static string Receipt(TermsAcceptance a)
        {
            return "GlucoWin Terms and Conditions: acceptance receipt\r\n\r\n"
                + "Agreement version: " + a.AgreementVersion + "\r\n"
                + "Language: " + a.Language + "\r\n"
                + "Effective date: " + (a.EffectiveDate.Length > 0 ? a.EffectiveDate : "(draft, not in effect)") + "\r\n"
                + "Document SHA-256: " + a.DocumentSha256 + "\r\n"
                + "Accepted (UTC, this PC's clock): " + a.AcceptedAtUtc + "\r\n"
                + "GlucoWin version: " + a.AppVersion + "\r\n"
                + "Read and agreed to the Terms: " + (a.AcceptedTerms ? "yes" : "no") + "\r\n"
                + "Acknowledged GlucoWin is supplementary only: " + (a.AcknowledgedSafetyNotice ? "yes" : "no") + "\r\n"
                + "Method: " + a.Method + "\r\n\r\n"
                + "This record was made and kept on this computer only. It does not identify who accepted, and the computer's\r\n"
                + "clock and the file can be changed, so it is not proof of identity or of enforceability.\r\n";
        }
    }

    /// <summary>Decides, before anything is started, whether GlucoWin may run (LEG-03, LEG-05).</summary>
    static class TermsGate
    {
        public enum Result { Accepted, FirstAcceptance, Reacceptance, RecordUnreadable, DocumentInvalid }

        public static Result Evaluate(LegalDoc terms)
        {
            if (terms == null || !terms.Valid) return Result.DocumentInvalid;
            List<TermsAcceptance> list;
            var st = TermsRecord.Load(out list);
            if (st == TermsRecord.State.Unreadable) return Result.RecordUnreadable;
            if (list.Any(a => a.Matches(terms))) return Result.Accepted;
            return list.Count == 0 ? Result.FirstAcceptance : Result.Reacceptance;
        }

        /// <summary>Tests only: replaces showing the dialog (returns true when the user accepted).</summary>
        internal static Func<TermsDialog, bool> ShowHook;
        /// <summary>Tests only: replaces the message boxes.</summary>
        internal static Action<string> MessageHook;

        /// <summary>Runs before the main window, engines, alarms, PhoneBox, update checks or any provider sign-in exist.
        /// Returns true only when this exact text has been accepted on this PC and Windows account.</summary>
        public static bool Run(AppSettings s, bool minimized)
        {
            var terms = Legal.Terms;
            var r = Evaluate(terms);
            if (r == Result.Accepted)
            {
                if (s.PublicBetaNoticeSeen < Beta.NoticeRevision) Log.I("Public Beta: notice pending");
                return true;
            }
            if (r == Result.DocumentInvalid)
            {
                Log.E("Terms: the built-in Terms could not be verified (" + (terms == null ? "missing" : terms.Problem) + ")");
                Message(I18n.T("Esta copia de GlucoWin está dañada: no se pudieron verificar sus Términos y condiciones incorporados.\n\nDescarga GlucoWin de nuevo desde la página oficial.") + "\n\n" + Beta.KeepPrimary());
                return false;
            }
            Log.I(r == Result.FirstAcceptance ? "Terms: acceptance required" : r == Result.Reacceptance ? "Terms: reacceptance required" : "Terms: acceptance record unreadable, acceptance required");
            bool accepted;
            using (var dlg = new TermsDialog(terms, Legal.Privacy, r, s, minimized))
                accepted = ShowHook != null ? ShowHook(dlg) : dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK && dlg.Accepted;
            if (!accepted)
            {
                Log.I("Terms: not accepted, GlucoWin is not running");
                return false;
            }
            return true;
        }

        internal static void Message(string text)
        {
            if (MessageHook != null) { MessageHook(text); return; }
            System.Windows.Forms.MessageBox.Show(text, "GlucoWin", System.Windows.Forms.MessageBoxButtons.OK, System.Windows.Forms.MessageBoxIcon.Warning);
        }
    }

    /// <summary>Public Beta status (LEG-10). The display label only: version numbers, update checks, signed manifests and
    /// the Terms version are separate.</summary>
    static class Beta
    {
        /// <summary>The release status. Set to false when the owner ends the beta.</summary>
        public static readonly bool PublicBeta = true;
        /// <summary>Revision of the short notice; raise it only when the notice changes materially (shown once again).</summary>
        public const int NoticeRevision = 1;
        public const string KnownIssuesUrl = "https://github.com/marhgilbm/GlucoWin/issues";
        public const string FeedbackUrl = "https://github.com/marhgilbm/GlucoWin/issues/new/choose";

        public static string Label { get { return I18n.T("Beta pública"); } }
        /// <summary>"v2.9.0 • Public Beta" (just "v2.9.0" once the beta ends).</summary>
        public static string VersionLabel(string version) { return "v" + version + (PublicBeta ? " • " + Label : ""); }
        public static string Notice
        {
            get
            {
                return I18n.T("GlucoWin está en beta pública. Las lecturas pueden llegar tarde o faltar, y las alertas pueden fallar. Sigue usando la app oficial de tu MCG o tu receptor. No dependas de GlucoWin para decisiones de tratamiento ni para alertas de emergencia.");
            }
        }
        public static string KeepPrimary()
        {
            return I18n.T("GlucoWin no está mostrando lecturas ni alarmas. Sigue usando tu dispositivo de glucosa oficial y su app, con sus alarmas.");
        }
    }

    /// <summary>Reads the glucose history files as they are, without converting, repairing, creating a key or writing
    /// anything: for saving a copy when the Terms are not accepted (LEG-05). Readings are never changed.</summary>
    static class HistoryReader
    {
        public class Result
        {
            public List<Tuple<string, string, List<GlucoseValue>>> People = new List<Tuple<string, string, List<GlucoseValue>>>();
            /// <summary>Files that exist but could not be read (e.g. encrypted with another Windows account).</summary>
            public int Unreadable;
            public int Count { get { return People.Sum(p => p.Item3.Count); } }
        }

        /// <summary>The history files on this PC, for the people in these settings: (stem, ID, name).</summary>
        public static List<Tuple<string, string, string>> Files(AppSettings s)
        {
            var l = new List<Tuple<string, string, string>> { Tuple.Create("history", "*", s.MainName ?? "") };
            foreach (var p in s.People ?? new List<PersonConfig>())
                if (p != null && !string.IsNullOrEmpty(p.Id)) l.Add(Tuple.Create(Path.GetFileNameWithoutExtension(p.HistoryFile), p.Id, p.Name ?? ""));
            return l;
        }

        public static bool Any(AppSettings s)
        {
            foreach (var f in Files(s))
                foreach (var ext in new[] { ".csv", ".dat" })
                    try { if (File.Exists(Safe.HistoryPath(f.Item1 + ext))) return true; }
                    catch { }
            return false;
        }

        public static Result ReadAll(AppSettings s)
        {
            var r = new Result();
            foreach (var f in Files(s))
            {
                var list = new List<GlucoseValue>();
                foreach (var ext in new[] { ".dat", ".csv" })
                {
                    string path;
                    try { path = Safe.HistoryPath(f.Item1 + ext); if (!File.Exists(path)) continue; }
                    catch { r.Unreadable++; continue; }
                    try
                    {
                        if (ext == ".dat") HistoryCrypto.ReadFile(path, list);
                        else DataStore.ParsePlain(File.ReadAllText(path), list);
                    }
                    catch (Exception ex) { r.Unreadable++; Log.E("History export: a file could not be read (" + ex.GetType().Name + ")"); }
                }
                // the same reading can be in both files (an older version wrote both): keep one per time
                var clean = list.Where(v => v != null && v.Time > 0 && Gl.Valid(v.Mgdl)).GroupBy(v => v.Time).Select(g => g.First()).OrderBy(v => v.Time).ToList();
                if (clean.Count > 0) r.People.Add(Tuple.Create(f.Item2, f.Item3, clean));
            }
            return r;
        }
    }
}
