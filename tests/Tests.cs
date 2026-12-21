// Security regression tests for GlucoWin. Built with the app's own sources by tests\run-tests.bat; they use only
// fake values, a temporary data folder (GLUCOWIN_DATA) and no network.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

namespace GlucoPC.Tests
{
    static partial class Runner
    {
        static int pass, fail;
        static readonly List<Action> All = new List<Action>();

        const int MinMethods = 147, MinChecks = 1100;

        [STAThread]
        static int Main()
        {
            string dir = Path.Combine(Path.GetTempPath(), "GlucoWin-tests-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(dir);
            Environment.SetEnvironmentVariable("GLUCOWIN_DATA", dir);
            Console.WriteLine("Data folder: " + dir);
            int methods = 0;
            foreach (var m in typeof(Runner).GetMethods(BindingFlags.NonPublic | BindingFlags.Static).Where(x => x.Name.StartsWith("Test_")).OrderBy(x => x.Name))
            {
                methods++;
                try { m.Invoke(null, null); }
                catch (TargetInvocationException ex) { Fail(m.Name + " crashed: " + ex.InnerException); }
            }
            // Lets the CI gate itself be tested: a run with this set must fail and stop the workflow.
            if (Environment.GetEnvironmentVariable("GLUCOWIN_TEST_FORCE_FAIL") == "1") Fail("deliberate failure (GLUCOWIN_TEST_FORCE_FAIL=1)");
            // a run that found or checked far fewer tests than exist is a broken run, not a pass (G04). Raise these when tests are added.
            if (methods < MinMethods) Fail("only " + methods + " test methods ran (at least " + MinMethods + " expected)");
            if (pass < MinChecks) Fail("only " + pass + " checks passed (at least " + MinChecks + " expected)");
            try { Directory.Delete(dir, true); } catch { }
            Console.WriteLine();
            Console.WriteLine((fail == 0 ? "ALL PASSED: " : "FAILED: ") + pass + " passed, " + fail + " failed");
            return fail == 0 ? 0 : 1;
        }

        static void Ok(bool cond, string what) { if (cond) pass++; else Fail(what); }
        static void Fail(string what) { fail++; Console.WriteLine("FAIL  " + what); }
        static void Eq<T>(T expected, T actual, string what) { Ok(Equals(expected, actual), what + " (expected " + expected + ", got " + actual + ")"); }
        /// <summary>Passes only if the action fails for the expected reason: the exception type or message must contain
        /// <paramref name="reason"/> (case ignored), so a test can't pass because of an unrelated error.</summary>
        static void Throws(Action a, string what, string reason)
        {
            Exception e = null;
            try { a(); } catch (Exception ex) { e = ex; }
            while (e is TargetInvocationException && e.InnerException != null) e = e.InnerException;
            if (e == null) { Fail(what + " (no exception)"); return; }
            if (Environment.GetEnvironmentVariable("GLUCOWIN_TEST_REASONS") == "1") Console.WriteLine("REASON|" + what + "|" + e.GetType().Name + "|" + e.Message);
            string text = e.GetType().Name + ": " + e.Message;
            if (text.IndexOf(reason, StringComparison.OrdinalIgnoreCase) >= 0) pass++;
            else Fail(what + " (failed for another reason: " + text + ")");
        }
        static object CallStatic(Type t, string name, params object[] args)
        {
            return t.GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Public).Invoke(null, args);
        }

        // ---------- SEC-03: server allowlists ----------
        static void Test_SEC03_ServerChoices()
        {
            Eq("io", Safe.LibreTld("io"), "Libre io");
            Eq("ru", Safe.LibreTld(" .RU "), "Libre ru, trimmed");
            Eq("io", Safe.LibreTld(""), "Libre empty = default");
            Eq("io", Safe.LibreTld(null), "Libre null = default");
            Eq(null, Safe.LibreTld("com.evil.example"), "Libre attacker domain refused");
            Eq(null, Safe.LibreTld("io.evil.example"), "Libre suffix trick refused");
            Eq(null, Safe.LibreTld("io/x"), "Libre path refused");
            Eq("eu", Safe.MedTld("eu"), "Medtrum eu");
            Eq("com", Safe.MedTld("com"), "Medtrum com");
            Eq(null, Safe.MedTld("com.evil.example"), "Medtrum attacker domain refused");
            Eq(null, Safe.MedTld("com:8080"), "Medtrum port refused");
            Eq("us", Safe.DexServer("us"), "Dexcom us");
            Eq("jp", Safe.DexServer("jp"), "Dexcom jp");
            Eq("eu", Safe.DexServer(""), "Dexcom default");
            Eq(null, Safe.DexServer("evil"), "Dexcom unknown refused");
        }

        static void Test_SEC03_SourcesRefuseBadServers()
        {
            var s = new AppSettings();
            s.MedTld = "com.evil.example";
            Throws(() => CallStatic(typeof(MedtrumSource), "Base", s), "Medtrum refuses to build an attacker URL", "InvalidOperationException");
            s.MedTld = "com";
            Eq("https://easyview.medtrum.com", (string)CallStatic(typeof(MedtrumSource), "Base", s), "Medtrum valid URL");
            Throws(() => CallStatic(typeof(DexcomSource), "Server", "evil.example"), "Dexcom refuses unknown server", "InvalidOperationException");
            Eq("https://share2.dexcom.com", (string)CallStatic(typeof(DexcomSource), "Server", "us"), "Dexcom US URL");
            var lib = new LibreSource();
            var url = typeof(LibreSource).GetMethod("Url", BindingFlags.NonPublic | BindingFlags.Instance);
            s.LibreTld = "io.evil.example";
            Throws(() => url.Invoke(lib, new object[] { s, "/llu/auth/login" }), "Libre refuses attacker URL", "InvalidOperationException");
            s.LibreTld = "ru";
            Eq("https://api.libreview.ru/llu/auth/login", (string)url.Invoke(lib, new object[] { s, "/llu/auth/login" }), "Libre valid URL");
        }

        // ---------- SEC-09: person IDs, history paths, imported settings ----------
        static void Test_SEC09_PersonIds()
        {
            Ok(Safe.IsPersonId(PersonConfig.NewId()), "generated ID is valid");
            Ok(Safe.IsPersonId("a1b2c3d4e5"), "10 hex digits valid");
            Ok(!Safe.IsPersonId(@"..\..\x"), "traversal ID refused");
            Ok(!Safe.IsPersonId("a/b"), "slash refused");
            Ok(!Safe.IsPersonId("a.b"), "dot refused");
            Ok(!Safe.IsPersonId(""), "empty refused");
            Ok(!Safe.IsPersonId(new string('a', 41)), "too long refused");
        }

        static void Test_SEC09_HistoryPaths()
        {
            string dir = Path.GetFullPath(Paths.Dir);
            Eq(Path.Combine(dir, "history.csv"), Safe.HistoryPath("history.csv"), "main history path");
            Eq(Path.Combine(dir, "history_abc123.csv"), Safe.HistoryPath("history_abc123.csv"), "person history path");
            Throws(() => Safe.HistoryPath(@"history_..\..\evil.csv"), "traversal refused", "invalid history file name");
            Throws(() => Safe.HistoryPath("history_a.txt"), "other extension refused", "invalid history file name");
            Throws(() => Safe.HistoryPath(@"C:\Windows\history.csv"), "absolute path refused", "invalid history file name");
            Throws(() => Safe.HistoryPath("settings.json"), "other files refused", "invalid history file name");
            Throws(() => Safe.HistoryPath(null), "null refused", "invalid history file name");
        }

        static void Test_SEC09_EnsureDefaultsFixesIds()
        {
            var s = new AppSettings();
            s.People.Add(new PersonConfig { Id = @"..\..\evil" });
            s.People.Add(new PersonConfig { Id = "same1" });
            s.People.Add(new PersonConfig { Id = "same1" });
            s.EnsureDefaults();
            Ok(s.People.All(p => Safe.IsPersonId(p.Id)), "all IDs valid after EnsureDefaults");
            Eq(3, s.People.Select(p => p.Id).Distinct().Count(), "IDs unique after EnsureDefaults");
            Eq("same1", s.People[1].Id, "first of a duplicate pair kept");
        }

        static void Test_SEC09_ImportChecks()
        {
            var good = new AppSettings();
            good.People.Add(new PersonConfig());
            Eq(0, Safe.SettingsProblems(good).Count, "default settings have no problems");
            var bad = Json.De<AppSettings>("{\"MedTld\":\"com.evil.example\",\"People\":[{\"Id\":\"..\\\\..\\\\x\",\"LibreTld\":\"io.evil\"},{\"Id\":\"aa\"},{\"Id\":\"aa\"}]}");
            var p = Safe.SettingsProblems(bad);
            Ok(p.Contains("MedTld"), "bad Medtrum server reported");
            Ok(p.Contains("People[0].Id"), "traversal ID reported");
            Ok(p.Contains("People[0].LibreTld"), "bad person Libre server reported");
            Ok(p.Contains("People[2].Id (duplicate)"), "duplicate ID reported");
        }
    }
}
