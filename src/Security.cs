using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;

namespace GlucoPC
{
    /// <summary>Validation for values that come from the settings file (which a user may import from elsewhere) before
    /// they become server names or file names. Anything not on the allowed lists is refused, never "fixed" by sending
    /// credentials to some other server.</summary>
    static class Safe
    {
        static readonly Regex IdRx = new Regex("^[A-Za-z0-9_-]{1,40}$");

        /// <summary>Person IDs are made by PersonConfig.NewId (10 hex digits); this also accepts any short ID of letters,
        /// digits, '-' and '_', so nothing with a dot or a slash can reach a file name.</summary>
        public static bool IsPersonId(string id) { return id != null && IdRx.IsMatch(id); }

        /// <summary>LibreLinkUp server domain ending: "io" (global) or "ru". Empty means the default "io";
        /// anything else returns null (refuse to connect).</summary>
        public static string LibreTld(string v) { return Pick(v, "io", "io", "ru"); }

        /// <summary>Medtrum server domain ending: "eu" or "com". Empty means "eu"; anything else returns null.</summary>
        public static string MedTld(string v) { return Pick(v, "eu", "eu", "com"); }

        /// <summary>Dexcom Share server: "eu" (outside the US), "us" or "jp". Empty means "eu"; anything else returns null.</summary>
        public static string DexServer(string v) { return Pick(v, "eu", "eu", "us", "jp"); }

        static string Pick(string v, string def, params string[] allowed)
        {
            v = (v ?? "").Trim().TrimStart('.').ToLowerInvariant();
            if (v == "") return def;
            return allowed.Contains(v) ? v : null;
        }

        /// <summary>A redirect may only stay on the same server (same host name, same scheme and port, or an upgrade from
        /// http to https on the default port); never to another server and never from https to http.</summary>
        public static bool RedirectAllowed(Uri from, Uri to)
        {
            if (from == null || to == null || !to.IsAbsoluteUri) return false;
            if (to.Scheme != Uri.UriSchemeHttp && to.Scheme != Uri.UriSchemeHttps) return false;
            if (to.UserInfo != "") return false;
            if (!string.Equals(from.IdnHost, to.IdnHost, StringComparison.OrdinalIgnoreCase)) return false;
            if (from.Scheme == to.Scheme) return from.Port == to.Port;
            return from.Scheme == Uri.UriSchemeHttp && to.Scheme == Uri.UriSchemeHttps && from.IsDefaultPort && to.IsDefaultPort;
        }

        /// <summary>This PC or an address on the home network, written as an IP address (or "localhost"): 127.x, 10.x,
        /// 172.16-31.x, 192.168.x, 169.254.x, and IPv6 loopback, link-local and unique-local addresses. Host names other than
        /// localhost are not trusted as local, because a name can point anywhere.</summary>
        public static bool IsLocalHost(string host)
        {
            if (string.IsNullOrEmpty(host)) return false;
            if (string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase)) return true;
            IPAddress ip;
            if (!IPAddress.TryParse(host.Trim('[', ']'), out ip)) return false;
            if (IPAddress.IsLoopback(ip)) return true;
            var b = ip.GetAddressBytes();
            if (ip.AddressFamily == AddressFamily.InterNetwork)
                return b[0] == 10 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) || (b[0] == 192 && b[1] == 168) || (b[0] == 169 && b[1] == 254);
            if (ip.AddressFamily == AddressFamily.InterNetworkV6)
                return ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal || (b[0] & 0xFE) == 0xFC;
            return false;
        }

        /// <summary>Checks and tidies a Nightscout (or Juggluco / xDrip+) address. Returns "" when empty, the address without
        /// a trailing slash when valid (a sub-path such as /nightscout is kept), or null with a message in error.
        /// Internet servers must use https; plain http is only accepted for this PC and the home network.</summary>
        public static string NightscoutBase(string raw, out string error)
        {
            error = null;
            string u = (raw ?? "").Trim();
            if (u == "") return "";
            if (!u.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && !u.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                if (u.Contains("://")) { error = I18n.T("La URL de Nightscout no es válida."); return null; }
                u = "https://" + u;
            }
            Uri uri;
            if (!Uri.TryCreate(u, UriKind.Absolute, out uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
                || uri.HostNameType == UriHostNameType.Basic || uri.HostNameType == UriHostNameType.Unknown || uri.Host == "")
            { error = I18n.T("La URL de Nightscout no es válida."); return null; }
            if (uri.UserInfo != "" || uri.Query != "" || uri.Fragment != "")
            { error = I18n.T("La URL de Nightscout no puede incluir usuario, contraseña, '?' ni '#': escribe el token en su propio campo."); return null; }
            if (uri.Scheme == Uri.UriSchemeHttp && !IsLocalHost(uri.Host))
            { error = I18n.T("Usa https:// para Nightscout en Internet. http:// solo se permite en este PC o en tu red local (p. ej. Juggluco / xDrip+)."); return null; }
            return uri.GetLeftPart(UriPartial.Path).TrimEnd('/');
        }

        // ---------- CSV export (SEC-07) ----------

        /// <summary>One CSV cell for a spreadsheet: text that a spreadsheet would run as a formula (starting with = + - @,
        /// a tab or a line break, also after leading spaces or control characters) gets a leading apostrophe so it stays
        /// plain text; numbers, including negative ones, are left as they are. Then the usual quoting for the separator,
        /// quotes and line breaks.</summary>
        /// <summary>Text a spreadsheet could run as a formula (and that is not simply a number).</summary>
        internal static bool CsvRisky(string s, System.Globalization.CultureInfo ci)
        {
            if (string.IsNullOrEmpty(s)) return false;
            string t = s.TrimStart();
            while (t.Length > 0 && char.IsControl(t[0]) && t[0] != '\t' && t[0] != '\r' && t[0] != '\n') t = t.Substring(1).TrimStart();
            bool risky = s[0] == '\t' || s[0] == '\r' || s[0] == '\n'
                || (t.Length > 0 && (t[0] == '=' || t[0] == '+' || t[0] == '-' || t[0] == '@'));
            double num;
            return risky && !(double.TryParse(s, System.Globalization.NumberStyles.Float, ci, out num)
                || double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out num));
        }

        public static string CsvCell(string s, System.Globalization.CultureInfo ci, string sep)
        {
            if (s == null) return "";
            // GlucoWin reads its files line by line: a line break inside a cell (e.g. in a name) becomes a space
            s = s.Replace("\r\n", " ").Replace('\r', ' ').Replace('\n', ' ');
            if (CsvRisky(s, ci)) s = "'" + s;
            return s.IndexOfAny((sep + "\"\r\n").ToCharArray()) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
        }

        // ---------- log redaction (SEC-05) ----------

        static readonly Regex[] RedactRx =
        {
            new Regex("(?i)\\b(bearer|basic)\\s+[A-Za-z0-9._~+/=-]+"),
            // key=value / key: value / "key":"value" pairs for anything that can authenticate (also percent-encoded "=")
            new Regex("(?i)(\"?\\b(?:token|access_token|api[-_]?secret|secret|password|passwd|pwd|pass|session(?:id)?|authorization|auth|cookie|patientid|account-id|key)\\b\"?\\s*(?:=|:|%3D)\\s*\"?)[^&\\s\",;}]+"),
            new Regex("\\beyJ[A-Za-z0-9_-]{5,}\\.[A-Za-z0-9_-]{5,}\\.[A-Za-z0-9_-]*"),               // JWTs
            new Regex("[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\\.[A-Za-z]{2,}"),                             // email addresses
            new Regex("\\b[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}\\b"), // GUIDs (session and patient IDs)
            new Regex("\\b[0-9a-fA-F]{32,}\\b"),                                                     // long hex (hashed secrets)
        };
        static readonly string[] RedactWith = { "$1 ***", "$1***", "***", "***@***", "***", "***" };

        [ThreadStatic] static bool redacting;

        /// <summary>Removes passwords, tokens, secrets, session IDs, email addresses, the current settings' own secret
        /// values and person names, and the Windows user folder, from text before it is written to the log.
        /// This is redaction by design for known patterns, not a guarantee for every possible server message.</summary>
        public static string Redact(string m, IEnumerable<string> secrets = null)
        {
            if (string.IsNullOrEmpty(m) || redacting) return m;
            redacting = true;
            try
            {
                if (secrets != null)
                    foreach (var v in secrets.Where(x => !string.IsNullOrEmpty(x) && x.Trim().Length >= 3).Select(x => x.Trim()).Distinct().OrderByDescending(x => x.Length))
                    {
                        m = m.Replace(v, "***");
                        m = m.Replace(Uri.EscapeDataString(v), "***");
                    }
                for (int i = 0; i < RedactRx.Length; i++) m = RedactRx[i].Replace(m, RedactWith[i]);
                string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                if (!string.IsNullOrEmpty(home)) m = m.Replace(home, "%USERPROFILE%");
                return m;
            }
            catch { return "[log line removed: redaction failed]"; }
            finally { redacting = false; }
        }

        static readonly Regex DataName = new Regex("^history(_[A-Za-z0-9_-]{1,40})?\\.(csv|dat)$");

        /// <summary>Full path of a history file in the data folder. Only names like "history.csv" or "history_&lt;id&gt;.dat"
        /// are allowed, and the result must stay inside the data folder; otherwise an exception is thrown.</summary>
        public static string HistoryPath(string name)
        {
            if (name == null || !DataName.IsMatch(name)) throw new InvalidOperationException("invalid history file name");
            string dir = Path.GetFullPath(Paths.Dir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            string full = Path.GetFullPath(Path.Combine(dir, name));
            if (!full.StartsWith(dir, StringComparison.OrdinalIgnoreCase) || full.IndexOf(Path.DirectorySeparatorChar, dir.Length) >= 0)
                throw new InvalidOperationException("history file outside the data folder");
            return Paths.Checked(full); // never a link (R-07): the history is then left alone and readings wait in memory
        }

        /// <summary>Problems in a settings file that GlucoWin itself never writes (so an imported file with them is refused):
        /// unknown server choices or person IDs that could become paths. Empty list = OK.</summary>
        public static List<string> SettingsProblems(AppSettings s)
        {
            var bad = new List<string>();
            Check(bad, "", s.LibreTld, s.MedTld, s.DexServer);
            if (!string.IsNullOrEmpty(s.MainHistoryId) && !IsPersonId(s.MainHistoryId)) bad.Add("MainHistoryId");
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (s.People != null)
                for (int i = 0; i < s.People.Count; i++)
                {
                    var p = s.People[i];
                    if (p == null) continue;
                    string who = "People[" + i + "].";
                    if (!string.IsNullOrEmpty(p.Id) && !IsPersonId(p.Id)) bad.Add(who + "Id");
                    else if (!string.IsNullOrEmpty(p.Id) && !ids.Add(p.Id)) bad.Add(who + "Id (duplicate)");
                    Check(bad, who, p.LibreTld, p.MedTld, p.DexServer);
                }
            // FD01: numbers only within the ranges the settings pages allow (glucose values with 2 mg/dL of room for the
            // rounding of mmol/L), so an imported file can never, for example, make old values look fresh or silence an
            // alarm with an impossible threshold. Refused as a whole: nothing is applied.
            Range(bad, "TargetMin", s.TargetMin, 40, 200, 2);
            Range(bad, "TargetMax", s.TargetMax, 100, 400, 2);
            // GW-CALC-02: the target minimum must be below the maximum, or the ranges would overlap
            if (!Stats.TargetsValid(s.TargetMin, s.TargetMax)) bad.Add("TargetMin >= TargetMax");
            Range(bad, "ObsoleteMin", s.ObsoleteMin, 2, 60, 0);
            Range(bad, "IntervalMin", s.IntervalMin, 1, 60, 0);
            Range(bad, "DelaySec", s.DelaySec, 0, 120, 0);
            Range(bad, "OvChartHours", s.OvChartHours, 1, 24, 0);
            Range(bad, "OvFxLowLevel", s.OvFxLowLevel, 40, 180, 2);
            Range(bad, "OvFxHighLevel", s.OvFxHighLevel, 120, 450, 2);
            if (s.Alarms != null)
                foreach (var a in s.Alarms)
                {
                    if (a == null) continue;
                    string w = "Alarms[" + (a.Type ?? "") + "].";
                    switch (a.Type)
                    {
                        case AlarmTypes.VeryLow: case AlarmTypes.Low: Range(bad, w + "Threshold", a.Threshold, 40, 150, 2); break;
                        case AlarmTypes.High: case AlarmTypes.VeryHigh: Range(bad, w + "Threshold", a.Threshold, 120, 500, 2); break;
                        case AlarmTypes.Obsolete: Range(bad, w + "Threshold", a.Threshold, 5, 180, 0); break;
                        case AlarmTypes.Falling: case AlarmTypes.Rising:
                            Range(bad, w + "Threshold", a.Threshold, 5, 60, 2); Range(bad, w + "Border", a.Border, 40, 400, 2); break;
                        default: bad.Add(w + "Type"); continue;
                    }
                    Range(bad, w + "RepeatMin", a.RepeatMin, 1, 240, 0);
                    Range(bad, w + "SoundSec", a.SoundSec, 3, 600, 0);
                    if (!string.IsNullOrEmpty(a.Mode) && a.Mode != "both" && a.Mode != "sound" && a.Mode != "visual") bad.Add(w + "Mode");
                }
            return bad;
        }

        static void Range(List<string> bad, string name, int v, int min, int max, int room)
        {
            if (v < min - room || v > max + room) bad.Add(name);
        }

        static void Check(List<string> bad, string who, string libre, string med, string dex)
        {
            if (LibreTld(libre) == null) bad.Add(who + "LibreTld");
            if (MedTld(med) == null) bad.Add(who + "MedTld");
            if (DexServer(dex) == null) bad.Add(who + "DexServer");
        }
    }
}
