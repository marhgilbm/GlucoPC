// QR code for the report PDF's footer (owner request, 2026-12-24): the website as a QR code. Checked against published
// reference values (ISO/IEC 18004 examples) and by reading the generated symbol back with an independent decoder below.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace GlucoPC.Tests
{
    static partial class Runner
    {
        /// <summary>Would fail if the Reed-Solomon error correction, the format information, the module placement, the
        /// masking or the byte encoding were wrong: any of them makes phones unable to scan the code.</summary>
        static void Test_Qr_EncodesTheWebsite()
        {
            // Reed-Solomon: the standard "HELLO WORLD" 1-M example (data codewords, then the 10 published EC codewords)
            var data = new byte[] { 32, 91, 11, 120, 209, 114, 220, 77, 67, 64, 236, 17, 236, 17, 236, 17 };
            var ec = QrCode.ReedSolomon(data, 10);
            Ok(ec.SequenceEqual(new byte[] { 196, 35, 39, 119, 235, 215, 231, 226, 93, 23 }), "QR: Reed-Solomon matches the published HELLO WORLD 1-M example");
            // format information from the specification's table (level M = 00)
            Eq(Convert.ToInt32("101010000010010", 2), QrCode.FormatBits(0), "QR: format bits for M, mask 0");
            Eq(Convert.ToInt32("100010111111001", 2), QrCode.FormatBits(4), "QR: format bits for M, mask 4");
            Eq(Convert.ToInt32("100000011001110", 2), QrCode.FormatBits(5), "QR: format bits for M, mask 5");
            Eq(Convert.ToInt32("100101010100000", 2), QrCode.FormatBits(7), "QR: format bits for M, mask 7");

            foreach (var text in new[] { Legal.Site, "https://glucowin.macuha.com/privacy/", "A", new string('x', 100) })
            {
                var m = QrCode.Encode(text);
                int size = m.GetLength(0), version = (size - 17) / 4;
                Ok(size >= 21 && (size - 17) % 4 == 0, "QR: a valid size for " + text.Length + " bytes (" + size + ")");
                string back = DecodeQr(m);
                Ok(back == text, "QR: reads back as the same text (" + text.Length + " bytes, version " + version + "): " + (back ?? "unreadable"));
            }
            Eq(29, QrCode.Encode(Legal.Site).GetLength(0), "QR: the website fits version 3 (29 x 29)");
            bool threw = false;
            try { QrCode.Encode(new string('x', 200)); } catch (ArgumentException) { threw = true; }
            Ok(threw, "QR: text too long for the supported versions is refused, not truncated");
        }

        // ---- an independent reader for the test: format, unmask, read in the standard order, check RS, decode bytes ----
        static readonly int[][] QrM = { null, new[] { 1, 16, 0, 0, 10 }, new[] { 1, 28, 0, 0, 16 }, new[] { 1, 44, 0, 0, 26 }, new[] { 2, 32, 0, 0, 18 }, new[] { 2, 43, 0, 0, 24 }, new[] { 4, 27, 0, 0, 16 } };

        static string DecodeQr(bool[,] m)
        {
            int n = m.GetLength(0), v = (n - 17) / 4;
            // format: first copy around the top-left finder
            int fmt = 0;
            for (int i = 0; i <= 5; i++) fmt = (fmt << 1) | (m[i, 8] ? 1 : 0);
            fmt = (fmt << 1) | (m[7, 8] ? 1 : 0); fmt = (fmt << 1) | (m[8, 8] ? 1 : 0); fmt = (fmt << 1) | (m[8, 7] ? 1 : 0);
            for (int i = 9; i <= 14; i++) fmt = (fmt << 1) | (m[8, 14 - i] ? 1 : 0);
            // bits were read bit 0 first: reverse into a number with bit 14 first
            int f = 0; for (int i = 0; i < 15; i++) if ((fmt >> (14 - i) & 1) != 0) f |= 1 << i;
            f ^= 0x5412;
            int level = f >> 13, mask = (f >> 10) & 7;
            if (level != 0) return null; // M
            // function modules: finders+separators+format, timing, alignment, dark module
            var fn = new bool[n, n];
            Action<int, int, int, int> box = (r0, c0, r1, c1) => { for (int r = Math.Max(0, r0); r <= Math.Min(n - 1, r1); r++) for (int c = Math.Max(0, c0); c <= Math.Min(n - 1, c1); c++) fn[r, c] = true; };
            box(0, 0, 8, 8); box(0, n - 8, 8, n - 1); box(n - 8, 0, n - 1, 8);
            for (int i = 0; i < n; i++) { fn[6, i] = true; fn[i, 6] = true; }
            if (v >= 2) { int a = 4 * v + 10; box(a - 2, a - 2, a + 2, a + 2); }
            // read codewords: two-column strips from the right, up and down in turn, skipping the timing column
            var bits = new List<bool>();
            bool up = true;
            for (int col = n - 1; col > 0; col -= 2)
            {
                if (col == 6) col = 5;
                for (int k = 0; k < n; k++)
                {
                    int r = up ? n - 1 - k : k;
                    for (int c = col; c >= col - 1; c--)
                    {
                        if (fn[r, c]) continue;
                        bool bit = m[r, c];
                        bool flip;
                        switch (mask)
                        {
                            case 0: flip = (r + c) % 2 == 0; break;
                            case 1: flip = r % 2 == 0; break;
                            case 2: flip = c % 3 == 0; break;
                            case 3: flip = (r + c) % 3 == 0; break;
                            case 4: flip = (r / 2 + c / 3) % 2 == 0; break;
                            case 5: flip = (r * c) % 2 + (r * c) % 3 == 0; break;
                            case 6: flip = ((r * c) % 2 + (r * c) % 3) % 2 == 0; break;
                            default: flip = ((r + c) % 2 + (r * c) % 3) % 2 == 0; break;
                        }
                        bits.Add(bit ^ flip);
                    }
                }
                up = !up;
            }
            var t = QrM[v];
            int blocks = t[0], dataPer = t[1], ecPer = t[4], total = blocks * (dataPer + ecPer);
            var cw = new byte[total];
            for (int i = 0; i < total; i++) { int b = 0; for (int j = 0; j < 8; j++) b = (b << 1) | (bits[i * 8 + j] ? 1 : 0); cw[i] = (byte)b; }
            // de-interleave and check each block's error correction against a recomputation
            var dataAll = new List<byte>();
            for (int bl = 0; bl < blocks; bl++)
            {
                var d = new byte[dataPer]; var e = new byte[ecPer];
                for (int i = 0; i < dataPer; i++) d[i] = cw[i * blocks + bl];
                for (int i = 0; i < ecPer; i++) e[i] = cw[blocks * dataPer + i * blocks + bl];
                if (!QrCode.ReedSolomon(d, ecPer).SequenceEqual(e)) return null;
                dataAll.AddRange(d);
            }
            // byte mode: 0100, an 8-bit length, the bytes
            int p = 0;
            Func<int, int> read = cnt => { int x = 0; for (int i = 0; i < cnt; i++) { x = (x << 1) | ((dataAll[p / 8] >> (7 - p % 8)) & 1); p++; } return x; };
            if (read(4) != 4) return null;
            int len = read(8);
            var bytes = new byte[len];
            for (int i = 0; i < len; i++) bytes[i] = (byte)read(8);
            return Encoding.UTF8.GetString(bytes);
        }
    }
}
