using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace GlucoPC
{
    /// <summary>The folder with the user's settings, history and log: %APPDATA%\GlucoWin.
    /// Before the rename it was %APPDATA%\GlucoPC: that folder stays in use until MoveOldFolder() moves it,
    /// which runs only when no other copy can be using it (see Program.Main).</summary>
    static class Paths
    {
        public static string Dir { get; private set; }
        static readonly string AppData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        static readonly string NewDir = Path.Combine(AppData, "GlucoWin");
        /// <summary>The data folder of GlucoPC 2.7.0 and older.</summary>
        static readonly string OldDir = Path.Combine(AppData, "GlucoPC");
        static readonly bool Overridden;

        static Paths()
        {
            string over = Environment.GetEnvironmentVariable("GLUCOWIN_DATA");
            if (string.IsNullOrEmpty(over)) over = Environment.GetEnvironmentVariable("GLUCOPC_DATA");
            if (!string.IsNullOrEmpty(over)) { Dir = over; Overridden = true; }
            else Dir = !HasFiles(NewDir) && HasFiles(OldDir) ? OldDir : NewDir;
            try { Directory.CreateDirectory(Dir); } catch { }
        }

        static bool HasFiles(string dir)
        {
            try { return Directory.Exists(dir) && Directory.GetFileSystemEntries(dir).Length > 0; }
            catch { return false; }
        }

        public static string Get(string name) { return Path.Combine(Dir, name); }

        /// <summary>Moves GlucoPC's data folder to GlucoWin's (one rename, so all or nothing) and updates the file paths
        /// saved in the settings (background images, alarm sounds). If the move fails, the old folder stays in use.</summary>
        public static void MoveOldFolder()
        {
            if (Overridden || !string.Equals(Dir, OldDir, StringComparison.OrdinalIgnoreCase)) return;
            try
            {
                if (Directory.Exists(NewDir))
                {
                    if (HasFiles(NewDir)) return;
                    Directory.Delete(NewDir);
                }
                Directory.Move(OldDir, NewDir);
                Dir = NewDir;
            }
            catch (Exception ex) { Log.E("Move data folder " + OldDir + ": " + ex.Message); return; }
            Log.I("Datos movidos de " + OldDir + " a " + NewDir);
            try
            {
                // paths are saved with JSON-escaped backslashes: C:\\Users\\...\\GlucoPC\\fondos\\x.jpg
                string f = Get("settings.json");
                if (!File.Exists(f)) return;
                string text = File.ReadAllText(f);
                string from = OldDir.Replace("\\", "\\\\") + "\\\\", to = NewDir.Replace("\\", "\\\\") + "\\\\";
                if (text.IndexOf(from, StringComparison.OrdinalIgnoreCase) < 0) return;
                text = System.Text.RegularExpressions.Regex.Replace(text, System.Text.RegularExpressions.Regex.Escape(from),
                    to.Replace("$", "$$"), System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                File.WriteAllText(f, text);
                Log.I("Rutas de archivos actualizadas en settings.json");
            }
            catch (Exception ex) { Log.E("Update paths in settings: " + ex.Message); }
        }
    }

    static class Log
    {
        static readonly object Lck = new object();
        public static void I(string m) { W("INFO", m); }
        public static void E(string m) { W("ERROR", m); }

        /// <summary>The current settings' secret values (usernames, passwords, tokens, person names), removed from every
        /// log line. Set once the settings are loaded.</summary>
        public static Func<IEnumerable<string>> Secrets;

        public static string LogFile { get { return Paths.Get("log.txt"); } }

        /// <summary>Deletes the log and its previous copy (General → Data).</summary>
        public static void DeleteAll()
        {
            lock (Lck)
                foreach (var f in new[] { LogFile, LogFile + ".old" })
                    if (File.Exists(f)) File.Delete(f);
        }

        static void W(string lvl, string m)
        {
            try
            {
                IEnumerable<string> secrets = null;
                try { var s = Secrets; if (s != null) secrets = s().ToList(); } catch { }
                m = Safe.Redact(m, secrets);
                lock (Lck)
                {
                    string f = Paths.Get("log.txt");
                    var fi = new FileInfo(f);
                    if (fi.Exists && fi.Length > 1000000) { File.Copy(f, f + ".old", true); File.Delete(f); }
                    File.AppendAllText(f, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " [" + lvl + "] " + m + Environment.NewLine, Encoding.UTF8);
                }
            }
            catch { }
        }
    }

    static class Json
    {
        static JavaScriptSerializer S()
        {
            var s = new JavaScriptSerializer();
            s.MaxJsonLength = int.MaxValue;
            return s;
        }
        public static object Parse(string t) { return S().DeserializeObject(t); }
        public static string Ser(object o) { return S().Serialize(o); }
        public static T De<T>(string t) { return S().Deserialize<T>(t); }

        public static object Get(object o, string key)
        {
            var d = o as Dictionary<string, object>;
            if (d == null) return null;
            object v;
            return d.TryGetValue(key, out v) ? v : null;
        }
        public static bool Has(object o, string key) { return Get(o, key) != null; }
        public static Dictionary<string, object> Obj(object o, string key) { return Get(o, key) as Dictionary<string, object>; }
        public static object[] Arr(object o, string key) { return Get(o, key) as object[]; }
        public static string Str(object o, string key, string def)
        {
            var v = Get(o, key);
            if (v == null) return def;
            if (v is string) return (string)v;
            return Convert.ToString(v, CultureInfo.InvariantCulture);
        }
        public static double Num(object o, string key, double def) { return ToNum(Get(o, key), def); }
        public static double ToNum(object v, double def)
        {
            if (v == null) return def;
            try
            {
                if (v is string)
                {
                    double d;
                    if (double.TryParse(((string)v).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out d)) return d;
                    return def;
                }
                if (v is bool) return def;
                return Convert.ToDouble(v, CultureInfo.InvariantCulture);
            }
            catch { return def; }
        }
        public static bool Bool(object o, string key)
        {
            var v = Get(o, key);
            return v is bool && (bool)v;
        }
    }

    class HttpResult
    {
        public int Code;
        public string Body;
        public string Error = "";
        public bool Ok { get { return Code >= 200 && Code < 300; } }
    }

    static class Http
    {
        static Http()
        {
            try { ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | (SecurityProtocolType)12288; }
            catch { ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12; }
            ServicePointManager.Expect100Continue = false;
        }

        /// <summary>Largest response body read (after decompression), so a broken or hostile server cannot exhaust memory.</summary>
        public const int MaxBody = 32 * 1024 * 1024;

        /// <summary>Sends a request. Redirects are followed only to the same server (and never from https to http),
        /// at most 5 times, so passwords, tokens and secrets in the headers or the address never go to another server.
        /// trustAll skips certificate checks for this request only (callers allow it only for local servers).</summary>
        public static HttpResult Request(string method, string url, Dictionary<string, string> headers, string body, CookieContainer cookies, bool trustAll)
        {
            var r = new HttpResult();
            try
            {
                var cur = new Uri(url);
                for (int hop = 0; ; hop++)
                {
                    using (var resp = Send(method, cur, headers, body, cookies, trustAll))
                    {
                        int code = (int)resp.StatusCode;
                        string loc = resp.Headers[HttpResponseHeader.Location];
                        if (code >= 300 && code < 400 && !string.IsNullOrEmpty(loc))
                        {
                            Uri next;
                            if (!Uri.TryCreate(cur, loc, out next) || !Safe.RedirectAllowed(cur, next))
                            { r.Code = -1; r.Error = I18n.T("Redirección a otro servidor bloqueada por seguridad."); return r; }
                            if (hop >= 5) { r.Code = -1; r.Error = I18n.T("Demasiadas redirecciones."); return r; }
                            // like browsers: 301/302/303 after a POST continue as a GET without the body
                            if (code != 307 && code != 308 && method == "POST") { method = "GET"; body = null; }
                            cur = next;
                            continue;
                        }
                        r.Code = code;
                        r.Body = ReadBody(resp);
                        return r;
                    }
                }
            }
            catch (WebException ex)
            {
                var resp = ex.Response as HttpWebResponse;
                if (resp != null)
                {
                    r.Code = (int)resp.StatusCode;
                    try { r.Body = ReadBody(resp); } catch { }
                    resp.Close();
                }
                else
                {
                    r.Code = -1;
                    r.Error = ex.Message;
                }
            }
            catch (Exception ex)
            {
                r.Code = -1;
                r.Error = ex.Message;
            }
            return r;
        }

        static HttpWebResponse Send(string method, Uri url, Dictionary<string, string> headers, string body, CookieContainer cookies, bool trustAll)
        {
            {
                var req = (HttpWebRequest)WebRequest.Create(url);
                req.AllowAutoRedirect = false;
                req.Method = method;
                req.Timeout = 30000;
                req.ReadWriteTimeout = 30000;
                req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
                req.UserAgent = "GlucoWin/1.0";
                if (cookies != null) req.CookieContainer = cookies;
                if (trustAll) req.ServerCertificateValidationCallback = delegate { return true; };
                if (headers != null)
                {
                    foreach (var kv in headers)
                    {
                        switch (kv.Key.ToLowerInvariant())
                        {
                            case "user-agent": req.UserAgent = kv.Value; break;
                            case "accept": req.Accept = kv.Value; break;
                            case "content-type": req.ContentType = kv.Value; break;
                            case "content-length": break;
                            default: req.Headers[kv.Key] = kv.Value; break;
                        }
                    }
                }
                if (body != null)
                {
                    byte[] b = Encoding.UTF8.GetBytes(body);
                    req.ContentLength = b.Length;
                    using (var s = req.GetRequestStream()) s.Write(b, 0, b.Length);
                }
                else if (method == "POST")
                {
                    req.ContentLength = 0;
                }
                return (HttpWebResponse)req.GetResponse();
            }
        }

        static string ReadBody(HttpWebResponse resp)
        {
            using (var s = resp.GetResponseStream())
            using (var rd = new StreamReader(s, Encoding.UTF8))
            {
                var sb = new StringBuilder();
                var buf = new char[16384];
                int n;
                while ((n = rd.Read(buf, 0, buf.Length)) > 0)
                {
                    if (sb.Length + n > MaxBody) throw new InvalidDataException(I18n.T("Respuesta del servidor demasiado grande."));
                    sb.Append(buf, 0, n);
                }
                return sb.ToString();
            }
        }
    }

    static class Crypto
    {
        static readonly byte[] Entropy = Encoding.UTF8.GetBytes("GlucoPC-v1");
        public static string Sha256Hex(string s) { using (var h = SHA256.Create()) return Hex(h.ComputeHash(Encoding.UTF8.GetBytes(s ?? ""))); }
        public static string Sha1Hex(string s) { using (var h = SHA1.Create()) return Hex(h.ComputeHash(Encoding.UTF8.GetBytes(s ?? ""))); }
        static string Hex(byte[] b)
        {
            var sb = new StringBuilder();
            foreach (var x in b) sb.Append(x.ToString("x2"));
            return sb.ToString();
        }
        public static string Protect(string plain)
        {
            if (string.IsNullOrEmpty(plain)) return "";
            try { return Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(plain), Entropy, DataProtectionScope.CurrentUser)); }
            catch { return ""; }
        }
        public static string Unprotect(string enc)
        {
            if (string.IsNullOrEmpty(enc)) return "";
            try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(enc), Entropy, DataProtectionScope.CurrentUser)); }
            catch { return ""; }
        }
    }

    /// <summary>Glucose helpers (units, formatting, trends) - same rules as GlucoDataHandler.</summary>
    static class Gl
    {
        public const float Factor = 18.0182f;
        public const int Min = 36, Max = 600;
        public static bool Valid(int mg) { return mg >= Min && mg <= Max; }
        public static bool IsMmol(double v) { return v <= Max / Factor; }
        public static int ToMg(double v) { return IsMmol(v) ? (int)Math.Round(v * Factor) : (int)Math.Round(v); }
        public static string Fmt(int mg, bool mmol)
        {
            if (!Valid(mg)) return "---";
            return mmol ? (mg / Factor).ToString("0.0") : mg.ToString();
        }
        public static string Unit(bool mmol) { return mmol ? "mmol/L" : "mg/dL"; }
        public static string FmtDelta(float d, bool mmol)
        {
            if (float.IsNaN(d)) return "--";
            if (mmol) return (d / Factor).ToString("+0.0#;-0.0#;0.0");
            return Math.Round(d, 1).ToString("+0.#;-0.#;0");
        }
        /// <summary>3 = double up, 2 up, 1 45 up, 0 flat, -1, -2, -3 double down, int.MinValue unknown</summary>
        public static int TrendLevel(float rate)
        {
            if (float.IsNaN(rate)) return int.MinValue;
            if (rate >= 3f) return 3;
            if (rate >= 2f) return 2;
            if (rate >= 1f) return 1;
            if (rate > -1f) return 0;
            if (rate > -2f) return -1;
            if (rate > -3f) return -2;
            return -3;
        }
        public static string ArrowChar(float rate)
        {
            switch (TrendLevel(rate))
            {
                case 3: return "⇈";
                case 2: return "↑";
                case 1: return "↗";
                case 0: return "→";
                case -1: return "↘";
                case -2: return "↓";
                case -3: return "⇊";
                default: return "?";
            }
        }
        public static float RateFromLabel(string l)
        {
            switch (l ?? "")
            {
                case "DoubleDown": return -4f;
                case "SingleDown": return -2f;
                case "FortyFiveDown": return -1f;
                case "Flat": return 0f;
                case "FortyFiveUp": return 1f;
                case "SingleUp": return 2f;
                case "DoubleUp": return 4f;
                default: return float.NaN;
            }
        }
        public static bool Use24 = true;
        /// <summary>Time in 24 h or 12 h (a. m./p. m.) format.</summary>
        public static string T(DateTime d, bool seconds)
        {
            if (Use24) return d.ToString(seconds ? "HH:mm:ss" : "HH:mm");
            return d.ToString(seconds ? "h:mm:ss" : "h:mm") + " " + (d.Hour < 12 ? I18n.T("a. m.") : I18n.T("p. m."));
        }
        public static string T(long ms) { return T(Local(ms), false); }
        public static long Now() { return DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(); }
        public static DateTime Local(long ms) { return DateTimeOffset.FromUnixTimeMilliseconds(ms).LocalDateTime; }
        public static long FromDate(DateTime d)
        {
            if (d.Kind == DateTimeKind.Unspecified) d = DateTime.SpecifyKind(d, DateTimeKind.Local);
            return new DateTimeOffset(d).ToUnixTimeMilliseconds();
        }
        public static string Ago(long time, long now)
        {
            long min = (now - time) / 60000;
            if (min < 1) return I18n.T("<1 min");
            if (min < 60) return min + I18n.T(" min");
            if (min < 48 * 60) return (min / 60) + " h";
            return (min / 1440) + " d";
        }
    }

    class GlucoseValue
    {
        public long Time;
        public int Mgdl;
        public GlucoseValue(long t, int m) { Time = t; Mgdl = m; }
    }

    class Reading
    {
        public long Time;
        public int Mgdl;
        public float Rate = float.NaN;
        public float Delta = float.NaN;
        public float Iob = float.NaN;
        public float Cob = float.NaN;
        public string Serial = "";
        public string Patient = "";
        public long SensorStart;
        public string Source = "";
    }

    /// <summary>Local glucose history, persisted as CSV (time;mg/dL per line). How long it is kept follows the settings (Cutoff).</summary>
    class DataStore
    {
        /// <summary>Oldest reading time to keep (unix ms) at a given "now"; 0 or less keeps everything. Set from the settings at start-up.</summary>
        public static Func<long, long> Cutoff = now => now - 8L * 24 * 3600000;

        readonly object lck = new object();
        List<GlucoseValue> vals = new List<GlucoseValue>();
        // File sync: new readings at the end are appended to the file. An insert in the middle, a clear,
        // or many readings pruned since the last full write make the next Save rewrite the whole file.
        int appended;
        bool rewrite;
        int pruned;
        public volatile Reading Current;
        /// <summary>History file (one per person).</summary>
        public string FileName = "history.csv";

        public long LastTime { get { lock (lck) return vals.Count > 0 ? vals[vals.Count - 1].Time : 0; } }
        public long FirstTime { get { lock (lck) return vals.Count > 0 ? vals[0].Time : 0; } }

        public void Add(IEnumerable<GlucoseValue> list)
        {
            if (Closed) return;
            lock (lck)
            {
                foreach (var v in list)
                    if (Gl.Valid(v.Mgdl) && v.Time > 0) Insert(v);
                Prune();
            }
        }

        void Insert(GlucoseValue v)
        {
            int idx = vals.Count;
            while (idx > 0 && vals[idx - 1].Time > v.Time) idx--;
            if (idx > 0 && v.Time - vals[idx - 1].Time < 30000) return;
            if (idx < vals.Count && vals[idx].Time - v.Time < 30000) return;
            vals.Insert(idx, v);
            if (idx == vals.Count - 1) appended++; else rewrite = true;
        }

        /// <summary>Index of the first reading at or after t (vals is sorted by time).</summary>
        int LowerBound(long t)
        {
            int lo = 0, hi = vals.Count;
            while (lo < hi) { int mid = (lo + hi) >> 1; if (vals[mid].Time < t) lo = mid + 1; else hi = mid; }
            return lo;
        }

        void Prune()
        {
            long lim = Cutoff(Gl.Now());
            if (lim <= 0) return;
            int n = LowerBound(lim);
            if (n == 0) return;
            vals.RemoveRange(0, n);
            pruned += n;
            // old lines left in the file are skipped on load; clean the file up once they add up
            if (pruned > Math.Max(500, vals.Count / 10)) rewrite = true;
        }

        /// <summary>Applies the current Cutoff now and rewrites the file (after the user shortens the history).</summary>
        public void PruneNow()
        {
            lock (lck) { Prune(); rewrite = true; }
            Save();
        }

        /// <summary>Number of stored readings older than t.</summary>
        public int CountBefore(long t) { lock (lck) return LowerBound(t); }

        public void Clear()
        {
            lock (lck) { vals.Clear(); appended = 0; rewrite = true; }
            Current = null;
            Save();
            // the history may also be in the other form (plain and encrypted): clearing means both
            lock (flk)
                try { string other = UseDat ? CsvFile : DatFile; if (File.Exists(other)) File.Delete(other); }
                catch (Exception ex) { Log.E("Clear history: " + ex.Message); }
        }

        public List<GlucoseValue> Range(long from, long to)
        {
            lock (lck)
            {
                int i = LowerBound(from), j = to == long.MaxValue ? vals.Count : LowerBound(to + 1);
                return vals.GetRange(i, Math.Max(0, j - i));
            }
        }

        /// <summary>Delta like GDH: 5 minute delta, or delta per minute.</summary>
        public float Delta(long time, int mg, bool five)
        {
            lock (lck)
            {
                GlucoseValue best = null;
                if (five)
                {
                    long target = time - 300000;
                    long bestDiff = long.MaxValue;
                    for (int i = LowerBound(target - 150000); i < vals.Count && vals[i].Time < time - 60000; i++)
                    {
                        var v = vals[i];
                        long diff = Math.Abs(v.Time - target);
                        if (diff < bestDiff && diff <= 150000) { bestDiff = diff; best = v; }
                    }
                    if (best == null) return float.NaN;
                    double dt = (time - best.Time) / 60000.0;
                    return (float)Math.Round((mg - best.Mgdl) * 5.0 / dt, 1);
                }
                for (int i = vals.Count - 1; i >= 0; i--)
                {
                    var v = vals[i];
                    if (v.Time > time - 30000) continue;
                    if (time - v.Time > 6 * 60000) break;
                    best = v;
                    break;
                }
                if (best == null) return float.NaN;
                double dtm = (time - best.Time) / 60000.0;
                return (float)Math.Round((mg - best.Mgdl) / dtm, 1);
            }
        }

        // ---------- files: plain history*.csv or encrypted history*.dat ----------

        /// <summary>Keep the history encrypted (history*.dat) instead of plain text; set from the settings at start-up.</summary>
        public static volatile bool Encrypt = true;
        /// <summary>Set when plain history was converted to an encrypted file this run (for the one-time notice).</summary>
        public static volatile bool ConvertedToEncrypted;
        // file access (engine threads and the window), one lock per history file: stores are re-created when the people change
        static readonly Dictionary<string, object> fileLocks = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        object flk { get { lock (fileLocks) { object o; if (!fileLocks.TryGetValue(Stem, out o)) fileLocks[Stem] = o = new object(); return o; } } }
        bool datBroken; // the encrypted file could not be read this run for another reason: never written to, plain is used
        /// <summary>The engine that owned this store stopped (people changed, or GlucoWin is closing): a poll still running
        /// must not write any more, because a new store may already own the file, or the person was removed.</summary>
        public volatile bool Closed;

        string Stem { get { return Path.GetFileNameWithoutExtension(FileName); } }
        string CsvFile { get { return Safe.HistoryPath(Stem + ".csv"); } }
        string DatFile { get { return Safe.HistoryPath(Stem + ".dat"); } }
        /// <summary>Encrypted, unless that is off or cannot be used on this PC: then plain text, so no reading is lost.</summary>
        bool UseDat { get { return Encrypt && !datBroken && HistoryCrypto.Available(); } }

        /// <summary>Deletes a person's history files (plain and encrypted).</summary>
        public static void DeleteFiles(string fileName)
        {
            string stem = Path.GetFileNameWithoutExtension(fileName ?? "");
            foreach (var ext in new[] { ".csv", ".dat" })
                try { var f = Safe.HistoryPath(stem + ext); if (File.Exists(f)) File.Delete(f); } catch { }
        }

        /// <summary>Reads "time;mg/dL" lines.</summary>
        internal static void ParsePlain(string text, List<GlucoseValue> list)
        {
            foreach (var line in text.Split('\n'))
            {
                var p = line.TrimEnd('\r').Split(';');
                long t; int m;
                if (p.Length >= 2 && long.TryParse(p[0], out t) && int.TryParse(p[1], out m)) list.Add(new GlucoseValue(t, m));
            }
        }

        static string PlainText(IList<GlucoseValue> list, int from, int count)
        {
            var sb = new StringBuilder();
            for (int i = from; i < from + count; i++) sb.Append(list[i].Time).Append(';').Append(list[i].Mgdl).Append('\n');
            return sb.ToString();
        }

        /// <summary>Writes the whole file to a temporary file first, then puts it in place in one step.</summary>
        static void WriteAll(string f, IList<GlucoseValue> list, bool enc)
        {
            string text;
            if (!enc) text = PlainText(list, 0, list.Count);
            else
            {
                var sb = new StringBuilder(HistoryCrypto.HeaderLine()).Append('\n');
                for (int i = 0; i < list.Count; i += 4096)
                    sb.Append(HistoryCrypto.EncryptLine(Encoding.ASCII.GetBytes(PlainText(list, i, Math.Min(4096, list.Count - i))))).Append('\n');
                text = sb.ToString();
            }
            var bytes = Encoding.ASCII.GetBytes(text);
            using (var fs = new FileStream(f + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
            {
                fs.Write(bytes, 0, bytes.Length);
                fs.Flush(true); // on disk before it replaces the old file, so a power cut cannot leave an empty history
            }
            if (File.Exists(f)) File.Replace(f + ".tmp", f, null);
            else File.Move(f + ".tmp", f);
        }

        static void AppendTo(string f, IList<GlucoseValue> list, bool enc)
        {
            string text = PlainText(list, 0, list.Count);
            if (enc) text = HistoryCrypto.EncryptLine(Encoding.ASCII.GetBytes(text)) + "\n";
            using (var fs = new FileStream(f, FileMode.Open, FileAccess.ReadWrite))
            {
                // after a crash the last line may be cut short: start on a new line then
                if (fs.Length > 0) { fs.Seek(-1, SeekOrigin.End); if (fs.ReadByte() != '\n') text = "\n" + text; }
                fs.Seek(0, SeekOrigin.End);
                var b = Encoding.ASCII.GetBytes(text);
                fs.Write(b, 0, b.Length);
            }
        }

        static bool Same(List<GlucoseValue> a, List<GlucoseValue> b)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++) if (a[i].Time != b[i].Time || a[i].Mgdl != b[i].Mgdl) return false;
            return true;
        }

        public void Load()
        {
            try
            {
                var list = new List<GlucoseValue>();
                bool hasCsv, hasDat;
                int damaged = 0;
                lock (flk)
                {
                    string dat = DatFile, csv = CsvFile;
                    hasDat = File.Exists(dat);
                    if (hasDat)
                    {
                        try { damaged = HistoryCrypto.ReadFile(dat, list); }
                        catch (HistoryKeyException ex)
                        {
                            if (ex.SetAside)
                            {
                            // the file was encrypted with another key (copied from another PC or account) or is not ours:
                            // set aside, never overwritten
                            string aside = dat + ".unreadable-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                            try { File.Move(dat, aside); Log.E("Historial cifrado ilegible en este PC (" + ex.Message + "): guardado aparte como " + Path.GetFileName(aside)); }
                            catch (Exception mx) { datBroken = true; Log.E("Historial cifrado ilegible y no se pudo apartar: " + mx.Message); }
                                hasDat = File.Exists(dat);
                            }
                            else
                            {
                            // the key cannot be used right now: the file stays exactly as it is, plain text is used meanwhile
                            datBroken = true;
                            Log.E("Historial cifrado: " + ex.Message + "; se conserva sin cambios");
                            }
                        }
                        catch (Exception ex) { datBroken = true; Log.E("No se pudo leer el historial cifrado: " + ex.Message); }
                    }
                    hasCsv = File.Exists(csv);
                    if (hasCsv) ParsePlain(File.ReadAllText(csv), list);
                }
                Add(list.OrderBy(v => v.Time));
                lock (lck)
                {
                    // what was read is on disk already; lines dropped (expired or duplicates) count towards a clean-up rewrite
                    appended = 0;
                    rewrite = damaged > 0;
                    pruned = Math.Max(0, list.Count - vals.Count);
                    if (pruned > Math.Max(500, vals.Count / 10)) rewrite = true;
                    if (vals.Count > 0)
                    {
                        var last = vals[vals.Count - 1];
                        var r = new Reading { Time = last.Time, Mgdl = last.Mgdl, Source = "historial" };
                        r.Delta = float.NaN;
                        Current = r;
                    }
                }
                if (damaged > 0)
                {
                    // the next save rewrites the file without the damaged blocks: keep a copy of it as it was
                    Log.E("Historial: " + damaged + " bloques dañados omitidos");
                    lock (flk)
                        try { File.Copy(DatFile, DatFile + ".damaged-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"), false); }
                        catch (Exception ex) { Log.E("Copia del historial dañado: " + ex.Message); }
                }
                if (Current != null)
                {
                    Current.Delta = Delta(Current.Time, Current.Mgdl, true);
                    if (!float.IsNaN(Current.Delta)) Current.Rate = Current.Delta / 5f;
                }
                // in the other form than the settings say, or in both (an older version wrote plain text): convert
                if (!datBroken && (hasCsv && hasDat || hasCsv && Encrypt || hasDat && !Encrypt)) Convert();
            }
            catch (Exception ex) { Log.E("Load history: " + ex.Message); }
        }

        /// <summary>Stores the whole history in the form the settings say: writes it, reads it back and compares every
        /// reading, and only then deletes the other file. On any problem nothing is deleted (tried again at the next start).</summary>
        public bool Convert()
        {
            if (Closed) return false;
            lock (flk)
            {
                List<GlucoseValue> snap;
                lock (lck) { snap = new List<GlucoseValue>(vals); appended = 0; rewrite = false; pruned = 0; }
                bool toDat = UseDat;
                string target = toDat ? DatFile : CsvFile, other = toDat ? CsvFile : DatFile;
                try
                {
                    WriteAll(target, snap, toDat);
                    var back = new List<GlucoseValue>();
                    int bad = 0;
                    if (toDat) bad = HistoryCrypto.ReadFile(target, back); else ParsePlain(File.ReadAllText(target), back);
                    if (bad != 0 || !Same(snap, back)) throw new Exception("the written file does not match");
                    bool hadOther = File.Exists(other);
                    if (hadOther && !(toDat == false && datBroken)) File.Delete(other);
                    if (hadOther)
                    {
                        Log.I(toDat ? "Historial cifrado (" + snap.Count + " lecturas)" : "Historial guardado sin cifrar (" + snap.Count + " lecturas)");
                        if (toDat) ConvertedToEncrypted = true;
                    }
                    return true;
                }
                catch (Exception ex)
                {
                    lock (lck) rewrite = true;
                    Log.E("No se pudo convertir el historial (se reintentará): " + ex.Message);
                    return false;
                }
            }
        }

        /// <summary>Adds readings (from a restored backup). Returns how many were new.</summary>
        public int Merge(IEnumerable<GlucoseValue> list)
        {
            int added = 0;
            if (Closed) return 0;
            var add = list.Where(v => v != null && Gl.Valid(v.Mgdl) && v.Time > 0).OrderBy(v => v.Time).ToList();
            lock (lck)
            {
                // one pass over both sorted lists (a restore can hold years of readings): existing readings always stay,
                // a new one is skipped when it is within 30 s of a kept one, as when readings arrive
                var res = new List<GlucoseValue>(vals.Count + add.Count);
                int i = 0;
                foreach (var v in add)
                {
                    while (i < vals.Count && vals[i].Time <= v.Time) res.Add(vals[i++]);
                    if (res.Count > 0 && v.Time - res[res.Count - 1].Time < 30000) continue;
                    if (i < vals.Count && vals[i].Time - v.Time < 30000) continue;
                    res.Add(v);
                    added++;
                }
                while (i < vals.Count) res.Add(vals[i++]);
                if (added > 0) { vals = res; rewrite = true; }
                Prune();
                if (added > 0)
                {
                    var r = vals.Count > 0 ? vals[vals.Count - 1] : null;
                    if (r != null && (Current == null || r.Time > Current.Time)) Current = new Reading { Time = r.Time, Mgdl = r.Mgdl, Source = "historial", Delta = float.NaN };
                }
            }
            Save();
            return added;
        }

        /// <summary>Writes new readings to the file: appends them when they are all newer than what is on disk, otherwise rewrites the file.</summary>
        public void Save()
        {
            if (Closed) return;
            try
            {
                lock (flk)
                {
                    bool toDat = UseDat;
                    string f = toDat ? DatFile : CsvFile;
                    List<GlucoseValue> part;
                    bool full;
                    lock (lck)
                    {
                        full = rewrite || appended > vals.Count || !File.Exists(f);
                        if (!full && appended == 0) return;
                        part = full ? new List<GlucoseValue>(vals) : vals.GetRange(vals.Count - appended, appended);
                        appended = 0;
                        rewrite = false;
                        if (full) pruned = 0;
                    }
                    try
                    {
                        if (full) WriteAll(f, part, toDat);
                        else AppendTo(f, part, toDat);
                    }
                    catch { lock (lck) rewrite = true; throw; } // the file may be incomplete: write it whole next time
                }
            }
            catch (Exception ex) { Log.E("Save history: " + ex.Message); }
        }
    }

    class Stats
    {
        /// <summary>GMI in IFCC units (mmol/mol) from GMI in % (NGSP): mmol/mol = 10.929 * (% - 2.15).</summary>
        public static double GmiMmolMol(double gmiPercent) { return 10.929 * (gmiPercent - 2.15); }

        public int Count;
        public double Avg, Sd, Cv, Gmi, VeryLow, Low, InRange, High, VeryHigh;

        public static Stats Compute(List<GlucoseValue> v, int targetMin, int targetMax)
        {
            var s = new Stats();
            s.Count = v.Count;
            if (v.Count == 0) return s;
            s.Avg = v.Average(x => (double)x.Mgdl);
            double avg = s.Avg;
            s.Sd = Math.Sqrt(v.Sum(x => (x.Mgdl - avg) * (x.Mgdl - avg)) / v.Count);
            s.Cv = s.Avg > 0 ? s.Sd / s.Avg * 100 : 0;
            s.Gmi = 3.31 + 0.02392 * s.Avg;
            double n = v.Count;
            s.VeryLow = v.Count(x => x.Mgdl < 54) * 100 / n;
            s.Low = v.Count(x => x.Mgdl >= 54 && x.Mgdl < targetMin) * 100 / n;
            s.InRange = v.Count(x => x.Mgdl >= targetMin && x.Mgdl <= targetMax) * 100 / n;
            s.High = v.Count(x => x.Mgdl > targetMax && x.Mgdl <= 250) * 100 / n;
            s.VeryHigh = v.Count(x => x.Mgdl > 250) * 100 / n;
            return s;
        }
    }
}
