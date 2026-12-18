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
    static class Paths
    {
        public static readonly string Dir;
        static Paths()
        {
            string over = Environment.GetEnvironmentVariable("GLUCOPC_DATA");
            Dir = !string.IsNullOrEmpty(over) ? over : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GlucoPC");
            try { Directory.CreateDirectory(Dir); } catch { }
        }
        public static string Get(string name) { return Path.Combine(Dir, name); }
    }

    static class Log
    {
        static readonly object Lck = new object();
        public static void I(string m) { W("INFO", m); }
        public static void E(string m) { W("ERROR", m); }
        static void W(string lvl, string m)
        {
            try
            {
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

        public static HttpResult Request(string method, string url, Dictionary<string, string> headers, string body, CookieContainer cookies, bool trustAll)
        {
            var r = new HttpResult();
            try
            {
                var req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = method;
                req.Timeout = 30000;
                req.ReadWriteTimeout = 30000;
                req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
                req.UserAgent = "GlucoPC/1.0";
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
                using (var resp = (HttpWebResponse)req.GetResponse())
                {
                    r.Code = (int)resp.StatusCode;
                    r.Body = ReadBody(resp);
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

        static string ReadBody(HttpWebResponse resp)
        {
            using (var s = resp.GetResponseStream())
            using (var rd = new StreamReader(s, Encoding.UTF8))
                return rd.ReadToEnd();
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

    /// <summary>Local glucose history (last 8 days), persisted as CSV.</summary>
    class DataStore
    {
        readonly object lck = new object();
        List<GlucoseValue> vals = new List<GlucoseValue>();
        bool dirty;
        public volatile Reading Current;
        /// <summary>History file (one per person).</summary>
        public string FileName = "history.csv";

        public long LastTime { get { lock (lck) return vals.Count > 0 ? vals[vals.Count - 1].Time : 0; } }

        public void Add(IEnumerable<GlucoseValue> list)
        {
            lock (lck)
            {
                foreach (var v in list)
                    if (Gl.Valid(v.Mgdl) && v.Time > 0) Insert(v);
                Prune();
                dirty = true;
            }
        }

        void Insert(GlucoseValue v)
        {
            int idx = vals.Count;
            while (idx > 0 && vals[idx - 1].Time > v.Time) idx--;
            if (idx > 0 && v.Time - vals[idx - 1].Time < 30000) return;
            if (idx < vals.Count && vals[idx].Time - v.Time < 30000) return;
            vals.Insert(idx, v);
        }

        void Prune()
        {
            long lim = Gl.Now() - 8L * 24 * 3600000;
            int n = 0;
            while (n < vals.Count && vals[n].Time < lim) n++;
            if (n > 0) vals.RemoveRange(0, n);
        }

        public void Clear()
        {
            lock (lck) { vals.Clear(); dirty = true; }
            Current = null;
            Save();
        }

        public List<GlucoseValue> Range(long from, long to)
        {
            lock (lck) return vals.Where(v => v.Time >= from && v.Time <= to).ToList();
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
                    foreach (var v in vals)
                    {
                        if (v.Time >= time - 60000) continue;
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

        public void Load()
        {
            try
            {
                string f = Paths.Get(FileName);
                if (!File.Exists(f)) return;
                var list = new List<GlucoseValue>();
                foreach (var line in File.ReadAllLines(f))
                {
                    var p = line.Split(';');
                    long t; int m;
                    if (p.Length >= 2 && long.TryParse(p[0], out t) && int.TryParse(p[1], out m)) list.Add(new GlucoseValue(t, m));
                }
                Add(list.OrderBy(v => v.Time));
                lock (lck)
                {
                    dirty = false;
                    if (vals.Count > 0)
                    {
                        var last = vals[vals.Count - 1];
                        var r = new Reading { Time = last.Time, Mgdl = last.Mgdl, Source = "historial" };
                        r.Delta = float.NaN;
                        Current = r;
                    }
                }
                if (Current != null)
                {
                    Current.Delta = Delta(Current.Time, Current.Mgdl, true);
                    if (!float.IsNaN(Current.Delta)) Current.Rate = Current.Delta / 5f;
                }
            }
            catch (Exception ex) { Log.E("Load history: " + ex.Message); }
        }

        public void Save()
        {
            try
            {
                string text;
                lock (lck)
                {
                    if (!dirty) return;
                    var sb = new StringBuilder();
                    foreach (var v in vals) sb.Append(v.Time).Append(';').Append(v.Mgdl).Append('\n');
                    text = sb.ToString();
                    dirty = false;
                }
                string f = Paths.Get(FileName);
                File.WriteAllText(f + ".tmp", text);
                if (File.Exists(f)) File.Delete(f);
                File.Move(f + ".tmp", f);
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
