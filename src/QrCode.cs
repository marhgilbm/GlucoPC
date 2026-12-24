using System;
using System.Collections.Generic;
using System.Text;

namespace GlucoPC
{
    /// <summary>A small QR code generator (ISO/IEC 18004) for the report PDF's footer: byte mode (UTF-8), error correction
    /// level M (about 15 % of the symbol can be damaged), versions 1-6 (up to 106 bytes), the mask with the lowest
    /// penalty. No outside code: GlucoWin takes no libraries.</summary>
    static class QrCode
    {
        // per version, level M: blocks, data codewords per block, EC codewords per block (all blocks equal up to version 6)
        static readonly int[][] Table = { null, new[] { 1, 16, 10 }, new[] { 1, 28, 16 }, new[] { 1, 44, 26 }, new[] { 2, 32, 18 }, new[] { 2, 43, 24 }, new[] { 4, 27, 16 } };

        /// <summary>The symbol, without the quiet zone: true = dark. [row, column].</summary>
        public static bool[,] Encode(string text)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            int v = 1;
            while (v <= 6 && bytes.Length + 2 > Table[v][0] * Table[v][1]) v++; // 4-bit mode + 8-bit length + data: 2 bytes overhead
            if (v > 6) throw new ArgumentException("Text too long for a QR code of version 6 or less.");
            int blocks = Table[v][0], dataPer = Table[v][1], ecPer = Table[v][2], cap = blocks * dataPer;

            // data bits: byte mode, length, bytes, terminator, padding
            var bits = new List<bool>();
            Action<int, int> add = (val, len) => { for (int i = len - 1; i >= 0; i--) bits.Add(((val >> i) & 1) != 0); };
            add(4, 4); add(bytes.Length, 8);
            foreach (var b in bytes) add(b, 8);
            add(0, Math.Min(4, cap * 8 - bits.Count));
            while (bits.Count % 8 != 0) bits.Add(false);
            for (int pad = 0xEC; bits.Count < cap * 8; pad ^= 0xEC ^ 0x11) add(pad, 8);
            var data = new byte[cap];
            for (int i = 0; i < cap; i++) { int x = 0; for (int j = 0; j < 8; j++) x = (x << 1) | (bits[i * 8 + j] ? 1 : 0); data[i] = (byte)x; }

            // error correction per block, then interleave: data codewords column by column, then EC codewords
            var ecs = new byte[blocks][];
            for (int b = 0; b < blocks; b++)
            {
                var d = new byte[dataPer];
                Array.Copy(data, b * dataPer, d, 0, dataPer);
                ecs[b] = ReedSolomon(d, ecPer);
            }
            var all = new List<byte>();
            for (int i = 0; i < dataPer; i++) for (int b = 0; b < blocks; b++) all.Add(data[b * dataPer + i]);
            for (int i = 0; i < ecPer; i++) for (int b = 0; b < blocks; b++) all.Add(ecs[b][i]);

            int n = 17 + 4 * v;
            var m = new bool[n, n];
            var fn = new bool[n, n];
            Action<int, int, bool> set = (r, c, dark) => { m[r, c] = dark; fn[r, c] = true; };
            // finder patterns with their separators
            foreach (var o in new[] { new[] { 0, 0 }, new[] { 0, n - 7 }, new[] { n - 7, 0 } })
                for (int r = -1; r <= 7; r++)
                    for (int c = -1; c <= 7; c++)
                    {
                        int rr = o[0] + r, cc = o[1] + c;
                        if (rr < 0 || rr >= n || cc < 0 || cc >= n) continue;
                        bool dark = r >= 0 && r <= 6 && c >= 0 && c <= 6 && (r == 0 || r == 6 || c == 0 || c == 6 || (r >= 2 && r <= 4 && c >= 2 && c <= 4));
                        set(rr, cc, dark);
                    }
            // timing patterns
            for (int i = 8; i < n - 8; i++) { set(6, i, i % 2 == 0); set(i, 6, i % 2 == 0); }
            // the one alignment pattern of versions 2-6
            if (v >= 2)
            {
                int a = 4 * v + 10;
                for (int r = -2; r <= 2; r++) for (int c = -2; c <= 2; c++) set(a + r, a + c, Math.Max(Math.Abs(r), Math.Abs(c)) != 1);
            }
            // format areas reserved (written per mask) and the dark module
            for (int i = 0; i < 9; i++) { fn[8, i] = true; fn[i, 8] = true; }
            for (int i = 0; i < 8; i++) { fn[8, n - 1 - i] = true; fn[n - 1 - i, 8] = true; }
            set(n - 8, 8, true);

            // data: two-column strips from the right edge, upwards then downwards in turn, skipping the timing column
            int bit = 0, total = all.Count * 8;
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
                        if (bit < total) m[r, c] = ((all[bit / 8] >> (7 - bit % 8)) & 1) != 0; // the rest: remainder bits, light
                        bit++;
                    }
                }
                up = !up;
            }

            // the mask with the lowest penalty
            bool[,] best = null; int bestScore = int.MaxValue;
            for (int mask = 0; mask < 8; mask++)
            {
                var t = (bool[,])m.Clone();
                for (int r = 0; r < n; r++) for (int c = 0; c < n; c++) if (!fn[r, c] && Mask(mask, r, c)) t[r, c] = !t[r, c];
                WriteFormat(t, n, FormatBits(mask));
                int score = Penalty(t, n);
                if (score < bestScore) { bestScore = score; best = t; }
            }
            return best;
        }

        static bool Mask(int mask, int r, int c)
        {
            switch (mask)
            {
                case 0: return (r + c) % 2 == 0;
                case 1: return r % 2 == 0;
                case 2: return c % 3 == 0;
                case 3: return (r + c) % 3 == 0;
                case 4: return (r / 2 + c / 3) % 2 == 0;
                case 5: return (r * c) % 2 + (r * c) % 3 == 0;
                case 6: return ((r * c) % 2 + (r * c) % 3) % 2 == 0;
                default: return ((r + c) % 2 + (r * c) % 3) % 2 == 0;
            }
        }

        /// <summary>The 15 format bits for level M and a mask: BCH(15,5) code, XORed with 101010000010010.</summary>
        public static int FormatBits(int mask)
        {
            int d = (0 << 3) | mask; // level M = 00
            int rem = d;
            for (int i = 0; i < 10; i++) rem = (rem << 1) ^ ((rem >> 9) * 0x537);
            return ((d << 10) | (rem & 0x3FF)) ^ 0x5412;
        }

        static void WriteFormat(bool[,] m, int n, int f)
        {
            Func<int, bool> b = i => ((f >> i) & 1) != 0;
            // around the top-left finder
            for (int i = 0; i <= 5; i++) m[i, 8] = b(i);
            m[7, 8] = b(6); m[8, 8] = b(7); m[8, 7] = b(8);
            for (int i = 9; i <= 14; i++) m[8, 14 - i] = b(i);
            // the copy beside the other two finders
            for (int i = 0; i <= 7; i++) m[8, n - 1 - i] = b(i);
            for (int i = 8; i <= 14; i++) m[n - 15 + i, 8] = b(i);
            m[n - 8, 8] = true; // the dark module
        }

        /// <summary>The specification's four penalty rules: runs, 2 x 2 blocks, finder-like patterns, dark balance.</summary>
        static int Penalty(bool[,] m, int n)
        {
            int p = 0;
            for (int pass = 0; pass < 2; pass++)
                for (int a = 0; a < n; a++)
                {
                    int run = 1;
                    for (int b = 1; b < n; b++)
                    {
                        bool cur = pass == 0 ? m[a, b] : m[b, a], prev = pass == 0 ? m[a, b - 1] : m[b - 1, a];
                        if (cur == prev) { run++; if (b == n - 1 && run >= 5) p += run - 2; }
                        else { if (run >= 5) p += run - 2; run = 1; }
                    }
                    // 1:1:3:1:1 with 4 light modules on either side
                    for (int b = 0; b + 10 < n; b++)
                    {
                        bool f1 = true, f2 = true;
                        string pat = "10111010000";
                        for (int k = 0; k < 11; k++)
                        {
                            bool cur = pass == 0 ? m[a, b + k] : m[b + k, a];
                            if (cur != (pat[k] == '1')) f1 = false;
                            if (cur != (pat[10 - k] == '1')) f2 = false;
                        }
                        if (f1) p += 40;
                        if (f2) p += 40;
                    }
                }
            for (int r = 0; r + 1 < n; r++)
                for (int c = 0; c + 1 < n; c++)
                    if (m[r, c] == m[r + 1, c] && m[r, c] == m[r, c + 1] && m[r, c] == m[r + 1, c + 1]) p += 3;
            int dark = 0;
            foreach (bool x in m) if (x) dark++;
            p += Math.Abs(dark * 20 - n * n * 10) / (n * n) * 10;
            return p;
        }

        /// <summary>Reed-Solomon error correction codewords over GF(256) with the QR polynomial 0x11D.</summary>
        public static byte[] ReedSolomon(byte[] data, int ecLen)
        {
            var exp = new int[512]; var log = new int[256];
            int x = 1;
            for (int i = 0; i < 255; i++) { exp[i] = x; log[x] = i; x <<= 1; if (x >= 256) x ^= 0x11D; }
            for (int i = 255; i < 512; i++) exp[i] = exp[i - 255];
            Func<int, int, int> mul = (a, b) => a == 0 || b == 0 ? 0 : exp[log[a] + log[b]];
            // generator: (x - a^0)(x - a^1)...(x - a^(ecLen-1)), highest coefficient first
            var gen = new int[ecLen + 1]; gen[0] = 1;
            for (int i = 0; i < ecLen; i++)
            {
                var next = new int[ecLen + 1];
                for (int j = 0; j <= i; j++) { next[j] ^= gen[j]; next[j + 1] ^= mul(gen[j], exp[i]); }
                gen = next;
            }
            var rem = new int[ecLen];
            foreach (byte d in data)
            {
                int factor = d ^ rem[0];
                Array.Copy(rem, 1, rem, 0, ecLen - 1); rem[ecLen - 1] = 0;
                for (int j = 0; j < ecLen; j++) rem[j] ^= mul(gen[j + 1], factor);
            }
            var outp = new byte[ecLen];
            for (int i = 0; i < ecLen; i++) outp[i] = (byte)rem[i];
            return outp;
        }
    }
}
