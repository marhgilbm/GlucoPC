using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
            return full;
        }

        /// <summary>Problems in a settings file that GlucoWin itself never writes (so an imported file with them is refused):
        /// unknown server choices or person IDs that could become paths. Empty list = OK.</summary>
        public static List<string> SettingsProblems(AppSettings s)
        {
            var bad = new List<string>();
            Check(bad, "", s.LibreTld, s.MedTld, s.DexServer);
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
            return bad;
        }

        static void Check(List<string> bad, string who, string libre, string med, string dex)
        {
            if (LibreTld(libre) == null) bad.Add(who + "LibreTld");
            if (MedTld(med) == null) bad.Add(who + "MedTld");
            if (DexServer(dex) == null) bad.Add(who + "DexServer");
        }
    }
}
