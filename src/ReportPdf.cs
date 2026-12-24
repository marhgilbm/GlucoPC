using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;

namespace GlucoPC
{
    /// <summary>A one-page PDF holding one image (the report as drawn, with its header and footer already in the picture), so
    /// any language or script prints as shown without embedding fonts. Built here, without a printer driver or library:
    /// "Microsoft Print to PDF" is not on every PC. Landscape Letter in regions that use it, A4 elsewhere; the image is fitted
    /// inside a margin, lossless (Flate).</summary>
    static class ReportPdf
    {
        /// <summary>Regions that use Letter paper; every other one uses A4.</summary>
        static readonly string[] LetterRegions = { "US", "CA", "MX", "PH", "CL", "CO", "VE", "GT", "PR", "CR", "SV", "PA", "DO", "NI", "BZ" };

        public static byte[] Build(Bitmap image, CultureInfo ci)
        {
            string region = "";
            try { region = new RegionInfo(ci.Name).TwoLetterISORegionName; } catch (ArgumentException) { }
            bool letter = Array.IndexOf(LetterRegions, region) >= 0;
            int pw = letter ? 792 : 842, ph = letter ? 612 : 595; // landscape, in points
            const double margin = 24;
            int w = image.Width, h = image.Height;
            double scale = Math.Min((pw - 2 * margin) / w, (ph - 2 * margin) / h);
            double dw = w * scale, dh = h * scale, dx = (pw - dw) / 2, dy = (ph - dh) / 2;

            byte[] pixels = Zlib(Rgb(image));
            var inv = CultureInfo.InvariantCulture;
            string content = string.Format(inv, "q {0:0.###} 0 0 {1:0.###} {2:0.###} {3:0.###} cm /Im1 Do Q\n", dw, dh, dx, dy);

            var ms = new MemoryStream();
            var offsets = new long[6];
            Action<string> put = t => { var b = Encoding.ASCII.GetBytes(t); ms.Write(b, 0, b.Length); };
            put("%PDF-1.4\n");
            ms.Write(new byte[] { 0x25, 0xE2, 0xE3, 0xCF, 0xD3, 0x0A }, 0, 6); // binary marker: the file is not plain text
            offsets[1] = ms.Position; put("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
            offsets[2] = ms.Position; put("2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n");
            offsets[3] = ms.Position; put(string.Format(inv, "3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {0} {1}] /Resources << /XObject << /Im1 4 0 R >> >> /Contents 5 0 R >>\nendobj\n", pw, ph));
            offsets[4] = ms.Position;
            put(string.Format(inv, "4 0 obj\n<< /Type /XObject /Subtype /Image /Width {0} /Height {1} /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /FlateDecode /Length {2} >>\nstream\n", w, h, pixels.Length));
            ms.Write(pixels, 0, pixels.Length);
            put("\nendstream\nendobj\n");
            offsets[5] = ms.Position; put(string.Format(inv, "5 0 obj\n<< /Length {0} >>\nstream\n{1}endstream\nendobj\n", content.Length, content));
            long xref = ms.Position;
            var sb = new StringBuilder("xref\n0 6\n0000000000 65535 f \n");
            for (int i = 1; i <= 5; i++) sb.Append(offsets[i].ToString("D10", inv)).Append(" 00000 n \n");
            sb.Append("trailer\n<< /Size 6 /Root 1 0 R >>\nstartxref\n").Append(xref.ToString(inv)).Append("\n%%EOF\n");
            put(sb.ToString());
            return ms.ToArray();
        }

        /// <summary>The image's pixels, top row first, as R, G, B bytes.</summary>
        static byte[] Rgb(Bitmap image)
        {
            int w = image.Width, h = image.Height;
            var outp = new byte[w * h * 3];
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
                            outp[o] = row[x * 3 + 2]; outp[o + 1] = row[x * 3 + 1]; outp[o + 2] = row[x * 3]; // BGR to RGB
                        }
                    }
                }
                finally { copy.UnlockBits(data); }
            }
            return outp;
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
}
