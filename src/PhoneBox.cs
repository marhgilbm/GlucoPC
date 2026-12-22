using System;
using System.Collections.Generic;
using System.Net;
using System.Text;
using System.Threading;

namespace GlucoPC
{
    /// <summary>Sends readings and alarms to a local PhoneBox agent (https://github.com/ersinkoc/phonebox),
    /// which shows them on an Android phone. Best effort: if PhoneBox is not running nothing happens.</summary>
    static class PhoneBox
    {
        const string BaseUrl = "http://127.0.0.1:8765";

        /// <summary>Pushes the value for a "Pushed value" widget with the key "glucosa" (or "glucosa-2", ...).</summary>
        public static void PushReading(AppSettings s, Reading r, string key, string person) { PushReading(s, r, key, person, null); }

        /// <summary>stillLive: checked again just before sending (GW-14), so a value of an older connection or a cleared
        /// history that was queued is never sent.</summary>
        public static void PushReading(AppSettings s, Reading r, string key, string person, Func<bool> stillLive)
        {
            if (s == null || r == null || !s.PhoneBoxEnabled || !ReadingRules.Live(r, Gl.Now())) return; // never a value ahead of the clock (GW-14)
            // the value disappears from the phone when it is too old to be trusted
            long ttl = Math.Max(5, s.ObsoleteMin) * 60L - (Gl.Now() - r.Time) / 1000;
            if (ttl <= 0) return;
            bool mmol = s.UseMmol;
            string level;
            if (r.Mgdl <= s.Alarm(AlarmTypes.VeryLow).Threshold || r.Mgdl >= s.Alarm(AlarmTypes.VeryHigh).Threshold) level = "error";
            else if (r.Mgdl < s.TargetMin || r.Mgdl > s.TargetMax) level = "warn";
            else level = "ok";

            var sub = new StringBuilder();
            sub.Append(Gl.ArrowChar(r.Rate));
            if (!float.IsNaN(r.Delta)) sub.Append("  ").Append(Gl.FmtDelta(r.Delta, mmol));
            sub.Append("  · ").Append(Gl.T(r.Time));

            var data = new Dictionary<string, object>
            {
                { "value", Gl.Fmt(r.Mgdl, mmol) },
                { "unit", Gl.Unit(mmol) },
                { "title", string.IsNullOrEmpty(person) ? I18n.T("Glucosa") : person },
                { "sub", sub.ToString() },
                { "level", level },
                { "ttl", ttl }
            };
            Post("/api/push/" + Uri.EscapeDataString(key), Json.Ser(data), stillLive);
        }

        /// <summary>Shows an alarm on the phone (toast, vibration, lights up the night screen).</summary>
        public static void Notify(AppSettings s, string type, Reading r, string person)
        {
            if (s == null || r == null || !s.PhoneBoxEnabled) return;
            bool mmol = s.UseMmol;
            string text = Gl.Fmt(r.Mgdl, mmol) + " " + Gl.Unit(mmol) + " " + Gl.ArrowChar(r.Rate);
            string title = AlarmTypes.Name(type) + (string.IsNullOrEmpty(person) ? "" : " · " + person);
            bool danger = type == AlarmTypes.VeryLow || type == AlarmTypes.VeryHigh || type == AlarmTypes.Low;
            var data = new Dictionary<string, object>
            {
                { "title", "GlucoWin: " + title },
                { "text", text },
                { "level", danger ? "error" : "warn" },
                { "vibrate", true },
                { "wake", true },
                { "seconds", 30 }
            };
            Post("/api/notify", Json.Ser(data));
        }

        /// <summary>The only PhoneBox API methods GlucoWin calls: /api/notify and /api/push/<escaped key>.</summary>
        internal static bool PathAllowed(string path)
        {
            if (path == "/api/notify") return true;
            const string push = "/api/push/";
            if (path == null || !path.StartsWith(push, StringComparison.Ordinal) || path.Length == push.Length || path.Length > push.Length + 200) return false;
            foreach (char c in path.Substring(push.Length))
                if (!(char.IsLetterOrDigit(c) && c < 128) && c != '%' && c != '-' && c != '_' && c != '.' && c != '~') return false;
            return path.IndexOf("..", StringComparison.Ordinal) < 0;
        }

        static void Post(string path, string json) { Post(path, json, null); }

        /// <summary>Tests only: receives what would be sent (path, json) instead of the network. Never set by GlucoWin.</summary>
        internal static Action<string, string> SendHook;

        static void Post(string path, string json, Func<bool> stillLive)
        {
            ThreadPool.QueueUserWorkItem(_ =>
            {
                // a check that fails for any reason counts as "no longer current": nothing is sent, and the worker never crashes
                try { if (stillLive != null && !stillLive()) return; }
                catch { return; }
                var h = SendHook;
                if (h != null) h(path, json); else Send(BaseUrl, path, json);
            });
        }

        /// <summary>Best effort: true only for a 2xx answer from the agent itself. Redirects are never followed (the
        /// glucose data must not go anywhere but the local agent), and nothing about the answer is logged.</summary>
        internal static bool Send(string baseUrl, string path, string json)
        {
            if (!PathAllowed(path)) { Log.E("PhoneBox: unexpected API path refused"); return false; }
            Net.Count();
            try
            {
                var req = (HttpWebRequest)WebRequest.Create(baseUrl + path);
                req.Method = "POST";
                req.ContentType = "application/json; charset=utf-8";
                req.Timeout = 3000;
                req.ReadWriteTimeout = 3000;
                req.AllowAutoRedirect = false;
                req.Proxy = null;
                byte[] body = Encoding.UTF8.GetBytes(json);
                req.ContentLength = body.Length;
                using (var st = req.GetRequestStream()) st.Write(body, 0, body.Length);
                using (var r = (HttpWebResponse)req.GetResponse())
                {
                    int code = (int)r.StatusCode;
                    if (code >= 200 && code < 300) return true;
                    Log.I("PhoneBox: answer " + code + " not accepted (redirects are not followed)");
                    return false;
                }
            }
            catch (WebException ex)
            {
                var r = ex.Response as HttpWebResponse;
                Log.I("PhoneBox: " + (r != null ? "answer " + (int)r.StatusCode : ex.Status.ToString()));
                if (r != null) r.Close();
                return false;
            }
            catch (Exception ex) { Log.I("PhoneBox: " + ex.GetType().Name); return false; }
        }
    }
}
