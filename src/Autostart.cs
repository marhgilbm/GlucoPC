using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace GlucoPC
{
    /// <summary>Start with Windows: one entry in the user's Run key (shown in Task Manager > Startup apps).
    /// If the user disables it in Task Manager, that choice is respected.</summary>
    static class Autostart
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        /// <summary>Where Task Manager keeps "Disabled" for Run entries, by the same value name.</summary>
        const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
        const string Name = "GlucoWin";
        /// <summary>The Run entry's name before the rename (GlucoPC 2.7.0 and older).</summary>
        const string OldName = "GlucoPC";

        /// <summary>Shortcut that older versions put in the Startup folder (removed: the Run entry is enough).</summary>
        static string LegacyLink { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "GlucoPC.lnk"); } }

        public static bool IsEnabled()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(RunKey, false))
                    return k != null && k.GetValue(Name) != null;
            }
            catch { return false; }
        }

        /// <summary>exe = program to start (default: this one).</summary>
        public static void Set(bool on, string exe = null)
        {
            if (exe == null) exe = Application.ExecutablePath;
            MoveTaskManagerChoice();
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (on) k.SetValue(Name, "\"" + exe + "\" /min");
                    else k.DeleteValue(Name, false);
                    k.DeleteValue(OldName, false);
                }
            }
            catch (Exception ex) { Log.E("Autostart registry: " + ex.Message); }
            try { if (File.Exists(LegacyLink)) File.Delete(LegacyLink); }
            catch (Exception ex) { Log.E("Autostart old shortcut: " + ex.Message); }
        }

        /// <summary>After uninstalling: removes GlucoWin's (and GlucoPC's) entry from Task Manager's start-up choices.</summary>
        public static void ForgetTaskManagerChoice()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(ApprovedKey, true))
                    if (k != null) { k.DeleteValue(Name, false); k.DeleteValue(OldName, false); }
            }
            catch (Exception ex) { Log.E("Autostart Task Manager choice: " + ex.Message); }
        }

        /// <summary>The Run entry starts exactly this program (so keeping it up to date changes nothing else).</summary>
        public static bool PointsAt(string exe)
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(RunKey, false))
                {
                    var v = k == null ? null : k.GetValue(Name) as string;
                    return v != null && v.StartsWith("\"" + exe + "\"", StringComparison.OrdinalIgnoreCase);
                }
            }
            catch { return false; }
        }

        /// <summary>GlucoPC's Run entry from before the rename is still there.</summary>
        public static bool HasOld()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(RunKey, false))
                    return k != null && k.GetValue(OldName) != null;
            }
            catch { return false; }
        }

        /// <summary>A user who disabled GlucoPC in Task Manager > Startup apps keeps GlucoWin disabled there too.</summary>
        static void MoveTaskManagerChoice()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(ApprovedKey, true))
                {
                    if (k == null) return;
                    var old = k.GetValue(OldName);
                    if (old == null) return;
                    if (k.GetValue(Name) == null) k.SetValue(Name, old, k.GetValueKind(OldName));
                    k.DeleteValue(OldName, false);
                }
            }
            catch (Exception ex) { Log.E("Autostart Task Manager choice: " + ex.Message); }
        }
    }

    /// <summary>Creates .lnk shortcuts with the Windows shell link interface.</summary>
    static class Shortcut
    {
        [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
        class ShellLink { }

        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
        interface IShellLinkW
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int cch, IntPtr fd, uint flags);
            void GetIDList(out IntPtr pidl);
            void SetIDList(IntPtr pidl);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder name, int cch);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string name);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder dir, int cch);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string dir);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder args, int cch);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string args);
            void GetHotkey(out short hotkey);
            void SetHotkey(short hotkey);
            void GetShowCmd(out int showCmd);
            void SetShowCmd(int showCmd);
            void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int cch, out int index);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path, int index);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string rel, uint reserved);
            void Resolve(IntPtr hwnd, uint flags);
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
        }

        public static void Create(string link, string target, string args, string description)
        {
            var sl = (IShellLinkW)new ShellLink();
            try
            {
                sl.SetPath(target);
                sl.SetArguments(args ?? "");
                sl.SetWorkingDirectory(Path.GetDirectoryName(target));
                sl.SetDescription(description ?? "");
                sl.SetIconLocation(target, 0);
                ((IPersistFile)sl).Save(link, true);
            }
            finally { Marshal.ReleaseComObject(sl); }
        }
    }
}
