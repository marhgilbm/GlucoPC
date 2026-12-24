using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;

namespace GlucoPC
{
    abstract class Source
    {
        public string LastError = "";
        /// <summary>The last attempt was refused because of the sign-in details, or because of too many requests
        /// (HTTP 429). The engine then waits longer before trying again (C08), so a wrong password does not mean a
        /// login every minute. Cleared by the engine before each attempt.</summary>
        public bool CredentialsRejected, RateLimited;
        /// <summary>The last attempt got a value that doesn't fit the unit set for the source (Medtrum): nothing was shown.
        /// Cleared by the engine before each attempt.</summary>
        public bool UnitMismatch;
        /// <summary>The last attempt was refused because the unit of a new or switched Medtrum connection is not confirmed yet
        /// (GW-CALC-06, owner decision 2026-12-24): nothing was shown or stored. Cleared by the engine before each attempt.</summary>
        public bool UnitUnconfirmed;
        public abstract string Name { get; }
        public abstract Reading Fetch(AppSettings s, DataStore st);
        public virtual Dictionary<string, string> GetPatients(AppSettings s) { return null; }
        public virtual void Reset() { }

        /// <summary>Time from which history is still missing (max. maxHours back).</summary>
        protected static long HistoryFrom(DataStore st, int maxHours)
        {
            long from = Gl.Now() - maxHours * 3600000L;
            long last = st.LastTime;
            if (last > from) from = last;
            return from;
        }

        /// <summary>A server choice in the settings that GlucoWin does not offer (e.g. from an edited or imported file):
        /// refuse to connect rather than send the password somewhere else.</summary>
        protected static Exception BadServer()
        {
            return new InvalidOperationException(I18n.T("La configuración tiene un servidor no válido: elige el servidor otra vez en Fuente de datos."));
        }

        protected string NetErr(HttpResult r)
        {
            if (r.Code == 429) RateLimited = true;
            if (r.Code < 0) return I18n.T("Sin conexión: ") + r.Error;
            if (r.Code == 429) return I18n.T("Demasiadas solicitudes (HTTP 429). Espera unos minutos o aumenta el intervalo.");
            if (r.Code == 401) return I18n.T("Acceso denegado (HTTP 401).");
            return I18n.T("Error HTTP ") + r.Code;
        }

        /// <summary>The patient whose readings are fetched (D01): the one chosen in the settings, and never another one
        /// instead. With none chosen, the account's only patient; with several, none, until the user picks one, so one
        /// person's readings and alarms are never shown as another's.</summary>
        internal static string PickPatient(string chosen, Dictionary<string, string> patients)
        {
            if (patients == null || patients.Count == 0) return null;
            if (!string.IsNullOrEmpty(chosen)) return patients.ContainsKey(chosen) ? chosen : null;
            return patients.Count == 1 ? patients.Keys.First() : null;
        }

        /// <summary>Set by Fetch when it bound the account's only patient this poll (GW-20): nothing was taken in, the binding
        /// is saved first, and the engine polls again at once with it.</summary>
        public volatile bool BoundNow;

        /// <summary>The patient to fetch (GW-20). A chosen patient: only that one. None chosen: the patient bound earlier
        /// (protected in boundEnc), and never another one in its place, even if it is now the account's only patient; if none
        /// is bound yet, the account's only patient is bound (setBound) and null is returned for this poll, so no reading is
        /// taken in before the binding is saved. Returns null when there is no patient to fetch.</summary>
        internal string ResolvePatient(string chosen, string boundEnc, Dictionary<string, string> patients, Action<string> setBound)
        {
            if (!string.IsNullOrEmpty(chosen)) return PickPatient(chosen, patients);
            string bound = string.IsNullOrEmpty(boundEnc) ? "" : (Crypto.Unprotect(boundEnc) ?? "");
            if (bound != "") return patients != null && patients.ContainsKey(bound) ? bound : null;
            string pid = PickPatient("", patients);
            if (pid == null) return null;
            setBound(Crypto.Protect(pid));
            BoundNow = true;
            return null;
        }

        /// <summary>Why ResolvePatient found no patient to fetch.</summary>
        protected static string NoPatient(string chosen, string boundEnc)
        {
            if (string.IsNullOrEmpty(chosen) && !string.IsNullOrEmpty(boundEnc) && Crypto.Unprotect(boundEnc) != "")
                return I18n.T("El paciente elegido ya no aparece en esta cuenta: elígelo otra vez en Fuente de datos (Buscar).");
            return NoPatient(chosen);
        }

        protected static string NoPatient(string chosen)
        {
            return string.IsNullOrEmpty(chosen)
                ? I18n.T("Esta cuenta sigue a varios pacientes: elige uno en Fuente de datos (Buscar).")
                : I18n.T("El paciente elegido ya no aparece en esta cuenta: elígelo otra vez en Fuente de datos (Buscar).");
        }

        public static Source Create(string key)
        {
            switch (key)
            {
                case "libre": return new LibreSource();
                case "dexcom": return new DexcomSource();
                case "medtrum": return new MedtrumSource();
                case "nightscout": return new NightscoutSource();
                case "demo": return new DemoSource();
            }
            return null;
        }
    }

    // =====================================================================
    // LibreLinkUp (follower) - API: https://libreview-unofficial.stoplight.io/
    // =====================================================================
    class LibreSource : Source
    {
        public override string Name { get { return "LibreLinkUp"; } }
        readonly object lck = new object();
        string token = "", userId = "", region = "";
        long expire;
        bool stateLoaded;
        Dictionary<string, string> patients;
        long patientsTime;

        void LoadState(AppSettings s)
        {
            if (stateLoaded) return;
            stateLoaded = true;
            try
            {
                string j = Crypto.Unprotect(s.LibreStateEnc);
                if (j != "")
                {
                    var o = Json.Parse(j);
                    token = Json.Str(o, "t", "");
                    userId = Json.Str(o, "u", "");
                    region = SafeRegion(Json.Str(o, "r", ""));
                    expire = (long)Json.Num(o, "e", 0);
                }
            }
            catch { }
        }

        void SaveState(AppSettings s)
        {
            var d = new Dictionary<string, object> { { "t", token }, { "u", userId }, { "r", region }, { "e", expire } };
            s.LibreStateEnc = Crypto.Protect(Json.Ser(d));
            s.Save();
        }

        public override void Reset()
        {
            lock (lck) { token = ""; userId = ""; region = ""; expire = 0; patients = null; stateLoaded = true; }
        }

        string Url(AppSettings s, string ep)
        {
            string tld = Safe.LibreTld(s.LibreTld);
            if (tld == null) throw BadServer();
            return (region == "" ? "https://api.libreview." + tld : "https://api-" + region + ".libreview." + tld) + ep;
        }

        Dictionary<string, string> Hdr(AppSettings s)
        {
            var h = new Dictionary<string, string> {
                { "product", "llu.android" }, { "version", VersionOk(s.LibreVersion) ? s.LibreVersion : "4.17.0" }, { "Accept", "application/json" },
                { "Content-Type", "application/json" }, { "cache-control", "no-cache" }, { "Account-Id", Crypto.Sha256Hex(userId) } };
            if (token != "") h["Authorization"] = "Bearer " + token;
            return h;
        }

        internal static bool VersionOk(string v) { return v != null && System.Text.RegularExpressions.Regex.IsMatch(v, @"\A\d{1,3}(\.\d{1,3}){1,3}\z"); }

        /// <summary>A patient ID from the server goes into the request path only if it is a plain ID (C06).</summary>
        internal static bool PatientIdOk(string id) { return id != null && System.Text.RegularExpressions.Regex.IsMatch(id, @"\A[A-Za-z0-9-]{1,64}\z"); }

        HttpResult Call(AppSettings s, string method, string ep, string body)
        {
            var r = Http.Request(method, Url(s, ep), Hdr(s), body, null, false);
            // 403 - {"data":{"minimumVersion":"4.16.0"},"status":920}
            if (r.Code == 403 && r.Body != null && r.Body.Contains("minimumVersion"))
            {
                try
                {
                    string v = Json.Str(Json.Obj(Json.Parse(r.Body), "data"), "minimumVersion", "");
                    // only a plain version number ever goes into a request header (C06): a line break would add headers
                    if (v != "" && v != s.LibreVersion && VersionOk(v))
                    {
                        s.LibreVersion = v;
                        s.Save();
                        Log.I("LibreLinkUp: versión de API actualizada a " + v);
                        r = Http.Request(method, Url(s, ep), Hdr(s), body, null, false);
                    }
                }
                catch { }
            }
            return r;
        }

        static string ErrMsg(object root)
        {
            string m = Json.Str(Json.Obj(root, "error"), "message", "");
            if (m == "") m = Json.Str(Json.Obj(root, "data"), "message", "");
            return m == "" ? "Error" : m;
        }

        object Check(AppSettings s, HttpResult r, string lastType)
        {
            if (r.Code < 0 || string.IsNullOrEmpty(r.Body)) { LastError = NetErr(r); return null; }
            if (r.Code == 401) { token = ""; LastError = I18n.T("LibreLinkUp: sesión caducada, reconectando..."); return null; }
            object root;
            try { root = Json.Parse(r.Body); }
            catch { LastError = NetErr(r) + I18n.T(" (respuesta no válida)"); return null; }
            int status = (int)Json.Num(root, "status", 0);
            if (status == 4) return Step4(s, root, lastType);
            if (status != 0)
            {
                token = "";
                if (status == 2) CredentialsRejected = true;
                LastError = status == 2 ? I18n.T("Email o contraseña de LibreLinkUp incorrectos.") : I18n.T("LibreLinkUp error ") + status + ": " + ErrMsg(root);
                return null;
            }
            if (r.Code >= 300) { LastError = NetErr(r); return null; }
            if (!Json.Has(root, "data")) { LastError = I18n.T("LibreLinkUp: respuesta sin datos."); return null; }
            return root;
        }

        // status 4: a step is required, e.g. accept terms of use (tou) or privacy policy / token (pp)
        object Step4(AppSettings s, object root, string lastType)
        {
            var data = Json.Obj(root, "data");
            token = "";
            if (data != null)
            {
                CheckRedirect(data);
                string type = Json.Str(Json.Obj(data, "step"), "type", "");
                GetToken(data);
                if (type != "" && token != "")
                {
                    if (type != lastType && (type == "pp" || type == "tou") && s.LibreAcceptTerms)
                    {
                        Log.I("LibreLinkUp: aceptando paso '" + type + "'");
                        return Check(s, Call(s, "POST", "/auth/continue/" + type, null), type);
                    }
                    token = "";
                    LastError = type == "tou"
                        ? I18n.T("LibreLinkUp pide aceptar sus nuevos términos de uso. Léelos y acéptalos en la app LibreLinkUp, o activa 'Aceptar términos y privacidad por mí'.")
                        : type == "pp"
                        ? I18n.T("LibreLinkUp pide aceptar su política de privacidad. Léela y acéptala en la app LibreLinkUp, o activa 'Aceptar términos y privacidad por mí'.")
                        : I18n.T("LibreLinkUp: se requiere una acción en la app LibreLinkUp (") + type + ").";
                    return null;
                }
            }
            token = "";
            LastError = I18n.T("LibreLinkUp: se requiere una acción adicional en la app LibreLinkUp.");
            return null;
        }

        /// <summary>The region goes into the server name, so only short letter/digit codes (e.g. "eu", "us", "ae") are accepted.</summary>
        static string SafeRegion(string r)
        {
            r = (r ?? "").Trim().ToLowerInvariant();
            return System.Text.RegularExpressions.Regex.IsMatch(r, "^[a-z0-9]{1,10}$") ? r : "";
        }

        bool CheckRedirect(Dictionary<string, object> data)
        {
            if (data != null && Json.Bool(data, "redirect"))
            {
                string raw = Json.Str(data, "region", "");
                region = SafeRegion(raw);
                if (region == "" && raw != "") { Log.E("LibreLinkUp: región no válida ignorada"); return false; }
                Log.I("LibreLinkUp: redirección a región " + region);
                return region != "";
            }
            return false;
        }

        void GetToken(Dictionary<string, object> data)
        {
            var u = Json.Obj(data, "user");
            if (u != null && Json.Has(u, "id")) userId = Json.Str(u, "id", "");
            var a = Json.Obj(data, "authTicket");
            if (a != null)
            {
                token = Json.Str(a, "token", "");
                expire = (long)Json.Num(a, "expires", 0) * 1000;
            }
        }

        bool Login(AppSettings s)
        {
            patients = null;
            for (int i = 0; i < 3; i++)
            {
                token = "";
                string body = Json.Ser(new Dictionary<string, string> {
                    { "email", (s.LibreUser ?? "").Trim() }, { "password", Crypto.Unprotect(s.LibrePassEnc).Trim() } });
                var root = Check(s, Call(s, "POST", "/llu/auth/login", body), "");
                if (root == null) { token = ""; SaveState(s); return false; }
                var data = Json.Obj(root, "data");
                if (CheckRedirect(data)) continue;
                GetToken(data);
                if (token == "") { LastError = I18n.T("LibreLinkUp no devolvió ningún token."); return false; }
                if (expire <= Gl.Now()) expire = Gl.Now() + 24L * 3600000;
                SaveState(s);
                Log.I("LibreLinkUp: sesión iniciada");
                return true;
            }
            LastError = I18n.T("LibreLinkUp: demasiadas redirecciones de región.");
            return false;
        }

        bool Ensure(AppSettings s)
        {
            LoadState(s);
            if (token == "" || expire <= Gl.Now()) return Login(s);
            return true;
        }

        Dictionary<string, string> LoadPatients(AppSettings s)
        {
            var root = Check(s, Call(s, "GET", "/llu/connections", null), "");
            if (root == null) return null;
            var res = new Dictionary<string, string>();
            var arr = Json.Arr(root, "data");
            if (arr != null)
                foreach (var o in arr)
                {
                    string id = Json.Str(o, "patientId", "");
                    if (id == "") continue;
                    string name = (Json.Str(o, "firstName", "") + " " + Json.Str(o, "lastName", "")).Trim();
                    res[id] = name == "" ? id : name;
                }
            if (res.Count == 0) LastError = I18n.T("Tu cuenta LibreLinkUp no sigue a nadie todavía: acepta la invitación en la app LibreLinkUp.");
            return res;
        }

        public override Dictionary<string, string> GetPatients(AppSettings s)
        {
            lock (lck)
            {
                LastError = "";
                for (int a = 0; a < 2; a++)
                {
                    if (!Ensure(s)) return null;
                    var p = LoadPatients(s);
                    if (p == null && token == "") continue;
                    if (p != null) { patients = p; patientsTime = Gl.Now(); }
                    return p;
                }
                return null;
            }
        }

        public override Reading Fetch(AppSettings s, DataStore st)
        {
            lock (lck)
            {
                LastError = "";
                if (string.IsNullOrEmpty(s.LibreUser) || string.IsNullOrEmpty(s.LibrePassEnc))
                {
                    LastError = I18n.T("Introduce tu email y contraseña de LibreLinkUp en Configuración.");
                    return null;
                }
                for (int attempt = 0; attempt < 2; attempt++)
                {
                    if (!Ensure(s)) return null;
                    if (patients == null || patients.Count == 0 || Gl.Now() - patientsTime > 30 * 60000)
                    {
                        var p = LoadPatients(s);
                        if (p == null) { if (token == "") continue; return null; }
                        patients = p; patientsTime = Gl.Now();
                        if (p.Count == 0) return null;
                    }
                    string pid = ResolvePatient(s.LibrePatientId, s.LibreBoundEnc, patients, b => { s.LibreBoundEnc = b; s.Save(); });
                    if (BoundNow) return null; // the binding is saved before any reading is taken in (GW-20)
                    if (pid == null) { LastError = NoPatient(s.LibrePatientId, s.LibreBoundEnc); return null; }
                    if (!PatientIdOk(pid)) { LastError = I18n.T("LibreLinkUp: respuesta sin datos."); return null; }

                    var root = Check(s, Call(s, "GET", "/llu/connections/" + pid + "/graph", null), "");
                    if (root == null) { if (token == "") { SaveState(s); continue; } return null; }
                    var data = Json.Obj(root, "data");
                    ParseGraph(Json.Arr(data, "graphData"), st);
                    var conn = Json.Obj(data, "connection");
                    var gm = Json.Obj(conn, "glucoseMeasurement");
                    if (gm == null) { LastError = I18n.T("LibreLinkUp no tiene un valor actual (¿sensor activo y app Libre conectada?)."); return null; }
                    var r = new Reading { Source = Name, Patient = patients[pid] };
                    r.Time = ParseTime(gm);
                    r.Mgdl = (int)Json.Num(gm, "ValueInMgPerDl", 0);
                    r.Rate = TrendRate((int)Json.Num(gm, "TrendArrow", 0));
                    var sensor = Json.Obj(conn, "sensor");
                    if (sensor != null)
                    {
                        r.Serial = Json.Str(sensor, "sn", "");
                        long a = (long)Json.Num(sensor, "a", 0);
                        if (a > 0) r.SensorStart = a * 1000;
                    }
                    return r;
                }
                if (LastError == "") LastError = I18n.T("No se pudo conectar con LibreLinkUp.");
                return null;
            }
        }

        static readonly string[] Fmts = { "M/d/yyyy h:mm:ss tt", "M/d/yyyy h:m:s tt", "M/d/yyyy H:mm:ss" };
        static long ParseTime(Dictionary<string, object> o)
        {
            DateTime d;
            string f = Json.Str(o, "FactoryTimestamp", "");
            if (DateTime.TryParseExact(f, Fmts, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out d))
                return Gl.FromDate(d);
            f = Json.Str(o, "Timestamp", "");
            if (DateTime.TryParseExact(f, Fmts, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out d))
                return Gl.FromDate(d);
            return 0; // no time: never shown as measured now (D02); the engine leaves such a reading out
        }

        static void ParseGraph(object[] arr, DataStore st)
        {
            if (arr == null) return;
            var list = new List<GlucoseValue>();
            foreach (var o in arr)
            {
                var d = o as Dictionary<string, object>;
                if (d == null) continue;
                int v = (int)Json.Num(d, "ValueInMgPerDl", 0);
                if (Gl.Valid(v)) list.Add(new GlucoseValue(ParseTime(d), v));
            }
            st.Add(list.OrderBy(x => x.Time));
        }

        static float TrendRate(int t)
        {
            switch (t)
            {
                case 1: return -2f;
                case 2: return -1f;
                case 3: return 0f;
                case 4: return 1f;
                case 5: return 2f;
            }
            return float.NaN;
        }
    }

    // =====================================================================
    // Dexcom Share
    // =====================================================================
    class DexcomSource : Source
    {
        public override string Name { get { return I18n.T("Dexcom Share"); } }
        readonly object lck = new object();
        string session;
        const string AppId = "d89443d2-327c-4a6f-89e5-496bbb0317db";
        const string AppIdJp = "d8665ade-9673-4e27-9ff6-92db4ce13d13";
        const string Invalid = "00000000-0000-0000-0000-000000000000";

        static string Server(string c)
        {
            c = Safe.DexServer(c);
            if (c == null) throw BadServer();
            if (c == "us") return "https://share2.dexcom.com";
            if (c == "jp") return "https://share.dexcom.jp";
            return "https://shareous1.dexcom.com";
        }

        static Dictionary<string, string> Hdr()
        {
            return new Dictionary<string, string> {
                { "User-Agent", "Dexcom Share/3.0.2.11 CFNetwork/711.2.23 Darwin/14.0.0" },
                { "Accept", "application/json" }, { "Content-Type", "application/json" } };
        }

        public override void Reset() { lock (lck) session = null; }

        string DexErr(HttpResult r)
        {
            if (r.Code > 0 && !string.IsNullOrEmpty(r.Body))
            {
                try
                {
                    var o = Json.Parse(r.Body);
                    string code = Json.Str(o, "Code", "");
                    string m = Json.Str(o, "Message", "");
                    if (code.Contains("Password") || code.Contains("AccountNotFound"))
                        return I18n.T("Usuario o contraseña de Dexcom incorrectos.");
                    if (m != "") return "Dexcom: " + m;
                }
                catch { }
            }
            return NetErr(r);
        }

        string PostId(AppSettings s, string path, Dictionary<string, string> body)
        {
            var r = Http.Request("POST", Server(s.DexServer) + "/ShareWebServices/Services/General/" + path, Hdr(), Json.Ser(body), null, false);
            if (r.Code != 200) { LastError = DexErr(r); return null; }
            string id = (r.Body ?? "").Trim().Trim('"');
            if (id == "" || id == Invalid)
            {
                CredentialsRejected = true;
                LastError = I18n.T("Usuario o contraseña de Dexcom incorrectos (usa la cuenta del paciente con Share activado, no la de seguidor).");
                return null;
            }
            // the session ID goes into a URL: only a plain ID (C06)
            if (!System.Text.RegularExpressions.Regex.IsMatch(id, @"\A[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12}\z"))
            { LastError = I18n.T("Dexcom: respuesta no válida."); return null; }
            return id;
        }

        bool Auth(AppSettings s)
        {
            string app = s.DexServer == "jp" ? AppIdJp : AppId;
            string pw = Crypto.Unprotect(s.DexPassEnc);
            string acc = PostId(s, "AuthenticatePublisherAccount", new Dictionary<string, string> {
                { "accountName", (s.DexUser ?? "").Trim() }, { "password", pw }, { "applicationId", app } });
            if (acc == null) return false;
            session = PostId(s, "LoginPublisherAccountById", new Dictionary<string, string> {
                { "accountId", acc }, { "password", pw }, { "applicationId", app } });
            if (session != null) Log.I("Dexcom: sesión iniciada");
            return session != null;
        }

        static float Trend(object t)
        {
            if (t is string)
            {
                int n;
                if (int.TryParse((string)t, out n)) t = n;
                else return Gl.RateFromLabel((string)t);
            }
            switch ((int)Json.ToNum(t, 0))
            {
                case 1: return 3f;
                case 2: return 2f;
                case 3: return 1f;
                case 4: return 0f;
                case 5: return -1f;
                case 6: return -2f;
                case 7: return -3f;
            }
            return float.NaN;
        }

        static long ParseWT(string wt)
        {
            var digits = new string((wt ?? "").Where(char.IsDigit).ToArray());
            long t;
            return long.TryParse(digits, out t) ? t : 0;
        }

        public override Reading Fetch(AppSettings s, DataStore st)
        {
            lock (lck)
            {
                LastError = "";
                if (string.IsNullOrEmpty(s.DexUser) || string.IsNullOrEmpty(s.DexPassEnc))
                {
                    LastError = I18n.T("Introduce tu usuario y contraseña de Dexcom en Configuración.");
                    return null;
                }
                for (int a = 0; a < 2; a++)
                {
                    if (session == null && !Auth(s)) return null;
                    long from = HistoryFrom(st, 24);
                    int minutes = (int)((Gl.Now() - from) / 60000);
                    string q = minutes > 5
                        ? "minutes=" + Math.Min(minutes + 5, 1440) + "&maxCount=" + Math.Min(minutes / 5 + 2, 288)
                        : "minutes=30&maxCount=1";
                    var r = Http.Request("POST", Server(s.DexServer) + "/ShareWebServices/Services/Publisher/ReadPublisherLatestGlucoseValues?sessionId="
                        + session + "&" + q, Hdr(), "", null, false);
                    if (r.Code == 500 && r.Body != null && r.Body.Contains("Session")) { session = null; continue; }
                    if (r.Code != 200) { LastError = DexErr(r); session = null; return null; }
                    object[] arr;
                    try { arr = Json.Parse(r.Body) as object[]; }
                    catch { LastError = I18n.T("Dexcom: respuesta no válida."); return null; } // C16
                    if (arr == null || arr.Length == 0) { LastError = I18n.T("Dexcom no devolvió valores recientes."); return null; }
                    Reading best = null;
                    var list = new List<GlucoseValue>();
                    foreach (var o in arr)
                    {
                        long t = ParseWT(Json.Str(o, "WT", ""));
                        int v = (int)Json.Num(o, "Value", 0);
                        if (t <= 0 || !Gl.Valid(v)) continue;
                        list.Add(new GlucoseValue(t, v));
                        if (best == null || t > best.Time)
                            best = new Reading { Time = t, Mgdl = v, Rate = Trend(Json.Get(o, "Trend")), Source = Name };
                    }
                    st.Add(list.OrderBy(x => x.Time));
                    if (best == null) LastError = I18n.T("Dexcom: valores no válidos.");
                    return best;
                }
                if (LastError == "") LastError = I18n.T("No se pudo conectar con Dexcom.");
                return null;
            }
        }
    }

    // =====================================================================
    // Medtrum EasyFollow
    // =====================================================================
    class MedtrumSource : Source
    {
        public override string Name { get { return "Medtrum"; } }
        readonly object lck = new object();
        CookieContainer jar;
        Dictionary<string, string> patients;

        static string Base(AppSettings s)
        {
            string tld = Safe.MedTld(s.MedTld);
            if (tld == null) throw BadServer();
            return "https://easyview.medtrum." + tld;
        }

        static Dictionary<string, string> Hdr()
        {
            return new Dictionary<string, string> {
                { "DevInfo", "Android 14;Windows PC;Android 14" }, { "AppTag", "v=1.2.70(112);n=eyfo;p=android" }, { "User-Agent", "okhttp/3.5.0" } };
        }

        public override void Reset() { lock (lck) { jar = null; patients = null; } }

        /// <summary>The server answered, and said no (e.g. wrong user or password at login).</summary>
        bool refused;

        object Check(HttpResult r)
        {
            refused = false;
            if (r.Code < 0 || string.IsNullOrEmpty(r.Body)) { LastError = NetErr(r); return null; }
            object o;
            try { o = Json.Parse(r.Body); }
            catch { LastError = NetErr(r) + I18n.T(" (respuesta no válida)"); return null; }
            string res = Json.Str(o, "res", "OK");
            if (res != "OK") { refused = true; LastError = "Medtrum: " + Json.Str(o, "msg", "error"); jar = null; return null; }
            if (r.Code >= 300) { LastError = NetErr(r); return null; }
            return o;
        }

        bool Login(AppSettings s)
        {
            jar = new CookieContainer();
            patients = null;
            string data = "apptype=Follow&user_type=M&platform=google&user_name=" + Uri.EscapeDataString((s.MedUser ?? "").Trim())
                + "&password=" + Uri.EscapeDataString(Crypto.Unprotect(s.MedPassEnc).Trim());
            var h = Hdr();
            h["Content-Type"] = "application/x-www-form-urlencoded";
            if (Check(Http.Request("POST", Base(s) + "/mobile/ajax/login", h, data, jar, false)) == null) { if (refused) CredentialsRejected = true; jar = null; return false; }
            Log.I("Medtrum: sesión iniciada");
            return true;
        }

        Dictionary<string, string> LoadPatients(AppSettings s)
        {
            var o = Check(Http.Request("GET", Base(s) + "/mobile/ajax/logindata", Hdr(), null, jar, false));
            if (o == null) return null;
            var res = new Dictionary<string, string>();
            var arr = Json.Arr(o, "monitorlist");
            if (arr != null)
                foreach (var d in arr)
                {
                    string id = Json.Str(d, "username", "");
                    if (id != "") res[id] = Json.Str(d, "real_name", id).Trim();
                }
            if (res.Count == 0) LastError = I18n.T("Medtrum: no hay pacientes en esta cuenta.");
            return res;
        }

        public override Dictionary<string, string> GetPatients(AppSettings s)
        {
            lock (lck)
            {
                LastError = "";
                if (jar == null && !Login(s)) return null;
                var p = LoadPatients(s);
                if (p == null && jar == null && Login(s)) p = LoadPatients(s);
                if (p != null) patients = p;
                return p;
            }
        }

        /// <summary>The unit of a new or switched connection whose check was declined or failed: no value is accepted until the
        /// user confirms the unit or chooses it (GW-CALC-06, owner decision 2026-12-24).</summary>
        internal const string Pending = "pending";

        /// <summary>Whether saving a Medtrum connection must first compare Medtrum's value with the user's app: a new connection, or
        /// one switched to another account, server or patient, unless the user chose mmol/L or mg/dL by hand in this edit.</summary>
        internal static bool NeedsConfirm(bool newOrSwitched, string before, string after)
        {
            if (!newOrSwitched) return false;
            after = after ?? "";
            return !((after == "mmol" || after == "mgdl") && after != (before ?? ""));
        }

        /// <summary>A unit this connection may be read in: confirmed ("mmol", "mgdl") or an existing connection never checked ("",
        /// read as mmol/L, as before 2.10.6). Not confirmed or unknown: no value is accepted.</summary>
        internal static bool UnitUsable(string unit) { unit = unit ?? ""; return unit == "" || unit == "mmol" || unit == "mgdl"; }

        /// <summary>A Medtrum value in mg/dL, read in the unit the user confirmed: "mgdl" as mg/dL, "mmol" or "" (an existing
        /// connection never checked) as mmol/L. Not confirmed or unknown: 0. 0 = not a reading; the caller checks Gl.Valid.</summary>
        internal static int ToMgdl(double g, string unit)
        {
            if (!UnitUsable(unit)) return 0;
            return unit == "mgdl" ? Gl.FromMgdl(g) : Gl.FromMmol(g);
        }

        /// <summary>For the unit check: the one unit in which the value is a valid glucose value, or null when it is valid in
        /// neither. The ranges never overlap (mmol/L up to 33.3, mg/dL from 36), so at most one fits. This only builds the
        /// question; the user decides by comparing with their Medtrum app, and nothing is read in it until they confirm.</summary>
        internal static string UnitThatFits(double g)
        {
            if (Gl.Valid(ToMgdl(g, "mmol"))) return "mmol";
            if (Gl.Valid(ToMgdl(g, "mgdl"))) return "mgdl";
            return null;
        }

        /// <summary>For the unit check: the value Medtrum sends now for the chosen patient, as sent (NaN when there is none, with
        /// the reason in LastError). Signs in with the given settings; stores nothing, binds no patient, takes in no reading.</summary>
        public double CurrentRawValue(AppSettings s)
        {
            lock (lck)
            {
                LastError = "";
                if (string.IsNullOrEmpty(s.MedUser) || string.IsNullOrEmpty(s.MedPassEnc))
                {
                    LastError = I18n.T("Introduce tu usuario y contraseña de Medtrum EasyFollow en Configuración.");
                    return double.NaN;
                }
                if (jar == null && !Login(s)) return double.NaN;
                var p = LoadPatients(s);
                if (p == null || p.Count == 0) return double.NaN;
                string pid = !string.IsNullOrEmpty(s.MedPatientId) && p.ContainsKey(s.MedPatientId) ? s.MedPatientId : p.Count == 1 ? p.Keys.First() : null;
                if (pid == null) { LastError = I18n.T("Elige primero el paciente."); return double.NaN; }
                var o = Check(Http.Request("GET", Base(s) + "/mobile/ajax/monitor?flag=monitor_list", Hdr(), null, jar, false));
                if (o == null) return double.NaN;
                var arr = Json.Arr(o, "monitorlist");
                if (arr != null)
                    foreach (var d in arr)
                    {
                        if (Json.Str(d, "username", "") != pid) continue;
                        double g = Json.Num(Json.Obj(d, "sensor_status"), "glucose", double.NaN);
                        if (g == 0 || double.IsNaN(g)) { LastError = I18n.T("Medtrum: no hay valor válido."); return double.NaN; }
                        return g;
                    }
                LastError = I18n.T("Medtrum: paciente no encontrado.");
                return double.NaN;
            }
        }

        static float Trend(int t)
        {
            if (t >= 1 && t <= 3) return t;
            if (t >= 4 && t <= 6) return 3 - t;
            if (t == 0 || t == 8) return 0f;
            return float.NaN;
        }

        public override Reading Fetch(AppSettings s, DataStore st)
        {
            lock (lck)
            {
                LastError = "";
                if (string.IsNullOrEmpty(s.MedUser) || string.IsNullOrEmpty(s.MedPassEnc))
                {
                    LastError = I18n.T("Introduce tu usuario y contraseña de Medtrum EasyFollow en Configuración.");
                    return null;
                }
                for (int a = 0; a < 2; a++)
                {
                    if (jar == null && !Login(s)) return null;
                    if (patients == null || patients.Count == 0)
                    {
                        var p = LoadPatients(s);
                        if (p == null) { if (jar == null) continue; return null; }
                        patients = p;
                        if (p.Count == 0) return null;
                    }
                    string pid = ResolvePatient(s.MedPatientId, s.MedBoundEnc, patients, b => { s.MedBoundEnc = b; s.Save(); });
                    if (BoundNow) return null; // the binding is saved before any reading is taken in (GW-20)
                    if (pid == null) { LastError = NoPatient(s.MedPatientId, s.MedBoundEnc); return null; }

                    long from = HistoryFrom(st, 24);
                    var o = Check(Http.Request("GET", Base(s) + "/mobile/ajax/monitor?flag=monitor_list", Hdr(), null, jar, false));
                    if (o == null) { if (jar == null) continue; return null; }
                    var r = ParseMonitor(o, pid, s.MedUnit);
                    if (r == null) return null;
                    r.Patient = patients[pid];
                    if ((Gl.Now() - from) / 60000 > 2) LoadGraph(s, pid, from, st);
                    return r;
                }
                if (LastError == "") LastError = I18n.T("No se pudo conectar con Medtrum.");
                return null;
            }
        }

        Reading ParseMonitor(object o, string pid, string unit)
        {
            UnitMismatch = false;
            UnitUnconfirmed = false;
            var arr = Json.Arr(o, "monitorlist");
            if (arr == null || arr.Length == 0) { LastError = I18n.T("Medtrum: no hay pacientes."); return null; }
            foreach (var d in arr)
            {
                if (Json.Str(d, "username", "") != pid) continue;
                var ss = Json.Obj(d, "sensor_status");
                if (ss == null) { LastError = I18n.T("Medtrum: sin datos del sensor."); return null; }
                double g = Json.Num(ss, "glucose", double.NaN);
                if (g == 0 || double.IsNaN(g)) // 0 = no value: the sensor state says why
                {
                    int seq = (int)Json.Num(ss, "sequence", 0);
                    int cal = (int)Json.Num(ss, "nextSequenceNeedCalibrate", int.MaxValue);
                    if (Json.Has(ss, "sequence") && seq <= 15) LastError = I18n.T("Medtrum: sensor nuevo calentando.");
                    else if (Json.Has(ss, "nextSequenceNeedCalibrate") && seq >= cal) LastError = I18n.T("Medtrum: el sensor necesita calibración.");
                    else LastError = I18n.T("Medtrum: no hay valor válido.");
                    return null;
                }
                // GW-CALC-06 (UNVERIFIED provider behaviour): EasyFollow publishes no documentation and this endpoint sends
                // no unit field. Values are read in the unit the user confirmed against their Medtrum app (MedUnit), or as
                // mmol/L when not checked, the unit seen in public third-party traces. Never guessed from the size of the
                // value: one that doesn't fit the unit (5.9 as mg/dL, 106 as mmol/L) is not a valid reading, so nothing is
                // shown and the user is asked to check the unit; a high can never become a low.
                if (!UnitUsable(unit))
                {
                    UnitUnconfirmed = true;
                    LastError = I18n.T("Medtrum: confirma la unidad de esta conexión para ver sus lecturas.");
                    return null;
                }
                int mg = ToMgdl(g, unit);
                if (!Gl.Valid(mg))
                {
                    UnitMismatch = true;
                    LastError = I18n.T("Medtrum: el valor {0} no encaja con la unidad elegida para Medtrum y no se muestra. Comprueba la unidad en la configuración de la conexión.",
                        g.ToString(CultureInfo.CurrentCulture));
                    return null;
                }
                var r = new Reading { Source = Name };
                r.Time = (long)Json.Num(ss, "updateTime", 0) * 1000;
                r.Mgdl = mg;
                if (Json.Has(ss, "glucoseRate")) r.Rate = Trend((int)Json.Num(ss, "glucoseRate", 7));
                if (Json.Has(ss, "serial") && Json.Has(ss, "sensorId"))
                    r.Serial = ((long)Json.Num(ss, "serial", 0)).ToString("X8") + "-" + (long)Json.Num(ss, "sensorId", 0);
                if (Json.Has(ss, "sequence"))
                    r.SensorStart = Gl.Now() - (long)Json.Num(ss, "sequence", 0) * 2 * 60000;
                var pump = Json.Obj(d, "pump_status");
                if (pump != null && Json.Has(pump, "iob")) r.Iob = (float)Json.Num(pump, "iob", double.NaN);
                return r;
            }
            LastError = I18n.T("Medtrum: paciente no encontrado.");
            return null;
        }

        /// <summary>History rows [?, time in seconds, ?, glucose]: glucose is read as mmol/L like the live value (GW-CALC-06,
        /// UNVERIFIED provider behaviour: no documentation or unit field; same fail-safe as the live value);
        /// rows with a missing, malformed or out-of-range value are left out, never guessed to be mg/dL.</summary>
        internal static List<GlucoseValue> ParseGraph(object[] arr, long from) { return ParseGraph(arr, from, ""); }

        /// <summary>As above, in the unit the user confirmed (MedUnit); rows that don't fit it are left out.</summary>
        internal static List<GlucoseValue> ParseGraph(object[] arr, long from, string unit)
        {
            var list = new List<GlucoseValue>();
            if (arr == null) return list;
            foreach (var row in arr)
            {
                var a = row as object[];
                if (a == null || a.Length < 4) continue;
                long t = (long)(Json.ToNum(a[1], 0) * 1000);
                int mg = ToMgdl(Json.ToNum(a[3], double.NaN), unit);
                if (t > 0 && t >= from && Gl.Valid(mg)) list.Add(new GlucoseValue(t, mg));
            }
            return list;
        }

        void LoadGraph(AppSettings s, string pid, long from, DataStore st)
        {
            try
            {
                string f = "yyyy-MM-dd HH:mm:ss";
                string url = Base(s) + "/mobile/ajax/download?flag=sg&st=" + Uri.EscapeDataString(Gl.Local(from).ToString(f, CultureInfo.InvariantCulture))
                    + "&et=" + Uri.EscapeDataString(DateTime.Now.ToString(f, CultureInfo.InvariantCulture)) + "&user_name=" + Uri.EscapeDataString(pid);
                var o = Check(Http.Request("GET", url, Hdr(), null, jar, false));
                var arr = Json.Arr(o, "data");
                if (arr == null) return;
                st.Add(ParseGraph(arr, from, s.MedUnit).OrderBy(x => x.Time));
            }
            catch (Exception ex) { Log.E("Medtrum graph: " + ex.Message); }
        }
    }

    // =====================================================================
    // Nightscout (also Juggluco / xDrip+ local web server, which provide the same API)
    // =====================================================================
    class NightscoutSource : Source
    {
        /// <summary>An /entries "sgv" is in mg/dL by the Nightscout API; values under 39 are sensor error codes (e.g. 5 =
        /// sensor not ready), not readings (D03): never converted as if they were mmol/L.</summary>
        internal static int EntryMg(double sgv) { return sgv >= 39 && sgv <= 1000 ? (int)Math.Round(sgv) : 0; }

        public override string Name { get { return "Nightscout"; } }

        /// <summary>The checked server address ("" if none entered); an unsafe address stops the connection with a message.</summary>
        static string Base(AppSettings s)
        {
            string err;
            string u = Safe.NightscoutBase(s.NsUrl, out err);
            if (u == null) throw new InvalidOperationException(err);
            return u;
        }

        /// <summary>"Accept invalid certificates" only ever applies to a server on this PC or the home network.</summary>
        static bool TrustAll(AppSettings s)
        {
            if (!s.NsTrustAll) return false;
            Uri u;
            string b = Base(s);
            return b != "" && Uri.TryCreate(b, UriKind.Absolute, out u) && Safe.IsLocalHost(u.Host);
        }

        static string Url(AppSettings s, string ep)
        {
            string u = Base(s) + ep;
            if (!string.IsNullOrEmpty(s.NsToken)) u += (u.Contains("?") ? "&" : "?") + "token=" + Uri.EscapeDataString(s.NsToken.Trim());
            return u;
        }

        static Dictionary<string, string> Hdr(AppSettings s)
        {
            var h = new Dictionary<string, string> { { "Accept", "application/json" } };
            string secret = Crypto.Unprotect(s.NsSecretEnc);
            if (secret != "") h["api-secret"] = Crypto.Sha1Hex(secret);
            return h;
        }

        HttpResult Get(AppSettings s, string ep) { return Http.Request("GET", Url(s, ep), Hdr(s), null, null, TrustAll(s)); }

        static float Trend(object o)
        {
            if (Json.Has(o, "trend"))
            {
                switch ((int)Json.Num(o, "trend", 0))
                {
                    case 1: return 4f;
                    case 2: return 2f;
                    case 3: return 1f;
                    case 4: return 0f;
                    case 5: return -1f;
                    case 6: return -2f;
                    case 7: return -4f;
                }
            }
            if (Json.Has(o, "direction")) return Gl.RateFromLabel(Json.Str(o, "direction", ""));
            return float.NaN;
        }

        public override Reading Fetch(AppSettings s, DataStore st)
        {
            LastError = "";
            string berr;
            string nsBase = Safe.NightscoutBase(s.NsUrl, out berr);
            if (nsBase == null) { LastError = berr; return null; }
            if (nsBase == "") { LastError = I18n.T("Introduce la URL de Nightscout en Configuración."); return null; }

            long from = HistoryFrom(st, 24);
            int minutes = (int)((Gl.Now() - from) / 60000);
            if (minutes > 2)
            {
                var h = Get(s, "/api/v1/entries/sgv.json?find%5Bdate%5D%5B%24gt%5D=" + from + "&count=" + Math.Min(minutes + 5, 2000));
                if (h.Code == 200)
                {
                    try
                    {
                        var arr = Json.Parse(h.Body) as object[];
                        if (arr != null)
                        {
                            var list = new List<GlucoseValue>();
                            foreach (var e in arr)
                            {
                                long t = (long)Json.Num(e, "date", 0);
                                int v = EntryMg(Json.Num(e, "sgv", 0));
                                if (t > 0 && Gl.Valid(v)) list.Add(new GlucoseValue(t, v));
                            }
                            st.Add(list.OrderBy(x => x.Time));
                        }
                    }
                    catch { }
                }
            }

            Reading r = null;
            // GW-CALC-06: the Pebble value is in the server's display unit unless mg/dL is asked for (Nightscout honours
            // units=mg/dl; xDrip+ ignores it). It is accepted only as a valid mg/dL value, like an /entries value: an mmol/L
            // number or a sensor error code is never converted, and the current entry (mg/dL by the API) is used instead.
            var p = Get(s, "/pebble?units=mg/dl");
            long pebbleTime = 0;
            float pebbleIob = float.NaN, pebbleCob = float.NaN;
            if (p.Code == 200)
            {
                try
                {
                    var bgs = Json.Arr(Json.Parse(p.Body), "bgs");
                    if (bgs != null && bgs.Length > 0)
                    {
                        var b = bgs[0];
                        long t = (long)Json.Num(b, "datetime", 0);
                        if (s.NsIobCob && t > 0)
                        {
                            pebbleTime = t;
                            if (Json.Has(b, "iob")) pebbleIob = (float)Json.Num(b, "iob", double.NaN);
                            if (Json.Has(b, "cob")) pebbleCob = (float)Json.Num(b, "cob", double.NaN);
                        }
                        int mg = EntryMg(Json.Num(b, "sgv", double.NaN));
                        if (Gl.Valid(mg) && t > 0)
                        {
                            r = new Reading { Source = Name, Time = t, Mgdl = mg, Rate = Trend(b) };
                            if (Json.Has(b, "device")) r.Serial = Json.Str(b, "device", "");
                            r.Iob = pebbleIob; r.Cob = pebbleCob;
                        }
                    }
                }
                catch { r = null; }
            }
            if (r == null)
            {
                var c = Get(s, "/api/v1/entries/current.json");
                if (c.Code == 200)
                {
                    try
                    {
                        var arr = Json.Parse(c.Body) as object[];
                        object e = arr != null && arr.Length > 0 ? arr[0] : Json.Parse(c.Body);
                        long t = (long)Json.Num(e, "date", 0);
                        int v = EntryMg(Json.Num(e, "sgv", 0));
                        if (t > 0 && Gl.Valid(v))
                        {
                            r = new Reading { Source = Name, Time = t, Mgdl = v, Rate = Trend(e), Serial = Json.Str(e, "device", "") };
                            // IOB/COB come only from the Pebble endpoint: kept when it describes the same moment
                            if (pebbleTime == t) { r.Iob = pebbleIob; r.Cob = pebbleCob; }
                        }
                        else LastError = I18n.T("Nightscout: no hay valores de glucosa.");
                    }
                    catch { LastError = I18n.T("Nightscout: respuesta no válida."); }
                }
                else if (c.Code == 401 || p.Code == 401)
                { CredentialsRejected = true;
                    LastError = I18n.T("Nightscout: acceso denegado (revisa API secret o token)."); }
                else
                    LastError = "Nightscout: " + NetErr(c);
            }
            return r;
        }
    }

    // =====================================================================
    // Demo values (for testing the display)
    // =====================================================================
    class DemoSource : Source
    {
        public override string Name { get { return I18n.T("Demostración"); } }

        static int Val(long t)
        {
            double h = t / 3600000.0;
            double v = 135 + 75 * Math.Sin(h * 2 * Math.PI / 5) + 25 * Math.Sin(h * 2 * Math.PI / 1.3);
            return Math.Max(40, (int)Math.Round(v));
        }

        public override Reading Fetch(AppSettings s, DataStore st)
        {
            LastError = "";
            // each extra person gets a different (but stable) curve
            long shift = st.FileName == "history.csv" ? 0 : (Math.Abs(st.FileName.GetHashCode()) % 300) * 60000L;
            Func<long, int> V = t => Val(t + shift);
            long now = Gl.Now() / 60000 * 60000;
            long from = HistoryFrom(st, 24) / 60000 * 60000 + 60000;
            var list = new List<GlucoseValue>();
            for (long t = from; t < now; t += 60000) list.Add(new GlucoseValue(t, V(t)));
            st.Add(list);
            return new Reading
            {
                Source = Name, Time = now, Mgdl = V(now), Rate = (V(now) - V(now - 300000)) / 5f,
                Iob = 1.35f, Cob = 18f, Patient = "Demo", Serial = "DEMO-0001", SensorStart = now - 6L * 24 * 3600000
            };
        }
    }
}
