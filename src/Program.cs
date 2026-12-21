using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace GlucoPC
{
    static class Program
    {
        public static bool Restart;
        /// <summary>Arguments for the restarted copy, e.g. "/pagina:6" to reopen the window on that page.</summary>
        public static string RestartArgs = "";
        /// <summary>Program to start after exiting (the installed copy after "Install"); overrides Restart.</summary>
        public static string RestartPath;
        public static EventWaitHandle ShowSignal;
        /// <summary>Set by "GlucoWin.exe /uninstall" to make the running copy exit normally.</summary>
        public static EventWaitHandle ExitSignal;
        public const string ExitSignalName = "GlucoPC-exit";

        const uint LOAD_LIBRARY_SEARCH_SYSTEM32 = 0x800;
        [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
        static extern bool SetDefaultDllDirectories(uint flags);

        /// <summary>Version of this program (from src/AssemblyInfo.cs), e.g. "2.5.4".</summary>
        public static string Version { get { return typeof(Program).Assembly.GetName().Version.ToString(3); } }

        [STAThread]
        static void Main(string[] args)
        {
            // before anything else: DLLs that Windows loads for GlucoWin come from System32 only, never from the folder the
            // program was started from (e.g. Downloads, where a planted DLL could wait) (F10)
            try { SetDefaultDllDirectories(LOAD_LIBRARY_SEARCH_SYSTEM32); } catch { }
            Func<string, bool> has = a => args.Any(x => x.Equals(a, StringComparison.OrdinalIgnoreCase));
            try { Native.SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            if (has("/uninstall"))
            {
                try { Installer.RunUninstall(); }
                catch (Exception ex) { Log.E("Uninstall: " + ex); MessageBox.Show(ex.Message, "GlucoWin", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                return;
            }
            bool minimized = has("/min");
            // a copy that is not the installed one: update the installed copy, or hand over to it
            if (!minimized)
            {
                try { if (Installer.HandOver(has("/autoupdate"))) return; } // /autoupdate: downloaded by the updater, the user already said yes
                catch (Exception ex) { Log.E("Update check: " + ex); }
            }
            bool created;
            using (var mutex = new Mutex(true, "GlucoPC-single-instance", out created))
            {
                ShowSignal = new EventWaitHandle(false, EventResetMode.AutoReset, "GlucoPC-show-window");
                if (!created)
                {
                    // already running: bring the existing window to the front (unless started by Windows), then exit quietly
                    if (!minimized) ShowSignal.Set();
                    return;
                }
                ExitSignal = new EventWaitHandle(false, EventResetMode.AutoReset, ExitSignalName);
                // GlucoPC and GlucoWin share this lock, so no other copy is using the data folder now
                Paths.MoveOldFolder();
                // the lock above covers this Windows session only: the same account signed in elsewhere (e.g. remote desktop)
                // must not run a second copy on the same files (A10, F08)
                FileStream dataLock;
                if (!Paths.LockData(5000, out dataLock))
                {
                    Log.I("Otra copia de GlucoWin usa la carpeta de datos (otra sesión de Windows de esta cuenta)");
                    if (!minimized)
                    {
                        I18n.Init("");
                        MessageBox.Show(I18n.T("GlucoWin ya está abierto en otra sesión de Windows de esta cuenta (por ejemplo, por escritorio remoto). Ciérralo allí primero."),
                            "GlucoWin", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                    return;
                }
                using (dataLock)
                try
                {
                    Log.I("GlucoWin iniciado" + (minimized ? " (inicio con Windows)" : ""));
                    if (Paths.DirIsLink) Log.I("La carpeta de datos es un enlace (junction o enlace simbólico); los archivos dentro nunca se siguen como enlaces");
                    Application.ThreadException += (s, e) => Log.E("UI: " + e.Exception);
                    AppDomain.CurrentDomain.UnhandledException += (s, e) => Log.E("Fatal: " + e.ExceptionObject);
                    using (var g = Graphics.FromHwnd(IntPtr.Zero)) OverlayForm.Dpi = g.DpiX / 96f;

                    var settings = AppSettings.Load();
                    Log.Secrets = settings.SecretValues; // never write the user's own secrets or names to the log
                    I18n.Init(settings.UiLanguage);
                    Theme.Apply(settings);
                    // the Terms come first: nothing that signs in, reads glucose, alarms or connects starts before they are accepted
                    if (!TermsGate.Run(settings, minimized)) return;
                    // installed now: the installed copy starts below, after the lock is closed
                    if (minimized || !OfferInstall(settings))
                    {
                        Theme.Apply(settings);
                        MainForm.OpenAdjust = has("/ajuste");
                        Application.Run(new MainForm(settings, minimized));
                    }
                }
                catch (Exception ex)
                {
                    Log.E("Fatal en el inicio: " + ex);
                    MessageBox.Show(I18n.T("GlucoWin no pudo iniciarse:") + "\n" + ex.Message, "GlucoWin", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
            // only now, with the single-instance lock closed, can another copy start normally
            Process p = null;
            if (RestartPath != null) p = Process.Start(RestartPath, "/pagina:0"); // just installed: open the window on the Dashboard
            else if (Restart) p = Process.Start(Application.ExecutablePath, RestartArgs);
            if (p != null)
            {
                // this copy was in front when the user asked for the restart: let the new one take the front, or Windows only flashes it on the taskbar
                try { Native.AllowSetForegroundWindow(p.Id); } catch { }
            }
        }

        /// <summary>First run of a copy that is not installed: offer to install it (asked only once).
        /// Returns true if it was installed and the installed copy should start instead.</summary>
        static bool OfferInstall(AppSettings s)
        {
            if (s.InstallOffered || Installer.RunningInstalled) return false;
            s.InstallOffered = true;
            s.Save();
            if (MessageBox.Show(I18n.T("¿Instalar GlucoWin en este PC?\n\nSe copiará a tu carpeta de programas, con accesos directos en el menú Inicio y en el escritorio, y se iniciará con Windows. No necesita permisos de administrador.\n\nTambién puedes hacerlo más tarde desde la configuración de GlucoWin."),
                "GlucoWin", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return false;
            try { RestartPath = Installer.Install(s); return true; }
            catch (Exception ex)
            {
                Log.E("Install: " + ex);
                MessageBox.Show(I18n.T("No se pudo instalar: ") + ex.Message, "GlucoWin", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }
        }
    }
}
