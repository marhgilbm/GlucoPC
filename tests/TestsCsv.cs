// SEC-07 tests: names that look like spreadsheet formulas stay plain text in CSV exports; numbers are untouched.
using System.Collections.Generic;
using System.Globalization;

namespace GlucoPC.Tests
{
    static partial class Runner
    {
        static void Test_SEC07_CsvCells()
        {
            var en = CultureInfo.GetCultureInfo("en-US");
            var es = CultureInfo.GetCultureInfo("es-ES");
            Eq("'=HYPERLINK(\"\"http://x\"\")", Safe.CsvCell("=HYPERLINK(\"http://x\")", en, ",").Trim('"'), "formula made literal");
            Eq("'+cmd", Safe.CsvCell("+cmd", en, ","), "plus made literal");
            Eq("'@SUM(A1)", Safe.CsvCell("@SUM(A1)", en, ","), "at made literal");
            Eq("'  =1+1", Safe.CsvCell("  =1+1", en, ","), "leading spaces then formula made literal");
            Ok(Safe.CsvCell("\t=1", en, ",").StartsWith("'"), "leading tab neutralised");
            Eq("-5", Safe.CsvCell("-5", en, ","), "negative number untouched");
            Eq("-1,5", Safe.CsvCell("-1,5", es, ";"), "negative decimal (Spanish) untouched");
            Eq("Ana", Safe.CsvCell("Ana", en, ","), "ordinary name untouched");
            Eq("Zoë Ñúñez", Safe.CsvCell("Zoë Ñúñez", en, ","), "non-ASCII name untouched");
            Eq("\"Ana, Bee\"", Safe.CsvCell("Ana, Bee", en, ","), "separator quoted");
            Eq("\"Say \"\"hi\"\"\"", Safe.CsvCell("Say \"hi\"", en, ","), "quotes doubled");
            Eq("a b", Safe.CsvCell("a\nb", en, ","), "line break inside a cell becomes a space (files are read line by line)");
            Eq("\"a b;c\"", Safe.CsvCell("a\r\nb;c", en, ";"), "CRLF too, and the separator is still quoted");
            Eq("", Safe.CsvCell(null, en, ","), "null becomes empty");
        }

        static void Test_SEC07_HistoryExportWithFormulaName()
        {
            var sets = new List<KeyValuePair<string, List<GlucoseValue>>>
            {
                new KeyValuePair<string, List<GlucoseValue>>("=HYPERLINK(\"http://evil.example\",\"Click\")",
                    new List<GlucoseValue> { new GlucoseValue(1700000000000, 112), new GlucoseValue(1700000300000, 98) }),
            };
            string csv = MainForm.BuildCsv(sets, true, CultureInfo.GetCultureInfo("en-US"));
            Ok(csv.Contains("'=HYPERLINK"), "person name exported as text");
            Ok(!csv.Contains(",=HYPERLINK") && !csv.Contains(",\"=HYPERLINK"), "no cell starts with =");
            Ok(csv.Contains(",112,") && csv.Contains(",98,"), "readings unchanged");
        }
    }
}
