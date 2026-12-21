using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace GlucoPC
{
    /// <summary>The key cannot be used here (missing, made by another Windows account or PC, or not the file's key):
    /// the file is unreadable on this PC, not damaged.</summary>
    class HistoryKeyException : Exception { public HistoryKeyException(string m) : base(m) { } }

    /// <summary>Encryption of the glucose history files (history*.dat). A random 64-byte key (32 for AES-256-CBC, 32 for
    /// HMAC-SHA256) is kept in history.key, protected with DPAPI for the current Windows user, like the saved passwords.
    /// File: a header line with the format and a key check value, then one line per block of readings, each
    /// Base64(IV | ciphertext | HMAC over IV and ciphertext), so new readings are appended as one more line.</summary>
    static class HistoryCrypto
    {
        public const string Header = "GlucoWin-history-enc-v1";
        static readonly byte[] Entropy = Encoding.UTF8.GetBytes("GlucoWin-history-v1");
        static readonly object lk = new object();
        static byte[] key; // cached for this run

        public static string KeyPath { get { return Path.Combine(Paths.Dir, "history.key"); } }

        /// <summary>The key, created if there is none. A key this Windows account cannot open is kept aside (renamed) and
        /// replaced. Throws on other problems (then the history is kept as plain text this time, nothing is lost).</summary>
        static byte[] GetKey(bool create)
        {
            lock (lk)
            {
                if (key != null) return key;
                string f = KeyPath;
                if (File.Exists(f))
                {
                    try { key = ProtectedData.Unprotect(File.ReadAllBytes(f), Entropy, DataProtectionScope.CurrentUser); }
                    catch (CryptographicException)
                    {
                        if (!create) throw new HistoryKeyException("history key belongs to another Windows account or PC");
                        string aside = f + ".unreadable-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                        File.Move(f, aside);
                        Log.E("Clave del historial ilegible en esta cuenta de Windows: guardada aparte como " + Path.GetFileName(aside) + "; se crea una nueva");
                    }
                    if (key != null && key.Length != 64) { key = null; throw new HistoryKeyException("history key has a wrong length"); }
                    if (key != null) return key;
                }
                if (!create) throw new HistoryKeyException("no history key on this PC");
                var k = new byte[64];
                using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(k);
                var enc = ProtectedData.Protect(k, Entropy, DataProtectionScope.CurrentUser);
                Directory.CreateDirectory(Paths.Dir);
                File.WriteAllBytes(f + ".tmp", enc);
                File.Move(f + ".tmp", f); // fails if another key appeared meanwhile: then nothing is replaced
                key = k;
                Log.I("Clave del historial creada");
                return key;
            }
        }

        /// <summary>Encryption can be used on this PC (the key exists or was just created).</summary>
        public static bool Available()
        {
            try { GetKey(true); return true; }
            catch (Exception ex) { Log.E("Cifrado del historial no disponible: " + ex.Message); return false; }
        }

        /// <summary>Forgets the cached key (tests).</summary>
        internal static void Reset() { lock (lk) key = null; }

        static byte[] Part(byte[] k, int off) { var p = new byte[32]; Buffer.BlockCopy(k, off, p, 0, 32); return p; }

        static string Check(byte[] k)
        {
            using (var h = new HMACSHA256(Part(k, 32)))
                return BitConverter.ToString(h.ComputeHash(Encoding.ASCII.GetBytes("GlucoWin-history-key-check")), 0, 8).Replace("-", "").ToLowerInvariant();
        }

        public static string HeaderLine() { return Header + ";" + Check(GetKey(true)); }

        public static string EncryptLine(byte[] plain)
        {
            var k = GetKey(true);
            using (var aes = Aes.Create())
            {
                aes.Key = Part(k, 0);
                aes.GenerateIV();
                byte[] ct;
                using (var e = aes.CreateEncryptor()) ct = e.TransformFinalBlock(plain, 0, plain.Length);
                var outb = new byte[16 + ct.Length + 32];
                Buffer.BlockCopy(aes.IV, 0, outb, 0, 16);
                Buffer.BlockCopy(ct, 0, outb, 16, ct.Length);
                using (var h = new HMACSHA256(Part(k, 32))) Buffer.BlockCopy(h.ComputeHash(outb, 0, 16 + ct.Length), 0, outb, 16 + ct.Length, 32);
                return Convert.ToBase64String(outb);
            }
        }

        /// <summary>The block's plain bytes, or null when the line is damaged (cut short or changed).</summary>
        static byte[] DecryptLine(string line, byte[] k)
        {
            byte[] b;
            try { b = Convert.FromBase64String(line.Trim()); } catch { return null; }
            if (b.Length < 16 + 16 + 32 || (b.Length - 16 - 32) % 16 != 0) return null;
            int n = b.Length - 32;
            byte[] mac;
            using (var h = new HMACSHA256(Part(k, 32))) mac = h.ComputeHash(b, 0, n);
            int diff = 0;
            for (int i = 0; i < 32; i++) diff |= mac[i] ^ b[n + i];
            if (diff != 0) return null;
            using (var aes = Aes.Create())
            {
                aes.Key = Part(k, 0);
                var iv = new byte[16];
                Buffer.BlockCopy(b, 0, iv, 0, 16);
                aes.IV = iv;
                try { using (var d = aes.CreateDecryptor()) return d.TransformFinalBlock(b, 16, n - 16); }
                catch (CryptographicException) { return null; }
            }
        }

        /// <summary>Reads an encrypted history file into list. Returns the number of damaged lines skipped.
        /// Throws HistoryKeyException when the file cannot be opened with this PC's key.</summary>
        public static int ReadFile(string path, List<GlucoseValue> list)
        {
            var lines = File.ReadAllLines(path);
            if (lines.Length == 0 || !lines[0].StartsWith(Header + ";", StringComparison.Ordinal)) throw new HistoryKeyException("not a GlucoWin encrypted history file");
            var k = GetKey(false);
            if (lines[0].Substring(Header.Length + 1) != Check(k)) throw new HistoryKeyException("history file was encrypted with another key");
            int damaged = 0;
            for (int i = 1; i < lines.Length; i++)
            {
                if (lines[i].Length == 0) continue;
                var p = DecryptLine(lines[i], k);
                if (p == null) { damaged++; continue; }
                DataStore.ParsePlain(Encoding.ASCII.GetString(p), list);
            }
            return damaged;
        }
    }
}
