// Report PDF export (owner request, 2026-12-24): one landscape page holding the report as drawn, built without a printer
// driver or library. Checks the file's structure byte by byte; synthetic images only.
using System;
using System.Collections.Generic;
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
            Ok(rp.Contains("return ReportPdf.Build(") && rp.Contains("pdf = BuildReportPdf(snap, out rows);") && rp.Contains("SafeExport.Write(dlg.FileName, pdf);"), "PDF: the file is written the safe way, like the CSV");
            string lang = I18n.Lang;
            try
            {
                foreach (var code in new[] { "en", "de", "fil", "fr", "it", "ja", "nl", "pl", "pt", "ru", "tr", "zh" })
                {
                    I18n.Init(code);
                    Ok(I18n.T("Exportar a PDF") != "Exportar a PDF" && I18n.T(ReportPdfFooterKey) != ReportPdfFooterKey && (code == "pt" || I18n.T("Página {0} de {1}") != "Página {0} de {1}") && (code == "fil" || I18n.T("{0}: datos") != "{0}: datos"), "PDF: texts translated to " + code);
                }
            }
            finally { I18n.Init(lang); }
        }

        /// <summary>Would fail if the PDF followed the app's theme (owner: dark pictures; light theme text unclear), if the
        /// print colours were too faint to read on white, or if the theme were not put back after drawing, even after an error.</summary>
        static void Test_Pdf_PrintPaletteIsFixedAndRestored()
        {
            Color bg = Theme.Bg, side = Theme.Side, card = Theme.Card, border = Theme.Border, input = Theme.Input, fg = Theme.Fg, dim = Theme.Dim, acc = Theme.Accent, accd = Theme.AccentDark;
            int alpha = Theme.CardAlpha; bool mecha = Theme.Mecha;
            try
            {
                foreach (var dark in new[] { true, false })
                {
                    Theme.Bg = Theme.Card = dark ? Color.FromArgb(17, 19, 23) : Color.FromArgb(243, 245, 248);
                    Theme.Fg = dark ? Color.FromArgb(236, 239, 244) : Color.FromArgb(24, 28, 36);
                    Theme.Dim = Color.FromArgb(150, 158, 172); Theme.CardAlpha = 180; Theme.Mecha = dark;
                    Color seenCard = Color.Empty, seenFg = Color.Empty, seenDim = Color.Empty, seenBorder = Color.Empty; int seenAlpha = 0; bool seenMecha = true;
                    Theme.Print(() => { seenCard = Theme.Card; seenFg = Theme.Fg; seenDim = Theme.Dim; seenBorder = Theme.Border; seenAlpha = Theme.CardAlpha; seenMecha = Theme.Mecha; });
                    string t = dark ? "dark" : "light";
                    Ok(seenCard.ToArgb() == Color.White.ToArgb() && seenAlpha == 255, "PDF print (" + t + " theme): white, opaque card");
                    Ok(!seenMecha, "PDF print (" + t + " theme): no Mecha styling");
                    Ok(Contrast(seenFg, Color.White) >= 12, "PDF print (" + t + " theme): main text near black (" + Contrast(seenFg, Color.White).ToString("0.0") + ":1)");
                    Ok(Contrast(seenDim, Color.White) >= 7, "PDF print (" + t + " theme): secondary text and axis labels readable (" + Contrast(seenDim, Color.White).ToString("0.0") + ":1)");
                    Ok(Contrast(seenBorder, Color.White) >= 1.5, "PDF print (" + t + " theme): grid lines visible");
                    Ok(Theme.Card == Theme.Bg && Theme.CardAlpha == 180 && Theme.Mecha == dark && Theme.Dim.ToArgb() == Color.FromArgb(150, 158, 172).ToArgb(), "PDF print (" + t + " theme): theme put back");
                }
                Theme.Fg = Color.Red;
                try { Theme.Print(() => { throw new InvalidOperationException("x"); }); } catch (InvalidOperationException) { }
                Ok(Theme.Fg.ToArgb() == Color.Red.ToArgb(), "PDF print: theme put back after an error");
            }
            finally
            {
                Theme.Bg = bg; Theme.Side = side; Theme.Card = card; Theme.Border = border; Theme.Input = input; Theme.Fg = fg; Theme.Dim = dim; Theme.Accent = acc; Theme.AccentDark = accd;
                Theme.CardAlpha = alpha; Theme.Mecha = mecha;
            }
            string mf = File.ReadAllText(@"src\MainForm.cs"), rp = File.ReadAllText(@"src\Reports.cs");
            Ok(mf.Contains("if (Printing) { using (var b = new SolidBrush(c)) g.DrawString("), "PDF print: report text drawn smoothly (scales, no ClearType)");
            Ok(mf.Contains("if (vals.Count > 3000 && !Printing)"), "PDF print: long ranges drawn directly, not from the screen-size picture");
            Ok(rp.Contains("Theme.Print(") && rp.Contains("g.ScaleTransform(k, k)"), "PDF print: drawn with the print colours at print resolution");
        }

        /// <summary>Would fail if the data pages lost rows, repeated or skipped any, dropped the header from a page, if a
        /// multi-page PDF had a broken page tree or cross-reference table, or if black-and-white pages were stored in colour.</summary>
        static void Test_Pdf_DataTablePages()
        {
            var t = new List<string[]> { new[] { "Date and time", "mg/dL", "mmol/L" } };
            for (int i = 0; i < 1000; i++) t.Add(new[] { "2026-12-" + (1 + i / 288).ToString("00") + " row" + i, (60 + i % 200).ToString(), "5.0" });
            var tp = new TablePages(t, "Readings by date range: data", "Page {0} of {1}");
            Ok(tp.Count >= 2, "PDF data: 1000 rows need more than one page (" + tp.Count + ")");
            Ok(tp.RowsPerPage * tp.Count >= 1000 && tp.RowsPerPage * (tp.Count - 1) < 1000, "PDF data: just enough pages for every row");
            Ok(tp.Blocks >= 2, "PDF data: a narrow table flows into side-by-side blocks (" + tp.Blocks + ")");
            var seen = new List<int>();
            for (int p = 0; p < tp.Count; p++)
            {
                var rows = tp.RowsOn(p);
                seen.AddRange(rows);
            }
            Ok(seen.Count == 1000 && seen.SequenceEqual(Enumerable.Range(1, 1000)), "PDF data: every row once, in order");
            using (var bmp = tp.Render(0, tp.Count + 1))
            {
                Ok(bmp.Width > bmp.Height, "PDF data: landscape page");
                bool gray = true;
                for (int y = 0; y < bmp.Height && gray; y += 3) for (int x = 0; x < bmp.Width; x += 3) { var c = bmp.GetPixel(x, y); if (c.R != c.G || c.G != c.B) { gray = false; break; } }
                Ok(gray, "PDF data: the page is pure grey (no colour fringes)");
            }
            var wide = new List<string[]> { new[] { "A", "B", "C", "D", "E", "F", "G", "H", "Note" } };
            for (int i = 0; i < 30; i++) wide.Add(new[] { "00:30", "70.1", "80.2", "90.3", "100.4", "110.5", "14", "4000", "Few readings in this half hour, so the line is only a guide" });
            var wp = new TablePages(wide, "AGP: data", "Page {0} of {1}");
            Ok(wp.Blocks == 1 && wp.Count == 1, "PDF data: a wide table fits one block, 30 rows on one page (blocks " + wp.Blocks + ", pages " + wp.Count + ", rows a page " + wp.RowsPerPage + ")");
            Eq(0, new TablePages(new List<string[]> { new[] { "Hour", "Mean" } }, "x", "{0}/{1}").Count, "PDF data: no rows, no data page");

            // a 3-page PDF: page tree, xref and a grey page stored as grey
            int disposed = 0;
            byte[] pdf = ReportPdf.Build(3, i => { if (i > 0) return tp.Render(i - 1, 3); var c = new Bitmap(60, 40); using (var cg = Graphics.FromImage(c)) cg.Clear(Color.FromArgb(46, 204, 113)); return c; }, b => { disposed++; b.Dispose(); }, CultureInfo.GetCultureInfo("en-CA"));
            string s = Encoding.ASCII.GetString(pdf);
            Eq(3, disposed, "PDF: each page picture is released once it is written");
            Ok(s.Contains("/Count 3") && Regex.Matches(s, "/Type /Page ").Count == 3, "PDF: three pages in the page tree");
            Ok(s.Contains("/ColorSpace /DeviceGray") && s.Contains("/ColorSpace /DeviceRGB"), "PDF: grey pages stored as grey, the graph in colour");
            var m = Regex.Match(s, @"startxref\s+(\d+)\s+%%EOF\s*$");
            int xref = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            var lines = s.Substring(xref).Split('\n');
            int count = int.Parse(lines[1].Trim().Split(' ')[1], CultureInfo.InvariantCulture);
            Eq(12, count, "PDF: 2 + 3 per page objects plus the free entry");
            bool all = true;
            for (int i = 1; i < count; i++) { int off = int.Parse(lines[2 + i].Substring(0, 10), CultureInfo.InvariantCulture); if (!s.Substring(off).StartsWith(i + " 0 obj")) all = false; }
            Ok(all, "PDF: every xref entry of the 3-page file points at its object");
        }

        /// <summary>Would fail if page 1 took the card's on-screen shape again (a tall card gave a portrait page; owner: make
        /// it landscape), or if any report painter still sized its graph from the on-screen card.</summary>
        static void Test_Pdf_GraphPageIsLandscape()
        {
            string mf = File.ReadAllText(@"src\MainForm.cs"), rp = File.ReadAllText(@"src\Reports.cs");
            Ok(rp.Contains("dayPrintSize = new Size(Theme.S(1000), Theme.S(560));"), "PDF page 1: the graph is drawn at a fixed landscape size");
            Ok(rp.Contains("var qr = QrCode.Encode(Legal.Site);") && rp.Contains("string site = Legal.Site.TrimEnd('/');"), "PDF page 1: the footer has the website and its QR code");
            var painters = new[] { "void PaintHourCard(", "void PaintDayCardBody(", "void PaintGmiCard(" };
            foreach (var p in painters)
            {
                int a = mf.IndexOf(p), b = mf.IndexOf("\n        }\n", a);
                if (b < 0) b = mf.IndexOf("\r\n        }\r\n", a);
                string body = mf.Substring(a, b - a);
                Ok(!body.Contains("dayCard.Width") && !body.Contains("dayCard.Height"), "PDF page 1: " + p.Trim('(') + " uses the drawing size, not the card's");
            }
            int r0 = rp.IndexOf("Bitmap ReportImage(");
            Ok(!rp.Substring(0, r0).Contains("dayCard.Width") && !rp.Substring(0, r0).Contains("dayCard.Height"), "PDF page 1: the report painters in Reports.cs use the drawing size");
            using (var wide = new Bitmap(300, 200))
                Ok(Encoding.ASCII.GetString(ReportPdf.Build(wide, CultureInfo.GetCultureInfo("en-CA"))).Contains("/MediaBox [0 0 792 612]"), "PDF page 1: a wide picture gets a landscape page");
        }

        /// <summary>Would fail if the website on page 1 were only a picture (owner: the link should be clickable): each link
        /// must become a PDF link area over the right spot, pointing at the right address, on its page only.</summary>
        static void Test_Pdf_ClickableLinks()
        {
            var ci = CultureInfo.GetCultureInfo("en-CA");
            var link = new PdfLink(new RectangleF(30, 150, 60, 20), "https://glucowin.macuha.com/");
            byte[] pdf = ReportPdf.Build(2, i => new Bitmap(300, 200), b => b.Dispose(), ci, i => i == 0 ? new List<PdfLink> { link } : null);
            string s = Encoding.ASCII.GetString(pdf);
            Eq(1, Regex.Matches(s, "/Subtype /Link").Count, "PDF link: one link area, on page 1 only");
            Ok(s.Contains("/URI (https://glucowin.macuha.com/)"), "PDF link: it opens the website");
            // 300 x 200 picture on Letter landscape: scale 2.48, placed at 24, 58; the PDF y axis points up
            Ok(s.Contains("/Rect [98.4 132.4 247.2 182]"), "PDF link: the area sits exactly over the linked spot of the picture");
            Ok(s.Contains("/Border [0 0 0]"), "PDF link: no box drawn around it");
            Eq(1, Regex.Matches(s, "/Annots ").Count, "PDF link: only page 1 lists links");
            var m = Regex.Match(s, @"startxref\s+(\d+)\s+%%EOF\s*$");
            int xref = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            var lines = s.Substring(xref).Split('\n');
            int count = int.Parse(lines[1].Trim().Split(' ')[1], CultureInfo.InvariantCulture);
            Eq(10, count, "PDF link: 2 + 3 per page + 1 link object, plus the free entry");
            bool all = true;
            for (int i = 1; i < count; i++) { int off = int.Parse(lines[2 + i].Substring(0, 10), CultureInfo.InvariantCulture); if (!s.Substring(off).StartsWith(i + " 0 obj")) all = false; }
            Ok(all, "PDF link: every xref entry points at its object");
            string odd = Encoding.ASCII.GetString(ReportPdf.Build(1, i => new Bitmap(300, 200), b => b.Dispose(), ci, i => new List<PdfLink> { new PdfLink(new RectangleF(0, 0, 10, 10), @"https://x.example/a(b)\c") }));
            Ok(odd.Contains(@"/URI (https://x.example/a\(b\)\\c)"), "PDF link: brackets and backslashes in an address are escaped");
            string rp = File.ReadAllText(@"src\Reports.cs");
            Ok(Regex.Matches(rp, @"pageLinks\.Add\(new PdfLink\(").Count == 2 && rp.Contains("i => i == 0 ? pageLinks : null"), "PDF page 1: the website text and the QR code are both clickable");
        }

        static double Contrast(Color a, Color b)
        {
            Func<Color, double> lum = c => { Func<int, double> ch = v => { double s = v / 255.0; return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); }; return 0.2126 * ch(c.R) + 0.7152 * ch(c.G) + 0.0722 * ch(c.B); };
            double x = lum(a), y = lum(b);
            return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
        }

        const string ReportPdfFooterKey = "Creado con GlucoWin el {0}. Solo informativo, no validado clínicamente: tu app del MCG, receptor o glucómetro sigue siendo la referencia.";
    }
}
