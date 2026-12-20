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
        public static void PushReading(AppSettings s, Reading r, string key, string person)
        {
            if (s == null || r == null || !s.PhoneBoxEnabled || !Gl.Valid(r.Mgdl)) return;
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
            Post("/api/push/" + Uri.EscapeDataString(key), Json.Ser(data));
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

        static void Post(string path, string json)
        {
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    var req = (HttpWebRequest)WebRequest.Create(BaseUrl + path);
                    req.Method = "POST";
                    req.ContentType = "application/json; charset=utf-8";
                    req.Timeout = 3000;
                    req.Proxy = null;
                    byte[] body = Encoding.UTF8.GetBytes(json);
                    req.ContentLength = body.Length;
                    using (var st = req.GetRequestStream()) st.Write(body, 0, body.Length);
                    using (req.GetResponse()) { }
                }
                catch (Exception ex) { Log.I("PhoneBox: " + ex.Message); }
            });
        }
    }
}
