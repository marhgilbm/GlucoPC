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
            try { new UTF8Encoding(false, true).GetString(Bytes); } catch (ArgumentException) { Problem = "format"; return; } // strict UTF-8
            if (!Regex.IsMatch(Sha256 ?? "", "^[0-9a-f]{64}$") || Hash(Bytes) != Sha256) { Problem = "hash"; return; }
            if (!Regex.IsMatch(Version ?? "", @"^\d+\.\d+$") || !Regex.IsMatch(Language ?? "", "^[a-z]{2,3}$")) { Problem = "manifest"; return; }
            if ((Kind != "terms" && Kind != "privacy") || (Status != "approved" && Status != "draft")) { Problem = "manifest"; return; }
            if (!TermsRecord.ValidDate(EffectiveDate, Approved)) { Problem = "manifest"; return; }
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

        const int MaxManifest = 64 * 1024, MaxDocument = 512 * 1024;

        static void Load()
        {
            LegalDoc t, p;
            Parse(Read(typeof(Legal).Assembly, "GlucoPC.legal.manifest.json", MaxManifest),
                name => Read(typeof(Legal).Assembly, name, MaxDocument), out t, out p);
            terms = t; privacy = p;
        }

        /// <summary>Reads the manifest strictly (GW-05): schema 1, every entry a known kind with well-formed fields, and
        /// exactly one current document of each kind. Anything else (a duplicate, an unknown kind, a malformed entry,
        /// bad UTF-8) makes both documents invalid: no "first entry wins".</summary>
        internal static void Parse(byte[] manifest, Func<string, byte[]> resource, out LegalDoc t, out LegalDoc p)
        {
            t = null; p = null;
            bool broken = false;
            try
            {
                var root = manifest == null ? null : Json.Parse(new UTF8Encoding(false, true).GetString(manifest)) as Dictionary<string, object>;
                var docs = root == null ? null : Json.Arr(root, "documents");
                if (docs == null || !(Json.Get(root, "schemaVersion") is int) || (int)Json.Get(root, "schemaVersion") != 1) broken = true;
                foreach (var e in docs ?? new object[0])
                {
                    var o = e as Dictionary<string, object>;
                    if (o == null || !(Json.Get(o, "current") is bool)) { broken = true; continue; }
                    var d = new LegalDoc
                    {
                        Kind = Json.Str(o, "kind", ""), Version = Json.Str(o, "version", ""), Language = Json.Str(o, "language", ""),
                        Status = Json.Str(o, "status", ""), EffectiveDate = Json.Str(o, "effectiveDate", ""), Sha256 = Json.Str(o, "sha256", "")
                    };
                    if (d.Kind != "terms" && d.Kind != "privacy") { broken = true; continue; }
                    if (!(bool)Json.Get(o, "current")) continue;
                    // the resource name is only built from well-formed values
                    if (Regex.IsMatch(d.Version, @"^\d+\.\d+$") && Regex.IsMatch(d.Language, "^[a-z]{2,3}$"))
                        d.Bytes = resource("GlucoPC.legal." + d.Kind + "." + d.Version + "." + d.Language + ".md");
                    d.Verify();
                    if (d.Kind == "terms") { if (t != null) broken = true; t = d; }
                    else { if (p != null) broken = true; p = d; }
                }
            }
            catch (Exception ex) { broken = true; Log.E("Legal: " + ex.GetType().Name); }
            if (broken) { t = null; p = null; Log.E("Legal: the built-in manifest is not valid"); }
            t = t ?? new LegalDoc { Kind = "terms", Problem = broken ? "manifest" : "missing" };
            p = p ?? new LegalDoc { Kind = "privacy", Problem = broken ? "manifest" : "missing" };
        }

        static byte[] Read(System.Reflection.Assembly asm, string name, int max)
        {
            using (var s = asm.GetManifestResourceStream(name))
            {
                if (s == null || s.Length > max) return null;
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

        /// <summary>An acceptance of exactly this document: the same version, text, language, approval status and effective
        /// date, with both boxes checked. A draft's acceptance never counts for the approved text (GW-01).</summary>
        public bool Matches(LegalDoc d)
        {
            return d != null && d.Valid && AgreementVersion == d.Version && DocumentSha256 == d.Sha256 && Language == d.Language
                && DocumentStatus == (d.Approved ? "approved" : "draft") && EffectiveDate == (d.EffectiveDate ?? "")
                && AcceptedTerms && AcknowledgedSafetyNotice;
        }

        public bool SameAs(TermsAcceptance o)
        {
            return o != null && Event == o.Event && AgreementVersion == o.AgreementVersion && DocumentSha256 == o.DocumentSha256
                && Language == o.Language && EffectiveDate == o.EffectiveDate && AcceptedAtUtc == o.AcceptedAtUtc && AppVersion == o.AppVersion
                && DocumentStatus == o.DocumentStatus && AcceptedTerms == o.AcceptedTerms && AcknowledgedSafetyNotice == o.AcknowledgedSafetyNotice
                && Method == o.Method;
        }
    }

    /// <summary>The local record of Terms acceptances (legal-agreements.json in the data folder). It is never sent anywhere,
    /// never part of settings exports, imports or history backups, and cannot be imported from another PC or account.
    /// Anything unexpected in it counts as no acceptance (fail closed); earlier acceptances are never rewritten.
    ///
    /// Schema 2 (GW-01): a small envelope whose payload is the event list protected with Windows DPAPI for the current
    /// Windows account, with its own purpose label. A copied, edited or hand-made file, a file from another Windows account
    /// and a receipt never count. Schema 1 (plain JSON, GlucoWin 2.10.0) is recognised but never trusted: it cannot show
    /// which account made it, so the Terms are accepted once again, and the old file is kept as one archive copy.
    /// DPAPI protects the stored bytes against copying and changes; it cannot prove who clicked, and a program running
    /// as the same Windows user could still make a record.</summary>
    static class TermsRecord
    {
        public const string FileName = "legal-agreements.json";
        /// <summary>The schema 1 file as it was before the first protected acceptance (one copy, deleted with the record).</summary>
        public const string LegacyArchiveName = "legal-agreements.legacy-v1.json";
        const string AsidePrefix = "legal-agreements.unreadable-";
        /// <summary>Unreadable records set aside for recovery: only the newest few are kept.</summary>
        public const int MaxAside = 3;
        public const int MaxEvents = 50;
        const int MaxFileBytes = 256 * 1024, MaxPlainBytes = 128 * 1024;
        const string Protection = "dpapi-current-user";
        static readonly byte[] Purpose = Encoding.UTF8.GetBytes("GlucoWin/legal-acceptance/v2");
        static readonly UTF8Encoding Strict = new UTF8Encoding(false, true);
        static readonly object lk = new object();

        /// <summary>Legacy: a well-formed schema 1 (unprotected) record, which never counts as acceptance.</summary>
        public enum State { Missing, Valid, Unreadable, Legacy }

        public static string FilePath { get { return Paths.Checked(Path.Combine(Paths.Dir, FileName)); } }

        static readonly string[] Keys = { "event", "agreementVersion", "documentSha256", "language", "effectiveDate", "acceptedAtUtc",
            "appVersion", "documentStatus", "acceptedTerms", "acknowledgedSafetyNotice", "method" };
        static readonly string[] EnvelopeKeys = { "schemaVersion", "protection", "payload" };

        /// <summary>Reads the record. Only a schema 2 record protected for this Windows account is Valid; nothing is changed.</summary>
        public static State Load(out List<TermsAcceptance> list)
        {
            list = new List<TermsAcceptance>();
            lock (lk)
            {
                byte[] plain = null;
                try
                {
                    string f = FilePath;
                    if (!File.Exists(f)) return State.Missing;
                    if (new FileInfo(f).Length > MaxFileBytes) return State.Unreadable; // checked before reading
                    string text = Strict.GetString(File.ReadAllBytes(f));
                    var root = Json.Parse(text) as Dictionary<string, object>;
                    if (root == null || !(Json.Get(root, "schemaVersion") is int)) return State.Unreadable;
                    int schema = (int)Json.Get(root, "schemaVersion");
                    if (schema == 1) return ParseList(root, 1, new List<TermsAcceptance>()) ? State.Legacy : State.Unreadable;
                    if (schema != 2) return State.Unreadable;

                    // the envelope: exactly these keys, each once, and nothing else
                    if (root.Count != EnvelopeKeys.Length || EnvelopeKeys.Any(k => !root.ContainsKey(k))) return State.Unreadable;
                    foreach (var k in EnvelopeKeys)
                        if (Regex.Matches(text, "\"" + k + "\"\\s*:").Count != 1) return State.Unreadable;
                    if (!(root["protection"] is string) || (string)root["protection"] != Protection) return State.Unreadable;
                    var payload = root["payload"] as string;
                    if (payload == null || payload.Length == 0 || payload.Length > MaxFileBytes || payload.Length % 4 != 0
                        || !Regex.IsMatch(payload, "^[A-Za-z0-9+/]+={0,2}$")) return State.Unreadable;
                    byte[] sealedBytes = Convert.FromBase64String(payload);
                    try { plain = ProtectedData.Unprotect(sealedBytes, Purpose, DataProtectionScope.CurrentUser); }
                    catch (CryptographicException)
                    {
                        // changed, cut short, another purpose, or another Windows account: never acceptance
                        Log.E("Terms: the acceptance record cannot be opened with this Windows account");
                        return State.Unreadable;
                    }
                    if (plain.Length > MaxPlainBytes) return State.Unreadable;
                    var inner = Json.Parse(Strict.GetString(plain)) as Dictionary<string, object>;
                    var tmp = new List<TermsAcceptance>();
                    if (inner == null || !ParseList(inner, 2, tmp)) return State.Unreadable;
                    list = tmp;
                    return State.Valid;
                }
                catch (Exception ex)
                {
                    Log.E("Terms: the acceptance record cannot be read (" + ex.GetType().Name + ")");
                    list.Clear();
                    return State.Unreadable;
                }
                finally { if (plain != null) Array.Clear(plain, 0, plain.Length); }
            }
        }

        /// <summary>{"schemaVersion": n, "acceptances": [...]} with exactly these keys and valid events.</summary>
        static bool ParseList(Dictionary<string, object> root, int schema, List<TermsAcceptance> list)
        {
            if (!(Json.Get(root, "schemaVersion") is int) || (int)Json.Get(root, "schemaVersion") != schema) return false;
            if (root.Count != 2 || root.Keys.Any(k => k != "schemaVersion" && k != "acceptances")) return false;
            var arr = Json.Arr(root, "acceptances");
            if (arr == null || arr.Length > MaxEvents) return false;
            foreach (var o in arr)
            {
                var a = Parse(o as Dictionary<string, object>);
                if (a == null) { list.Clear(); return false; }
                list.Add(a);
            }
            return true;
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
                || !Regex.IsMatch(a.Language, "^[a-z]{2,3}$") || !ValidDate(a.EffectiveDate, a.DocumentStatus == "approved")
                || !Regex.IsMatch(a.AppVersion, @"^\d+\.\d+\.\d+$") || (a.DocumentStatus != "approved" && a.DocumentStatus != "draft")
                || !DateTime.TryParseExact(a.AcceptedAtUtc, "yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture,
                       DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out when)) return null;
            return a;
        }

        /// <summary>A real calendar date as yyyy-MM-dd; empty only for a draft.</summary>
        internal static bool ValidDate(string s, bool required)
        {
            if (string.IsNullOrEmpty(s)) return !required;
            DateTime d;
            return Regex.IsMatch(s, @"^\d{4}-\d{2}-\d{2}$")
                && DateTime.TryParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d);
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
                string archive = null;
                if (st == State.Legacy)
                {
                    // the unprotected 2.10.0 record: kept once, as it was, by the same step that swaps the new one in;
                    // never part of the new record
                    archive = Paths.Checked(Path.Combine(Paths.Dir, LegacyArchiveName));
                    list = new List<TermsAcceptance>();
                }
                else if (st == State.Unreadable && File.Exists(f))
                {
                    SetAside(f);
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
                Paths.WriteAtomic(f, Seal(list), archive); // throws when Windows cannot protect it: then nothing is saved in plain text
                // success only when the record on disk now ends with this new acceptance, not an older matching one
                List<TermsAcceptance> back;
                if (Load(out back) != State.Valid || back.Count == 0 || !back[back.Count - 1].SameAs(a) || !back[back.Count - 1].Matches(d))
                    throw new IOException("the acceptance record could not be read back");
                Log.I("Terms: accepted version " + d.Version + " (" + d.Language + ")");
                return a;
            }
        }

        /// <summary>Moves an unreadable record aside under a new name (never through a link), keeping only the newest
        /// MaxAside of them; anything else is left alone.</summary>
        static void SetAside(string f)
        {
            // names sort by time (the clock can repeat within ~15 ms, so a counter follows it); the newest are kept below
            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff");
            string aside = null;
            for (int i = 0; aside == null || File.Exists(aside) || Directory.Exists(aside); i++) // never replaces one already set aside
                aside = Paths.Checked(Path.Combine(Paths.Dir, AsidePrefix + stamp + "-" + i.ToString("D3") + ".json"));
            File.Move(f, aside);
            Log.I("Terms: unreadable acceptance record set aside");
            foreach (var old in AsideFiles().OrderByDescending(x => x, StringComparer.Ordinal).Skip(MaxAside))
                try { File.Delete(Paths.Checked(old)); } catch { }
        }

        static IEnumerable<string> AsideFiles()
        {
            try { return Directory.GetFiles(Paths.Dir, AsidePrefix + "*.json").Where(x => !Paths.IsLink(x)).ToList(); }
            catch { return new List<string>(); }
        }

        /// <summary>Deletes the record (General > About), with the archived 2.10.0 record and any records set aside.
        /// The Terms are asked again before monitoring starts; settings and history are not touched.</summary>
        public static void Delete()
        {
            lock (lk)
            {
                string f = FilePath;
                if (File.Exists(f)) File.Delete(f);
                string arch = Paths.Checked(Path.Combine(Paths.Dir, LegacyArchiveName));
                if (File.Exists(arch)) File.Delete(arch);
                foreach (var x in AsideFiles()) File.Delete(Paths.Checked(x));
                Log.I("Terms: acceptance record deleted");
            }
        }

        /// <summary>The protected file: {"schemaVersion":2,"protection":"dpapi-current-user","payload":"..."}.</summary>
        internal static byte[] Seal(List<TermsAcceptance> list) { return SealText(Serialize(list, 2)); }

        /// <summary>Tests only (and Seal): protects this exact text as the record's payload.</summary>
        internal static byte[] SealText(string inner)
        {
            byte[] plain = Strict.GetBytes(inner);
            try
            {
                string payload = Convert.ToBase64String(ProtectedData.Protect(plain, Purpose, DataProtectionScope.CurrentUser));
                return Strict.GetBytes("{\n  \"schemaVersion\": 2,\n  \"protection\": \"" + Protection + "\",\n  \"payload\": \"" + payload + "\"\n}\n");
            }
            finally { Array.Clear(plain, 0, plain.Length); }
        }

        /// <summary>Tests only: the decrypted event list of a protected file's bytes.</summary>
        internal static string OpenForTest(byte[] file)
        {
            var root = (Dictionary<string, object>)Json.Parse(Strict.GetString(file));
            return Strict.GetString(ProtectedData.Unprotect(Convert.FromBase64String((string)root["payload"]), Purpose, DataProtectionScope.CurrentUser));
        }

        static string Q(string s) { return Json.Ser(s ?? ""); }

        /// <summary>The event list as JSON: schema 2 inside the protected payload; schema 1 was 2.10.0's plain file.</summary>
        public static string Serialize(List<TermsAcceptance> list, int schema = 2)
        {
            var sb = new StringBuilder("{\n  \"schemaVersion\": " + schema + ",\n  \"acceptances\": [");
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
                + "Document status: " + a.DocumentStatus + "\r\n"
                + "Document SHA-256: " + a.DocumentSha256 + "\r\n"
                + "Accepted (UTC, this PC's clock): " + a.AcceptedAtUtc + "\r\n"
                + "GlucoWin version: " + a.AppVersion + "\r\n"
                + "Read and agreed to the Terms: " + (a.AcceptedTerms ? "yes" : "no") + "\r\n"
                + "Acknowledged GlucoWin is supplementary only: " + (a.AcknowledgedSafetyNotice ? "yes" : "no") + "\r\n"
                + "Method: " + a.Method + "\r\n\r\n"
                + "This receipt was generated locally by GlucoWin on this computer. It is not a digital signature and does not\r\n"
                + "identify who accepted; the computer's clock can be changed. It is not proof of identity or of enforceability,\r\n"
                + "and it cannot be used to accept the Terms on any computer.\r\n";
        }
    }

    /// <summary>Decides, before anything is started, whether GlucoWin may run (LEG-03, LEG-05).</summary>
    static class TermsGate
    {
        /// <summary>LegacyRecord: a 2.10.0 (unprotected) record, accepted again once on this PC (GW-01).</summary>
        public enum Result { Accepted, FirstAcceptance, Reacceptance, RecordUnreadable, DocumentInvalid, LegacyRecord }

        /// <summary>privacy: the built-in Privacy Policy, which must verify too (GW-05); null skips that check (tests of the
        /// Terms on their own).</summary>
        public static Result Evaluate(LegalDoc terms, LegalDoc privacy = null)
        {
            if (terms == null || !terms.Valid || terms.Kind != "terms") return Result.DocumentInvalid;
            if (privacy != null && (!privacy.Valid || privacy.Kind != "privacy" || privacy.Approved != terms.Approved)) return Result.DocumentInvalid;
            List<TermsAcceptance> list;
            var st = TermsRecord.Load(out list);
            if (st == TermsRecord.State.Unreadable) return Result.RecordUnreadable;
            if (st == TermsRecord.State.Legacy) return Result.LegacyRecord;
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
            var privacy = Legal.Privacy;
            var r = Evaluate(terms, privacy);
            if (r == Result.Accepted)
            {
                if (s.PublicBetaNoticeSeen < Beta.NoticeRevision) Log.I("Public Beta: notice pending");
                return true;
            }
            if (r == Result.DocumentInvalid)
            {
                Log.E("Terms: the built-in legal documents could not be verified (terms " + (terms == null ? "missing" : terms.Problem ?? "ok")
                    + ", privacy " + (privacy == null ? "missing" : privacy.Problem ?? "ok") + ")");
                Message(I18n.T("Esta copia de GlucoWin está dañada: no se pudieron verificar sus Términos y condiciones o su Política de privacidad incorporados.\n\nDescarga GlucoWin de nuevo desde la página oficial.") + "\n\n" + Beta.KeepPrimary());
                // a copy of the history can still be saved: offline, read-only, not acceptance and not monitoring
                if (HistoryReader.Any(s) && Ask(I18n.T("¿Guardar una copia de tu historial antes de cerrar?")))
                    HistoryExport.Run(null, s);
                return false;
            }
            Log.I(r == Result.FirstAcceptance ? "Terms: acceptance required" : r == Result.Reacceptance ? "Terms: reacceptance required"
                : r == Result.LegacyRecord ? "Terms: earlier record is not protected, acceptance required" : "Terms: acceptance record unreadable, acceptance required");
            bool accepted;
            using (var dlg = new TermsDialog(terms, privacy, r, s, minimized))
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

        /// <summary>Tests only: answers the yes/no questions.</summary>
        internal static Func<string, bool> AskHook;

        static bool Ask(string text)
        {
            if (AskHook != null) return AskHook(text);
            return System.Windows.Forms.MessageBox.Show(text, "GlucoWin", System.Windows.Forms.MessageBoxButtons.YesNo,
                System.Windows.Forms.MessageBoxIcon.Question, System.Windows.Forms.MessageBoxDefaultButton.Button2) == System.Windows.Forms.DialogResult.Yes;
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
        /// <summary>What was read, and what could not be (GW-02). Counts only: no readings are invented or repaired.</summary>
        public class Result
        {
            public List<Tuple<string, string, List<GlucoseValue>>> People = new List<Tuple<string, string, List<GlucoseValue>>>();
            /// <summary>Files that exist but could not be read (e.g. encrypted with another Windows account).</summary>
            public int Unreadable;
            /// <summary>Damaged lines skipped in encrypted files that could otherwise be read (each line can hold many readings).</summary>
            public int DamagedLines;
            /// <summary>Rows in plain files that are not a reading (a header line does not count), or impossible values.</summary>
            public int MalformedRows;
            /// <summary>The same reading in both files (an older version wrote both): kept once. Not damage.</summary>
            public int Duplicates;
            /// <summary>Two different values at the same time: the encrypted file's value is kept, as when GlucoWin loads it.</summary>
            public int Conflicts;
            /// <summary>At least one history file exists.</summary>
            public bool AnyFile;
            /// <summary>Earlier problems recorded for these histories and not yet reviewed (GW-08): readings already missing.</summary>
            public int KnownGaps;
            public int Count { get { return People.Sum(p => p.Item3.Count); } }
            /// <summary>Everything that exists was read. A copy is only "complete" when this is true.</summary>
            public bool Complete { get { return Unreadable == 0 && DamagedLines == 0 && MalformedRows == 0 && KnownGaps == 0; } }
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
                // parts of this history known to be missing since an earlier load (recovery copies not reviewed, GW-08)
                r.KnownGaps += HistoryIntegrity.Open(f.Item1).Count;
                foreach (var ext in new[] { ".dat", ".csv" })
                {
                    string path;
                    try { path = Safe.HistoryPath(f.Item1 + ext); if (!File.Exists(path)) continue; }
                    catch { r.Unreadable++; continue; }
                    r.AnyFile = true;
                    try
                    {
                        if (ext == ".dat") r.DamagedLines += HistoryCrypto.ReadFile(path, list);
                        else r.MalformedRows += DataStore.ParsePlainCounted(File.ReadAllText(path), list);
                    }
                    catch (Exception ex) { r.Unreadable++; Log.E("History export: a file could not be read (" + ex.GetType().Name + ")"); }
                }
                int impossible = list.Count(v => v == null || v.Time <= 0 || !Gl.Valid(v.Mgdl));
                r.MalformedRows += impossible;
                var clean = new List<GlucoseValue>();
                // the same reading can be in both files (an older version wrote both): keep one per time, the first read
                // (encrypted file first, as when GlucoWin loads the history); a different value at the same time is counted
                foreach (var g in list.Where(v => v != null && v.Time > 0 && Gl.Valid(v.Mgdl)).GroupBy(v => v.Time))
                {
                    var first = g.First();
                    foreach (var other in g.Skip(1)) { if (other.Mgdl == first.Mgdl) r.Duplicates++; else r.Conflicts++; }
                    clean.Add(first);
                }
                clean.Sort((a, b) => a.Time.CompareTo(b.Time));
                if (clean.Count > 0) r.People.Add(Tuple.Create(f.Item2, f.Item3, clean));
            }
            Log.I("History export read: " + r.Count + " readings, unreadable files " + r.Unreadable + ", damaged lines " + r.DamagedLines
                + ", malformed rows " + r.MalformedRows + ", known gaps " + r.KnownGaps + ", duplicates " + r.Duplicates + ", conflicts " + r.Conflicts);
            return r;
        }
    }

    /// <summary>Saves a copy of the history read straight from the files (HistoryReader), when the Terms are not
    /// accepted or the built-in documents could not be verified (GW-02). It never calls a copy "complete" when part of
    /// the history could not be read: the user is told, can decline, and a partial copy is named "-partial". The files
    /// themselves are never changed.</summary>
    static class HistoryExport
    {
        /// <summary>Tests only: choose the file (null = cancelled), answer questions, receive messages.</summary>
        internal static Func<string, string> PickHook;
        internal static Func<string, bool> AskHook;
        internal static Action<string> MessageHook;

        /// <summary>True when a copy was saved.</summary>
        public static bool Run(System.Windows.Forms.IWin32Window owner, AppSettings s)
        {
            HistoryReader.Result r;
            try { r = HistoryReader.ReadAll(s); }
            catch (Exception ex) { Log.E("History export: " + ex.GetType().Name); Say(owner, I18n.T("No se pudo guardar la copia: ") + ex.GetType().Name); return false; }
            if (r.Count == 0)
            {
                Say(owner, r.AnyFile
                    ? I18n.T("No se pudo leer ninguna lectura del historial en este PC, así que no se ha guardado ninguna copia. Los archivos del historial no se han modificado.")
                    : I18n.T("No hay lecturas para exportar."));
                return false;
            }
            bool partial = !r.Complete;
            if (partial && !Ask(owner, I18n.T("Parte del historial no se pudo leer en este PC: {0}. La copia estará INCOMPLETA. Los archivos del historial no se modificarán.\n\n¿Guardar una copia parcial de todos modos?", Missing(r))))
                return false;
            string name = "GlucoWin-backup-" + DateTime.Now.ToString("yyyy-MM-dd") + (partial ? "-partial" : "") + ".csv";
            string path = Pick(owner, name);
            if (path == null) return false;
            try { SafeExport.WriteText(path, HistoryBackup.Build(r.People)); }
            catch (ExportRefusedException ex) { Say(owner, ex.UserMessage); return false; }
            catch (Exception ex) { Say(owner, I18n.T("No se pudo guardar la copia: ") + ex.Message); return false; }
            Log.I("History export without monitoring: " + r.Count + " readings" + (partial ? ", partial" : ""));
            Say(owner, (partial
                    ? I18n.T("Copia PARCIAL guardada: {0} lecturas. Faltan las partes del historial que no se pudieron leer.", r.Count)
                    : I18n.T("Copia guardada: {0} lecturas.", r.Count))
                + "\n\n" + I18n.T("El archivo no está cifrado: guárdalo en un lugar seguro."));
            return true;
        }

        /// <summary>What could not be read, in words, e.g. "1 file, 3 damaged blocks".</summary>
        internal static string Missing(HistoryReader.Result r)
        {
            var l = new List<string>();
            if (r.Unreadable > 0) l.Add(I18n.T("archivos ilegibles: {0}", r.Unreadable));
            if (r.DamagedLines > 0) l.Add(I18n.T("bloques dañados: {0}", r.DamagedLines));
            if (r.MalformedRows > 0) l.Add(I18n.T("filas no válidas: {0}", r.MalformedRows));
            if (r.KnownGaps > 0) l.Add(I18n.T("partes que ya no se pudieron leer antes (copias de recuperación): {0}", r.KnownGaps));
            return string.Join(", ", l);
        }

        static string Pick(System.Windows.Forms.IWin32Window owner, string name)
        {
            if (PickHook != null) return PickHook(name);
            using (var dlg = new System.Windows.Forms.SaveFileDialog { Filter = I18n.T("Historial") + " (*.csv)|*.csv", FileName = name,
                Title = I18n.T("Guardar una copia SIN CIFRAR del historial") })
                return dlg.ShowDialog(owner) == System.Windows.Forms.DialogResult.OK ? dlg.FileName : null;
        }

        static bool Ask(System.Windows.Forms.IWin32Window owner, string text)
        {
            if (AskHook != null) return AskHook(text);
            return System.Windows.Forms.MessageBox.Show(owner, text, "GlucoWin", System.Windows.Forms.MessageBoxButtons.YesNo,
                System.Windows.Forms.MessageBoxIcon.Warning, System.Windows.Forms.MessageBoxDefaultButton.Button2) == System.Windows.Forms.DialogResult.Yes;
        }

        static void Say(System.Windows.Forms.IWin32Window owner, string text)
        {
            if (MessageHook != null) { MessageHook(text); return; }
            System.Windows.Forms.MessageBox.Show(owner, text, "GlucoWin");
        }
    }
}
