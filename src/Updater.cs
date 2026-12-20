using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Threading;
using System.Windows.Forms;

namespace GlucoPC
{
    /// <summary>Checks this fork's GitHub releases for a newer GlucoWin (once a day, or on request), and on the user's
    /// "Yes" downloads it, verifies its SHA-256 checksum and version, and runs it with /autoupdate, which closes this
    /// copy and replaces the installed one without asking again.</summary>
    static class Updater
    {
        public const string Repo = "marhgilbm/GlucoWin";
        static readonly string TempDir = Path.Combine(Path.GetTempPath(), "GlucoWin-update");
        static bool busy;

        class Release { public Version Version; public string Tag, ExeUrl, ShaUrl; }

        /// <summary>At most once a day (first start of the day), only for the installed copy and if the setting is on.</summary>
        public static void CheckDaily(Form owner, AppSettings s)
        {
            // left over from the last update (GlucoPC-update: the update from GlucoPC, before the rename)
            foreach (var dir in new[] { TempDir, Path.Combine(Path.GetTempPath(), "GlucoPC-update") })
                try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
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
            if (busy) return;
            busy = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                Release rel = null; string err = null;
                try { rel = Latest(); }
                catch (Exception ex) { err = ex.Message; Log.E("Actualización: " + ex.Message); }
                try { owner.BeginInvoke(new Action(() => { busy = false; Offer(owner, rel, err, manual); })); }
                catch { busy = false; }
            });
        }

        static Release Latest()
        {
            var h = new Dictionary<string, string> { { "Accept", "application/vnd.github+json" }, { "User-Agent", "GlucoWin/" + Program.Version } };
            var r = Http.Request("GET", "https://api.github.com/repos/" + Repo + "/releases/latest", h, null, null, false);
            if (!r.Ok) throw new Exception(r.Error != "" ? r.Error : "HTTP " + r.Code);
            var d = Json.Parse(r.Body) as Dictionary<string, object>;
            if (d == null || !d.ContainsKey("tag_name")) throw new Exception("GitHub: invalid response");
            var rel = new Release { Tag = Convert.ToString(d["tag_name"]) };
            Version v;
            if (!Version.TryParse(rel.Tag.TrimStart('v', 'V'), out v)) throw new Exception("GitHub: invalid version " + rel.Tag);
            rel.Version = v;
            var assets = d.ContainsKey("assets") ? d["assets"] as IEnumerable : null;
            if (assets != null)
                foreach (var o in assets)
                {
                    var a = o as Dictionary<string, object>;
                    if (a == null || !a.ContainsKey("name") || !a.ContainsKey("browser_download_url")) continue;
                    string name = Convert.ToString(a["name"]), url = Convert.ToString(a["browser_download_url"]);
                    if (name == "GlucoWin.exe") rel.ExeUrl = url;
                    else if (name == "GlucoWin.exe.sha256") rel.ShaUrl = url;
                }
            return rel;
        }

        static void Offer(Form owner, Release rel, string err, bool manual)
        {
            var mine = typeof(Program).Assembly.GetName().Version;
            if (rel == null)
            {
                if (manual) Show(owner, I18n.T("No se pudo buscar actualizaciones: ") + err, MessageBoxIcon.Warning);
                return;
            }
            Version cur = new Version(mine.Major, mine.Minor, Math.Max(0, mine.Build));
            Version latest = new Version(rel.Version.Major, rel.Version.Minor, Math.Max(0, rel.Version.Build));
            if (latest <= cur || rel.ExeUrl == null || rel.ShaUrl == null)
            {
                Log.I("Actualización: " + Program.Version + " está al día (última " + rel.Tag + ")");
                if (manual) Show(owner, I18n.T("Ya tienes la última versión ({0}).", Program.Version), MessageBoxIcon.Information);
                return;
            }
            Log.I("Actualización disponible: " + rel.Tag);
            if (Ask(owner, I18n.T("GlucoWin {0} está disponible (tienes la {1}).\n\n¿Descargarla e instalarla ahora? GlucoWin se cerrará y volverá a abrirse con la versión nueva. Tu configuración y tu historial se conservan.", latest.ToString(3), Program.Version)) != DialogResult.Yes)
            {
                Log.I("Actualización a " + rel.Tag + " rechazada");
                return;
            }
            busy = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                string file = null, error = null;
                try { file = Download(rel); }
                catch (Exception ex) { error = ex.Message; Log.E("Descarga de la actualización: " + ex.Message); }
                try
                {
                    owner.BeginInvoke(new Action(() =>
                    {
                        busy = false;
                        if (file == null) { Show(owner, I18n.T("No se pudo descargar la actualización: ") + error, MessageBoxIcon.Warning); return; }
                        Log.I("Actualización descargada y verificada: " + rel.Tag + "; se instala");
                        var p = Process.Start(file, "/autoupdate");
                        try { if (p != null) Native.AllowSetForegroundWindow(p.Id); } catch { }
                    }));
                }
                catch { busy = false; }
            });
        }

        /// <summary>Downloads the release's GlucoWin.exe to the temp folder and checks its SHA-256 checksum and version.</summary>
        static string Download(Release rel)
        {
            var sha = Http.Request("GET", rel.ShaUrl, new Dictionary<string, string> { { "User-Agent", "GlucoWin/" + Program.Version } }, null, null, false);
            if (!sha.Ok) throw new Exception("checksum: HTTP " + sha.Code);
            string expected = sha.Body.Trim().Split(' ', '\t', '\r', '\n')[0].ToLowerInvariant();
            if (expected.Length != 64) throw new Exception("checksum: invalid file");

            Directory.CreateDirectory(TempDir);
            string file = Path.Combine(TempDir, "GlucoWin.exe");
            var req = (HttpWebRequest)WebRequest.Create(rel.ExeUrl);
            req.UserAgent = "GlucoWin/" + Program.Version;
            req.Timeout = 60000;
            req.ReadWriteTimeout = 60000;
            using (var resp = (HttpWebResponse)req.GetResponse())
            using (var src = resp.GetResponseStream())
            using (var dst = File.Create(file))
            {
                var buf = new byte[81920];
                long total = 0; int n;
                while ((n = src.Read(buf, 0, buf.Length)) > 0)
                {
                    total += n;
                    if (total > 50L * 1024 * 1024) throw new Exception("file too large");
                    dst.Write(buf, 0, n);
                }
            }

            string actual;
            using (var s = File.OpenRead(file))
            using (var h = SHA256.Create())
                actual = string.Concat(h.ComputeHash(s).Select(b => b.ToString("x2")));
            if (actual != expected) { try { File.Delete(file); } catch { } throw new Exception("checksum mismatch"); }

            Version fv;
            if (!Version.TryParse(FileVersionInfo.GetVersionInfo(file).ProductVersion ?? "", out fv) || fv < rel.Version)
            { try { File.Delete(file); } catch { } throw new Exception("unexpected file version"); }
            return file;
        }

        // message boxes stay on top even when only the overlay is showing
        static DialogResult Ask(Form owner, string text)
        {
            using (var top = new Form { TopMost = true, ShowInTaskbar = false, StartPosition = FormStartPosition.CenterScreen, Size = new System.Drawing.Size(1, 1), Opacity = 0 })
            {
                top.Show();
                return MessageBox.Show(owner.Visible ? (IWin32Window)owner : top, text, "GlucoWin", MessageBoxButtons.YesNo, MessageBoxIcon.Information);
            }
        }

        static void Show(Form owner, string text, MessageBoxIcon icon)
        {
            using (var top = new Form { TopMost = true, ShowInTaskbar = false, StartPosition = FormStartPosition.CenterScreen, Size = new System.Drawing.Size(1, 1), Opacity = 0 })
            {
                top.Show();
                MessageBox.Show(owner.Visible ? (IWin32Window)owner : top, text, "GlucoWin", MessageBoxButtons.OK, icon);
            }
        }
    }
}
