using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace GlucoPC
{
    /// <summary>The key cannot be used here (missing, made by another Windows account or PC, or not the file's key):
    /// the file is unreadable on this PC, not damaged.</summary>
    class HistoryKeyException : Exception
    {
        /// <summary>The file itself is the problem (another key, not our format): it is set aside. Otherwise the key is
        /// the problem, and every file is left exactly as it is.</summary>
        public readonly bool SetAside;
        public HistoryKeyException(string m, bool setAside) : base(m) { SetAside = setAside; }
    }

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

        /// <summary>Why encrypted history cannot be used on this PC right now (null when it can); shown to the user once.</summary>
        public static volatile string Problem;
        static bool failedLogged;

        /// <summary>The key, created when there is none and no encrypted history exists yet. A key this Windows account
        /// cannot open, or encrypted history whose key is gone, is never replaced: everything stays as it is, the
        /// history is read and written as plain text meanwhile (nothing is lost), and the user is told.</summary>
        static byte[] GetKey(bool create)
        {
            lock (lk)
            {
                if (ForceFailure != null) { Problem = ForceFailure; throw new HistoryKeyException("history key unavailable (test)", false); }
                if (key != null) return key;
                string f = KeyPath;
                if (Paths.IsLink(f)) { Problem = "key"; throw new HistoryKeyException("the history key file is a link; it is never followed", false); }
                if (File.Exists(f))
                {
                    byte[] k;
                    try { k = ProtectedData.Unprotect(File.ReadAllBytes(f), Entropy, DataProtectionScope.CurrentUser); }
                    catch (CryptographicException)
                    {
                        Problem = "key";
                        throw new HistoryKeyException("this Windows account cannot open the history key", false);
                    }
                    if (k.Length != 64) { Problem = "key"; throw new HistoryKeyException("history key has a wrong length", false); }
                    return key = k;
                }
                if (Directory.Exists(Paths.Dir) && Directory.GetFiles(Paths.Dir, "history*").Any(n => Path.GetExtension(n).Equals(".dat", StringComparison.OrdinalIgnoreCase)))
                {
                    Problem = "key";
                    throw new HistoryKeyException("encrypted history exists but its key is missing", false);
                }
                if (!create) throw new HistoryKeyException("no history key on this PC", false);
                var nk = new byte[64];
                using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(nk);
                var enc = ProtectedData.Protect(nk, Entropy, DataProtectionScope.CurrentUser);
                Directory.CreateDirectory(Paths.Dir);
                // on disk before it is used (a lost key after a power cut would make the history unreadable), through a
                // temporary file with a random name; fails if another key appeared meanwhile: then nothing is replaced
                Paths.WriteAtomic(f, enc, null, false);
                key = nk;
                Log.I("Clave del historial creada");
                return key;
            }
        }

        /// <summary>Encryption can be used on this PC (the key exists or was just created).</summary>
        public static bool Available()
        {
            try { GetKey(true); Problem = null; return true; }
            catch (Exception ex)
            {
                if (Problem == null) Problem = "unavailable"; // e.g. the key could not be created (disk, permissions)
                lock (lk) { if (failedLogged) return false; failedLogged = true; } // logged once per run, not on every save
                Log.E("Cifrado del historial no disponible: " + ex.Message);
                return false;
            }
        }

        /// <summary>Tests: makes the key unusable ("key" or "unavailable") without touching any file.</summary>
        internal static volatile string ForceFailure;

        /// <summary>Forgets the cached key and state (tests).</summary>
        internal static void Reset() { lock (lk) { key = null; failedLogged = false; Problem = null; } }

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
            if (lines.Length == 0 || !lines[0].StartsWith(Header + ";", StringComparison.Ordinal)) throw new HistoryKeyException("not a GlucoWin encrypted history file", true);
            var k = GetKey(false);
            if (lines[0].Substring(Header.Length + 1) != Check(k)) throw new HistoryKeyException("history file was encrypted with another key", true);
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
