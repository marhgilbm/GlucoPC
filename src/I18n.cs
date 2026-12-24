using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace GlucoPC
{
    /// <summary>Translations. Spanish text is the key; other languages are embedded resources
    /// (lang/keys.txt = numbered Spanish keys, lang/xx.txt = "number|translation").</summary>
    static class I18n
    {
        public static string Lang = "es";
        // Windows display language, read once before Init switches the thread culture to the chosen language
        static readonly string windowsLang = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.ToLowerInvariant();
        static Dictionary<string, string> map;

        /// <summary>code, native name</summary>
        public static readonly string[][] Languages = {
            new[] { "es", "Español" }, new[] { "en", "English" }, new[] { "pt", "Português" }, new[] { "fr", "Français" },
            new[] { "de", "Deutsch" }, new[] { "it", "Italiano" }, new[] { "nl", "Nederlands" }, new[] { "pl", "Polski" },
            new[] { "tr", "Türkçe" }, new[] { "ru", "Русский" }, new[] { "zh", "中文 (简体)" },
            new[] { "ja", "日本語" }, new[] { "fil", "Filipino" } };

        public static bool Supported(string code) { return Languages.Any(l => l[0] == code); }

        /// <summary>Language of Windows (falls back to English if not translated).</summary>
        public static string Detect()
        {
            string c = windowsLang;
            if (c == "ca" || c == "gl" || c == "eu") c = "es";
            if (c == "uk" || c == "be") c = "ru";
            if (c == "tl") c = "fil";
            return Supported(c) ? c : "en";
        }

        /// <summary>setting = "" (automatic) or a language code.</summary>
        public static void Init(string setting)
        {
            string code = string.IsNullOrEmpty(setting) || !Supported(setting) ? Detect() : setting;
            Lang = code;
            map = null;
            if (code != "es") map = Load(code);
            try
            {
                var ci = CultureInfo.CurrentCulture;
                // keep the user's regional formats if they match the language, else use the language's culture
                if (ci.TwoLetterISOLanguageName != code)
                {
                    var c2 = CultureInfo.CreateSpecificCulture(code == "zh" ? "zh-CN" : code);
                    Thread.CurrentThread.CurrentCulture = c2;
                    CultureInfo.DefaultThreadCurrentCulture = c2;
                }
                var ui = CultureInfo.CreateSpecificCulture(code == "zh" ? "zh-CN" : code);
                Thread.CurrentThread.CurrentUICulture = ui;
                CultureInfo.DefaultThreadCurrentUICulture = ui;
            }
            catch { }
        }

        static string Res(string name)
        {
            using (var s = typeof(I18n).Assembly.GetManifestResourceStream("GlucoPC.lang." + name + ".txt"))
            {
                if (s == null) return null;
                using (var r = new StreamReader(s, Encoding.UTF8)) return r.ReadToEnd();
            }
        }

        static string Unescape(string s)
        {
            return s.Replace("\\n", "\n").Replace("\\\"", "\"").Replace("\\\\", "\\");
        }

        static Dictionary<string, string> Load(string code)
        {
            var d = new Dictionary<string, string>();
            try
            {
                string keys = Res("keys"), tr = Res(code);
                if (keys == null || tr == null) return d;
                var k = new Dictionary<int, string>();
                foreach (var line in keys.Split('\n'))
                {
                    int p = line.IndexOf('|');
                    int n;
                    if (p > 0 && int.TryParse(line.Substring(0, p), out n)) k[n] = Unescape(line.Substring(p + 1).TrimEnd('\r'));
                }
                foreach (var line in tr.Split('\n'))
                {
                    int p = line.IndexOf('|');
                    int n;
                    string key;
                    if (p > 0 && int.TryParse(line.Substring(0, p), out n) && k.TryGetValue(n, out key))
                    {
                        string v = Unescape(line.Substring(p + 1).TrimEnd('\r'));
                        if (v.Length > 0) d[key] = v;
                    }
                }
            }
            catch (Exception ex) { Log.E("Idioma " + code + ": " + ex.Message); }
            return d;
        }

        public static string T(string es)
        {
            if (map == null || es == null) return es;
            string v;
            if (!map.TryGetValue(es, out v)) return es;
            // a text that ends in a space (a label followed by a value) keeps it: the translation files lose
            // trailing spaces, which glued the value to the label ("Invalid file:invalid values")
            if (es.Length > 0 && es[es.Length - 1] == ' ' && v.Length > 0 && !char.IsWhiteSpace(v[v.Length - 1])) v += " ";
            return v;
        }

        public static string T(string es, params object[] args)
        {
            try { return string.Format(T(es), args); }
            catch { return string.Format(es, args); }
        }
    }
}
