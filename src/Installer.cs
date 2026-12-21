using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace GlucoPC
{
    /// <summary>Per-user install done by GlucoWin.exe itself (no scripts, no administrator rights):
    /// copy to %LOCALAPPDATA%\Programs\GlucoWin, Start menu and desktop shortcuts, start with Windows,
    /// and an entry in Windows' installed apps list whose "Uninstall" runs "GlucoWin.exe /uninstall".</summary>
    static class Installer
    {
        const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\GlucoWin";
        /// <summary>Files left in the install folder by the old script installer.</summary>
        static readonly string[] LegacyFiles = { "instalar.ps1", "Desinstalar.bat", "LEEME.md" };

        public static string Dir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "GlucoWin"); } }
        public static string Exe { get { return Path.Combine(Dir, "GlucoWin.exe"); } }
        static string MenuLink { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "GlucoWin.lnk"); } }
        static string DesktopLink { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "GlucoWin.lnk"); } }

        // the install of GlucoPC 2.7.0 and older, before the rename: replaced by GlucoWin's and then removed
        const string OldUninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\GlucoPC";
        static string OldDir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "GlucoPC"); } }
        static string OldExe { get { return Path.Combine(OldDir, "GlucoPC.exe"); } }
        static string OldMenuLink { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "GlucoPC.lnk"); } }
        static string OldDesktopLink { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "GlucoPC.lnk"); } }

        /// <summary>The installed copy: GlucoWin's, else GlucoPC's from before the rename, else null.</summary>
        static string InstalledExe { get { return File.Exists(Exe) ? Exe : File.Exists(OldExe) ? OldExe : null; } }

        /// <summary>This copy is the installed one.</summary>
        public static bool RunningInstalled
        {
            get
            {
                try { return string.Equals(Path.GetFullPath(Application.ExecutablePath), Path.GetFullPath(Exe), StringComparison.OrdinalIgnoreCase); }
                catch { return false; }
            }
        }

        /// <summary>Copies this program to the install folder and registers it. Returns the installed exe.
        /// update = replacing an installed version: keeps the user's start-up choice and only refreshes existing shortcuts.</summary>
        public static string Install(AppSettings s, bool update = false)
        {
            Directory.CreateDirectory(Dir);
            if (!RunningInstalled) Stage(Application.ExecutablePath, Exe);
            Register(!update);
            RemoveOldInstall();
            if (!update) s.StartWithWindows = true;
            s.InstallOffered = true;
            s.Save();
            if (s.StartWithWindows) Autostart.Set(true, Exe);
            Log.I((update ? "Actualizado a " + Program.Version + " en " : "Instalado en ") + Dir);
            return Exe;
        }

        /// <summary>Puts a copy of src at dest in steps (F04): written next to it under a new name, checked byte for byte
        /// (SHA-256), then swapped in at once. If anything fails, the installed program is the one that was there before,
        /// never a half-written file.</summary>
        internal static void Stage(string src, string dest)
        {
            string tmp = dest + ".new-" + Guid.NewGuid().ToString("N").Substring(0, 8);
            string old = dest + ".old";
            try
            {
                using (var i = new FileStream(src, FileMode.Open, FileAccess.Read, FileShare.Read))
                using (var o = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    i.CopyTo(o);
                    o.Flush(true);
                }
                if (Sha256(tmp) != Sha256(src)) throw new IOException(I18n.T("La copia del programa no coincide con el original."));
                if (File.Exists(dest))
                {
                    if (File.Exists(old)) File.Delete(old);
                    File.Replace(tmp, dest, old, true);
                    try { File.Delete(old); } catch { } // still in use (e.g. by a copy that is closing): removed next time
                }
                else File.Move(tmp, dest);
            }
            finally { try { if (File.Exists(tmp)) File.Delete(tmp); } catch { } }
        }

        static string Sha256(string f)
        {
            using (var h = System.Security.Cryptography.SHA256.Create())
            using (var s = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.Read))
                return BitConverter.ToString(h.ComputeHash(s));
        }

        /// <summary>"/autoupdate" (install without asking) is only taken from a copy the updater itself downloaded, verified
        /// and started from its own temporary folder (F05). Started any other way, the user is asked as usual.</summary>
        internal static bool IsUpdaterCopy(string exePath)
        {
            try
            {
                string dir = Path.GetDirectoryName(Path.GetFullPath(exePath));
                string tmp = Path.GetFullPath(Path.GetTempPath()).TrimEnd('\\');
                return string.Equals(Path.GetFileName(exePath), "GlucoWin.exe", StringComparison.OrdinalIgnoreCase)
                    && string.Equals(Path.GetDirectoryName(dir), tmp, StringComparison.OrdinalIgnoreCase)
                    && System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(dir), @"\AGlucoWin-update-[0-9a-f]{32}\z");
            }
            catch { return false; }
        }

        /// <summary>Programs moved to the temp folder by an earlier uninstall (F06): removed after a day.</summary>
        internal static void CleanUninstalled()
        {
            try
            {
                foreach (var f in Directory.GetFiles(Path.GetTempPath(), "GlucoWin-uninstalled-*.exe"))
                {
                    var fi = new FileInfo(f);
                    if (!System.Text.RegularExpressions.Regex.IsMatch(fi.Name, @"\AGlucoWin-uninstalled-[0-9a-f]{8}\.exe\z")) continue;
                    if ((fi.Attributes & FileAttributes.ReparsePoint) != 0 || fi.LastWriteTimeUtc > DateTime.UtcNow.AddDays(-1)) continue;
                    try { fi.Delete(); } catch { }
                }
                string old = Exe + ".old";
                if (File.Exists(old)) try { File.Delete(old); } catch { }
            }
            catch { }
        }

        /// <summary>Version of the installed copy (0.0.0.0 for versions before 2.5.1, which had no version information).</summary>
        static Version InstalledVersion(string exe)
        {
            try
            {
                var fv = FileVersionInfo.GetVersionInfo(exe);
                return new Version(fv.FileMajorPart, fv.FileMinorPart, fv.FileBuildPart, fv.FilePrivatePart);
            }
            catch { return new Version(0, 0, 0, 0); }
        }

        /// <summary>Runs before anything else when this copy is not the installed one and a copy is installed.
        /// Newer than the installed copy: asks, closes the running copy, updates the installed copy and starts it.
        /// Same or older: opens the installed copy instead (it shows its window if already running).
        /// Returns true when this process should exit.</summary>
        /// <summary>Starts the installed copy with its window open on the Dashboard (even if it normally starts as overlay only)
        /// and lets it come to the front.</summary>
        static void StartInstalled(string exe = null)
        {
            var p = Process.Start(exe ?? Exe, "/pagina:0");
            try { if (p != null) Native.AllowSetForegroundWindow(p.Id); } catch { }
        }

        public static bool HandOver(bool auto)
        {
            if (auto && !IsUpdaterCopy(Application.ExecutablePath)) { Log.I("/autoupdate ignorado: no es una copia del actualizador"); auto = false; }
            string installed = InstalledExe; // GlucoPC's install counts too: it is updated to GlucoWin
            if (RunningInstalled || installed == null) return false;
            var mine = typeof(Program).Assembly.GetName().Version;
            var inst = InstalledVersion(installed);
            if (mine <= inst)
            {
                Log.I("Versión instalada " + inst.ToString(3) + " >= " + Program.Version + ": se abre la instalada");
                StartInstalled(installed);
                return true;
            }

            var s = AppSettings.Load();
            I18n.Init(s.UiLanguage);
            string from = inst.Major == 0 ? I18n.T("2.5 o anterior") : inst.ToString(3);
            if (!auto && MessageBox.Show(I18n.T("Hay una versión nueva de GlucoWin.\n\nInstalada: {0}\nNueva: {1}\n\n¿Actualizar ahora? GlucoWin se cerrará y volverá a abrirse. Tu configuración y tu historial se conservan.", from, Program.Version),
                "GlucoWin", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            {
                Log.I("Actualización a " + Program.Version + " rechazada");
                return false;
            }
            if (!CloseRunning())
            {
                MessageBox.Show(I18n.T("GlucoWin sigue abierto y no se pudo cerrar.\n\nCiérralo (clic derecho en su icono junto al reloj > Salir) y vuelve a abrir este archivo para actualizar."),
                    "GlucoWin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return true;
            }
            try
            {
                Install(AppSettings.Load(), true); // reloaded: the running copy saved its settings when it closed
                StartInstalled();
            }
            catch (Exception ex)
            {
                Log.E("Update: " + ex);
                MessageBox.Show(I18n.T("No se pudo instalar: ") + ex.Message, "GlucoWin", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            return true;
        }

        /// <summary>Shortcuts and the installed apps entry; removes files of the old script installer.
        /// createShortcuts = false: only refresh shortcuts that exist (a deleted one stays deleted).</summary>
        static void Register(bool createShortcuts)
        {
            foreach (var l in new[] { MenuLink, DesktopLink })
            {
                if (!createShortcuts && !File.Exists(l)) continue;
                try { Shortcut.Create(l, Exe, "", "GlucoWin"); }
                catch (Exception ex) { Log.E("Shortcut " + l + ": " + ex.Message); }
            }
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(UninstallKey))
                {
                    k.SetValue("DisplayName", "GlucoWin");
                    k.SetValue("DisplayVersion", Program.Version);
                    k.SetValue("Publisher", "GlucoWin contributors");
                    k.SetValue("DisplayIcon", Exe + ",0");
                    k.SetValue("InstallLocation", Dir);
                    k.SetValue("UninstallString", "\"" + Exe + "\" /uninstall");
                    k.SetValue("URLInfoAbout", "https://github.com/marhgilbm/GlucoWin");
                    k.SetValue("NoModify", 1, RegistryValueKind.DWord);
                    k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                    k.SetValue("EstimatedSize", (int)(new FileInfo(Exe).Length / 1024), RegistryValueKind.DWord);
                }
            }
            catch (Exception ex) { Log.E("Uninstall entry: " + ex.Message); }
            DeleteLegacyFiles();
        }

        /// <summary>At start-up of the installed copy: adds what the old script installer did not create
        /// (installed apps entry) and keeps the shown version up to date.</summary>
        public static void Repair()
        {
            if (!RunningInstalled) return;
            CleanUninstalled();
            RemoveOldInstall(); // in case the update from GlucoPC could not finish it
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(UninstallKey, false))
                    if (k != null && (k.GetValue("DisplayVersion") as string) == Program.Version) return;
                Register(false);
            }
            catch (Exception ex) { Log.E("Install repair: " + ex.Message); }
        }

        static void DeleteLegacyFiles(string dir = null)
        {
            foreach (var f in LegacyFiles)
            {
                try { string p = Path.Combine(dir ?? Dir, f); if (File.Exists(p)) File.Delete(p); } catch { }
            }
        }

        /// <summary>After GlucoWin is installed: removes GlucoPC's install from before the rename. Its shortcuts are replaced
        /// by GlucoWin ones (only those the user kept), its start-up entry by GlucoWin's, and its installed-apps entry,
        /// program and folder are deleted. Settings and history are moved separately (Paths.MoveOldFolder).
        /// Does nothing when there is no old install; safe to repeat if something was locked the first time.</summary>
        static void RemoveOldInstall()
        {
            if (!File.Exists(Exe)) return;
            bool found = false;
            foreach (var pair in new[] { new[] { OldMenuLink, MenuLink }, new[] { OldDesktopLink, DesktopLink } })
            {
                if (!File.Exists(pair[0])) continue;
                found = true;
                try
                {
                    if (!File.Exists(pair[1])) Shortcut.Create(pair[1], Exe, "", "GlucoWin");
                    File.Delete(pair[0]);
                }
                catch (Exception ex) { Log.E("Replace shortcut " + pair[0] + ": " + ex.Message); }
            }
            if (Autostart.HasOld())
            {
                found = true;
                Autostart.Set(true, Exe); // it started with Windows before: GlucoWin does too
            }
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(OldUninstallKey, false))
                    if (k != null) found = true;
                Registry.CurrentUser.DeleteSubKeyTree(OldUninstallKey, false);
            }
            catch (Exception ex) { Log.E("Remove GlucoPC uninstall entry: " + ex.Message); }
            try
            {
                if (File.Exists(OldExe)) { found = true; File.Delete(OldExe); }
                DeleteLegacyFiles(OldDir);
                if (Directory.Exists(OldDir) && Directory.GetFileSystemEntries(OldDir).Length == 0) Directory.Delete(OldDir);
            }
            catch (Exception ex) { Log.E("Remove GlucoPC program: " + ex.Message); }
            if (found) Log.I("Instalación de GlucoPC sustituida por GlucoWin");
        }

        /// <summary>"GlucoWin.exe /uninstall" (from Windows' installed apps): asks, closes the running copy,
        /// removes everything except the user's settings and history.</summary>
        public static void RunUninstall()
        {
            var s = AppSettings.Load();
            I18n.Init(s.UiLanguage);
            if (MessageBox.Show(I18n.T("¿Desinstalar GlucoWin?\n\nTu configuración y tu historial se conservan en {0}.", Paths.Dir),
                "GlucoWin", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            // optional, off unless chosen (F09): the user's settings, sign-in details and glucose history on this PC
            bool purge = MessageBox.Show(I18n.T("¿Borrar también tu configuración, tus contraseñas guardadas y tu historial de glucosa de este PC?\n\nNo: se conservan, por si vuelves a instalar GlucoWin.\nSí: se borran y no se pueden recuperar."),
                "GlucoWin", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
            bool closed = CloseRunning();
            int failed = Uninstall();
            if (purge) failed += closed ? PurgeData() : 1;
            else ForgetInstall();
            // the result says what really happened (F09)
            if (failed == 0)
                MessageBox.Show(purge ? I18n.T("GlucoWin se ha desinstalado y sus datos se han borrado de este PC.") : I18n.T("GlucoWin se ha desinstalado."), "GlucoWin", MessageBoxButtons.OK, MessageBoxIcon.Information);
            else
                MessageBox.Show(I18n.T("GlucoWin se ha desinstalado, pero {0} elementos no se pudieron quitar (puede que GlucoWin siguiera abierto). Vuelve a intentarlo después de reiniciar el PC.", failed)
                    + (purge ? "\n\n" + Paths.Dir : ""), "GlucoWin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        /// <summary>Deletes GlucoWin's own files from its data folder (settings, history and its recovery copies, keys, the
        /// log, the acceptance record, pictures and sounds), and the folder itself when nothing else is left. Only names
        /// GlucoWin creates are deleted: when the data folder is shared with other files (GLUCOWIN_DATA), those stay.
        /// Never follows a link, and refuses while another copy of GlucoWin uses the folder (for example in another
        /// Windows session). Returns how many of GlucoWin's items could not be deleted.</summary>
        internal static int PurgeData()
        {
            int failed = 0;
            try
            {
                string dir = Paths.Dir;
                if (!Directory.Exists(dir)) return 0;
                if (Paths.DirIsLink) { Log.E("Datos no borrados: la carpeta de datos es un enlace"); return 1; }
                FileStream held;
                if (!Paths.LockData(0, out held)) { Log.E("Datos no borrados: otra copia de GlucoWin usa la carpeta"); return 1; }
                using (held)
                {
                    foreach (var e in new DirectoryInfo(dir).GetFileSystemInfos())
                    {
                        bool own = e is DirectoryInfo ? OwnDirs.Contains(e.Name, StringComparer.OrdinalIgnoreCase) : OwnFile.IsMatch(e.Name);
                        if (!own || e.Name.Equals("instance.lock", StringComparison.OrdinalIgnoreCase)) continue;
                        failed += DeleteItem(e);
                    }
                }
                try { File.Delete(Path.Combine(dir, "instance.lock")); } catch { failed++; }
                if (failed == 0 && Directory.GetFileSystemEntries(dir).Length == 0) try { Directory.Delete(dir, false); } catch { }
            }
            catch { failed++; }
            return failed;
        }

        /// <summary>The names of the files GlucoWin writes in its data folder (and its recovery and set-aside copies).</summary>
        static readonly System.Text.RegularExpressions.Regex OwnFile = new System.Text.RegularExpressions.Regex(
            @"\A(settings\.json(\.bak)?|history(_[A-Za-z0-9-]{1,64})?\.(csv|dat)(\.[A-Za-z0-9-]+)*|history\.key(\.[A-Za-z0-9-]+)*"
            + @"|integrity\.json(\.bak)?|legal-agreements[A-Za-z0-9._-]*|log\.txt(\.old)?|instance\.lock|~[^\\/]+\.[0-9a-f]{12}\.tmp)\z",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        static readonly string[] OwnDirs = { Media.ImageFolder, Media.SoundFolder };

        /// <summary>Deletes one item; a link is removed itself, never what it points to; a folder only with its own contents.</summary>
        static int DeleteItem(FileSystemInfo e)
        {
            try
            {
                if ((e.Attributes & FileAttributes.ReparsePoint) != 0)
                {
                    if (e is DirectoryInfo) Directory.Delete(e.FullName, false); else File.Delete(e.FullName);
                    return 0;
                }
                if (e is DirectoryInfo)
                {
                    int failed = 0;
                    foreach (var c in ((DirectoryInfo)e).GetFileSystemInfos()) failed += DeleteItem(c);
                    if (failed == 0) ((DirectoryInfo)e).Delete(false);
                    return failed;
                }
                e.Attributes = FileAttributes.Normal;
                e.Delete();
                return 0;
            }
            catch { return 1; }
        }

        /// <summary>Settings and history are kept after uninstalling, but not the install choices: a copy opened
        /// later asks again whether to install, and does not put itself back in Windows start-up.
        /// Reloaded here because the running copy saved its settings when it closed.</summary>
        static void ForgetInstall()
        {
            try
            {
                var s = AppSettings.Load();
                s.InstallOffered = false;
                s.StartWithWindows = false;
                s.Save();
            }
            catch (Exception ex) { Log.E("Reset install settings: " + ex.Message); }
        }

        /// <summary>Asks the running copy to exit normally (it saves first) and waits for it.
        /// Returns false if a copy is still running (e.g. a version before 2.5.1, which does not listen for this).</summary>
        static bool CloseRunning()
        {
            bool allClosed = true;
            try
            {
                EventWaitHandle ev;
                if (EventWaitHandle.TryOpenExisting(Program.ExitSignalName, out ev)) using (ev) ev.Set();
                var self = Process.GetCurrentProcess();
                int me = self.Id, session = self.SessionId;
                // "GlucoPC": a copy from before the rename, and this program when GlucoPC's updater downloaded it as GlucoPC.exe.
                // Only copies of this Windows session: another user's GlucoWin on the same PC is theirs (F04).
                foreach (var name in new[] { "GlucoWin", "GlucoPC" })
                    foreach (var p in Process.GetProcessesByName(name))
                        using (p)
                        {
                            try { if (p.Id != me && p.SessionId == session && !p.WaitForExit(15000)) allClosed = false; }
                            catch (Exception ex) { Log.E("Close running copy: " + ex.GetType().Name); }
                        }
            }
            catch (Exception ex) { Log.E("Close running copy: " + ex.Message); }
            return allClosed;
        }

        /// <summary>Removes the program, shortcuts, start-up entry and installed-apps entry. Returns how many could not be removed.</summary>
        static int Uninstall()
        {
            int failed = 0;
            Autostart.Set(false);
            Autostart.ForgetTaskManagerChoice(); // nothing of GlucoWin left in Task Manager's start-up list (F09)
            foreach (var l in new[] { MenuLink, DesktopLink })
            {
                try { if (File.Exists(l)) File.Delete(l); } catch (Exception ex) { failed++; Log.E("Remove shortcut: " + ex.GetType().Name); }
            }
            try { Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false); }
            catch (Exception ex) { failed++; Log.E("Remove uninstall entry: " + ex.Message); }
            DeleteLegacyFiles();
            try
            {
                if (File.Exists(Exe))
                {
                    // a running program cannot delete itself, but it can be moved: removed from the temp folder later (F06)
                    if (RunningInstalled) File.Move(Exe, Path.Combine(Path.GetTempPath(), "GlucoWin-uninstalled-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".exe"));
                    else File.Delete(Exe);
                }
                try { if (File.Exists(Exe + ".old")) File.Delete(Exe + ".old"); } catch { }
                if (Directory.Exists(Dir) && Directory.GetFileSystemEntries(Dir).Length == 0) Directory.Delete(Dir);
            }
            catch (Exception ex) { failed++; Log.E("Remove program files: " + ex.Message); }
            if (File.Exists(Exe)) failed++;
            Log.I("Desinstalado" + (failed > 0 ? " (" + failed + " elementos no se pudieron quitar)" : ""));
            return failed;
        }
    }
}
