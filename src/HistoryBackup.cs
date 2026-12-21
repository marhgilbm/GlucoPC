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

        /// <summary>Removes the apostrophe Safe.CsvCell puts before text that looks like a formula.</summary>
        static string Unescape(string s)
        {
            // only where CsvCell puts it: before text a spreadsheet could run as a formula
            if (s.Length > 1 && s[0] == '\'' && (Safe.CsvRisky(s.Substring(1), CultureInfo.CurrentCulture) || Safe.CsvRisky(s.Substring(1), CultureInfo.InvariantCulture))) return s.Substring(1);
            return s;
        }
    }
}
