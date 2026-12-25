// Person picker (owner request, 2026-12-24): the History graph, Statistics and Reports (with their PDF and CSV exports)
// show the person chosen above the Dashboard cards: the main person or anyone followed. Synthetic values only.
using System;
using System.Collections.Generic;
using System.Linq;

namespace GlucoPC.Tests
{
    static partial class Runner
    {
        /// <summary>Would fail if a person no longer followed (removed, disabled, following several people turned off) were
        /// still chosen, instead of going back to the main person.</summary>
        static void Test_PersonView_ChoiceFallsBackToTheMainPerson()
        {
            var running = new[] { "p1", "p2" };
            Eq("p2", MainForm.ViewId("p2", running, true), "PVIEW: a followed person can be shown");
            Eq("", MainForm.ViewId("gone", running, true), "PVIEW: a person no longer followed: the main person");
            Eq("", MainForm.ViewId("p2", running, false), "PVIEW: following several people turned off: the main person");
            Eq("", MainForm.ViewId(null, running, true), "PVIEW: nothing chosen: the main person");
            Eq("", MainForm.ViewId("", new string[0], true), "PVIEW: no one else followed: the main person");
            Eq("", new AppSettings().DashPerson, "PVIEW: a fresh settings file shows the main person");
        }

        /// <summary>Would fail if a file name could carry characters Windows doesn't allow, or if exports of the main person
        /// with no one else followed got a name added.</summary>
        static void Test_PersonView_FileNamesNameThePerson()
        {
            Eq("-Anna", MainForm.FileTag("Anna"), "PVIEW: a person's exports are named after them");
            Eq("-AnnaB", MainForm.FileTag("Anna/B:"), "PVIEW: characters Windows doesn't allow in file names are left out");
            Eq("", MainForm.FileTag(""), "PVIEW: no name: nothing added");
            Eq("", MainForm.FileTag("  "), "PVIEW: a blank name: nothing added");
        }

        /// <summary>Would fail if the History graph, Statistics or a report still read the main person's history directly,
        /// so a chosen person would show another person's readings.</summary>
        static void Test_PersonView_CardsReadTheChosenHistory()
        {
            string rp = System.IO.File.ReadAllText(@"src\Reports.cs"), mf = System.IO.File.ReadAllText(@"src\MainForm.cs");
            Ok(!rp.Contains("Engine.Store"), "PVIEW: reports never read the main history directly");
            Ok(rp.Contains("snapshot = ReportSnapshot.Capture(ViewStore,") || rp.Contains("snap = ReportSnapshot.Capture(ViewStore,"), "PVIEW: a PDF is built from the chosen person's history");
            Ok(rp.Contains("snap.PersonName = ViewName;") && rp.Contains("string who = RPersonName;"), "PVIEW: the PDF header names the person captured with the data");
            foreach (var s in new[] { "long first = ViewStore.FirstTime;", "var vals = ViewStore.Range(from, now);",
                "statsCache = ReportCalc.Statistics(ViewStore.Range(", "ViewStore.Range(0, long.MaxValue).Select(v => Gl.Local(v.Time).Date)" })
                Ok(mf.Contains(s), "PVIEW: uses the chosen history: " + s);
            Ok(!mf.Contains("var vals = Engine.Store.Range(from, now);") && !mf.Contains("statsCache = ReportCalc.Statistics(Engine.Store.Range("),
                "PVIEW: the History graph and Statistics no longer read the main history directly");
            Ok(mf.Contains("var shown = DashPeople();") && mf.Contains("if (DashPeople().Count > 0) p.Controls.Add(PersonPicker());"),
                "PVIEW: the picker lists the people set up and followed, not only those already running (the Dashboard is built before they start)");
            Ok(mf.Contains("Engine.Store.Current") , "PVIEW: the big value at the top still shows the main person");
            string was = I18n.Lang;
            try
            {
                foreach (var lang in new[] { "en", "de", "fil", "fr", "it", "ja", "nl", "pl", "pt", "ru", "tr", "zh" })
                {
                    I18n.Init(lang);
                    Ok(I18n.T("Mostrando:") != "Mostrando:" || lang == "pt", "PVIEW: 'Showing:' translated (" + lang + ")");
                }
            }
            finally { I18n.Init(was); }
        }
    }
}
