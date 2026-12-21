using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace GlucoPC
{
    /// <summary>A destination that GlucoWin will not write an export to. Reason is a short code for the log (no path).</summary>
    class ExportRefusedException : IOException
    {
        public readonly string Reason;
        /// <summary>True: GlucoWin's own data or program folder. False: a link, special name or unsafe location.</summary>
        public readonly bool OwnFolder;
        public ExportRefusedException(string reason, bool ownFolder) : base(reason) { Reason = reason; OwnFolder = ownFolder; }

        /// <summary>What to tell the user (translated).</summary>
        public string UserMessage
        {
            get
            {
                return OwnFolder
                    ? I18n.T("Esta carpeta no se puede usar para exportar: es la carpeta de datos o del programa de GlucoWin. Elige otra carpeta.")
                    : I18n.T("Este lugar no se puede usar de forma segura (un enlace, un nombre especial o una carpeta no válida). Elige otra carpeta.");
            }
        }
    }

    /// <summary>Writes files the user saves outside GlucoWin (history backups, CSV exports, the settings export, the
    /// acceptance receipt) without ever touching GlucoWin's own files (GW-02). The target is checked on its real, resolved
    /// location: never inside the data folder (wherever it really is), the older GlucoPC data folder, the release-signing
    /// folder or the install folder, never the running program, never through a symbolic link or junction, never a file
    /// with other names (hard links), never an alternate data stream or a reserved device name. The file is written to a
    /// new temporary file next to it and swapped in at the end, so a failure leaves any earlier file as it was.
    /// This guards against mistakes and simple tricks, not against a program already controlling the user's files.</summary>
    static class SafeExport
    {
        const uint IO_REPARSE_TAG_MOUNT_POINT = 0xA0000003, IO_REPARSE_TAG_SYMLINK = 0xA000000C;

        /// <summary>Writes data to the file the user chose. Throws ExportRefusedException for a refused destination and
        /// IOException/UnauthorizedAccessException when writing fails; in every failure the earlier file is unchanged.</summary>
        public static void Write(string target, byte[] data)
        {
            string full = Check(target);
            string dir = Path.GetDirectoryName(full);
            string tmp = Path.Combine(dir, "~" + Path.GetFileName(full) + "." + Guid.NewGuid().ToString("N").Substring(0, 12) + ".tmp");
            bool existed = File.Exists(full);
            try
            {
                using (var fs = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    fs.Write(data, 0, data.Length);
                    fs.Flush(true);
                }
                Check(target); // again, as close to the swap as possible
                if (existed) File.Replace(tmp, full, null, true); // fails on a file system that cannot swap: the old file stays
                else File.Move(tmp, full);                        // fails if a file appeared meanwhile: nothing is overwritten
            }
            catch (ExportRefusedException ex) { Log.E("Export refused: " + ex.Reason); throw; }
            catch (Exception ex) { Log.E("Export failed (" + ex.GetType().Name + ")"); throw; }
            finally { try { if (File.Exists(tmp) && !Paths.IsLink(tmp)) File.Delete(tmp); } catch { } }
        }

        /// <summary>Writes text as UTF-8 with a byte order mark (as the exports always were, so spreadsheets read accents).</summary>
        public static void WriteText(string target, string text)
        {
            var enc = new UTF8Encoding(true);
            var pre = enc.GetPreamble();
            var body = enc.GetBytes(text);
            var all = new byte[pre.Length + body.Length];
            Buffer.BlockCopy(pre, 0, all, 0, pre.Length);
            Buffer.BlockCopy(body, 0, all, pre.Length, body.Length);
            Write(target, all);
        }

        /// <summary>The canonical full path when the destination is acceptable; throws ExportRefusedException otherwise.</summary>
        internal static string Check(string target)
        {
            if (string.IsNullOrWhiteSpace(target)) throw new ExportRefusedException("empty", false);
            if (target.StartsWith(@"\\?\", StringComparison.Ordinal) || target.StartsWith(@"\\.\", StringComparison.Ordinal))
                throw new ExportRefusedException("device-path", false);
            // Windows drops a trailing dot or space silently: the file would not be the one named
            if (target.EndsWith(".", StringComparison.Ordinal) || target.EndsWith(" ", StringComparison.Ordinal))
                throw new ExportRefusedException("name", false);
            string full;
            try { full = Path.GetFullPath(target); }
            catch (Exception) { throw new ExportRefusedException("invalid-path", false); }
            // alternate data streams: a colon anywhere but after the drive letter
            if (full.IndexOf(':', full.Length > 2 && full[1] == ':' ? 2 : 0) >= 0) throw new ExportRefusedException("stream", false);
            string name = Path.GetFileName(full);
            if (string.IsNullOrEmpty(name) || name != name.TrimEnd('.', ' ') || name.StartsWith(" ", StringComparison.Ordinal))
                throw new ExportRefusedException("name", false);
            string stem = name.Split('.')[0].Trim().ToUpperInvariant();
            if (new[] { "CON", "PRN", "AUX", "NUL", "CLOCK$" }.Contains(stem) || System.Text.RegularExpressions.Regex.IsMatch(stem, "^(COM|LPT)[0-9]$"))
                throw new ExportRefusedException("reserved", false);

            string dir = Path.GetDirectoryName(full);
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) throw new ExportRefusedException("no-folder", false);
            // no symbolic link or junction anywhere on the way (OneDrive and other cloud folders are fine)
            for (var d = new DirectoryInfo(dir); d != null; d = d.Parent)
                if (IsLinkTag(d.FullName)) throw new ExportRefusedException("folder-link", false);
            if (File.Exists(full) || Directory.Exists(full))
            {
                if (Directory.Exists(full)) throw new ExportRefusedException("is-folder", false);
                if (IsLinkTag(full)) throw new ExportRefusedException("file-link", false);
                using (var fs = new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    if (Paths.HasHardLinks(fs)) throw new ExportRefusedException("hard-link", false);
            }

            // where the folder really is (8.3 names, letter case, mapped paths resolved by Windows itself)
            string real = FinalPath(dir) ?? dir;
            foreach (var own in OwnFolders())
                if (Inside(real, own)) throw new ExportRefusedException("own-folder", true);
            // the running program itself (a portable copy may live in Downloads: only the program file is protected there)
            string exe = FinalPath(typeof(SafeExport).Assembly.Location);
            if (exe != null && string.Equals(Path.Combine(real, name), exe, StringComparison.OrdinalIgnoreCase))
                throw new ExportRefusedException("program", true);
            return full;
        }

        /// <summary>GlucoWin's own folders, resolved to where they really are.</summary>
        static IEnumerable<string> OwnFolders()
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            var l = new List<string> { Paths.Dir, Path.Combine(appData, "GlucoWin"), Path.Combine(appData, "GlucoPC"),
                Path.Combine(appData, "GlucoWin-release-signing") };
            try { l.Add(Path.GetDirectoryName(Installer.Exe)); } catch { }
            foreach (var x in l)
            {
                if (string.IsNullOrEmpty(x)) continue;
                string f = null;
                try { f = Path.GetFullPath(x); } catch { continue; }
                yield return f;
                string r = Directory.Exists(f) ? FinalPath(f) : null;
                if (r != null && !string.Equals(r, f, StringComparison.OrdinalIgnoreCase)) yield return r;
            }
        }

        /// <summary>path is folder or inside it, compared by whole folder names (C:\Data-other is not inside C:\Data).</summary>
        internal static bool Inside(string path, string folder)
        {
            string a = path.TrimEnd('\\') + "\\", b = folder.TrimEnd('\\') + "\\";
            return a.StartsWith(b, StringComparison.OrdinalIgnoreCase);
        }

        // ---------- Windows ----------

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct WIN32_FIND_DATA
        {
            public uint dwFileAttributes;
            public System.Runtime.InteropServices.ComTypes.FILETIME ftCreationTime, ftLastAccessTime, ftLastWriteTime;
            public uint nFileSizeHigh, nFileSizeLow, dwReserved0, dwReserved1;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string cFileName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)] public string cAlternateFileName;
        }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr FindFirstFile(string name, out WIN32_FIND_DATA data);
        [DllImport("kernel32.dll")] static extern bool FindClose(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr sec, uint disposition, uint flags, IntPtr template);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern uint GetFinalPathNameByHandle(SafeFileHandle h, StringBuilder path, uint len, uint flags);

        /// <summary>A symbolic link or junction (mount point). Other reparse points, such as OneDrive's cloud files, are not links.</summary>
        static bool IsLinkTag(string path)
        {
            FileAttributes a;
            try { a = File.GetAttributes(path); } catch { return false; }
            if ((a & FileAttributes.ReparsePoint) == 0) return false;
            if (path.Length <= 3) return false; // a drive root
            WIN32_FIND_DATA fd;
            var h = FindFirstFile(path.TrimEnd('\\'), out fd);
            if (h == new IntPtr(-1)) return true; // cannot tell: treat as a link
            FindClose(h);
            return fd.dwReserved0 == IO_REPARSE_TAG_SYMLINK || fd.dwReserved0 == IO_REPARSE_TAG_MOUNT_POINT;
        }

        /// <summary>Where a file or folder really is, as Windows resolves it (null when it cannot be opened).</summary>
        internal static string FinalPath(string path)
        {
            const uint FILE_READ_ATTRIBUTES = 0x80, SHARE_ALL = 7, OPEN_EXISTING = 3, FILE_FLAG_BACKUP_SEMANTICS = 0x02000000;
            try
            {
                using (var h = CreateFile(path, FILE_READ_ATTRIBUTES, SHARE_ALL, IntPtr.Zero, OPEN_EXISTING, FILE_FLAG_BACKUP_SEMANTICS, IntPtr.Zero))
                {
                    if (h.IsInvalid) return null;
                    var sb = new StringBuilder(1024);
                    uint n = GetFinalPathNameByHandle(h, sb, (uint)sb.Capacity, 0);
                    if (n == 0 || n >= sb.Capacity) return null;
                    string s = sb.ToString();
                    if (s.StartsWith(@"\\?\UNC\", StringComparison.Ordinal)) s = @"\\" + s.Substring(8);
                    else if (s.StartsWith(@"\\?\", StringComparison.Ordinal)) s = s.Substring(4);
                    return s.TrimEnd('\\');
                }
            }
            catch { return null; }
        }
    }
}
