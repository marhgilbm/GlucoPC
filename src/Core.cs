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
            // never stops start-up: an offline network folder or a malformed GLUCOWIN_DATA fails later, file by file
            try { DirIsLink = IsLink(Dir); } catch { }
            CleanTemp();
        }

        /// <summary>The data folder itself is a link (junction or symbolic link). Allowed, since people move folders this
        /// way on purpose, but logged at start-up so it is visible; the files inside are still never links.</summary>
        public static bool DirIsLink { get; private set; }

        static bool HasFiles(string dir)
        {
            try { return Directory.Exists(dir) && Directory.GetFileSystemEntries(dir).Length > 0; }
            catch { return false; }
        }

        public static string Get(string name) { return Path.Combine(Dir, name); }

        /// <summary>Holds the data folder for this copy of GlucoWin (A10, F08). The single-instance lock only covers one
        /// Windows session, so the same account signed in twice (for example on the console and by remote desktop) could
        /// otherwise run two copies on the same history files. Returns false only when another copy holds the folder
        /// (after waiting up to waitMs, e.g. for a copy that is closing). When the lock cannot be made for any other reason,
        /// returns true without a lock (lck null): GlucoWin still starts, as before.</summary>
        internal static bool LockData(int waitMs, out FileStream lck)
        {
            lck = null;
            var until = DateTime.UtcNow.AddMilliseconds(waitMs);
            while (true)
            {
                try
                {
                    string p = Checked(Get("instance.lock")); // never a link (R-07)
                    lck = new FileStream(p, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.None);
                    return true;
                }
                catch (IOException ex)
                {
                    int code = ex.HResult & 0xFFFF;
                    if (code != 32 && code != 33) { Log.E("Bloqueo de la carpeta de datos no disponible (" + ex.GetType().Name + ")"); return true; }
                    if (DateTime.UtcNow >= until) return false; // sharing or lock violation: another copy has it
                    System.Threading.Thread.Sleep(250);
                }
                catch (Exception ex) { Log.E("Bloqueo de la carpeta de datos no disponible (" + ex.GetType().Name + ")"); return true; }
            }
        }

        // ---------- safe files in the data folder (R-07) ----------

        /// <summary>The full path of a file directly in the data folder, checked: names that would leave the folder are
        /// refused, and so is a file that is a link (symbolic link or junction). GlucoWin never reads or writes its data
        /// through a link. A file that does not exist yet is fine.</summary>
        public static string Checked(string path)
        {
            string dir = Path.GetFullPath(Dir).TrimEnd(Path.DirectorySeparatorChar);
            string full = Path.GetFullPath(path);
            if (!string.Equals(Path.GetDirectoryName(full), dir, StringComparison.OrdinalIgnoreCase))
                throw new IOException("not a file of GlucoWin's data folder: " + Path.GetFileName(full));
            if (IsLink(full)) throw new IOException("refusing a link in GlucoWin's data folder: " + Path.GetFileName(full));
            return full;
        }

        /// <summary>True when the path is a symbolic link or junction (the link itself, never what it points to).</summary>
        public static bool IsLink(string path)
        {
            try { return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0; }
            catch (FileNotFoundException) { return false; }
            catch (DirectoryNotFoundException) { return false; }
        }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, Pack = 4)] // BY_HANDLE_FILE_INFORMATION
        struct FileInfoByHandle
        {
            public uint Attributes; public long Created, Accessed, Written;
            public uint Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
        }
        [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
        static extern bool GetFileInformationByHandle(Microsoft.Win32.SafeHandles.SafeFileHandle h, out FileInfoByHandle info);

        /// <summary>Refuses to change a file in place when it has other names (hard links): the change would also land
        /// in the other file. Replacing it as a whole (WriteAtomic) is fine, and gives it its own data again.</summary>
        public static void RefuseHardLinks(FileStream fs)
        {
            if (HasHardLinks(fs))
                throw new IOException("refusing to change a file with other names (hard links): " + Path.GetFileName(fs.Name));
        }

        /// <summary>The open file has other names (hard links).</summary>
        public static bool HasHardLinks(FileStream fs)
        {
            FileInfoByHandle i;
            return GetFileInformationByHandle(fs.SafeFileHandle, out i) && i.Links > 1;
        }

        /// <summary>Which file this is (volume and file number) and how many names it has; false when Windows cannot say
        /// (callers that must be sure then refuse, GW-10).</summary>
        internal static bool Identity(FileStream fs, out string id, out uint links)
        {
            FileInfoByHandle i;
            id = null; links = 0;
            if (!GetFileInformationByHandle(fs.SafeFileHandle, out i)) return false;
            id = i.Volume.ToString("X8") + ":" + i.IndexHigh.ToString("X8") + i.IndexLow.ToString("X8");
            links = i.Links;
            return true;
        }

        /// <summary>Writes a data file all at once: into a new temporary file with a random name (never an existing file
        /// or link), on disk before it is swapped in. A crash leaves the old file or the new one, never half of one.
        /// backup (optional, a data-folder file) keeps the previous file; replace = false refuses an existing file.</summary>
        public static void WriteAtomic(string path, byte[] data, string backup = null, bool replace = true)
        {
            path = Checked(path);
            if (backup != null) backup = Checked(backup);
            string tmp = Path.Combine(Path.GetDirectoryName(path), "~" + Path.GetFileName(path) + "." + Guid.NewGuid().ToString("N").Substring(0, 12) + ".tmp");
            try
            {
                using (var fs = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    fs.Write(data, 0, data.Length);
                    fs.Flush(true);
                }
                if (File.Exists(path))
                {
                    if (!replace) throw new IOException("already exists: " + Path.GetFileName(path));
                    File.Replace(tmp, path, backup, true);
                }
                else File.Move(tmp, path); // also fails if the file appeared meanwhile: nothing is replaced then
            }
            catch
            {
                // if a failed swap left no file at the path, the temporary file is the only copy on disk: keep it
                try { if (File.Exists(path) && File.Exists(tmp)) File.Delete(tmp); } catch { }
                throw;
            }
        }

        /// <summary>The temporary files WriteAtomic makes: "~" + the file's name + "." + 12 hex digits + ".tmp".</summary>
        static readonly System.Text.RegularExpressions.Regex TempName = new System.Text.RegularExpressions.Regex(@"^~(.+)\.[0-9a-f]{12}\.tmp$");

        /// <summary>Removes temporary files left in the data folder by a crash (A11): only names WriteAtomic makes, older
        /// than ten minutes, never links, and only when the file they were for exists. When it does not (a swap that
        /// failed half way), the temporary file may be the only copy of that data: it is kept, and logged.</summary>
        public static void CleanTemp()
        {
            try
            {
                foreach (var f in Directory.GetFiles(Dir, "~*.tmp"))
                {
                    var fi = new FileInfo(f);
                    var m = TempName.Match(fi.Name);
                    if (!m.Success || (fi.Attributes & FileAttributes.ReparsePoint) != 0 || fi.LastWriteTimeUtc > DateTime.UtcNow.AddMinutes(-10)) continue;
                    if (!File.Exists(Path.Combine(Dir, m.Groups[1].Value))) { Log.E("Archivo temporal conservado (puede ser la única copia): " + fi.Name); continue; }
                    try { fi.Delete(); } catch { }
                }
            }
            catch { }
        }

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
                string f = Checked(Get("settings.json"));
                if (!File.Exists(f)) return;
                string text = File.ReadAllText(f);
                string from = OldDir.Replace("\\", "\\\\") + "\\\\", to = NewDir.Replace("\\", "\\\\") + "\\\\";
                if (text.IndexOf(from, StringComparison.OrdinalIgnoreCase) < 0) return;
                text = System.Text.RegularExpressions.Regex.Replace(text, System.Text.RegularExpressions.Regex.Escape(from),
                    to.Replace("$", "$$"), System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                WriteAtomic(f, new UTF8Encoding(false).GetBytes(text));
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

        /// <summary>Every message is one log line (E08): line breaks and other control characters in text from a server or
        /// a file can never add lines that look like GlucoWin's own. Stack traces keep their parts, separated by " | ".</summary>
        internal static string OneLine(string m)
        {
            if (m == null) return "";
            var sb = new StringBuilder(Math.Min(m.Length, 8000));
            for (int i = 0; i < m.Length && sb.Length < 8000; i++)
            {
                char c = m[i];
                if (c == '\r') continue;
                if (c == '\n') sb.Append(" | ");
                else if (char.IsControl(c) || c == '\u2028' || c == '\u2029' || c == '\u0085') sb.Append(' ');
                else sb.Append(c);
            }
            return sb.ToString();
        }

        static void W(string lvl, string m)
        {
            try
            {
                IEnumerable<string> secrets = null;
                try { var s = Secrets; if (s != null) secrets = s().ToList(); } catch { }
                m = OneLine(Safe.Redact(m, secrets));
                lock (Lck)
                {
                    // never through a link, and never into a file with other names (R-07)
                    string f = Paths.Checked(Paths.Get("log.txt")), old = Paths.Checked(f + ".old");
                    var fi = new FileInfo(f);
                    if (fi.Exists && fi.Length > 1000000) { if (File.Exists(old)) File.Delete(old); File.Move(f, old); }
                    var line = Encoding.UTF8.GetBytes(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " [" + lvl + "] " + m + Environment.NewLine);
                    bool linked;
                    using (var fs = new FileStream(f, FileMode.Append, FileAccess.Write, FileShare.Read))
                        if (!(linked = Paths.HasHardLinks(fs))) fs.Write(line, 0, line.Length);
                    if (linked)
                    {
                        // the log has other names: move it aside like a full log, and go on in a new file of its own
                        if (File.Exists(old)) File.Delete(old);
                        File.Move(f, old);
                        using (var fs = new FileStream(f, FileMode.CreateNew, FileAccess.Write, FileShare.Read)) fs.Write(line, 0, line.Length);
                    }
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

        /// <summary>True when two JSON texts hold the same values. Key order inside objects is ignored (JavaScriptSerializer
        /// does not always write properties in the same order); list order, types and values are compared. Missing or broken
        /// text never matches.</summary>
        public static bool SameValues(string a, string b)
        {
            if (a == null || b == null) return false;
            try { return Canon(Parse(a)) == Canon(Parse(b)); } catch { return false; }
        }

        static string Canon(object o)
        {
            var d = o as Dictionary<string, object>;
            if (d != null)
            {
                var keys = new List<string>(d.Keys);
                keys.Sort(StringComparer.Ordinal);
                var parts = new List<string>();
                foreach (var k in keys) parts.Add(Ser(k) + ":" + Canon(d[k]));
                return "{" + string.Join(",", parts) + "}";
            }
            var l = o as System.Collections.IList;
            if (l != null)
            {
                var parts = new List<string>();
                foreach (var x in l) parts.Add(Canon(x));
                return "[" + string.Join(",", parts) + "]";
            }
            return Ser(o);
        }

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

    /// <summary>Counts every outgoing connection attempt (providers, PhoneBox, updates). Used by the tests to show that
    /// nothing connects before the Terms are accepted; nothing is recorded about where or what.</summary>
    static class Net
    {
        static int attempts;
        public static int Attempts { get { return System.Threading.Volatile.Read(ref attempts); } }
        public static void Count() { System.Threading.Interlocked.Increment(ref attempts); }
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
            var clock = System.Diagnostics.Stopwatch.StartNew(); // the whole request, redirects included, has a limit (C07)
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
                            if (clock.ElapsedMilliseconds > TotalMs) throw new TimeoutException(I18n.T("El servidor tarda demasiado en responder."));
                            // like browsers: 301/302/303 after a POST continue as a GET without the body
                            if (code != 307 && code != 308 && method == "POST") { method = "GET"; body = null; }
                            cur = next;
                            continue;
                        }
                        r.Code = code;
                        r.Body = ReadBody(resp, clock);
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
                    try { r.Body = ReadBody(resp, clock); } catch { }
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
                Net.Count();
                var req = (HttpWebRequest)WebRequest.Create(url);
                req.AllowAutoRedirect = false;
                req.Method = method;
                req.Timeout = 30000;
                req.ReadWriteTimeout = 30000;
                req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
                req.UserAgent = "GlucoWin/1.0";
                // this PC or the home network: straight there, never through a proxy that would see the API secret over
                // plain http (C05)
                if (Safe.IsLocalHost(url.Host)) req.Proxy = null;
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

        /// <summary>Longest a whole request may take, however slowly a server sends (C07).</summary>
        internal static int TotalMs = 120000;

        static string ReadBody(HttpWebResponse resp, System.Diagnostics.Stopwatch clock)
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
                    if (clock.ElapsedMilliseconds > TotalMs) throw new TimeoutException(I18n.T("El servidor tarda demasiado en responder."));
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
        // GW-CALC-06: a provider value is converted only from the unit its source is known to use. The size of a value never
        // decides its unit (a mg/dL status code such as 5 must never become 90 mg/dL). Missing, non-finite, zero or negative
        // values are not readings (0); the caller then checks Valid.
        static bool Real(double v) { return !double.IsNaN(v) && !double.IsInfinity(v) && v > 0 && v < 1e6; }
        /// <summary>mg/dL from a value known to be in mg/dL (0 = not a reading).</summary>
        public static int FromMgdl(double v) { return Real(v) ? (int)Math.Round(v) : 0; }
        /// <summary>mg/dL from a value known to be in mmol/L (0 = not a reading).</summary>
        public static int FromMmol(double v) { return Real(v) && v < 1000 ? (int)Math.Round(v * Factor) : 0; }
        /// <summary>A glucose amount as text for a label or a bin edge: like Fmt, but without the check that it is a valid
        /// reading (an edge such as 30 or 610 mg/dL must still show).</summary>
        public static string FmtEdge(double mg, bool mmol)
        {
            return mmol ? (mg / Factor).ToString("0.0") : Math.Round(mg).ToString("0");
        }
        public static string Fmt(int mg, bool mmol)
        {
            if (!Valid(mg)) return "---";
            return mmol ? (mg / Factor).ToString("0.0") : mg.ToString();
        }

        /// <summary>GW-CALC-11: a mean or other aggregate in the unit shown, converted from the unrounded mg/dL value before
        /// rounding (100.5 mg/dL is 5.6 mmol/L, not 5.5); the same formatter the CSV export uses, in the current culture.</summary>
        public static string FmtAvg(double mg, bool mmol) { return ReportCalc.Mean(mg, mmol, System.Globalization.CultureInfo.CurrentCulture); }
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
        /// <summary>Tests only: replaces the clock (never set by GlucoWin itself).</summary>
        internal static Func<long> Clock;
        public static long Now() { var c = Clock; return c != null ? c() : DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(); }
        /// <summary>Latest time a reading can have (31 Dec 9999, the last instant .NET can turn into a date).</summary>
        public const long MaxTime = 253402300799999L;
        /// <summary>A measurement time that can be a real one: after 1970 and convertible to a date (GW-14). Check this before
        /// converting or subtracting times from outside.</summary>
        public static bool ValidTime(long t) { return t > 0 && t <= MaxTime; }
        /// <summary>Tests only: a time zone used instead of the PC's for local dates (never set by GlucoWin itself, and the
        /// PC's own zone is never changed).</summary>
        internal static TimeZoneInfo Zone;
        /// <summary>The time zone local dates come from, for cache keys (GW-CALC-07): a zone change moves day and hour boundaries.</summary>
        public static string ZoneKey() { var z = Zone ?? TimeZoneInfo.Local; return z.Id + "|" + z.BaseUtcOffset.Ticks; }
        public static DateTime Local(long ms)
        {
            var z = Zone;
            if (z == null) return DateTimeOffset.FromUnixTimeMilliseconds(ms).LocalDateTime;
            return TimeZoneInfo.ConvertTimeFromUtc(DateTimeOffset.FromUnixTimeMilliseconds(ms).UtcDateTime, z);
        }
        public static long FromDate(DateTime d)
        {
            var z = Zone;
            if (z != null && d.Kind != DateTimeKind.Utc)
            {
                var u = DateTime.SpecifyKind(d, DateTimeKind.Unspecified);
                return new DateTimeOffset(u, z.GetUtcOffset(u)).ToUnixTimeMilliseconds();
            }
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
        /// <summary>Which history and which connection it was published for (GW-14): a reading from an older connection,
        /// a cleared history or a stopped engine is never shown, alarmed or sent. Set by the engine; never saved.</summary>
        internal DataStore Owner;
        internal int Generation = -1;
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
        volatile Reading current;
        /// <summary>The value shown, alarmed and sent as current (GW-14). Never one measured after this PC's "now": a reading
        /// from the future (a clock set back, a provider ahead) is hidden until the clock reaches it, so it is never
        /// presented as fresh. Set only through TrySetCurrent (generation-checked) or by loading the history.</summary>
        public Reading Current
        {
            get { var c = current; return c != null && ReadingRules.Live(c, Gl.Now()) ? c : null; }
            set { current = value; }
        }
        /// <summary>The last current value even if its time is ahead of the clock (to compare and to warn, never to show).</summary>
        internal Reading RawCurrent { get { return current; } }

        /// <summary>Makes r the current value only if no clear, source change or stop happened since gen (GW-14, GW-15): the
        /// same lock as Clear, so a clear can never be followed by an older poll's value.</summary>
        internal bool TrySetCurrent(Reading r, int gen)
        {
            lock (lck)
            {
                if (Closed || Generation != gen || deletionBlocked) return false;
                r.Owner = this; r.Generation = gen;
                current = r;
                return true;
            }
        }
        /// <summary>History file (one per person).</summary>
        public string FileName = "history.csv";

        public long LastTime { get { lock (lck) return vals.Count > 0 ? vals[vals.Count - 1].Time : 0; } }
        public long FirstTime { get { lock (lck) return vals.Count > 0 ? vals[0].Time : 0; } }

        // GW-CALC-07: what a report computed from this store depends on. A backfilled reading, a prune or a clear can leave
        // the first and last times as they were, and two people's stores can share them; the key changes whenever the
        // readings change (under the same lock), and no two stores share one.
        static long nextStoreId;
        readonly long storeId = System.Threading.Interlocked.Increment(ref nextStoreId);
        long revision;
        /// <summary>Changes with every change to the stored readings; unique to this store. Read it before taking the
        /// readings a cached result is computed from, so a change in between makes the next key differ.</summary>
        public string Key { get { lock (lck) return storeId + "." + revision; } }
        /// <summary>Called under lck by every path that changes vals.</summary>
        void Changed() { revision++; }

        // ---------- which poll may still add readings (C09, D01) ----------

        int generation;
        /// <summary>Changes when the history is cleared or the source is reset: a poll that started before then adds nothing.</summary>
        public int Generation { get { return System.Threading.Volatile.Read(ref generation); } }
        public void NewGeneration() { System.Threading.Interlocked.Increment(ref generation); }
        [ThreadStatic] static DataStore pollStore;
        [ThreadStatic] static int pollGeneration;
        [ThreadStatic] static Func<bool> pollBound;
        /// <summary>The calling thread is polling for this store from this generation: its Adds are dropped once it changes.</summary>
        internal static void BeginPoll(DataStore s, int gen) { BeginPoll(s, gen, null); }
        /// <summary>bound: also checked at every Add (GW-18): false once the connection the poll was made for is no longer committed.</summary>
        internal static void BeginPoll(DataStore s, int gen, Func<bool> bound) { pollStore = s; pollGeneration = gen; pollBound = bound; }
        internal static void EndPoll() { pollStore = null; pollBound = null; }

        public void Add(IEnumerable<GlucoseValue> list)
        {
            if (Closed) return;
            var b = pollBound;
            if (pollStore == this && b != null && !b()) return;
            lock (lck)
            {
                if (pollStore == this && pollGeneration != Generation) return;
                long now = Gl.Now();
                foreach (var v in list) if (v != null) AddLocked(v, now);
                Prune();
            }
        }

        public enum AddOutcome { Inserted, Duplicate, Rejected, WrongGeneration, Closed }

        /// <summary>Stores one provider reading and says what happened (GW-14). Rejected = invalid, deleted by the user, or
        /// too far in the future; Duplicate = already stored. Neither says whether it may be shown: see ReadingRules.</summary>
        public AddOutcome AddOne(GlucoseValue v, int gen)
        {
            if (Closed) return AddOutcome.Closed;
            lock (lck)
            {
                if (Closed) return AddOutcome.Closed;
                if (Generation != gen) return AddOutcome.WrongGeneration;
                var o = AddLocked(v, Gl.Now());
                Prune();
                return o;
            }
        }

        AddOutcome AddLocked(GlucoseValue v, long now)
        {
            // never readings measured before the user deleted this history (GW-09: a poll that downloads the last hours
            // again does not bring them back), nor ones a day or more in the future (a clock error, D02)
            var verdict = ReadingRules.Classify(v.Time, v.Mgdl, now, clearedBefore);
            if (deletionBlocked || !ReadingRules.Storable(verdict, v.Time, now)) return AddOutcome.Rejected;
            return Insert(v) ? AddOutcome.Inserted : AddOutcome.Duplicate;
        }

        /// <summary>Readings measured up to this time were deleted by the user (0 = never): the history's deletion record.</summary>
        long clearedBefore;
        /// <summary>The deletion cutoff (GW-17): provider readings measured at or before it are never stored or shown.</summary>
        public long DeletedBefore { get { lock (lck) return clearedBefore; } }
        /// <summary>A deletion of this history is unfinished, or its record cannot be read (GW-17): its files are not read
        /// or written, nothing is stored, and no value is shown, until the deletion is finished.</summary>
        volatile bool deletionBlocked;
        public bool DeletionBlocked { get { return deletionBlocked; } }
        /// <summary>Blocked because the deletion record cannot be read (only the user can decide: keep or delete).</summary>
        volatile bool deletionUnknown;
        public bool DeletionRecordUnreadable { get { return deletionUnknown; } }

        /// <summary>Only reads (a copy for a backup): never writes, converts, moves or sets aside a file, and never
        /// creates the history key.</summary>
        public bool ReadOnly;

        bool Insert(GlucoseValue v)
        {
            int idx = vals.Count;
            while (idx > 0 && vals[idx - 1].Time > v.Time) idx--;
            if (idx > 0 && v.Time - vals[idx - 1].Time < SameReadingMs) return false;
            if (idx < vals.Count && vals[idx].Time - v.Time < SameReadingMs) return false;
            vals.Insert(idx, v);
            Changed();
            if (idx == vals.Count - 1) appended++; else rewrite = true;
            return true;
        }

        /// <summary>Index of the first reading at or after t (vals is sorted by time).</summary>
        int LowerBound(long t)
        {
            int lo = 0, hi = vals.Count;
            while (lo < hi) { int mid = (lo + hi) >> 1; if (vals[mid].Time < t) lo = mid + 1; else hi = mid; }
            return lo;
        }

        /// <summary>GW-21: a history no connection uses any more, read to convert or back it up: the retention setting is not
        /// applied to it (it is never trimmed just because GlucoWin read it; only the user deletes it).</summary>
        internal bool NoRetention;

        void Prune()
        {
            if (NoRetention) return;
            // the age limit counts from "now", but never from more than a day after the newest stored reading: a clock set
            // far ahead (a wrong date) must not make GlucoWin delete history that is not actually old (GW-14)
            long now = Gl.Now();
            if (vals.Count > 0) now = Math.Min(now, vals[vals.Count - 1].Time + 24L * 3600000);
            long lim = Cutoff(now);
            if (lim <= 0) return;
            int n = LowerBound(lim);
            if (n == 0) return;
            vals.RemoveRange(0, n);
            Changed();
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

        /// <summary>Deletes this history (asked for by the user): the readings in memory and its files, plain and
        /// encrypted, and (archives) its recovery copies. Readings measured until now are not taken in again from the
        /// provider; new ones are. The result says what could not be deleted (GW-09).
        /// GW-17: in this order, each step only if the one before succeeded:
        /// 1. polls already running are fenced off (new generation) and nothing more is stored or shown;
        /// 2. the deletion record (cutoff + "pending") is written and read back. If it cannot be, NOTHING is deleted, the
        ///    readings stay in memory and on disk, and the result says so (MarkerFailed);
        /// 3. the readings in memory are cleared and the files deleted and checked;
        /// 4. only when every file is confirmed gone is the record marked finished. Otherwise the history stays blocked
        ///    (not read, written or shown) and the deletion is finished later, also after a restart.
        /// The cutoff is the newest reading the history held (provider time; "now" if it held none): readings GlucoWin never
        /// stored were not deleted, and a PC clock that is ahead must not hide new ones. A boundary already recorded is never lowered.</summary>
        /// <summary>The newest reading this history holds, in the provider's time (0 = none). Only a plausible one counts (not
        /// more than a day ahead of this PC's clock): an invalid future reading on disk never pushes a boundary years ahead.</summary>
        long NewestStored(long now)
        {
            long n = 0;
            for (int i = vals.Count - 1; i >= 0; i--)
                if (vals[i].Time - now <= ReadingRules.StoreAheadMs) { n = vals[i].Time; break; }
            var rc = current;
            if (rc != null && Gl.ValidTime(rc.Time) && rc.Time - now <= ReadingRules.StoreAheadMs) n = Math.Max(n, rc.Time);
            return n;
        }

        /// <summary>Readings less than this apart are the same reading (a provider may report one with slightly different times).</summary>
        internal const long SameReadingMs = 30000;

        /// <summary>The deletion cutoff: the newest reading GlucoWin had (the readings it deleted), in the provider's time, so a
        /// PC clock that is ahead never blocks new readings; "now" only when the history held none. It covers the same-reading
        /// window after that reading, so the same reading sent again with a slightly later time is not taken in again.</summary>
        long NewestKnown(long now) { long n = NewestStored(now); return n > 0 ? n + SameReadingMs : now; }

        public HistoryIntegrity.DeleteResult Clear(bool archives)
        {
            long now = Gl.Now(), cut, oldCut;
            lock (lck)
            {
                NewGeneration();
                oldCut = clearedBefore;
                cut = NewestKnown(now);
                clearedBefore = Math.Max(clearedBefore, cut);
                deletionBlocked = true;
            }
            HistoryIntegrity.DeleteResult r;
            lock (flk)
            {
                r = HistoryIntegrity.DeleteDurably(Stem, archives, cut, "clear");
                if (r.MarkerFailed)
                {
                    // nothing was deleted: everything stays as it was (the readings, the files, the boundary)
                    lock (lck) clearedBefore = oldCut;
                    deletionBlocked = false;
                }
                else
                {
                    lock (lck) { vals.Clear(); Changed(); appended = 0; rewrite = false; unsavedSince = 0; pruned = 0; current = null; }
                    datBroken = csvBroken = false;
                    setAsideAtLoad = false;
                    DamagedAtLoad = MalformedAtLoad = 0;
                    // GW-19: blocked while the deletion is not certainly finished, also when only marking it finished failed
                    deletionBlocked = r.Pending || r.FinalizeFailed; deletionUnknown = false;
                    lastDeleteTry = Environment.TickCount;
                    loadedEpoch = EpochOf(Stem); // this copy started the deletion: it may write again once it is finished
                }
            }
            if (deletionBlocked) Hold("deleting", false); else UpdateState();
            return r;
        }

        /// <summary>A pending deletion of this history is finished if it can be (at most once a minute). Returns true when the
        /// history is no longer blocked. A deletion record that cannot be read keeps it blocked (only the user decides).</summary>
        bool FinishPendingDeletion()
        {
            if (!deletionBlocked) return true;
            long now = Environment.TickCount;
            if (lastDeleteTry != 0 && now - lastDeleteTry < RecoverEveryMs) return false;
            lastDeleteTry = now;
            // GW-19: the record on disk decides, read under this history's file lock (the same lock as deleting and saving):
            // finished = unblocked; pending = the deletion is finished first (no new file was written meanwhile, since the
            // history was blocked); unreadable = stays blocked until the user decides
            lock (flk)
            {
                HistoryIntegrity.TombState st;
                var t = HistoryIntegrity.ReadTomb(Stem, out st);
                if (st == HistoryIntegrity.TombState.Unreadable) return false;
                if (t == null || !t.Pending) { deletionBlocked = false; loadedEpoch = EpochOf(Stem); return true; }
                var r = HistoryIntegrity.Resume(Stem);
                if (r != null && r.Complete) { deletionBlocked = false; loadedEpoch = EpochOf(Stem); Log.I("Historial: el borrado pendiente se ha terminado"); return true; }
                return false;
            }
        }
        long lastDeleteTry;

        /// <summary>GW-19: a deletion that is not finished is retried (at most once a minute) also while every new reading is
        /// refused and nothing calls Save: a file that was locked and is free again is finished without a restart.</summary>
        internal void RetryPendingDeletion()
        {
            if (!deletionBlocked || Closed || ReadOnly) return;
            if (FinishPendingDeletion()) UpdateState();
        }

        // ---------- GW-19, GW-21: copies of a history in memory that a deletion has made stale ----------
        // Every deletion of a history (started) changes its epoch. A copy of the history that was read before (a background
        // encryption conversion, an export, a stopped engine) never writes its files again: what it holds may include
        // readings the user deleted, and writing them would bring them back.
        static readonly Dictionary<string, int> epochs = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        static int EpochOf(string stem) { lock (epochs) { int e; return epochs.TryGetValue(stem ?? "", out e) ? e : 0; } }
        int loadedEpoch;

        /// <summary>A deletion of this history has started (its record is written): readings carried in memory are dropped,
        /// and every copy read before can no longer write its files.</summary>
        internal static void DeletionStarted(string stem)
        {
            DropCarried(stem);
            lock (epochs) { int e; epochs.TryGetValue(stem ?? "", out e); epochs[stem ?? ""] = e + 1; }
        }

        /// <summary>This copy was read before a deletion of its history started: it must not write (GW-19, GW-21).</summary>
        bool Stale { get { return EpochOf(Stem) != loadedEpoch; } }

        /// <summary>The user decided about a history whose deletion record could not be read (GW-17). keep = the files are
        /// read and shown again; the record is replaced with a finished one whose boundary is the newest kept reading
        /// (or now, if none). Otherwise the history is deleted. Returns the deletion result, or null.</summary>
        public HistoryIntegrity.DeleteResult ResolveUnknownDeletion(bool keep)
        {
            if (!keep) return Clear(true);
            HistoryIntegrity.TombState st;
            HistoryIntegrity.ReadTomb(Stem, out st);
            if (st != HistoryIntegrity.TombState.Unreadable) return null;
            // GW-21: a copy of the damaged record is kept first; the record itself is then replaced in one atomic write, so an
            // interruption leaves either the damaged record (still blocked) or the new one, never no record at all
            try { HistoryIntegrity.PreserveDamagedRecord(Stem); } catch (Exception ex) { Log.E("Registro de borrado ilegible: no se pudo copiar (" + ex.GetType().Name + ")"); return null; }
            if (HistoryIntegrity.CrashAfterRecordCopy) return null;
            if (!HistoryIntegrity.WriteTomb(Stem, new HistoryIntegrity.Tomb { Cutoff = Gl.Now(), Pending = false, Kind = "clear" })) return null;
            deletionBlocked = false; deletionUnknown = false;
            Load();
            // the boundary written above is temporary: the kept files' newest reading (provider time) replaces it, so a PC
            // clock that is ahead does not hide new readings; "now" stays only if the files held none
            long newest;
            lock (lck) newest = NewestStored(Gl.Now());
            if (newest > 0)
            {
                newest += SameReadingMs;
                if (HistoryIntegrity.WriteTomb(Stem, new HistoryIntegrity.Tomb { Cutoff = newest, Pending = false, Kind = "clear" })) lock (lck) clearedBefore = newest;
                else Log.E("Historial (" + Stem + "): no se pudo ajustar el registro de borrado");
            }
            return new HistoryIntegrity.DeleteResult();
        }

        /// <summary>This store's identity: different for every store, so a report can tell whether the person it was asked
        /// for is still the one shown (GW-CALC-18).</summary>
        public long Id { get { return storeId; } }

        /// <summary>GW-CALC-18: the readings with from &lt;= Time &lt;= to as new objects, and the key they belong to, read under one
        /// lock, so the copy and its key always match and later changes to the store never reach the copy.</summary>
        public List<GlucoseValue> CopyRange(long from, long to, out string key)
        {
            lock (lck)
            {
                int i = LowerBound(from), j = to == long.MaxValue ? vals.Count : LowerBound(to + 1);
                var copy = new List<GlucoseValue>(Math.Max(0, j - i));
                for (int k = i; k < j; k++) copy.Add(new GlucoseValue(vals[k].Time, vals[k].Mgdl));
                key = storeId + "." + revision;
                return copy;
            }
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
        // a file could not be read this run: it is never written to or deleted (its readings would be lost) until a
        // later attempt reads it (Recover, every minute at most)
        bool datBroken, csvBroken;
        long lastRecover;
        /// <summary>How often a file that could not be read, or a key that could not be used, is tried again (ms).</summary>
        internal static long RecoverEveryMs = 60000;
        /// <summary>The engine that owned this store stopped (people changed, or GlucoWin is closing): a poll still running
        /// must not write any more, because a new store may already own the file, or the person was removed.</summary>
        public volatile bool Closed;

        // readings a closed history could not write (disk full, file locked, key unavailable): kept for this run and taken
        // over by the next copy of the same history that is opened, e.g. after a connection change, instead of being lost
        static readonly Dictionary<string, List<GlucoseValue>> carried = new Dictionary<string, List<GlucoseValue>>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Saves what it can, then closes for good: nothing more is written by this copy. Readings that could not
        /// be written stay in memory for this run and go to the next copy of the same history (its first save writes them).</summary>
        internal void Close()
        {
            Save();
            List<GlucoseValue> left = null;
            lock (lck)
            {
                Closed = true;
                if (!ReadOnly && !deletionBlocked && !Stale && (appended > 0 || rewrite) && vals.Count > 0) // never readings a deletion covers (GW-19)
                    left = rewrite || appended > vals.Count ? new List<GlucoseValue>(vals) : vals.GetRange(vals.Count - appended, appended);
            }
            if (left == null) return;
            lock (carried) { List<GlucoseValue> l; if (carried.TryGetValue(Stem, out l)) l.AddRange(left); else carried[Stem] = left; }
        }

        /// <summary>The history was deleted: readings carried for it are dropped too.</summary>
        internal static void DropCarried(string stem) { lock (carried) carried.Remove(stem ?? ""); }

        /// <summary>How many readings are waiting to be taken over by this history (tests).</summary>
        internal static int CarriedCount(string stem) { lock (carried) { List<GlucoseValue> l; return carried.TryGetValue(stem ?? "", out l) ? l.Count : 0; } }

        // ---------- what is really happening to the history (shown in General > Data and the tray) ----------

        /// <summary>While encryption is on but cannot be used: 0 = not asked this run, 1 = the user allowed saving new
        /// readings unencrypted until it works again, 2 = declined (kept in memory only). Never saved: asked again next run.</summary>
        public static volatile int PlainFallback;
        /// <summary>Raised once per run, from any thread, when readings are waiting because encryption cannot be used and
        /// the user has not been asked yet. The window asks (never while a file is locked).</summary>
        public static event Action NeedPlainConsent;
        /// <summary>Raised (any thread) when a history's status changes.</summary>
        public static event Action StateChanged;
        static int consentRaised;
        static readonly Dictionary<string, HistoryStatus> statuses = new Dictionary<string, HistoryStatus>(StringComparer.OrdinalIgnoreCase);

        /// <summary>This history's current status.</summary>
        public HistoryStatus Status { get { lock (statuses) { HistoryStatus s; return statuses.TryGetValue(Stem, out s) ? s : new HistoryStatus(); } } }

        /// <summary>The status of every history used this run.</summary>
        public static List<HistoryStatus> Statuses() { lock (statuses) return statuses.Values.ToList(); }

        /// <summary>Forgets this run's answers and statuses (tests).</summary>
        internal static void ResetRun() { PlainFallback = 0; consentRaised = 0; lock (statuses) statuses.Clear(); }

        void SetState(HistoryState st, string reason)
        {
            long unsaved;
            lock (lck) unsaved = st == HistoryState.Holding || st == HistoryState.Failing ? unsavedSince : 0;
            if (unsaved == 0) lock (lck) unsavedSince = 0;
            bool changed;
            lock (statuses)
            {
                HistoryStatus old;
                statuses.TryGetValue(Stem, out old);
                var n = new HistoryStatus { File = Stem, State = st, Reason = reason, UnsavedSince = unsaved };
                changed = old == null || old.State != n.State || old.Reason != n.Reason || old.UnsavedSince != n.UnsavedSince;
                statuses[Stem] = n;
            }
            if (changed) { var h = StateChanged; if (h != null) try { h(); } catch { } }
        }

        long unsavedSince; // time of the oldest reading not written to any file (0 = all written)

        /// <summary>Why encryption cannot be used right now (null when it can, or when it is off).</summary>
        string EncryptionProblem()
        {
            if (!Encrypt) return null;
            if (!HistoryCrypto.Available()) return HistoryCrypto.Problem == "key" ? "key" : "unavailable";
            if (datBroken) return "unreadable";
            return null;
        }

        /// <summary>New readings cannot be written now: they stay in memory (every reading is kept in memory anyway) and are
        /// written as soon as possible. Asks for the plain-text fallback once per run when encryption is the reason.</summary>
        void Hold(string reason, bool encryption)
        {
            bool waiting;
            lock (lck)
            {
                waiting = appended > 0 || rewrite;
                if (waiting && unsavedSince == 0) unsavedSince = appended > 0 && appended <= vals.Count ? vals[vals.Count - appended].Time : Gl.Now();
            }
            SetState(encryption ? HistoryState.Holding : HistoryState.Failing, reason);
            if (encryption && waiting && PlainFallback == 0 && System.Threading.Interlocked.Exchange(ref consentRaised, 1) == 0)
            {
                var h = NeedPlainConsent;
                if (h != null) System.Threading.ThreadPool.QueueUserWorkItem(_ => { try { h(); } catch { } });
            }
        }

        string Stem { get { return Path.GetFileNameWithoutExtension(FileName); } }
        /// <summary>The name its status is listed under (HistoryStatus.File).</summary>
        public string StatusName { get { return Stem; } }
        string CsvFile { get { return Safe.HistoryPath(Stem + ".csv"); } }
        string DatFile { get { return Safe.HistoryPath(Stem + ".dat"); } }
        /// <summary>Encryption is on and can be used now.</summary>
        bool UseDat { get { return Encrypt && !datBroken && HistoryCrypto.Available(); } }

        /// <summary>A history (plain or encrypted, or a recovery copy of one) is kept on this PC under this file name.</summary>
        public static bool HistoryExists(string fileName)
        {
            try
            {
                string stem = Path.GetFileNameWithoutExtension(fileName);
                return File.Exists(Safe.HistoryPath(stem + ".csv")) || File.Exists(Safe.HistoryPath(stem + ".dat")) || HistoryIntegrity.Archives(stem).Count > 0;
            }
            catch { return true; } // cannot tell: treat as taken, so the imported person gets a history of their own
        }

        /// <summary>Deletes a removed person's history files (plain and encrypted) and, when archives, their recovery
        /// copies; call after the person's engine stopped. Only this person's exact file names (GW-09).</summary>
        public static HistoryIntegrity.DeleteResult DeleteFiles(string fileName, bool archives)
        {
            string stem = Path.GetFileNameWithoutExtension(fileName ?? "");
            HistoryIntegrity.DeleteResult r;
            object o;
            // the same lock order as Save (the file lock, then the dictionary only briefly): never one inside the other here
            lock (fileLocks) { if (!fileLocks.TryGetValue(stem, out o)) fileLocks[stem] = o = new object(); }
            // durable (GW-17): the record first, then the files; the record stays, so this history's ID is never reused
            lock (o) r = HistoryIntegrity.DeleteDurably(stem, archives, 0, "remove");
            lock (statuses) statuses.Remove(stem);
            var h = StateChanged; if (h != null) try { h(); } catch { }
            return r;
        }

        /// <summary>Reads "time;mg/dL" lines.</summary>
        internal static void ParsePlain(string text, List<GlucoseValue> list) { ParsePlainCounted(text, list); }

        /// <summary>Reads "time;mg/dL" lines into list; returns how many other non-empty lines there were, including
        /// rows with an impossible time or value (A12). GlucoWin and GlucoPC never wrote a header to a history file, so a
        /// first line of text is counted too. Only the encrypted file's context line ("#ctx;") is not a row. Nothing is
        /// guessed: a row is a reading exactly as written, or it is counted and left out.</summary>
        static readonly System.Text.RegularExpressions.Regex HeaderRx = new System.Text.RegularExpressions.Regex(@"\A[A-Za-z][A-Za-z _/()-]{0,30}(;[A-Za-z][A-Za-z _/()-]{0,30}){1,5}\z");

        internal static int ParsePlainCounted(string text, List<GlucoseValue> list)
        {
            int bad = 0;
            bool first = true;
            foreach (var line in text.Split('\n'))
            {
                string l = line.TrimEnd('\r');
                if (l.Trim().Length == 0 || l.StartsWith("#ctx;", StringComparison.Ordinal)) continue;
                // a first line of column names only (e.g. "time;mgdl") is a header, not damage. A row with any digit is data,
                // so a damaged first reading is still counted (A12).
                bool header = first && HeaderRx.IsMatch(l);
                first = false;
                if (header) continue;
                var p = l.Split(';');
                long t; int m;
                if (p.Length >= 2 && long.TryParse(p[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out t)
                    && int.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out m) && t > 0 && Gl.Valid(m))
                    list.Add(new GlucoseValue(t, m));
                else bad++;
            }
            return bad;
        }

        /// <summary>Damaged encrypted lines skipped when the history was loaded (a copy of the file as it was is kept).</summary>
        public int DamagedAtLoad { get; private set; }
        /// <summary>A history file of this person exists but could not be read, or was set aside unread (another key): what is in memory is not all of it.</summary>
        public bool FilesUnread { get { return datBroken || csvBroken || setAsideAtLoad; } }
        bool setAsideAtLoad;
        /// <summary>Rows of the plain history file that were not readings when it was loaded (a header does not count).</summary>
        public int MalformedAtLoad { get; private set; }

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
                // which history this file is (A04): a copy of it under another person's name is not read as theirs
                sb.Append(HistoryCrypto.ContextLine(Path.GetFileNameWithoutExtension(f))).Append('\n');
                for (int i = 0; i < list.Count; i += 4096)
                    sb.Append(HistoryCrypto.EncryptLine(Encoding.ASCII.GetBytes(PlainText(list, i, Math.Min(4096, list.Count - i))))).Append('\n');
                text = sb.ToString();
            }
            // a new temporary file with a random name, on disk before it replaces the old file: a power cut cannot leave
            // an empty history, and a link planted at a fixed temporary name cannot redirect the write (R-07)
            Paths.WriteAtomic(f, Encoding.ASCII.GetBytes(text));
        }

        static void AppendTo(string f, IList<GlucoseValue> list, bool enc)
        {
            string text = PlainText(list, 0, list.Count);
            if (enc) text = HistoryCrypto.EncryptLine(Encoding.ASCII.GetBytes(text)) + "\n";
            using (var fs = new FileStream(Paths.Checked(f), FileMode.Open, FileAccess.ReadWrite))
            {
                Paths.RefuseHardLinks(fs); // the next save then rewrites the whole file, which gives it its own data
                // after a crash the last line may be cut short: start on a new line then
                if (fs.Length > 0) { fs.Seek(-1, SeekOrigin.End); if (fs.ReadByte() != '\n') text = "\n" + text; }
                fs.Seek(0, SeekOrigin.End);
                var b = Encoding.ASCII.GetBytes(text);
                fs.Write(b, 0, b.Length);
                fs.Flush(true);
            }
        }

        static bool Same(List<GlucoseValue> a, List<GlucoseValue> b)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++) if (a[i].Time != b[i].Time || a[i].Mgdl != b[i].Mgdl) return false;
            return true;
        }

        /// <summary>Reads the encrypted file. Returns false (and marks it unreadable) when it cannot be read now.</summary>
        bool ReadDat(List<GlucoseValue> list, out int damaged)
        {
            damaged = 0;
            string dat = DatFile;
            try
            {
                damaged = HistoryCrypto.ReadFile(dat, list);
                datBroken = false;
                if (damaged > 0 && !ReadOnly)
                {
                    // the next save rewrites the file without the damaged blocks: first a verified copy of the file as
                    // it is, and the gap recorded (GW-08). Without the copy the file is never rewritten.
                    try
                    {
                        string arch = HistoryIntegrity.CopyArchive(dat, "damaged");
                        HistoryIntegrity.Record(Stem, "damaged", damaged, arch); // if this fails, the copy on disk still counts as a gap
                        Log.E("Historial: " + damaged + " bloques dañados omitidos; copia: " + arch);
                    }
                    catch (Exception ax) { datBroken = true; Log.E("Historial dañado: no se pudo hacer la copia (" + ax.GetType().Name + "); el archivo no se toca"); }
                }
                return true;
            }
            catch (HistoryKeyException ex)
            {
                if (ex.SetAside && !ReadOnly)
                {
                    // encrypted with another key (copied from another PC or account), not ours, or another history's
                    // file: set aside under a new name, never overwritten, and recorded as a gap (GW-08)
                    try
                    {
                        string arch = HistoryIntegrity.MoveArchive(dat, "unreadable");
                        HistoryIntegrity.Record(Stem, ex.Kind == "context" ? "context" : "unreadable", -1, arch);
                        Log.E("Historial cifrado ilegible en este PC (" + ex.Message + "): guardado aparte como " + arch);
                        datBroken = false; setAsideAtLoad = true; return true;
                    }
                    catch (Exception mx) { datBroken = true; Log.E("Historial cifrado ilegible y no se pudo apartar: " + mx.GetType().Name); return false; }
                }
                // the key cannot be used right now: the file stays exactly as it is
                datBroken = true;
                Log.E("Historial cifrado: " + ex.Message + "; se conserva sin cambios");
                return false;
            }
            catch (Exception ex) { datBroken = true; Log.E("No se pudo leer el historial cifrado: " + ex.Message); return false; }
        }

        bool ReadCsv(List<GlucoseValue> list)
        {
            try
            {
                if (new FileInfo(CsvFile).Length > HistoryCrypto.MaxFileBytes) throw new IOException("history file too large to read");
                MalformedAtLoad = ParsePlainCounted(File.ReadAllText(CsvFile), list);
                csvBroken = false;
                if (MalformedAtLoad > 0 && !ReadOnly)
                {
                    // rows that are not readings are lost when the file is next written whole: copy it first (GW-08)
                    try
                    {
                        string arch = HistoryIntegrity.CopyArchive(CsvFile, "malformed");
                        HistoryIntegrity.Record(Stem, "malformed", MalformedAtLoad, arch);
                        lock (lck) cleanup = true;
                        Log.E("Historial: " + MalformedAtLoad + " filas no válidas omitidas; copia: " + arch);
                    }
                    catch (Exception ax) { csvBroken = true; Log.E("Historial con filas no válidas: no se pudo hacer la copia (" + ax.GetType().Name + "); el archivo no se toca"); }
                }
                return true;
            }
            catch (Exception ex) { csvBroken = true; Log.E("No se pudo leer el historial: " + ex.GetType().Name + "; se conserva sin cambios"); return false; }
        }

        /// <summary>The file had rows that are not readings and a copy was made: write it again whole, cleanly.</summary>
        bool cleanup;

        public void Load()
        {
            try
            {
                loadedEpoch = EpochOf(Stem); // GW-19, GW-21: a deletion that starts after this makes this copy stale
                var list = new List<GlucoseValue>();
                bool hasCsv, hasDat;
                int damaged = 0;
                bool unknownCut;
                long cut = HistoryIntegrity.CutoffOf(Stem, out unknownCut);
                lock (lck) clearedBefore = cut;
                // a deletion that was started and not confirmed finished (GW-17) is finished before anything is read; if it
                // cannot be, or its record cannot be read, the files are neither read nor written and nothing is shown
                if (unknownCut || HistoryIntegrity.DeletionPending(Stem))
                {
                    var dr = unknownCut || ReadOnly ? null : HistoryIntegrity.Resume(Stem);
                    if (dr == null || !dr.Complete)
                    {
                        lock (lck) { vals.Clear(); Changed(); current = null; if (unknownCut) clearedBefore = Math.Max(clearedBefore, Gl.Now()); }
                        deletionBlocked = true; deletionUnknown = unknownCut;
                        Log.E("Historial (" + Stem + "): " + (unknownCut ? "el registro de borrado no se puede leer" : "borrado sin terminar") + "; no se lee ni se muestra");
                        if (!ReadOnly) Hold(unknownCut ? "deletion-unknown" : "deleting", false);
                        return;
                    }
                }
                deletionBlocked = false; deletionUnknown = false;
                lock (flk)
                {
                    hasDat = File.Exists(DatFile);
                    if (hasDat && ReadDat(list, out damaged)) hasDat = File.Exists(DatFile);
                    hasCsv = File.Exists(CsvFile);
                    if (hasCsv) ReadCsv(list);
                }
                // readings already on disk are all taken in: the "deleted before" and "too far in the future" limits apply
                // to new downloads only (Add), never to what is stored. A clock that is behind, or a backup restored after a
                // deletion, must never make a load drop stored readings and the next save erase them.
                // readings an earlier copy of this history could not write (Close): taken over, after the deletion cutoff only;
                // a read-only copy (export, backup) includes them but leaves them for the copy that writes
                List<GlucoseValue> extra = null;
                lock (carried)
                {
                    List<GlucoseValue> l;
                    if (carried.TryGetValue(Stem, out l)) { extra = new List<GlucoseValue>(l); if (!ReadOnly) carried.Remove(Stem); }
                }
                int onDisk = list.Count;
                if (extra != null) list.AddRange(extra.Where(v => v != null && v.Time > clearedBefore));
                bool fromMemory = list.Count > onDisk;
                long oldestFromMemory = fromMemory ? list.Skip(onDisk).Min(v => v.Time) : 0;
                lock (lck)
                {
                    foreach (var v in list.OrderBy(x => x.Time)) if (Gl.Valid(v.Mgdl) && Gl.ValidTime(v.Time)) Insert(v);
                    Prune();
                }
                lock (lck)
                {
                    // what was read is on disk already; lines dropped (expired or duplicates) count towards a clean-up rewrite
                    appended = 0;
                    rewrite = !ReadOnly && (damaged > 0 && !datBroken || cleanup && !csvBroken);
                    cleanup = false;
                    unsavedSince = 0;
                    pruned = Math.Max(0, list.Count - vals.Count);
                    if (pruned > Math.Max(500, vals.Count / 10)) rewrite = true;
                    // taken over from memory: not on disk yet, so the next save writes the whole file and they count as unsaved
                    if (fromMemory && !ReadOnly) { rewrite = true; unsavedSince = oldestFromMemory; }
                    if (vals.Count > 0)
                    {
                        var last = vals[vals.Count - 1];
                        var r = new Reading { Time = last.Time, Mgdl = last.Mgdl, Source = "historial" };
                        r.Delta = float.NaN;
                        Current = r;
                    }
                }
                DamagedAtLoad = damaged;
                if (Current != null)
                {
                    Current.Delta = Delta(Current.Time, Current.Mgdl, true);
                    if (!float.IsNaN(Current.Delta)) Current.Rate = Current.Delta / 5f;
                }
                if (ReadOnly) return; // a copy for a backup: nothing is converted, and no status is shown for it
                // in the other form than the settings say, or in both (an older version wrote plain text): convert
                if (hasCsv && hasDat || hasCsv && Encrypt || hasDat && !Encrypt) Convert();
                else UpdateState();
            }
            catch (Exception ex)
            {
                // nothing could be checked: both files count as unread, so no save overwrites them until they are read
                datBroken = csvBroken = true;
                Log.E("Load history: " + ex.Message);
                SetState(HistoryState.Failing, "unreadable");
            }
        }

        /// <summary>Status without writing anything (after loading).</summary>
        void UpdateState()
        {
            string p = EncryptionProblem();
            if (p != null) Hold(p, p != "unreadable" || Encrypt);
            else if (csvBroken && !Encrypt) Hold("unreadable", false);
            else SetState(Encrypt ? HistoryState.Encrypted : HistoryState.Unencrypted, null);
        }

        /// <summary>Tries again (at most once a minute) to read a file that could not be read, now that the key or the
        /// file may work. What is read is merged in; nothing is written here.</summary>
        bool Recover()
        {
            if (!datBroken && !csvBroken) return false;
            long now = Environment.TickCount;
            if (lastRecover != 0 && now - lastRecover < RecoverEveryMs) return false;
            lastRecover = now;
            var list = new List<GlucoseValue>();
            bool got = false;
            int damaged;
            if (datBroken && (!Encrypt || HistoryCrypto.Available()) && File.Exists(DatFile) && ReadDat(list, out damaged)) got = true;
            else if (datBroken && !File.Exists(DatFile)) datBroken = false;
            if (csvBroken && File.Exists(CsvFile) && ReadCsv(list)) got = true;
            else if (csvBroken && !File.Exists(CsvFile)) csvBroken = false;
            if (got) { MergeIn(list); lock (lck) rewrite = true; Log.I("Historial: se pudo leer de nuevo y se ha recuperado"); }
            return got;
        }

        /// <summary>Stores the whole history in the form the settings say: writes it, reads it back and compares every
        /// reading, and only then deletes the other file. Never writes plain text while encryption is on (that needs the
        /// user's consent, see Save), and never deletes a file that could not be read. Returns false when the history is
        /// not (yet) in the form asked for; nothing is lost then, and it is tried again.</summary>
        public bool Convert()
        {
            if (Closed || ReadOnly) return false;
            if (!FinishPendingDeletion()) { Hold(deletionUnknown ? "deletion-unknown" : "deleting", false); return false; } // GW-17
            lock (flk)
            try // everything, also finding the files (a link there throws): any failure holds, nothing is lost
            {
                // GW-19, GW-21: rechecked under the file lock: a deletion that started meanwhile, or a copy read before one
                if (deletionBlocked) return false;
                if (Stale) { Log.I("Historial (" + Stem + "): copia anterior a un borrado; no se escribe"); return false; }
                Recover();
                string problem = EncryptionProblem();
                if (problem != null) { Hold(problem, true); return false; }
                bool toDat = Encrypt;
                if (!toDat && csvBroken) { Hold("unreadable", false); return false; }
                List<GlucoseValue> snap;
                lock (lck) { snap = new List<GlucoseValue>(vals); appended = 0; rewrite = false; pruned = 0; }
                string target = toDat ? DatFile : CsvFile, other = toDat ? CsvFile : DatFile;
                bool otherUnread = toDat ? csvBroken : datBroken;
                {
                    WriteAll(target, snap, toDat);
                    var back = new List<GlucoseValue>();
                    int bad = 0;
                    if (toDat) bad = HistoryCrypto.ReadFile(target, back); else ParsePlain(File.ReadAllText(target), back);
                    if (bad != 0 || !Same(snap, back)) throw new Exception("the written file does not match");
                    bool hadOther = File.Exists(other);
                    if (hadOther && !otherUnread) File.Delete(other);
                    if (hadOther && !otherUnread)
                    {
                        Log.I(toDat ? "Historial cifrado (" + snap.Count + " lecturas)" : "Historial guardado sin cifrar (" + snap.Count + " lecturas)");
                        if (toDat) ConvertedToEncrypted = true;
                    }
                    lock (lck) if (appended == 0 && !rewrite) unsavedSince = 0;
                    if (otherUnread) Hold("unreadable", false);
                    else SetState(toDat ? HistoryState.Encrypted : HistoryState.Unencrypted, null);
                    return !otherUnread;
                }
            }
            catch (Exception ex)
            {
                lock (lck) rewrite = true; // written again whole next time
                Log.E("No se pudo convertir el historial (se reintentará): " + ex.Message);
                Hold("write", false);
                return false;
            }
        }

        /// <summary>Merges readings into memory (one pass over both sorted lists). Existing readings always stay; a new
        /// one is skipped when it is within 30 s of a kept one, as when readings arrive. Returns how many were new.</summary>
        int MergeIn(IEnumerable<GlucoseValue> list)
        {
            int added = 0;
            var add = list.Where(v => v != null && Gl.Valid(v.Mgdl) && v.Time > 0).OrderBy(v => v.Time).ToList();
            lock (lck)
            {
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
                if (added > 0) { vals = res; Changed(); rewrite = true; if (unsavedSince == 0) unsavedSince = Gl.Now(); }
                Prune();
                if (added > 0)
                {
                    var r = vals.Count > 0 ? vals[vals.Count - 1] : null;
                    if (r != null && (Current == null || r.Time > Current.Time)) Current = new Reading { Time = r.Time, Mgdl = r.Mgdl, Source = "historial", Delta = float.NaN };
                }
            }
            return added;
        }

        /// <summary>Adds readings (from a restored backup) and saves them. Returns how many were new; check Saved
        /// afterwards to know whether they are on disk.</summary>
        /// <summary>Brings a history that is not in use now into the current form, encrypted or not (GW-21). inactive = no
        /// connection uses it: the retention setting is never applied to it, so reading it never trims it. True when it is
        /// in the current form afterwards.</summary>
        internal static bool ConvertIdle(string file, bool inactive)
        {
            var ds = new DataStore { FileName = file, NoRetention = inactive };
            ds.Load();
            return ds.Convert();
        }

        public int Merge(IEnumerable<GlucoseValue> list)
        {
            // GW19-T08: a restore never goes into a deletion that is still pending (it waits until the deletion finishes)
            if (Closed || ReadOnly || deletionBlocked) return 0;
            int added = MergeIn(list);
            Save();
            return added;
        }

        /// <summary>Every reading in memory is also in a file (nothing waiting because of a problem).</summary>
        public bool Saved { get { lock (lck) return appended == 0 && !rewrite; } }

        /// <summary>Writes new readings to the file: appends them when they are all newer than what is on disk, otherwise
        /// rewrites the file. While encryption is on but cannot be used, nothing is written in plain text unless the user
        /// allowed it: the readings wait in memory.</summary>
        public void Save()
        {
            if (Closed || ReadOnly) return;
            // an unfinished deletion (GW-17): nothing is written into files that are being deleted; finished first if possible
            if (!FinishPendingDeletion()) { Hold(deletionUnknown ? "deletion-unknown" : "deleting", false); return; }
            try
            {
                lock (flk)
                {
                    // GW-19, GW-21: rechecked under the file lock: a deletion that started meanwhile, or a copy read before one
                    if (deletionBlocked) return;
                    if (Stale) { Log.I("Historial (" + Stem + "): copia anterior a un borrado; no se escribe"); return; }
                    Recover();
                    string problem = EncryptionProblem();
                    bool toDat = Encrypt && problem == null;
                    // plain readings left from an allowed fallback (or an older version): merge them into the encrypted file
                    if (toDat && !csvBroken && File.Exists(CsvFile)) { Convert(); return; }
                    if (problem != null && (problem != "unreadable" || Encrypt) && PlainFallback != 1) { Hold(problem, true); return; }
                    if (!toDat && csvBroken) { Hold("unreadable", false); return; }
                    string f = toDat ? DatFile : CsvFile;
                    List<GlucoseValue> part;
                    bool full;
                    lock (lck)
                    {
                        full = rewrite || appended > vals.Count || !File.Exists(f);
                        if (!full && appended == 0) return;
                        part = full ? new List<GlucoseValue>(vals) : vals.GetRange(vals.Count - appended, appended);
                        // readings that arrive while writing count again from zero
                        appended = 0;
                        rewrite = false;
                    }
                    try
                    {
                        if (full) WriteAll(f, part, toDat);
                        else AppendTo(f, part, toDat);
                        lock (lck)
                        {
                            if (full) pruned = 0;
                            if (appended == 0 && !rewrite) unsavedSince = 0;
                        }
                        SetState(toDat ? HistoryState.Encrypted : Encrypt ? HistoryState.PlainFallback : HistoryState.Unencrypted, problem);
                    }
                    catch (Exception ex)
                    {
                        lock (lck) rewrite = true; // the file may be incomplete: write it whole next time
                        Log.E("Save history: " + ex.Message);
                        Hold("write", false);
                    }
                }
            }
            catch (Exception ex) { Log.E("Save history: " + ex.Message); }
        }
    }

    /// <summary>What is really happening to a history file (not just what the setting asks for).</summary>
    enum HistoryState
    {
        /// <summary>Saved encrypted.</summary>
        Encrypted,
        /// <summary>Saved as plain text because the user turned encryption off.</summary>
        Unencrypted,
        /// <summary>Encryption is on but cannot be used: new readings wait in memory (not saved).</summary>
        Holding,
        /// <summary>Encryption is on but cannot be used: new readings are saved as plain text, as the user allowed.</summary>
        PlainFallback,
        /// <summary>A history file could not be read or written: new readings wait in memory, the file is left alone.</summary>
        Failing
    }

    class HistoryStatus
    {
        public string File = "";
        public HistoryState State = HistoryState.Encrypted;
        /// <summary>key, unavailable, unreadable or write (no personal data).</summary>
        public string Reason;
        /// <summary>Time of the oldest reading only in memory (0 = none).</summary>
        public long UnsavedSince;
        public bool Problem { get { return State == HistoryState.Holding || State == HistoryState.PlainFallback || State == HistoryState.Failing; } }
    }

    class Stats
    {
        /// <summary>GMI in IFCC units (mmol/mol) from GMI in % (NGSP): mmol/mol = 10.929 * (% - 2.15).</summary>
        public static double GmiMmolMol(double gmiPercent) { return 10.929 * (gmiPercent - 2.15); }

        public int Count;
        public double Avg, Sd, Cv, Gmi, VeryLow, Low, InRange, High, VeryHigh;

        /// <summary>Whether there is enough data for the GMI to be shown (D05): set by the caller with GmiSufficient.</summary>
        public bool GmiOk;
        /// <summary>Readings in each band, very low first (index = Band + 2). All zero when the targets are not valid.</summary>
        public int[] Counts = new int[5];
        /// <summary>TargetsOk: the target minimum is below the maximum. Available: there are readings and valid targets,
        /// so the band percentages mean something (otherwise they are NaN, never 0 %).</summary>
        public bool TargetsOk, Available;
        /// <summary>Set by ApplyTime: the window's real length and the part of it readings stand for (0 = not applied).</summary>
        public long CoveredMs, WindowMs;
        /// <summary>Whether the band percentages are shares of time (ApplyTime) rather than of readings (Compute alone).</summary>
        public bool TimeBased;
        /// <summary>GW-CALC-10: whether CoveredMs comes from a verified interval or was estimated from the spacing of the readings.</summary>
        public CoverageBasis Basis;
        /// <summary>Days of the period with at least one reading, and days in the period (24-hour blocks back from now; a
        /// partial block counts), as the LibreLink app shows for its averages. Set by ReportCalc.Statistics.</summary>
        public int DaysWithData, DaysTotal;
        /// <summary>The same in 1-hour blocks ("3 of 24 h"), for periods shorter than 2 days.</summary>
        public int HoursWithData, HoursTotal;

        /// <summary>GW-CALC-03: replaces the band percentages with shares of the covered time, so a period with readings every
        /// minute doesn't outweigh one with a reading every 5 or 15 minutes. Counts stay exact reading counts, and the mean,
        /// SD, CV and GMI stay reading-based (unchanged).</summary>
        public void ApplyTime(Calc.TimeBands t)
        {
            if (t == null) return;
            CoveredMs = t.CoveredMs; WindowMs = t.WindowMs; TimeBased = true;
            Basis = t.CoveredMs <= 0 ? CoverageBasis.None : t.Estimated ? CoverageBasis.Estimated : CoverageBasis.Verified;
            VeryLow = Low = InRange = High = VeryHigh = double.NaN;
            Available = false;
            if (!TargetsOk || t.CoveredMs <= 0) return;
            VeryLow = t.Pct(-2); Low = t.Pct(-1); InRange = t.Pct(0); High = t.Pct(1); VeryHigh = t.Pct(2);
            Available = true;
        }

        // GW-CALC-02: five bands that never overlap. The personal target comes first; below it, very low is under 54
        // mg/dL; above it, very high is over 250 mg/dL. A target that already reaches past 54 or 250 leaves the low or high
        // band empty, so every reading belongs to exactly one band and the percentages add up to 100.
        public const int VeryLowBelow = 54, VeryHighAbove = 250;

        /// <summary>A target range classifications can use: minimum strictly below maximum.</summary>
        public static bool TargetsValid(int min, int max) { return min > 0 && max > 0 && min < max; }

        /// <summary>The band of a reading: -2 very low, -1 low, 0 in the target, 1 high, 2 very high. Only for valid targets.</summary>
        public static int Band(int mg, int min, int max)
        {
            if (mg < min) return mg < VeryLowBelow ? -2 : -1;
            if (mg > max) return mg > VeryHighAbove ? 2 : 1;
            return 0;
        }

        /// <summary>True when no reading can fall in this band with these targets (the band is then not shown).</summary>
        public static bool BandEmpty(int band, int min, int max)
        {
            if (band == -1) return min <= VeryLowBelow;
            if (band == 1) return max >= VeryHighAbove;
            return false;
        }

        /// <summary>The values a band holds, as shown in the chosen unit: "54 – 69", "&lt; 54", "&gt; 250".</summary>
        public static string BandLabel(int band, int min, int max, bool mmol)
        {
            switch (band)
            {
                case -2: return "< " + Gl.FmtEdge(Math.Min(VeryLowBelow, min), mmol);
                case -1: return Gl.FmtEdge(VeryLowBelow, mmol) + " – " + Gl.FmtEdge(min - 1, mmol);
                case 0: return Gl.FmtEdge(min, mmol) + " – " + Gl.FmtEdge(max, mmol);
                case 1: return Gl.FmtEdge(max + 1, mmol) + " – " + Gl.FmtEdge(VeryHighAbove, mmol);
                default: return "> " + Gl.FmtEdge(Math.Max(VeryHighAbove, max), mmol);
            }
        }

        // The GMI rule GlucoWin already uses in the GMI by day report, the usual minimum for a sensor report: at least 14
        // days, with readings in at least 70 % of their 15-minute periods. Not a new threshold: the same numbers.
        public const int GmiMinDays = 14;
        public const double GmiMinCoverage = 0.7;

        /// <summary>The latest start a window ending at <paramref name="to"/> may have and still count as GmiMinDays long:
        /// local midnight GmiMinDays - 1 days before to's day, so 13 full days plus today so far, like the GMI by day report.</summary>
        public static long GmiLatestStart(long to) { return Gl.FromDate(Gl.Local(to).Date.AddDays(-(GmiMinDays - 1))); }

        /// <summary>True when the readings cover the window [from, to) well enough for a GMI. Since GW-CALC-04 this is
        /// Calc.Gmi, the one rule shared by every GMI view: a window of at least GmiMinDays calendar days and readings
        /// standing for at least GmiMinCoverage of its real elapsed time. Repeated or out-of-order readings count once.</summary>
        public static bool GmiSufficient(IEnumerable<GlucoseValue> v, long from, long to)
        {
            return v != null && Calc.Gmi(v, from, to, to, 0).Ok;
        }

        public static Stats Compute(List<GlucoseValue> v, int targetMin, int targetMax)
        {
            var s = new Stats();
            s.Count = v.Count;
            s.TargetsOk = TargetsValid(targetMin, targetMax);
            s.VeryLow = s.Low = s.InRange = s.High = s.VeryHigh = double.NaN;
            if (v.Count == 0) return s;
            s.Avg = v.Average(x => (double)x.Mgdl);
            double avg = s.Avg;
            s.Sd = Math.Sqrt(v.Sum(x => (x.Mgdl - avg) * (x.Mgdl - avg)) / v.Count);
            s.Cv = s.Avg > 0 ? s.Sd / s.Avg * 100 : 0;
            s.Gmi = 3.31 + 0.02392 * s.Avg;
            if (!s.TargetsOk) return s; // invalid targets: no band split rather than an overlapping one (GW-CALC-02)
            foreach (var x in v) s.Counts[Band(x.Mgdl, targetMin, targetMax) + 2]++;
            double n = v.Count;
            s.VeryLow = s.Counts[0] * 100 / n;
            s.Low = s.Counts[1] * 100 / n;
            s.InRange = s.Counts[2] * 100 / n;
            s.High = s.Counts[3] * 100 / n;
            s.VeryHigh = s.Counts[4] * 100 / n;
            s.Available = true;
            return s;
        }
    }
}
