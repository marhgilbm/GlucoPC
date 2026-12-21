using System;
using System.IO;
using System.Linq;

namespace GlucoPC.Tests
{
    // Fixes from the independent review of R-01/R-07.
    partial class Runner
    {
        static void Test_R07_FailedLoadNeverOverwritesHistory()
        {
            // plain history with real readings; its .dat name is taken by a link, so Load can't check the files
            bool enc = DataStore.Encrypt;
            DataStore.Encrypt = false;
            string target = Path.GetDirectoryName(Outside("x"));
            try
            {
                var first = Store("r07f");
                first.Merge(Synth(6, 0));
                Ok(first.Saved && File.Exists(Csv("r07f")), "plain history saved");
                string before = File.ReadAllText(Csv("r07f"));
                if (!Junction(Dat("r07f"), target)) { Console.WriteLine("BLOCKED  junction could not be created (mklink /J)"); return; }
                var s = Store("r07f");
                s.Load();
                Ok(s.Status.Problem, "the failed load is shown as a problem");
                s.Merge(Synth(3, 100)); // a restore: would normally rewrite the whole file
                Eq(before, File.ReadAllText(Csv("r07f")), "the history file was not overwritten with only the new readings");
                Ok(!s.Saved, "the new readings wait in memory instead");
                Ok(!s.Convert(), "conversion is refused without throwing");
                s.Clear(true); // must not throw either
                Ok(true, "clearing with a link in place does not throw");
            }
            finally
            {
                DataStore.Encrypt = enc;
                if (Directory.Exists(Dat("r07f"))) Directory.Delete(Dat("r07f"));
                try { Directory.Delete(target, true); } catch { }
                DataStore.ResetRun();
            }
        }
    }
}
