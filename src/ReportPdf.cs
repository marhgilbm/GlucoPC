using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;

namespace GlucoPC
{
    /// <summary>A PDF of pictures, one per page (the report as drawn, then its data table), so any language or script prints
    /// as shown without embedding fonts. Built here, without a printer driver or library: "Microsoft Print to PDF" is not on
    /// every PC. Letter in regions that use it, A4 elsewhere, each page turned to suit its picture; pictures are lossless
    /// (Flate), and pages with no colour are stored as grey.</summary>
    static class ReportPdf
    {
        /// <summary>Regions that use Letter paper; every other one uses A4.</summary>
        static readonly string[] LetterRegions = { "US", "CA", "MX", "PH", "CL", "CO", "VE", "GT", "PR", "CR", "SV", "PA", "DO", "NI", "BZ" };

        public static byte[] Build(Bitmap image, CultureInfo ci) { return Build(1, i => image, b => { }, ci); }

        public static byte[] Build(int count, Func<int, Bitmap> page, Action<Bitmap> done, CultureInfo ci) { return Build(count, page, done, ci, null); }

        /// <summary>count pages; page(i) gives page i's picture, done(picture) is called as soon as it is written (one page
        /// in memory at a time, however long the table). links(i), asked after page(i), gives that page's clickable areas in the
        /// picture's pixels (or null).</summary>
        public static byte[] Build(int count, Func<int, Bitmap> page, Action<Bitmap> done, CultureInfo ci, Func<int, IList<PdfLink>> links)
        {
            string region = "";
            try { region = new RegionInfo(ci.Name).TwoLetterISORegionName; } catch (ArgumentException) { }
            bool letter = Array.IndexOf(LetterRegions, region) >= 0;
            int longSide = letter ? 792 : 842, shortSide = letter ? 612 : 595; // points
            const double margin = 24;
            var inv = CultureInfo.InvariantCulture;

            var ms = new MemoryStream();
            var offsets = new List<long>(new long[3 + 3 * count]); // link objects are numbered after the pages' objects
            Action<string> put = t => { var b = Encoding.ASCII.GetBytes(t); ms.Write(b, 0, b.Length); };
            put("%PDF-1.4\n");
            ms.Write(new byte[] { 0x25, 0xE2, 0xE3, 0xCF, 0xD3, 0x0A }, 0, 6); // binary marker: the file is not plain text
            offsets[1] = ms.Position; put("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
            var kids = new StringBuilder();
            for (int i = 0; i < count; i++)
            {
                int po = 3 + 3 * i, io = po + 1, co = po + 2;
                kids.Append(po).Append(" 0 R ");
                var image = page(i);
                var pageLinks = links == null ? null : links(i);
                try
                {
                    int w = image.Width, h = image.Height;
                    bool landscape = w >= h;
                    int pw = landscape ? longSide : shortSide, ph = landscape ? shortSide : longSide;
                    double scale = Math.Min((pw - 2 * margin) / w, (ph - 2 * margin) / h);
                    double dw = w * scale, dh = h * scale, dx = (pw - dw) / 2, dy = (ph - dh) / 2;
                    bool gray;
                    byte[] pixels = Zlib(Pixels(image, out gray));
                    string content = string.Format(inv, "q {0:0.###} 0 0 {1:0.###} {2:0.###} {3:0.###} cm /Im1 Do Q\n", dw, dh, dx, dy);
                    var annots = new StringBuilder();
                    var linkObjs = new List<string>();
                    if (pageLinks != null)
                        foreach (var l in pageLinks)
                        {
                            int lo = offsets.Count + linkObjs.Count;
                            annots.Append(lo).Append(" 0 R ");
                            // picture pixels to page points; the PDF y axis points up
                            linkObjs.Add(string.Format(inv, "{0} 0 obj\n<< /Type /Annot /Subtype /Link /Rect [{1:0.###} {2:0.###} {3:0.###} {4:0.###}] /Border [0 0 0] /A << /S /URI /URI ({5}) >> >>\nendobj\n",
                                lo, dx + l.Area.Left * scale, dy + (h - l.Area.Bottom) * scale, dx + l.Area.Right * scale, dy + (h - l.Area.Top) * scale, PdfString(l.Uri)));
                        }
                    offsets[po] = ms.Position;
                    put(string.Format(inv, "{0} 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {1} {2}] /Resources << /XObject << /Im1 {3} 0 R >> >> /Contents {4} 0 R{5} >>\nendobj\n", po, pw, ph, io, co,
                        annots.Length == 0 ? "" : " /Annots [" + annots.ToString().TrimEnd() + "]"));
                    offsets[io] = ms.Position;
                    put(string.Format(inv, "{0} 0 obj\n<< /Type /XObject /Subtype /Image /Width {1} /Height {2} /ColorSpace /{3} /BitsPerComponent 8 /Filter /FlateDecode /Length {4} >>\nstream\n",
                        io, w, h, gray ? "DeviceGray" : "DeviceRGB", pixels.Length));
                    ms.Write(pixels, 0, pixels.Length);
                    put("\nendstream\nendobj\n");
                    offsets[co] = ms.Position;
                    put(string.Format(inv, "{0} 0 obj\n<< /Length {1} >>\nstream\n{2}endstream\nendobj\n", co, content.Length, content));
                    foreach (var lo in linkObjs) { offsets.Add(ms.Position); put(lo); }
                }
                finally { done(image); }
            }
            offsets[2] = ms.Position;
            put(string.Format(inv, "2 0 obj\n<< /Type /Pages /Kids [{0}] /Count {1} >>\nendobj\n", kids.ToString().TrimEnd(), count));
            long xref = ms.Position;
            int n = offsets.Count;
            var sb = new StringBuilder("xref\n0 " + n + "\n0000000000 65535 f \n");
            for (int i = 1; i < n; i++) sb.Append(offsets[i].ToString("D10", inv)).Append(" 00000 n \n");
            sb.Append("trailer\n<< /Size ").Append(n).Append(" /Root 1 0 R >>\nstartxref\n").Append(xref.ToString(inv)).Append("\n%%EOF\n");
            put(sb.ToString());
            return ms.ToArray();
        }

        /// <summary>An ASCII PDF string body: brackets and backslashes escaped, anything else outside printable ASCII as octal.</summary>
        static string PdfString(string s)
        {
            var sb = new StringBuilder();
            foreach (var b in Encoding.UTF8.GetBytes(s))
            {
                if (b == (byte)'(' || b == (byte)')' || b == (byte)'\\') sb.Append('\\').Append((char)b);
                else if (b < 32 || b > 126) sb.Append('\\').Append(Convert.ToString(b, 8).PadLeft(3, '0'));
                else sb.Append((char)b);
            }
            return sb.ToString();
        }

        /// <summary>The picture's pixels, top row first: R, G, B bytes, or one grey byte each when no pixel has colour.</summary>
        static byte[] Pixels(Bitmap image, out bool gray)
        {
            int w = image.Width, h = image.Height;
            var rgb = new byte[w * h * 3];
            gray = true;
            using (var copy = new Bitmap(w, h, PixelFormat.Format24bppRgb))
            {
                using (var g = Graphics.FromImage(copy)) g.DrawImage(image, new Rectangle(0, 0, w, h), 0, 0, w, h, GraphicsUnit.Pixel);
                var data = copy.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
                try
                {
                    var row = new byte[Math.Abs(data.Stride)];
                    for (int y = 0; y < h; y++)
                    {
                        Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), row, 0, row.Length);
                        for (int x = 0; x < w; x++)
                        {
                            int o = (y * w + x) * 3;
                            byte b = row[x * 3], gr = row[x * 3 + 1], r = row[x * 3 + 2];
                            rgb[o] = r; rgb[o + 1] = gr; rgb[o + 2] = b; // BGR to RGB
                            if (r != gr || gr != b) gray = false;
                        }
                    }
                }
                finally { copy.UnlockBits(data); }
            }
            if (!gray) return rgb;
            var g1 = new byte[w * h];
            for (int i = 0; i < g1.Length; i++) g1[i] = rgb[i * 3];
            return g1;
        }

        /// <summary>zlib format (RFC 1950), what PDF's FlateDecode reads: a 2-byte header, raw deflate, the Adler-32 checksum.</summary>
        static byte[] Zlib(byte[] raw)
        {
            var ms = new MemoryStream();
            ms.WriteByte(0x78); ms.WriteByte(0x9C);
            using (var z = new DeflateStream(ms, CompressionMode.Compress, true)) z.Write(raw, 0, raw.Length);
            uint a = 1, b = 0;
            foreach (var x in raw) { a = (a + x) % 65521; b = (b + a) % 65521; }
            ms.WriteByte((byte)(b >> 8)); ms.WriteByte((byte)b); ms.WriteByte((byte)(a >> 8)); ms.WriteByte((byte)a);
            return ms.ToArray();
        }
    }

    /// <summary>A clickable area on a PDF page, in the page picture's pixels, and the web address it opens.</summary>
    sealed class PdfLink
    {
        public readonly RectangleF Area;
        public readonly string Uri;
        public PdfLink(RectangleF area, string uri) { Area = area; Uri = uri; }
    }

    /// <summary>A report's data table (the CSV's rows) laid out on landscape pages at 150 dpi: black on white, the header
    /// on every page, light stripes, and a narrow table flowing into side-by-side blocks so long tables need fewer pages.</summary>
    sealed class TablePages
    {
        const int Dpi = 150, W = 1650, H = 1275, Margin = 75, Gap = 40, Pad = 10; // 11 x 8.5 in
        readonly List<string[]> table;
        readonly string title, pageFormat;
        readonly int[] colW;
        readonly int rowH, top, tableW, rowsPerBlock;
        public int Blocks { get; private set; }
        public int RowsPerPage { get { return rowsPerBlock * Blocks; } }
        public int Count { get; private set; }

        public TablePages(List<string[]> table, string title, string pageFormat)
        {
            this.table = table; this.title = title; this.pageFormat = pageFormat;
            int cols = table[0].Length;
            colW = new int[cols];
            using (var bmp = NewPage(1, 1))
            using (var g = Graphics.FromImage(bmp))
            using (var f = Font(false))
            using (var fb = Font(true))
            using (var ft = TitleFont())
            {
                var sf = StringFormat.GenericTypographic;
                int scan = Math.Min(table.Count, 3000); // every row of the formats used here has the same shape
                for (int r = 0; r < scan; r++)
                    for (int c = 0; c < cols && c < table[r].Length; c++)
                        colW[c] = Math.Max(colW[c], (int)Math.Ceiling(g.MeasureString(table[r][c] ?? "", r == 0 ? fb : f, int.MaxValue, sf).Width) + 2 * Pad);
                rowH = (int)Math.Ceiling(f.GetHeight(g) * 1.3);
                top = Margin + (int)Math.Ceiling(ft.GetHeight(g)) + 24;
            }
            int usable = W - 2 * Margin, sum = 0;
            foreach (var c in colW) sum += c;
            if (sum > usable) // too wide: every column narrower in proportion; long text ends with "…"
            {
                for (int c = 0; c < cols; c++) colW[c] = Math.Max(30, colW[c] * usable / sum);
                sum = 0; foreach (var c in colW) sum += c;
            }
            tableW = sum;
            Blocks = Math.Max(1, (usable + Gap) / (tableW + Gap));
            rowsPerBlock = Math.Max(1, (H - Margin - top - rowH) / rowH);
            int data = table.Count - 1;
            Count = data <= 0 ? 0 : (data + RowsPerPage - 1) / RowsPerPage;
        }

        /// <summary>The table rows (1 = the first after the header) on page p (0 = the first data page).</summary>
        public List<int> RowsOn(int p)
        {
            var l = new List<int>();
            for (int r = 1 + p * RowsPerPage; r < table.Count && r <= (p + 1) * RowsPerPage; r++) l.Add(r);
            return l;
        }

        /// <summary>Data page p, labelled as page p + 2 of total (page 1 is the graph).</summary>
        public Bitmap Render(int p, int total)
        {
            var bmp = NewPage(W, H);
            using (var g = Graphics.FromImage(bmp))
            using (var f = Font(false))
            using (var fb = Font(true))
            using (var ft = TitleFont())
            using (var ink = new SolidBrush(Color.FromArgb(17, 17, 17)))
            using (var soft = new SolidBrush(Color.FromArgb(64, 64, 64)))
            using (var head = new SolidBrush(Color.FromArgb(228, 228, 228)))
            using (var stripe = new SolidBrush(Color.FromArgb(245, 245, 245)))
            using (var line = new Pen(Color.FromArgb(190, 190, 190)))
            using (var sf = new StringFormat(StringFormat.GenericTypographic) { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.LineLimit })
            {
                g.Clear(Color.White);
                g.TextRenderingHint = TextRenderingHint.AntiAlias; // grey smoothing: no colour fringes, the page stays grey
                g.SmoothingMode = SmoothingMode.None;
                g.DrawString(title, ft, ink, Margin, Margin, StringFormat.GenericTypographic);
                string label = string.Format(pageFormat, p + 2, total);
                var lw = g.MeasureString(label, f, int.MaxValue, StringFormat.GenericTypographic).Width;
                g.DrawString(label, f, soft, W - Margin - lw, Margin + 6, StringFormat.GenericTypographic);
                var rows = RowsOn(p);
                for (int b = 0; b < Blocks; b++)
                {
                    int x0 = Margin + b * (tableW + Gap);
                    int first = b * rowsPerBlock;
                    if (first >= rows.Count) break;
                    int n = Math.Min(rowsPerBlock, rows.Count - first);
                    g.FillRectangle(head, x0, top, tableW, rowH);
                    Cells(g, table[0], x0, top, fb, ink, sf);
                    for (int k = 0; k < n; k++)
                    {
                        int y = top + rowH * (k + 1);
                        if (k % 2 == 1) g.FillRectangle(stripe, x0, y, tableW, rowH);
                        Cells(g, table[rows[first + k]], x0, y, f, ink, sf);
                    }
                    g.DrawRectangle(line, x0, top, tableW, rowH * (n + 1));
                    g.DrawLine(line, x0, top + rowH, x0 + tableW, top + rowH);
                }
            }
            return bmp;
        }

        void Cells(Graphics g, string[] row, int x, int y, Font f, Brush b, StringFormat sf)
        {
            for (int c = 0; c < colW.Length; c++)
            {
                string s = c < row.Length ? row[c] ?? "" : "";
                g.DrawString(s, f, b, new RectangleF(x + Pad, y + (rowH - f.GetHeight(g)) / 2, colW[c] - 2 * Pad, rowH), sf);
                x += colW[c];
            }
        }

        static Bitmap NewPage(int w, int h)
        {
            var b = new Bitmap(w, h, PixelFormat.Format24bppRgb);
            b.SetResolution(Dpi, Dpi);
            return b;
        }

        static Font Font(bool bold) { return new Font("Segoe UI", 8.5f, bold ? FontStyle.Bold : FontStyle.Regular); }
        static Font TitleFont() { return new Font("Segoe UI", 12f, FontStyle.Bold); }
    }
}
