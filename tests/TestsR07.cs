using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace GlucoPC.Tests
{
    // R-07: data files are written all at once through temporary files with random names, and GlucoWin never reads or
    // writes its data through a link (junction, symbolic link) or into a file with other names (hard link).
    partial class Runner
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool CreateHardLink(string newName, string existing, IntPtr security);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool CreateSymbolicLink(string link, string target, int flags);

        static string Outside(string name)
        {
            string d = Path.Combine(Path.GetTempPath(), "GlucoWin-r07-outside-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(d);
            return Path.Combine(d, name);
        }

        static bool Junction(string link, string target)
        {
            var p = Process.Start(new ProcessStartInfo("cmd.exe", "/c mklink /J \"" + link + "\" \"" + target + "\"") { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true });
            p.WaitForExit(10000);
            return Directory.Exists(link) && Paths.IsLink(link);
        }

        static string[] TempLeft() { return Directory.GetFiles(Paths.Dir, "~*.tmp"); }

        static void Test_R07_WriteAtomicReplacesAndKeepsBackup()
        {
            string f = Paths.Get("r07-a.txt"), bak = Paths.Get("r07-a.txt.bak");
            Paths.WriteAtomic(f, new byte[] { 1, 2, 3 });
            Eq("1,2,3", string.Join(",", File.ReadAllBytes(f)), "new file written");
            Paths.WriteAtomic(f, new byte[] { 4, 5 }, bak);
            Eq("4,5", string.Join(",", File.ReadAllBytes(f)), "file replaced");
            Eq("1,2,3", string.Join(",", File.ReadAllBytes(bak)), "previous file kept as the backup");
            Throws(() => Paths.WriteAtomic(f, new byte[] { 9 }, null, false), "replace = false on an existing file", "already exists");
            Eq("4,5", string.Join(",", File.ReadAllBytes(f)), "refused write left the file as it was");
            Eq(0, TempLeft().Length, "no temporary files left behind");
            File.Delete(f); File.Delete(bak);
        }

        static void Test_R07_OnlyFilesOfTheDataFolder()
        {
            Throws(() => Paths.Checked(Path.Combine(Paths.Dir, "..", "x.txt")), "a path that leaves the data folder", "not a file of GlucoWin's data folder");
            Throws(() => Paths.Checked(Path.Combine(Paths.Dir, "sub", "x.txt")), "a path in a sub-folder", "not a file of GlucoWin's data folder");
            Throws(() => Paths.WriteAtomic(Path.Combine(Path.GetTempPath(), "r07-elsewhere.txt"), new byte[] { 1 }), "writing outside the data folder", "not a file of GlucoWin's data folder");
            Ok(!File.Exists(Path.Combine(Path.GetTempPath(), "r07-elsewhere.txt")), "nothing written outside");
        }

        static void Test_R07_JunctionIsNeverFollowed()
        {
            string target = Path.GetDirectoryName(Outside("x"));
            string link = Paths.Get("history_r07j.csv");
            if (!Junction(link, target)) { Console.WriteLine("BLOCKED  junction could not be created (mklink /J)"); return; }
            try
            {
                Ok(Paths.IsLink(link), "the junction is seen as a link");
                Throws(() => Paths.Checked(link), "a junction named like a data file", "refusing a link");
                var s = new DataStore { FileName = "history_r07j.csv" };
                s.Load();
                s.Add(Synth(5));
                s.Save();
                Ok(!s.Saved, "readings are not written through the link");
                Ok(s.Status.State == HistoryState.Failing || s.Status.State == HistoryState.Holding, "the history status shows a problem (" + s.Status.State + ")");
                Eq(5, Vals(s).Count, "readings stay in memory");
                Eq(0, Directory.GetFileSystemEntries(target).Length, "nothing appeared in the folder the link points to");
            }
            finally { Directory.Delete(link); Directory.Delete(target, true); DataStore.ResetRun(); }
        }

        static void Test_R07_FileSymlinkIsNeverFollowed()
        {
            string target = Outside("target.txt");
            File.WriteAllText(target, "outside");
            string link = Paths.Get("r07-link.txt");
            // 2 = SYMBOLIC_LINK_FLAG_ALLOW_UNPRIVILEGED_CREATE (Developer Mode); otherwise it needs admin rights
            bool made = CreateSymbolicLink(link, target, 2);
            int err = Marshal.GetLastWin32Error();
            if (!made || !File.Exists(link))
            {
                Console.WriteLine("BLOCKED  file symbolic link could not be created (needs Developer Mode or admin rights; error " + err + ")");
                Directory.Delete(Path.GetDirectoryName(target), true);
                return;
            }
            try
            {
                Throws(() => Paths.Checked(link), "a file symbolic link", "refusing a link");
                Throws(() => Paths.WriteAtomic(link, new byte[] { 1 }), "writing to a file symbolic link", "refusing a link");
                Eq("outside", File.ReadAllText(target), "the file it points to is unchanged");
            }
            finally { File.Delete(link); Directory.Delete(Path.GetDirectoryName(target), true); }
        }

        static void Test_R07_HardLinkedHistoryIsNotChangedInPlace()
        {
            var s = Store("r07h");
            s.Merge(Synth(3, 0));
            Ok(s.Saved && File.Exists(Csv("r07h")) || File.Exists(Dat("r07h")), "history saved");
            string file = File.Exists(Dat("r07h")) ? Dat("r07h") : Csv("r07h");
            string other = Outside("other-name");
            if (!CreateHardLink(other, file, IntPtr.Zero)) { Console.WriteLine("BLOCKED  hard link could not be created (error " + Marshal.GetLastWin32Error() + ")"); return; }
            try
            {
                var before = File.ReadAllBytes(other);
                s.Add(Synth(1, 100).Select(v => new GlucoseValue(Gl.Now() - 30000, v.Mgdl)).ToList());
                s.Save();   // an append would change the other name too: refused
                Eq(Convert.ToBase64String(before), Convert.ToBase64String(File.ReadAllBytes(other)), "the other name's content was not changed");
                s.Save();   // the retry rewrites the whole file, which gives it its own data
                Ok(s.Saved, "saved after the retry");
                Eq(Convert.ToBase64String(before), Convert.ToBase64String(File.ReadAllBytes(other)), "still not changed");
                Eq(4, Vals(LoadNew("r07h")).Count, "the history has all its readings");
            }
            finally { DataStore.ResetRun(); File.Delete(other); Directory.Delete(Path.GetDirectoryName(other), true); }
        }

        static void Test_R07_LogNeverWritesIntoAnotherFile()
        {
            string log = Paths.Get("log.txt");
            Log.I("r07 start");
            string other = Outside("log-other-name");
            if (!CreateHardLink(other, log, IntPtr.Zero)) { Console.WriteLine("BLOCKED  hard link could not be created"); return; }
            try
            {
                long before = new FileInfo(other).Length;
                Log.I("r07 this line must not reach the other file");
                Eq(before, new FileInfo(other).Length, "the hard-linked log was not appended to");
                Ok(File.ReadAllText(log).Contains("r07 this line must not reach the other file"), "the line went to a new log of its own");
                Ok(File.Exists(log + ".old"), "the linked log was moved aside");
            }
            finally { File.Delete(other); Directory.Delete(Path.GetDirectoryName(other), true); }
            File.Delete(log); // a fresh log for the other tests
            Log.I("r07 after");
            Ok(File.Exists(log), "logging works again with its own file");
        }

        static void Test_R07_SettingsSaveIsAtomic()
        {
            var s = new AppSettings();
            s.Save();
            string first = File.ReadAllText(AppSettings.FilePath);
            Ok(first.StartsWith("{"), "settings written");
            s.UseMmol = !s.UseMmol;
            s.Save();
            Ok(File.ReadAllText(AppSettings.FilePath) != first, "settings replaced");
            Eq(0, TempLeft().Length, "no temporary files left behind");
            Ok(!File.Exists(AppSettings.FilePath + ".tmp"), "the old fixed temporary name is not used");
        }

        static void Test_R07_CleanTempOnlyOldPlainFiles()
        {
            // WriteAtomic's own temporary names: "~" + the file's name + "." + 12 hex digits + ".tmp"
            string target = Paths.Get("r07-tgt.txt"), old = Paths.Get("~r07-tgt.txt.0123456789ab.tmp");
            string sole = Paths.Get("~r07-gone.txt.0123456789ab.tmp"); // its file is missing: may be the only copy (A11)
            string fresh = Paths.Get("~r07-tgt.txt.abcdef012345.tmp"), other = Paths.Get("~old-crash.tmp"), keep = Paths.Get("r07-keep.txt");
            File.WriteAllText(target, "x");
            foreach (var f in new[] { old, sole, other, keep }) { File.WriteAllText(f, "x"); File.SetLastWriteTimeUtc(f, DateTime.UtcNow.AddHours(-2)); }
            File.WriteAllText(fresh, "x");
            Paths.CleanTemp();
            Ok(!File.Exists(old), "an old temporary file whose real file exists is removed");
            Ok(File.Exists(sole), "an old temporary file whose real file is missing is kept: it may be the only copy (A11)");
            Ok(File.Exists(fresh), "a recent one (maybe in use) is kept");
            Ok(File.Exists(other), "a name GlucoWin never makes is not touched");
            Ok(File.Exists(keep), "other files are never touched");
            foreach (var f in new[] { target, sole, fresh, other, keep }) File.Delete(f);
        }
    }
}
