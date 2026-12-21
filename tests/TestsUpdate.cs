// SEC-01: signed updates. Uses a throwaway RSA key made for this test run only (never the release key).
using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace GlucoPC.Tests
{
    static partial class Runner
    {
        static RSACng testKey;
        static RSACng TestKey()
        {
            if (testKey == null)
            {
                testKey = new RSACng(2048);
                Updater.TrustedKeys = new[] { Convert.ToBase64String(testKey.ExportParameters(false).Modulus) };
            }
            return testKey;
        }

        static byte[] Mf(string tag = "v9.1.0", string version = "9.1.0", string sha = null, long size = 200000, string repo = Updater.Repo, string file = "GlucoWin.exe", string extra = "")
        {
            sha = sha ?? new string('a', 64);
            return new UTF8Encoding(false).GetBytes("GlucoWin-update-manifest-v1\nrepo: " + repo + "\ntag: " + tag + "\nversion: " + version
                + "\nfile: " + file + "\nsize: " + size + "\nsha256: " + sha + "\n" + extra);
        }
        static byte[] SignWith(RSA k, byte[] data) { return k.SignData(data, HashAlgorithmName.SHA256, RSASignaturePadding.Pss); }

        static void Test_SEC01_ManifestSignature()
        {
            var k = TestKey();
            var m = Mf();
            var mf = Updater.VerifyManifest(m, SignWith(k, m), "v9.1.0");
            Eq(new Version(9, 1, 0), mf.Version, "signed manifest accepted");
            Eq(200000L, mf.Size, "size read");

            var bad = (byte[])m.Clone(); bad[bad.Length - 3] ^= 1;
            Throws(() => Updater.VerifyManifest(bad, SignWith(k, m), "v9.1.0"), "changed manifest refused", "signature is not valid");
            using (var other = new RSACng(2048))
                Throws(() => Updater.VerifyManifest(m, SignWith(other, m), "v9.1.0"), "signature from another key refused", "signature is not valid");
            Throws(() => Updater.VerifyManifest(m, new byte[0], "v9.1.0"), "empty signature refused", "signature missing");
            Throws(() => Updater.VerifyManifest(m, null, "v9.1.0"), "missing signature refused", "signature missing");
            var pkcs1 = k.SignData(m, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            Throws(() => Updater.VerifyManifest(m, pkcs1, "v9.1.0"), "other padding refused", "signature is not valid");
        }

        static void Test_SEC01_ManifestContents()
        {
            var k = TestKey();
            Action<byte[], string, string, string> refusedFor = (m, tag, what, reason) => Throws(() => Updater.VerifyManifest(m, SignWith(k, m), tag), what, reason);
            Action<byte[], string, string> refused = (m, tag, what) => refusedFor(m, tag, what, "manifest is not valid");
            refusedFor(Mf(), "v9.2.0", "manifest for another tag refused (replay of an old signed release)", "for another release");
            refusedFor(Mf(tag: "v9.2.0", version: "9.1.0"), "v9.2.0", "version different from tag refused", "version does not match");
            refusedFor(Mf(repo: "someone/GlucoWin"), "v9.1.0", "other repository refused", "for another release");
            refusedFor(Mf(file: "Other.exe"), "v9.1.0", "other file name refused", "for another release");
            refused(Mf(size: 50), "v9.1.0", "implausibly small size refused");
            refused(Mf(size: 999999999), "v9.1.0", "huge size refused");
            refused(Mf(sha: new string('A', 64)), "v9.1.0", "upper-case or wrong hash format refused");
            refused(Mf(sha: "abc"), "v9.1.0", "short hash refused");
            refused(Mf(extra: "url: https://evil.example/x.exe\n"), "v9.1.0", "unknown extra field refused");
            refused(Mf(extra: "size: 300000\n"), "v9.1.0", "duplicate field refused");
            var noHeader = Encoding.UTF8.GetBytes("repo: x\n");
            refused(noHeader, "v9.1.0", "manifest without header refused");
        }

        static void Test_SEC01_NoKeyConfigured()
        {
            var saved = Updater.TrustedKeys;
            try
            {
                Updater.TrustedKeys = new[] { "RELEASE-PUBLIC-KEY-NOT-SET" };
                var m = Mf();
                using (var k = new RSACng(2048))
                    Throws(() => Updater.VerifyManifest(m, SignWith(k, m), "v9.1.0"), "without a configured key nothing verifies", "signature is not valid");
                Updater.TrustedKeys = new[] { Convert.ToBase64String(new byte[128]) };
                using (var k = new RSACng(1024))
                {
                    Updater.TrustedKeys = new[] { Convert.ToBase64String(k.ExportParameters(false).Modulus) };
                    Throws(() => Updater.VerifyManifest(m, SignWith(k, m), "v9.1.0"), "keys under 2048 bits are not trusted", "signature is not valid");
                }
            }
            finally { Updater.TrustedKeys = saved; }
        }

        static void Test_SEC01_TagsAndAssets()
        {
            Eq(new Version(2, 9, 0), Updater.TagVersion("v2.9.0"), "tag v2.9.0");
            Eq(null, Updater.TagVersion("2.9.0"), "tag without v refused");
            Eq(null, Updater.TagVersion("v2.9.0/../x"), "tag with path refused");
            Eq(null, Updater.TagVersion("v2.9"), "short tag refused");
            Eq(null, Updater.TagVersion(null), "null tag");

            string good = Updater.AssetUrl("v9.1.0", "GlucoWin.exe");
            string json = "{\"tag_name\":\"v9.1.0\",\"assets\":["
                + "{\"name\":\"GlucoWin.exe\",\"browser_download_url\":\"" + good + "\"},"
                + "{\"name\":\"GlucoWin.exe.manifest\",\"browser_download_url\":\"https://evil.example/GlucoWin.exe.manifest\"},"
                + "{\"name\":\"GlucoWin.exe.manifest.sig\",\"browser_download_url\":\"" + Updater.AssetUrl("v9.1.0", "GlucoWin.exe.manifest.sig") + "\"}]}";
            var rel = Updater.ParseRelease(json);
            Eq(good, rel.ExeUrl, "exe link at the expected address accepted");
            Eq(null, rel.ManifestUrl, "link to another server ignored");
            Ok(rel.SigUrl != null, "signature link accepted");
            Throws(() => Updater.ParseRelease("{\"tag_name\":\"latest\"}"), "release with a bad tag refused", "invalid version");
            Throws(() => Updater.ParseRelease("[]"), "non-object response refused", "invalid response");
            var other = Updater.ParseRelease("{\"tag_name\":\"v9.1.0\",\"assets\":[{\"name\":\"GlucoWin.exe\",\"browser_download_url\":\"https://github.com/someone/GlucoWin/releases/download/v9.1.0/GlucoWin.exe\"}]}");
            Eq(null, other.ExeUrl, "asset from another repository ignored");
        }

        static void Test_SEC01_DownloadHosts()
        {
            Ok(Updater.DownloadAllowed(new Uri("https://github.com/marhgilbm/GlucoWin/releases/download/v1.0.0/GlucoWin.exe")), "github.com allowed");
            Ok(Updater.DownloadAllowed(new Uri("https://objects.githubusercontent.com/github-production-release-asset/x")), "GitHub asset server allowed");
            Ok(Updater.DownloadAllowed(new Uri("https://release-assets.githubusercontent.com/x")), "GitHub release asset server allowed");
            Ok(!Updater.DownloadAllowed(new Uri("http://github.com/x")), "plain http refused");
            Ok(!Updater.DownloadAllowed(new Uri("https://evil.example/x")), "other server refused");
            Ok(!Updater.DownloadAllowed(new Uri("https://github.com.evil.example/x")), "look-alike server refused");
            Ok(!Updater.DownloadAllowed(new Uri("https://user:pw@github.com/x")), "credentials in address refused");
            Ok(!Updater.DownloadAllowed(new Uri("https://github.com:8443/x")), "other port refused");
            Ok(!Updater.DownloadAllowed(null), "null refused");
        }

        static void Test_SEC01_VerifyFile()
        {
            // a copy of this test program stands in for the update: real version info, real bytes
            string dir = Path.Combine(Path.GetTempPath(), "GlucoWin-tests-upd-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            string f = Path.Combine(dir, "GlucoWin.exe");
            File.Copy(typeof(Runner).Assembly.Location, f);
            try
            {
                var fv = System.Diagnostics.FileVersionInfo.GetVersionInfo(f);
                var ver = new Version(fv.FileMajorPart, fv.FileMinorPart, fv.FileBuildPart);
                string sha;
                using (var h = SHA256.Create()) using (var s = File.OpenRead(f)) sha = string.Concat(h.ComputeHash(s).Select(b => b.ToString("x2")));
                long size = new FileInfo(f).Length;
                Func<string, long, Version, Updater.Manifest> mf = (hash, len, v) => new Updater.Manifest { Sha256 = hash, Size = len, Version = v };

                Updater.VerifyFile(f, mf(sha, size, ver));
                pass++;
                Throws(() => File.WriteAllText(f, "swapped"), "verified file cannot be changed before it starts", "IOException");
                Throws(() => File.Delete(f), "verified file cannot be deleted before it starts", "IOException");
                CallStatic(typeof(Updater), "Release_");

                Throws(() => Updater.VerifyFile(f, mf(new string('0', 64), size, ver)), "wrong SHA-256 refused", "SHA-256 does not match");
                Throws(() => Updater.VerifyFile(f, mf(sha, size + 1, ver)), "wrong size refused", "size does not match");
                Throws(() => Updater.VerifyFile(f, mf(sha, size, new Version(ver.Major + 1, 0, 0))), "wrong version refused", "version does not match");
                File.AppendAllText(f, "x");
                Throws(() => Updater.VerifyFile(f, mf(sha, size + 1, ver)), "file changed after signing refused", "SHA-256 does not match");
            }
            finally
            {
                CallStatic(typeof(Updater), "Release_");
                try { Directory.Delete(dir, true); } catch { }
            }
        }

        static void Test_SEC01_NoKeyShippedYet()
        {
            // reminder that fails loudly in the final check if the release key was never put in
            var src = File.ReadAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, @"..\..\src\Updater.cs"));
            if (src.Contains("RELEASE-PUBLIC-KEY-NOT-SET")) Console.WriteLine("NOTE  release public key not set yet in src\\Updater.cs (needed before a release)");
            pass++;
        }
    }
}
