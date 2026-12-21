// SEC-05 tests: fake secrets put into log lines must never reach log.txt.
using System;
using System.IO;
using System.Linq;

namespace GlucoPC.Tests
{
    static partial class Runner
    {
        static void Test_SEC05_RedactPatterns()
        {
            string[] lines =
            {
                "GET https://ns.example/api/v1/entries.json?count=5&token=SENTINELTOKEN123 failed",
                "error {\"password\":\"SENTINELPASS\",\"email\":\"x\"}",
                "Authorization: Bearer SENTINELBEARER.abc",
                "jwt eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiIxMjMifQ.SENTINELsig",
                "user someone.sentinel@example.com not found",
                "session 1a2b3c4d-1111-2222-3333-444455556666 expired",
                "api-secret: 0123456789abcdef0123456789abcdef01234567",
                "token%3DSENTINELENC",
            };
            foreach (var l in lines)
            {
                string r = Safe.Redact(l);
                Ok(!r.Contains("SENTINEL") && !r.Contains("someone.sentinel") && !r.Contains("1a2b3c4d-1111") && !r.Contains("0123456789abcdef0123"),
                    "redacted: " + l + " -> " + r);
            }
            string normal = "Fuente LibreLinkUp: Error HTTP 503";
            Eq(normal, Safe.Redact(normal), "ordinary diagnostics unchanged");
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            Ok(!Safe.Redact("moved " + home + @"\AppData\x").Contains(home), "user folder hidden");
        }

        static void Test_SEC05_KnownSecretsNeverReachTheLog()
        {
            var s = new AppSettings();
            s.LibreUser = "libre.user.sentinel@example.com";
            s.LibrePassEnc = Crypto.Protect("Libre-Pass-SENTINEL!");
            s.NsSecretEnc = Crypto.Protect("ns-secret-SENTINEL");
            s.NsToken = "readable-SENTINEL-token";
            var p = new PersonConfig { Name = "Anabelle" };
            p.DexPassEnc = Crypto.Protect("Dex Pass SENTINEL");
            s.People.Add(p);
            Log.Secrets = s.SecretValues;
            try
            {
                Log.DeleteAll();
                Log.E("Login failed for libre.user.sentinel@example.com with Libre-Pass-SENTINEL!");
                Log.E("Server said: invalid secret " + Crypto.Sha1Hex("ns-secret-SENTINEL"));
                Log.I("url https://x.example/?token=" + Uri.EscapeDataString("readable-SENTINEL-token"));
                Log.I("raw token readable-SENTINEL-token in text, and Dex Pass SENTINEL for Anabelle");
                Log.I("Fuente Dexcom: Error HTTP 500");
                string text = File.ReadAllText(Log.LogFile);
                Ok(!text.Contains("SENTINEL"), "no fake secret in log.txt");
                Ok(!text.Contains("Anabelle"), "no person name in log.txt");
                Ok(!text.Contains(Crypto.Sha1Hex("ns-secret-SENTINEL")), "no hashed secret in log.txt");
                Ok(text.Contains("Error HTTP 500"), "ordinary diagnostics kept");
                Log.DeleteAll();
                Ok(!File.Exists(Log.LogFile), "Delete logs removes log.txt");
            }
            finally { Log.Secrets = null; }
        }

        static void Test_SEC05_LogRotationStillWorks()
        {
            Log.DeleteAll();
            File.WriteAllText(Log.LogFile, new string('x', 1000001));
            Log.I("after rotation");
            Ok(File.Exists(Log.LogFile + ".old"), "old log kept as log.txt.old");
            Ok(new FileInfo(Log.LogFile).Length < 1000, "new log started");
            Log.DeleteAll();
            Ok(!File.Exists(Log.LogFile + ".old"), "Delete logs also removes log.txt.old");
        }
    }
}
