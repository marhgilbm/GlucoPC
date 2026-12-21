using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace GlucoPC
{
    /// <summary>Checks this fork's GitHub releases for a newer GlucoWin (once a day, or on request). An update is installed
    /// automatically only when the release carries a manifest signed with the maintainer's release key (kept on the
    /// maintainer's PC, never on GitHub) that names this repository, the release tag, the version, the file size and its
    /// SHA-256. A newer release without a valid signature is only announced, with a link to the download page.</summary>
    static class Updater
    {
        public const string Repo = "marhgilbm/GlucoWin";
        const string ExeName = "GlucoWin.exe", ManifestName = "GlucoWin.exe.manifest", SigName = "GlucoWin.exe.manifest.sig";
        const string ManifestHeader = "GlucoWin-update-manifest-v1";
        const long MaxExe = 50L * 1024 * 1024, MaxSmall = 16 * 1024;

        /// <summary>Public keys trusted to sign releases (RSA, modulus in Base64, exponent 65537; signatures RSA-PSS with
        /// SHA-256). More than one allows rotating to a new key: sign with the new key once both are in a release.</summary>
        internal static string[] TrustedKeys =
        {
            "43XNw2uLBFuH7bSNJbbVqK+PDKJsAy1zOwdSKAGACIXWv8PszLeBuF7/zUMkAZeIDPyqZW+RGzWWumUbsxkjTv+zZyERCTDanpc3xDf6sZ0w5PJ1jyzDn3nUDm/Ny1YlOZJYDemT6bb+5QxouM0EGjoZZpjefzfIbillIoQrTSqQqPtFtHUxQPytOAQYs1C73HYVWxky5c8nDhJZY7CmammGmK0OsVfVzuPxXrmPfKaZNRb6R//UoFcTChBj6EvkBVDfFo2gHs0/yWaSBcp6y0cOStkndhyERWITVy/jTbhwGC52NcxchBwKivqYv8ZA8tSLwN7jFC/48+3X1Am8fLusuw+N4Hhq8VB4p9brdH2jLD3ov4pVZwSpV+rqtb+hbYn3Pp2TRyM2FSY5in91IAYL/fuFckzdsCVEwCsy/Qrl6FKtxEyDe6lXtoAE0hLJNv4Mx6TNUJVL9ynviRvi+xj4dbzEtz0/1vSKlwALtPrLRwy994kj69EN4vGmmEw5", // release key created 2026-12-21 (RSA 3072)
        };

        /// <summary>Servers a release download may come from or be redirected to (https only).</summary>
        static readonly string[] DownloadHosts = { "github.com", "objects.githubusercontent.com", "release-assets.githubusercontent.com" };

        static int busy; // 1 while a check, its question or a download runs (one at a time)
        static bool downloading; // UI thread only
        static FileStream heldUpdate; // the verified update stays open (no writing or deleting) until it has started

        internal class Release { public Version Version; public string Tag, ExeUrl, ManifestUrl, SigUrl; }
        internal class Manifest { public string Repo, Tag, File, Sha256; public Version Version; public long Size; }

        /// <summary>At most once a day (first start of the day), only for the installed copy and if the setting is on.</summary>
        public static void CheckDaily(Form owner, AppSettings s)
        {
            CleanUp();
            if (!s.AutoUpdateCheck || !Installer.RunningInstalled) return;
            string today = DateTime.Now.ToString("yyyy-MM-dd");
            if (s.LastUpdateCheck == today) return;
            s.LastUpdateCheck = today;
            s.Save();
            Check(owner, false);
        }

        /// <summary>Looks for a newer release in the background; manual = also report "up to date" and errors.</summary>
        public static void Check(Form owner, bool manual)
        {
            if (Interlocked.CompareExchange(ref busy, 1, 0) != 0) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                Release rel = null; string err = null;
                try { rel = Latest(); }
                catch (Exception ex) { err = ex.Message; Log.E("Actualización: " + ex.Message); }
                // busy stays set while the question is open, so a second check never shows a second prompt (F11)
                try { owner.BeginInvoke(new Action(() => { try { Offer(owner, rel, err, manual); } finally { if (!downloading) busy = 0; } })); }
                catch { busy = 0; }
            });
        }

        // ---------- release lookup ----------

        static readonly Regex TagRx = new Regex("^v(\\d{1,4})\\.(\\d{1,4})\\.(\\d{1,4})$");

        /// <summary>Version from a release tag such as "v2.8.3"; null for anything else.</summary>
        internal static Version TagVersion(string tag)
        {
            var m = TagRx.Match(tag ?? "");
            return m.Success ? new Version(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), int.Parse(m.Groups[3].Value)) : null;
        }

        /// <summary>The only address an asset of this release may have: this repository's release download URL.</summary>
        internal static string AssetUrl(string tag, string name) { return "https://github.com/" + Repo + "/releases/download/" + tag + "/" + name; }

        static Release Latest()
        {
            var h = new Dictionary<string, string> { { "Accept", "application/vnd.github+json" }, { "User-Agent", "GlucoWin/" + Program.Version } };
            var r = Http.Request("GET", "https://api.github.com/repos/" + Repo + "/releases/latest", h, null, null, false);
            if (!r.Ok) throw new Exception(r.Error != "" ? r.Error : "HTTP " + r.Code);
            return ParseRelease(r.Body);
        }

        /// <summary>Reads GitHub's release JSON; asset links are only accepted at their exact expected address.</summary>
        internal static Release ParseRelease(string json)
        {
            var d = Json.Parse(json) as Dictionary<string, object>;
            if (d == null || !d.ContainsKey("tag_name")) throw new Exception("GitHub: invalid response");
            var rel = new Release { Tag = Convert.ToString(d["tag_name"]) };
            rel.Version = TagVersion(rel.Tag);
            if (rel.Version == null) throw new Exception("GitHub: invalid version " + rel.Tag);
            var assets = d.ContainsKey("assets") ? d["assets"] as IEnumerable : null;
            if (assets != null)
                foreach (var o in assets)
                {
                    var a = o as Dictionary<string, object>;
                    if (a == null || !a.ContainsKey("name") || !a.ContainsKey("browser_download_url")) continue;
                    string name = Convert.ToString(a["name"]), url = Convert.ToString(a["browser_download_url"]);
                    if (url != AssetUrl(rel.Tag, name)) continue; // anything pointing elsewhere is ignored
                    if (name == ExeName) rel.ExeUrl = url;
                    else if (name == ManifestName) rel.ManifestUrl = url;
                    else if (name == SigName) rel.SigUrl = url;
                }
            return rel;
        }

        static Version Mine()
        {
            var v = typeof(Program).Assembly.GetName().Version;
            return new Version(v.Major, v.Minor, Math.Max(0, v.Build));
        }

        static void Offer(Form owner, Release rel, string err, bool manual)
        {
            if (rel == null)
            {
                if (manual) Show(owner, I18n.T("No se pudo buscar actualizaciones: ") + err, MessageBoxIcon.Warning);
                return;
            }
            if (rel.Version <= Mine() || rel.ExeUrl == null)
            {
                Log.I("Actualización: " + Program.Version + " está al día (última " + rel.Tag + ")");
                if (manual) Show(owner, I18n.T("Ya tienes la última versión ({0}).", Program.Version), MessageBoxIcon.Information);
                return;
            }
            Log.I("Actualización disponible: " + rel.Tag);
            if (rel.ManifestUrl == null || rel.SigUrl == null)
            {
                // newer but not signed: never installed automatically
                Log.I("Actualización " + rel.Tag + " sin firma: solo se avisa");
                if (Ask(owner, I18n.T("GlucoWin {0} está disponible, pero esta versión no está firmada, así que no se instalará automáticamente.\n\n¿Abrir la página de descarga para actualizar a mano?", Beta.VersionLabel(rel.Version.ToString(3)))) == DialogResult.Yes)
                    OpenReleasePage(rel.Tag);
                return;
            }
            if (Ask(owner, I18n.T("GlucoWin {0} está disponible (tienes la {1}).\n\n¿Descargarla e instalarla ahora? GlucoWin se cerrará y volverá a abrirse con la versión nueva. Tu configuración y tu historial se conservan.", Beta.VersionLabel(rel.Version.ToString(3)), Program.Version)) != DialogResult.Yes)
            {
                Log.I("Actualización a " + rel.Tag + " rechazada");
                return;
            }
            downloading = true; // busy is already set by Check
            ThreadPool.QueueUserWorkItem(delegate
            {
                string file = null, error = null;
                try { file = Download(rel); }
                catch (Exception ex) { error = ex.Message; Log.E("Descarga de la actualización: " + ex.Message); }
                try
                {
                    owner.BeginInvoke(new Action(() =>
                    {
                        busy = 0; downloading = false;
                        if (file == null) { Show(owner, I18n.T("No se pudo descargar la actualización: ") + error, MessageBoxIcon.Warning); return; }
                        Log.I("Actualización descargada y verificada (firma, tamaño, SHA-256, versión): " + rel.Tag + "; se instala");
                        try
                        {
                            var p = Process.Start(file, "/autoupdate");
                            try { if (p != null) Native.AllowSetForegroundWindow(p.Id); } catch { }
                        }
                        finally { Release_(); }
                    }));
                }
                catch { busy = 0; downloading = false; Release_(); }
            });
        }

        static void OpenReleasePage(string tag)
        {
            if (TagVersion(tag) == null) return;
            try { Process.Start("https://github.com/" + Repo + "/releases/tag/" + tag); } catch { }
        }

        // ---------- download and verification ----------

        /// <summary>Downloads and checks the update: the manifest's signature, then the file's size, SHA-256 and version.
        /// Returns the verified file, held open against changes until it has been started.</summary>
        static string Download(Release rel)
        {
            var mf = VerifyManifest(Fetch(rel.ManifestUrl, MaxSmall), Convert.FromBase64String(Encoding.ASCII.GetString(Fetch(rel.SigUrl, MaxSmall)).Trim()), rel.Tag);

            // a new folder with a random name for this attempt only
            string dir = Path.Combine(Path.GetTempPath(), "GlucoWin-update-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, ExeName);
            try
            {
                using (var dst = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    FetchTo(rel.ExeUrl, Math.Min(mf.Size, MaxExe), dst);
                VerifyFile(file, mf);
                return file;
            }
            catch
            {
                Release_();
                TryDelete(file); TryDeleteDir(dir);
                throw;
            }
        }

        /// <summary>Checks a downloaded file against a verified manifest and keeps it open (others may read, not change or
        /// delete it) so it cannot be swapped between the check and the start.</summary>
        internal static void VerifyFile(string file, Manifest mf)
        {
            var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
            try
            {
                if (fs.Length != mf.Size) throw new Exception("update size does not match the signed manifest");
                string actual;
                using (var h = SHA256.Create()) actual = string.Concat(h.ComputeHash(fs).Select(b => b.ToString("x2")));
                if (actual != mf.Sha256) throw new Exception("update SHA-256 does not match the signed manifest");
                Version fv;
                if (!Version.TryParse(FileVersionInfo.GetVersionInfo(file).ProductVersion ?? "", out fv)
                    || new Version(fv.Major, fv.Minor, Math.Max(0, fv.Build)) != mf.Version)
                    throw new Exception("update version does not match the signed manifest");
                Release_();
                heldUpdate = fs;
            }
            catch { fs.Dispose(); throw; }
        }

        static void Release_() { var h = heldUpdate; heldUpdate = null; if (h != null) try { h.Dispose(); } catch { } }

        /// <summary>Checks the signature (with any trusted key) over the exact manifest bytes, then its contents:
        /// this repository, this release tag, a version equal to the tag's, GlucoWin.exe, a plausible size and a SHA-256.</summary>
        internal static Manifest VerifyManifest(byte[] manifest, byte[] signature, string tag)
        {
            if (manifest == null || signature == null || manifest.Length == 0 || signature.Length == 0) throw new Exception("update signature missing");
            bool ok = false;
            foreach (var k in TrustedKeys)
            {
                byte[] mod;
                try { mod = Convert.FromBase64String(k); } catch { continue; }
                if (mod.Length < 256) continue; // at least RSA-2048
                using (var rsa = new RSACng())
                {
                    rsa.ImportParameters(new RSAParameters { Modulus = mod, Exponent = new byte[] { 1, 0, 1 } });
                    if (rsa.VerifyData(manifest, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pss)) { ok = true; break; }
                }
            }
            if (!ok) throw new Exception("update signature is not valid");

            string text;
            try { text = new UTF8Encoding(false, true).GetString(manifest); } catch { throw new Exception("update manifest is not valid"); }
            var lines = text.Split('\n');
            if (lines.Length < 1 || lines[0] != ManifestHeader) throw new Exception("update manifest is not valid");
            var f = new Dictionary<string, string>();
            foreach (var l in lines.Skip(1))
            {
                if (l == "") continue;
                int i = l.IndexOf(": ", StringComparison.Ordinal);
                if (i <= 0) throw new Exception("update manifest is not valid");
                string key = l.Substring(0, i), val = l.Substring(i + 2);
                if (f.ContainsKey(key)) throw new Exception("update manifest is not valid");
                f[key] = val;
            }
            var need = new[] { "repo", "tag", "version", "file", "size", "sha256" };
            if (f.Count != need.Length || need.Any(k => !f.ContainsKey(k))) throw new Exception("update manifest is not valid");
            var mf = new Manifest { Repo = f["repo"], Tag = f["tag"], File = f["file"], Sha256 = f["sha256"] };
            mf.Version = TagVersion("v" + f["version"]);
            long size;
            if (mf.Repo != Repo || mf.Tag != tag || mf.File != ExeName) throw new Exception("update manifest is for another release");
            if (mf.Version == null || mf.Version != TagVersion(tag)) throw new Exception("update manifest version does not match the release");
            if (!long.TryParse(f["size"], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out size) || size < 100 * 1024 || size > MaxExe)
                throw new Exception("update manifest is not valid");
            mf.Size = size;
            if (!Regex.IsMatch(mf.Sha256, "^[0-9a-f]{64}$")) throw new Exception("update manifest is not valid");
            return mf;
        }

        /// <summary>Downloads may only use https to GitHub's own servers.</summary>
        internal static bool DownloadAllowed(Uri u)
        {
            return u != null && u.IsAbsoluteUri && u.Scheme == Uri.UriSchemeHttps && u.UserInfo == "" && u.IsDefaultPort
                && DownloadHosts.Contains(u.IdnHost.ToLowerInvariant());
        }

        static byte[] Fetch(string url, long max)
        {
            using (var ms = new MemoryStream()) { FetchTo(url, max, ms); return ms.ToArray(); }
        }

        /// <summary>Downloads a release asset: https only, redirects (at most 5) only to GitHub's download servers, no
        /// credentials sent, at most max bytes.</summary>
        internal static int FetchLimitMs = 10 * 60000;

        static void FetchTo(string url, long max, Stream dst)
        {
            var cur = new Uri(url);
            var clock = System.Diagnostics.Stopwatch.StartNew(); // the whole download has a limit, however slow (C07)
            for (int hop = 0; hop <= 5; hop++)
            {
                if (!DownloadAllowed(cur)) throw new Exception("update download from an unexpected server was blocked");
                Net.Count();
                var req = (HttpWebRequest)WebRequest.Create(cur);
                req.AllowAutoRedirect = false;
                req.UserAgent = "GlucoWin/" + Program.Version;
                req.Timeout = 60000;
                req.ReadWriteTimeout = 60000;
                using (var resp = (HttpWebResponse)req.GetResponse())
                {
                    int code = (int)resp.StatusCode;
                    if (code >= 300 && code < 400)
                    {
                        string loc = resp.Headers[HttpResponseHeader.Location];
                        Uri next;
                        if (string.IsNullOrEmpty(loc) || !Uri.TryCreate(cur, loc, out next)) throw new Exception("update download: bad redirect");
                        cur = next;
                        continue;
                    }
                    if (code != 200) throw new Exception("update download: HTTP " + code);
                    using (var src = resp.GetResponseStream())
                    {
                        var buf = new byte[81920];
                        long total = 0; int n;
                        while ((n = src.Read(buf, 0, buf.Length)) > 0)
                        {
                            total += n;
                            if (total > max) throw new Exception("update file too large");
                            if (clock.ElapsedMilliseconds > FetchLimitMs) throw new Exception("update download took too long");
                            dst.Write(buf, 0, n);
                        }
                    }
                    return;
                }
            }
            throw new Exception("update download: too many redirects");
        }

        // ---------- clean-up of earlier attempts ----------

        /// <summary>Removes what earlier update attempts left in the temp folder: only GlucoWin.exe / GlucoPC.exe inside
        /// folders named like ours, never following links, never deleting anything else.</summary>
        static void CleanUp()
        {
            try
            {
                string tmp = Path.GetTempPath();
                var dirs = Directory.GetDirectories(tmp, "GlucoWin-update*").Concat(Directory.GetDirectories(tmp, "GlucoPC-update*"));
                foreach (var d in dirs)
                {
                    var di = new DirectoryInfo(d);
                    if ((di.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                    foreach (var name in new[] { "GlucoWin.exe", "GlucoPC.exe" })
                    {
                        var fi = new FileInfo(Path.Combine(d, name));
                        if (fi.Exists && (fi.Attributes & FileAttributes.ReparsePoint) == 0) TryDelete(fi.FullName);
                    }
                    TryDeleteDir(d);
                }
            }
            catch { }
        }

        static void TryDelete(string f) { try { if (File.Exists(f)) File.Delete(f); } catch { } }
        static void TryDeleteDir(string d) { try { if (Directory.Exists(d) && !Directory.EnumerateFileSystemEntries(d).Any()) Directory.Delete(d, false); } catch { } }

        // message boxes stay on top even when only the overlay is showing
        static DialogResult Ask(Form owner, string text)
        {
            using (var top = new Form { TopMost = true, ShowInTaskbar = false, StartPosition = FormStartPosition.CenterScreen, Size = new System.Drawing.Size(1, 1), Opacity = 0 })
            {
                top.Show();
                return MessageBox.Show(owner.Visible ? (IWin32Window)owner : top, text, "GlucoWin", MessageBoxButtons.YesNo, MessageBoxIcon.Information);
            }
        }

        internal static void Show(Form owner, string text, MessageBoxIcon icon)
        {
            using (var top = new Form { TopMost = true, ShowInTaskbar = false, StartPosition = FormStartPosition.CenterScreen, Size = new System.Drawing.Size(1, 1), Opacity = 0 })
            {
                top.Show();
                MessageBox.Show(owner.Visible ? (IWin32Window)owner : top, text, "GlucoWin", MessageBoxButtons.OK, icon);
            }
        }
    }
}
