using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace GlucoPC
{
    /// <summary>History backup file (all people, exact times in UTC) and reading it back, plus reading GlucoWin's own CSV
    /// exports (local times). The file is treated as untrusted: size and row limits, and rows with impossible times or
    /// values are skipped and counted, never imported. Readings are imported exactly as written or not at all.</summary>
    static class HistoryBackup
    {
        public const string Header = "# GlucoWin history backup v1";
        public const long MaxBytes = 100L * 1024 * 1024;
        const int MaxRows = 5000000;

        public class Row { public string Id, Name; public GlucoseValue V; }
        public class Parsed { public List<Row> Rows = new List<Row>(); public int Invalid; public bool IsBackup, HasPerson; }

        /// <summary>One backup with every person's readings: (person ID, name, readings). The main person's ID is "*".</summary>
        public static string Build(IEnumerable<Tuple<string, string, List<GlucoseValue>>> people)
        {
            var inv = CultureInfo.InvariantCulture;
            var sb = new StringBuilder(Header).Append("\r\n").Append("time_utc;person_id;person;mg/dL\r\n");
            foreach (var p in people)
            {
                string name = Safe.CsvCell(p.Item2 ?? "", inv, ";");
                foreach (var v in p.Item3)
                    sb.Append(DateTimeOffset.FromUnixTimeMilliseconds(v.Time).UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", inv))
                      .Append(';').Append(p.Item1).Append(';').Append(name).Append(';').Append(v.Mgdl.ToString(inv)).Append("\r\n");
            }
            return sb.ToString();
        }

        /// <summary>Reads a backup, or a CSV exported from the History or a report card.</summary>
        public static Parsed Parse(string text)
        {
            if (string.IsNullOrEmpty(text)) throw new FormatException("empty file");
            using (var rd = new System.IO.StringReader(text)) return Parse(rd);
        }

        /// <summary>Reads line by line, so a large file is never held in memory twice. Names are shared between rows.</summary>
        public static Parsed Parse(System.IO.TextReader rd)
        {
            var r = new Parsed();
            var names = new Dictionary<string, string>();
            Func<string, string> name = s => { s = Unescape(s); string v; if (!names.TryGetValue(s, out v)) { if (names.Count < 1000) names[s] = s; v = s; } return v; };
            string line;
            do { line = rd.ReadLine(); } while (line != null && line.Trim().Length == 0);
            if (line == null) throw new FormatException("empty file");
            long now = Gl.Now(), oldest = Gl.FromDate(new DateTime(2000, 1, 1)), newest = now + 10 * 60000L;
            var inv = CultureInfo.InvariantCulture;
            var utcFormats = new[] { "yyyy-MM-dd'T'HH:mm:ss.fff'Z'", "yyyy-MM-dd'T'HH:mm:ss'Z'" };

            if (line.Trim() == Header)
            {
                r.IsBackup = r.HasPerson = true;
                line = rd.ReadLine();
                if (line == null || !line.StartsWith("time_utc;", StringComparison.Ordinal)) throw new FormatException("not a GlucoWin history backup");
                while ((line = rd.ReadLine()) != null)
                {
                    if (line.Length == 0) continue;
                    if (r.Rows.Count + r.Invalid >= MaxRows) throw new FormatException("too many rows");
                    var c = Cells(line, ';');
                    DateTime t; int m;
                    if (c.Count != 4 || !DateTime.TryParseExact(c[0], utcFormats, inv, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out t)
                        || !int.TryParse(c[3], NumberStyles.None, inv, out m) || !Safe.IsPersonId(c[1] == "*" ? "main" : c[1]))
                    { r.Invalid++; continue; }
                    long ms = Gl.FromDate(DateTime.SpecifyKind(t, DateTimeKind.Utc));
                    if (!Gl.Valid(m) || ms < oldest || ms > newest) { r.Invalid++; continue; }
                    r.Rows.Add(new Row { Id = c[1], Name = name(c[2]), V = new GlucoseValue(ms, m) });
                }
                return r;
            }

            // an export: header "Date and time[;Person];mg/dL;mmol/L" (translated), separator ; or ,
            char sep = line.Contains(";") ? ';' : ',';
            var head = Cells(line, sep);
            int mgCol = head.IndexOf("mg/dL");
            if (mgCol < 1 || mgCol > 2) throw new FormatException("not a GlucoWin history or export file");
            r.HasPerson = mgCol == 2;
            while ((line = rd.ReadLine()) != null)
            {
                if (line.Length == 0) continue;
                if (r.Rows.Count + r.Invalid >= MaxRows) throw new FormatException("too many rows");
                var c = Cells(line, sep);
                DateTime t; int m;
                if (c.Count != head.Count || !DateTime.TryParseExact(c[0], "yyyy-MM-dd HH:mm:ss", inv, DateTimeStyles.AssumeLocal, out t)
                    || !int.TryParse(c[mgCol], NumberStyles.None, inv, out m))
                { r.Invalid++; continue; }
                long ms = Gl.FromDate(t);
                if (!Gl.Valid(m) || ms < oldest || ms > newest) { r.Invalid++; continue; }
                r.Rows.Add(new Row { Id = null, Name = r.HasPerson ? name(c[1]) : null, V = new GlucoseValue(ms, m) });
            }
            return r;
        }

        /// <summary>Splits a CSV line; cells may be in double quotes with "" for a quote.</summary>
        internal static List<string> Cells(string line, char sep)
        {
            var l = new List<string>();
            var sb = new StringBuilder();
            bool q = false;
            for (int i = 0; i < line.Length; i++)
            {
                char ch = line[i];
                if (q)
                {
                    if (ch == '"') { if (i + 1 < line.Length && line[i + 1] == '"') { sb.Append('"'); i++; } else q = false; }
                    else sb.Append(ch);
                }
                else if (ch == '"') q = true;
                else if (ch == sep) { l.Add(sb.ToString()); sb.Clear(); }
                else sb.Append(ch);
            }
            l.Add(sb.ToString());
            return l;
        }

        // ---------- where restored readings go (R-05) ----------

        /// <summary>Destination values besides an index into this PC's histories.</summary>
        public const int Skip = -1, Choose = -2;

        /// <summary>One person found in a restore file: how many readings, and which history they will go to.</summary>
        public class Source
        {
            public string Id, Name;
            public int Count;
            /// <summary>Index into this PC's histories, Skip (not restored) or Choose (the user has to decide).</summary>
            public int Dest;
            /// <summary>Matched by the same person ID; NameDiffers when the names do not agree.</summary>
            public bool ById, NameDiffers;
            internal string Key { get { return (Id ?? "") + "\n" + (Name ?? ""); } }
        }

        static string Norm(string s) { return (s ?? "").Trim(); }

        /// <summary>Indexes of this PC's histories whose person has this name (the main person also answers to mainLabel).</summary>
        public static List<int> NameMatches(IList<Tuple<string, string>> here, string name, string mainLabel)
        {
            var l = new List<int>();
            name = Norm(name);
            if (name == "") return l;
            for (int i = 0; i < here.Count; i++)
                if (string.Equals(Norm(here[i].Item2), name, StringComparison.OrdinalIgnoreCase)
                    || (i == 0 && string.Equals(Norm(mainLabel), name, StringComparison.OrdinalIgnoreCase)))
                    l.Add(i);
            return l;
        }

        /// <summary>Groups the rows by person and fills in a destination only when it is certain: the same person ID,
        /// or exactly one history with the same name (or, for a file without people, only one history on this PC).
        /// Everything else is Choose: the user picks a person or skips it. Nothing is written here.</summary>
        /// <param name="here">This PC's histories in order (person ID, name); index 0 is the main person ("*").</param>
        public static List<Source> Plan(Parsed p, IList<Tuple<string, string>> here, string mainLabel)
        {
            var list = new List<Source>();
            var byKey = new Dictionary<string, Source>();
            foreach (var r in p.Rows)
            {
                var s = new Source { Id = r.Id, Name = r.Name };
                Source have;
                if (byKey.TryGetValue(s.Key, out have)) { have.Count++; continue; }
                s.Count = 1;
                byKey[s.Key] = s;
                list.Add(s);
            }
            foreach (var s in list)
            {
                s.Dest = Choose;
                int id = -1;
                if (s.Id != null) for (int i = 0; i < here.Count; i++) if (here[i].Item1 == s.Id) { id = i; break; }
                if (id >= 0)
                {
                    s.Dest = id;
                    s.ById = true;
                    s.NameDiffers = !NameMatches(new[] { here[id] }, s.Name, id == 0 ? mainLabel : null).Any()
                        && !(Norm(s.Name) == "" && Norm(here[id].Item2) == "");
                    continue;
                }
                if (!p.HasPerson) { if (here.Count == 1) s.Dest = 0; continue; }
                var m = NameMatches(here, s.Name, mainLabel);
                if (m.Count == 1) s.Dest = m[0];
            }
            return list;
        }

        /// <summary>The readings to add to each history, following a plan with every person decided. Readings of people
        /// left out and readings older than the history keeps (cutoff, 0 = no limit) are only counted.</summary>
        public static Dictionary<int, List<GlucoseValue>> Assign(Parsed p, List<Source> plan, long cutoff, out int skipped, out int old)
        {
            if (plan.Any(s => s.Dest == Choose)) throw new InvalidOperationException("a person in the file has no destination");
            var dest = plan.ToDictionary(s => s.Key, s => s.Dest);
            var groups = new Dictionary<int, List<GlucoseValue>>();
            skipped = old = 0;
            foreach (var r in p.Rows)
            {
                int d;
                if (!dest.TryGetValue((r.Id ?? "") + "\n" + (r.Name ?? ""), out d) || d < 0) { skipped++; continue; }
                if (cutoff > 0 && r.V.Time < cutoff) { old++; continue; }
                List<GlucoseValue> l;
                if (!groups.TryGetValue(d, out l)) groups[d] = l = new List<GlucoseValue>();
                l.Add(r.V);
            }
            return groups;
        }

        /// <summary>Removes the apostrophe Safe.CsvCell puts before text that looks like a formula.</summary>
        static string Unescape(string s)
        {
            // only where CsvCell puts it: before text a spreadsheet could run as a formula
            if (s.Length > 1 && s[0] == '\'' && (Safe.CsvRisky(s.Substring(1), CultureInfo.CurrentCulture) || Safe.CsvRisky(s.Substring(1), CultureInfo.InvariantCulture))) return s.Substring(1);
            return s;
        }
    }
}
