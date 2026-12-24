// Report PDF export (owner request, 2026-12-24): one landscape page holding the report as drawn, built without a printer
// driver or library. Checks the file's structure byte by byte; synthetic images only.
using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace GlucoPC.Tests
{
    static partial class Runner
    {
        /// <summary>Would fail if the PDF's cross-reference table pointed at the wrong bytes (readers then call the file
        /// damaged), if the image were stored with the wrong size, colours or compression, or if the page size ignored the
        /// region.</summary>
        static void Test_Pdf_OnePageWithTheReportImage()
        {
            byte[] pdf;
            using (var bmp = new Bitmap(40, 30))
            {
                using (var g = Graphics.FromImage(bmp)) g.Clear(Color.FromArgb(10, 20, 30));
                bmp.SetPixel(0, 0, Color.FromArgb(255, 0, 0));
                bmp.SetPixel(39, 29, Color.FromArgb(0, 0, 255));
                pdf = ReportPdf.Build(bmp, CultureInfo.GetCultureInfo("en-CA"));
            }
            string s = Encoding.ASCII.GetString(pdf); // the binary stream is read as bytes below; offsets match one-to-one
            Ok(s.StartsWith("%PDF-1.4"), "PDF: starts with the PDF header");
            Ok(s.TrimEnd().EndsWith("%%EOF"), "PDF: ends with %%EOF");
            Ok(s.Contains("/MediaBox [0 0 792 612]"), "PDF: en-CA: Letter, landscape");

            // startxref points at the xref table, and every entry at its object
            var m = Regex.Match(s, @"startxref\s+(\d+)\s+%%EOF\s*$");
            Ok(m.Success, "PDF: has startxref");
            int xref = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            Ok(s.Substring(xref, 4) == "xref", "PDF: startxref points at the xref table");
            var lines = s.Substring(xref).Split('\n');
            int count = int.Parse(lines[1].Trim().Split(' ')[1], CultureInfo.InvariantCulture);
            Eq(6, count, "PDF: 5 objects plus the free entry");
            for (int i = 1; i < count; i++)
            {
                int off = int.Parse(lines[2 + i].Substring(0, 10), CultureInfo.InvariantCulture);
                Ok(s.Substring(off).StartsWith(i + " 0 obj"), "PDF: xref entry " + i + " points at object " + i);
            }

            // the image: 40 x 30, RGB, zlib-compressed, pixels in order
            Ok(s.Contains("/Width 40 /Height 30 /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /FlateDecode"), "PDF: the image is 40 x 30 RGB, Flate");
            var lm = Regex.Match(s, @"/Length (\d+) >>\nstream\n");
            int len = int.Parse(lm.Groups[1].Value, CultureInfo.InvariantCulture), start = lm.Index + lm.Length;
            Ok(s.Substring(start + len, 10) == "\nendstream", "PDF: the image stream has its stated length");
            Ok(pdf[start] == 0x78, "PDF: zlib header");
            byte[] raw;
            using (var ms = new MemoryStream(pdf, start + 2, len - 6))
            using (var z = new DeflateStream(ms, CompressionMode.Decompress))
            using (var o = new MemoryStream()) { z.CopyTo(o); raw = o.ToArray(); }
            Eq(40 * 30 * 3, raw.Length, "PDF: 3 bytes a pixel");
            Ok(raw[0] == 255 && raw[1] == 0 && raw[2] == 0, "PDF: the first pixel is red, in RGB order");
            int last = raw.Length - 3;
            Ok(raw[last] == 0 && raw[last + 1] == 0 && raw[last + 2] == 255, "PDF: the last pixel is blue");
            Ok(raw[3] == 10 && raw[4] == 20 && raw[5] == 30, "PDF: the background colour is kept");
            uint a = 1, b = 0;
            foreach (var x in raw) { a = (a + x) % 65521; b = (b + a) % 65521; }
            uint adler = (b << 16) | a, stored = (uint)(pdf[start + len - 4] << 24 | pdf[start + len - 3] << 16 | pdf[start + len - 2] << 8 | pdf[start + len - 1]);
            Eq(adler, stored, "PDF: the zlib checksum matches");

            using (var bmp = new Bitmap(10, 10))
                Ok(Encoding.ASCII.GetString(ReportPdf.Build(bmp, CultureInfo.GetCultureInfo("de-DE"))).Contains("/MediaBox [0 0 842 595]"), "PDF: de-DE: A4, landscape");

            string mf = File.ReadAllText(@"src\MainForm.cs"), rp = File.ReadAllText(@"src\Reports.cs");
            Ok(mf.Contains("dayPdf = new IconBtn(") && mf.Contains("I18n.T(\"Exportar a PDF\")"), "PDF: the Reports card has a PDF button");
            Ok(rp.Contains("SafeExport.Write(dlg.FileName, ReportPdf.Build("), "PDF: the file is written the safe way, like the CSV");
            string lang = I18n.Lang;
            try
            {
                foreach (var code in new[] { "en", "de", "fil", "fr", "it", "ja", "nl", "pl", "pt", "ru", "tr", "zh" })
                {
                    I18n.Init(code);
                    Ok(I18n.T("Exportar a PDF") != "Exportar a PDF" && I18n.T(ReportPdfFooterKey) != ReportPdfFooterKey, "PDF: texts translated to " + code);
                }
            }
            finally { I18n.Init(lang); }
        }

        const string ReportPdfFooterKey = "Creado con GlucoWin el {0}. Solo informativo, no validado clínicamente: tu app del MCG, receptor o glucómetro sigue siendo la referencia.";
    }
}
