using System;
using System.Collections.Generic;
using System.Linq;

namespace GlucoPC.Tests
{
    // R-05: a restore never guesses where readings go. Destinations are filled in only when certain; everything else
    // must be chosen or left out, and the counts reported are the real ones.
    partial class Runner
    {
        const string MainL = "Persona principal";

        static List<Tuple<string, string>> Here(params string[] idNames)
        {
            var l = new List<Tuple<string, string>>();
            for (int i = 0; i < idNames.Length; i += 2) l.Add(Tuple.Create(idNames[i], idNames[i + 1]));
            return l;
        }

        static HistoryBackup.Parsed BackupOf(params Tuple<string, string, int>[] people)
        {
            var sets = people.Select((x, k) => Tuple.Create(x.Item1, x.Item2, Synth(x.Item3, k * 7))).ToList();
            return HistoryBackup.Parse(HistoryBackup.Build(sets));
        }

        static void Test_R05_SameIdIsFilledIn()
        {
            var p = BackupOf(Tuple.Create("*", "Ana", 5), Tuple.Create("p1", "Luis", 3));
            var plan = HistoryBackup.Plan(p, Here("*", "Ana", "p1", "Luis"), MainL);
            Eq(2, plan.Count, "two people in the file");
            Eq(0, plan[0].Dest, "main person by ID");
            Eq(1, plan[1].Dest, "person by ID");
            Ok(plan.All(s => s.ById && !s.NameDiffers), "matched by ID, names agree");
            Eq(5, plan[0].Count, "count of the main person's readings");
            Eq(3, plan[1].Count, "count of the other person's readings");
        }

        static void Test_R05_SameIdDifferentNameIsShown()
        {
            var p = BackupOf(Tuple.Create("p1", "Luis", 3));
            var plan = HistoryBackup.Plan(p, Here("*", "Ana", "p1", "Marta"), MainL);
            Eq(1, plan[0].Dest, "still goes to the same ID");
            Ok(plan[0].NameDiffers, "but the name difference is flagged for the preview");
        }

        static void Test_R05_UniqueNameIsFilledIn()
        {
            var p = BackupOf(Tuple.Create("other-pc-id", "luis ", 3));
            var plan = HistoryBackup.Plan(p, Here("*", "Ana", "p1", "Luis"), MainL);
            Eq(1, plan[0].Dest, "one history with that name (case and spaces ignored)");
            Ok(!plan[0].ById, "matched by name, not ID");
        }

        static void Test_R05_UnclearMustBeChosen()
        {
            var twoLuis = HistoryBackup.Plan(BackupOf(Tuple.Create("x1", "Luis", 3)), Here("*", "Ana", "p1", "Luis", "p2", "Luis"), MainL);
            Eq(HistoryBackup.Choose, twoLuis[0].Dest, "two histories with the same name: the user chooses");
            var unknown = HistoryBackup.Plan(BackupOf(Tuple.Create("x1", "Pedro", 3)), Here("*", "Ana", "p1", "Luis"), MainL);
            Eq(HistoryBackup.Choose, unknown[0].Dest, "unknown person: the user chooses");
            var blank = HistoryBackup.Plan(BackupOf(Tuple.Create("x1", "", 3)), Here("*", "", "p1", "Luis"), MainL);
            Eq(HistoryBackup.Choose, blank[0].Dest, "a blank name never matches by name");
        }

        static void Test_R05_ExportsWithoutPeople()
        {
            var exp = HistoryBackup.Parse("Fecha y hora;mg/dL;mmol/L\r\n" + DateTime.Now.AddMinutes(-10).ToString("yyyy-MM-dd HH:mm:ss") + ";100;5,6\r\n");
            Eq(0, HistoryBackup.Plan(exp, Here("*", "Ana"), MainL)[0].Dest, "only one history on this PC: it goes there");
            Eq(HistoryBackup.Choose, HistoryBackup.Plan(exp, Here("*", "Ana", "p1", "Luis"), MainL)[0].Dest, "several histories: the user chooses");
            var withPerson = HistoryBackup.Parse("Fecha y hora;Persona;mg/dL;mmol/L\r\n" + DateTime.Now.AddMinutes(-10).ToString("yyyy-MM-dd HH:mm:ss") + ";Persona principal;100;5,6\r\n");
            Eq(0, HistoryBackup.Plan(withPerson, Here("*", "", "p1", "Luis"), MainL)[0].Dest, "an export's 'main person' label means the main person");
        }

        static void Test_R05_AssignNeedsEveryDecision()
        {
            var p = BackupOf(Tuple.Create("x1", "Pedro", 3));
            var plan = HistoryBackup.Plan(p, Here("*", "Ana"), MainL);
            int sk, old;
            Throws(() => HistoryBackup.Assign(p, plan, 0, out sk, out old), "restore with an undecided person", "no destination");
        }

        static void Test_R05_AssignCountsSkippedAndOld()
        {
            var p = BackupOf(Tuple.Create("*", "Ana", 10), Tuple.Create("p1", "Luis", 4));
            var plan = HistoryBackup.Plan(p, Here("*", "Ana", "p1", "Luis"), MainL);
            plan[1].Dest = HistoryBackup.Skip;
            int sk, old;
            long cut = p.Rows.Where(r => r.Id == "*").Select(r => r.V.Time).OrderBy(t => t).Skip(3).First(); // 3 oldest are too old
            var g = HistoryBackup.Assign(p, plan, cut, out sk, out old);
            Eq(4, sk, "the skipped person's readings are counted, not added");
            Eq(3, old, "readings older than the history keeps are counted");
            Eq(1, g.Count, "only one destination");
            Eq(7, g[0].Count, "the rest go to the main person");
        }

        static void Test_R05_RestoreWritesOnlyChosenHistory()
        {
            var a = Store("r05a"); var b = Store("r05b");
            a.Merge(Synth(3, 0)); b.Merge(Synth(2, 50));
            var p = BackupOf(Tuple.Create("x1", "Pedro", 6));
            var plan = HistoryBackup.Plan(p, Here("*", "Ana", "p1", "Luis"), MainL);
            Eq(HistoryBackup.Choose, plan[0].Dest, "Pedro is unknown");
            plan[0].Dest = 1; // the user picks Luis
            int sk, old;
            var g = HistoryBackup.Assign(p, plan, 0, out sk, out old);
            var stores = new[] { a, b };
            int added = g.Sum(x => stores[x.Key].Merge(x.Value));
            Eq(6, added, "all six readings are new");
            Ok(b.Saved, "and on disk");
            Eq(3, Vals(LoadNew("r05a")).Count, "the other history was not touched");
            Eq(8, Vals(LoadNew("r05b")).Count, "the chosen history has its 2 plus the 6 restored");
            Eq(0, g.Sum(x => stores[x.Key].Merge(x.Value)), "restoring the same file again adds nothing");
        }

        static void Test_R05_NamesWithLineBreaksRoundTrip()
        {
            var p = BackupOf(Tuple.Create("p1", "Ana\r\nMaría; \"Mamá\"", 4));
            Eq(0, p.Invalid, "a name with a line break, separator and quotes does not break the file");
            Eq(4, p.Rows.Count, "all readings read back");
            Eq("Ana María; \"Mamá\"", p.Rows[0].Name, "line break became a space; the rest is kept exactly");
        }

        static void Test_R05_TargetsAreTellApart()
        {
            var st = new List<Tuple<string, string, DataStore>> { Tuple.Create("*", "", (DataStore)null), Tuple.Create("p1", "Luis", (DataStore)null), Tuple.Create("p2", "luis", (DataStore)null) };
            var t = Pages.RestoreTargets(st, MainL);
            Eq(MainL, t[0], "main person with no name");
            Eq("Luis", t[1], "first Luis");
            Eq("luis (2)", t[2], "second Luis is numbered");
        }
    }
}
