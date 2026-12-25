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

        /// <summary>The body of the method that starts with head, up to the next member at the same indentation.</summary>
        static string MethodBody(string src, string head)
        {
            int i = src.IndexOf(head);
            if (i < 0) return null;
            int j = src.IndexOf("\n        }", i);
            return j < 0 ? src.Substring(i) : src.Substring(i, j - i);
        }

        /// <summary>Would fail if the current reading, its details, the sidebar's value, the value animation or the History
        /// CSV export still showed the main person while another person is chosen, or if the People card came back (owner
        /// request 2026-12-24: several people side by side only in the overlay).</summary>
        static void Test_PersonView_WholeDashboardFollowsTheChosenPerson()
        {
            string mf = System.IO.File.ReadAllText(@"src\MainForm.cs");
            var direct = new System.Text.RegularExpressions.Regex(@"(?<![A-Za-z.])Engine\.(Store|LastError|LastPoll)");
            foreach (var head in new[] { "void PaintHero(", "void PaintSideStatus(", "void AnimateValue(", "void PaintChartCard(", "Stats StatsFor(", "void ExportCsv()" })
            {
                string body = MethodBody(mf, head);
                Ok(body != null && !direct.IsMatch(body), "PVIEW: " + head + " reads the person shown, never the main person directly");
            }
            string hero = MethodBody(mf, "void PaintHero(");
            Ok(hero.Contains("var r = ViewEngine.Store.Current;") && hero.Contains("ViewEngine.LastError") && hero.Contains("ViewAlarms.SnoozeUntil"),
                "PVIEW: the current reading, its status and the alarm snooze are the shown person's");
            string side = MethodBody(mf, "void PaintSideStatus(");
            Ok(side.Contains("var r = ViewEngine.Store.Current;"), "PVIEW: the sidebar's value card follows the person shown");
            string csv = MethodBody(mf, "void ExportCsv()");
            Ok(csv.Contains("ViewStore.Range(from, now)") && csv.Contains("ViewFileTag") && !csv.Contains("people.") && !csv.Contains("pr.Engine"),
                "PVIEW: the History CSV export has only the person shown, and names them");
            Ok(!mf.Contains("peopleCard") && !mf.Contains("PaintPeople"), "PVIEW: no People card on the Dashboard");
            Ok(mf.Contains("internal Engine ViewEngine") && mf.Contains("ViewStore { get { return ViewEngine.Store; } }"), "PVIEW: one 'person shown' for every card");
            Ok(MethodBody(mf, "void UpdateTray(") != null && direct.IsMatch(MethodBody(mf, "void UpdateTray(")), "PVIEW: the tray icon still shows the main person, unchanged");
        }


        const string CopiedAccount = "Se copió tu cuenta de {0} a {1}. Pulsa \"Buscar\", elige el paciente y luego \"Guardar y conectar\".";

        /// <summary>Would fail if "Use the main person's account" were offered for a source whose account covers one person
        /// (Dexcom Share, Nightscout, demo), copying the main person onto someone else, or if it gave no sign it worked.</summary>
        static void Test_People_UseMainAccountOnlyForFollowerAccounts()
        {
            string pg = System.IO.File.ReadAllText(@"src\Pages.cs");
            Ok(pg.Contains("bool shareable = S.Source == \"libre\" || S.Source == \"medtrum\";"), "PEOPLE: only LibreLinkUp and Medtrum accounts can follow several patients");
            Ok(pg.Contains("if (shareable) btns.Add(new FlatBtn(I18n.T(\"Usar la cuenta de la persona principal\")"), "PEOPLE: the button shows only for those");
            Ok(pg.Contains("if (shareable) act.Note(I18n.T(\"\\\"Usar la cuenta de la persona principal\\\""), "PEOPLE: its explanation too");
            Ok(pg.Contains("I18n.T(\"" + CopiedAccount.Replace("\"", "\\\"") + "\""), "PEOPLE: it says what it copied and what to do next");
            string was = I18n.Lang;
            try
            {
                foreach (var lang in new[] { "en", "de", "fil", "fr", "it", "ja", "nl", "pl", "pt", "ru", "tr", "zh" })
                {
                    I18n.Init(lang);
                    Ok(I18n.T(CopiedAccount) != CopiedAccount, "PEOPLE: the confirmation is translated (" + lang + ")");
                }
            }
            finally { I18n.Init(was); }
        }


        /// <summary>Would fail if the enlarged Reports window didn't say whose report it is when several people are set up, or
        /// kept an old name after switching person, or if the person's name on the current reading were small again.</summary>
        static void Test_PersonView_NamesAreClear()
        {
            string mf = System.IO.File.ReadAllText(@"src\MainForm.cs");
            Ok(mf.Contains("string DayPopTitle(int view)") && mf.Split(new[] { "\"GlucoWin · \" + DayViewName(" }, StringSplitOptions.None).Length == 2, "PVIEW: one title for the enlarged Reports window");
            string t = MethodBody(mf, "string DayPopTitle(int view)");
            Ok(t != null && t.Contains("DashPeople().Count > 0") && t.Contains("ViewName"), "PVIEW: it names the person when several people are set up");
            string pick = MethodBody(mf, "Control PersonPicker()");
            Ok(pick != null && pick.Contains("if (dayPop != null) dayPop.Text = DayPopTitle(DayView);"), "PVIEW: switching person renames an open enlarged window");
            string hero = MethodBody(mf, "void PaintHero(");
            Ok(hero.Contains("using (var nf = Theme.Semi(14f)) Txt(g, ViewName, nf, Theme.Accent,"), "PVIEW: the person's name on the current reading is a heading size");
            Ok(hero.Contains("float x = Theme.S(30), y = named ? Theme.S(50) : Theme.S(26)"), "PVIEW: the value moves down to make room for the name");
            Ok(hero.Contains("int need = Math.Max(stack ? (int)(dy + Theme.S(12)) : 0, (int)Math.Ceiling(leftBottom));"), "PVIEW: the card grows if the value needs it");
        }


        /// <summary>Would fail if the enlarged Reports card's own title stopped naming the person ("Reports - Anna"), named them
        /// on the Dashboard too, or could run under the PDF button with a long name.</summary>
        static void Test_PersonView_EnlargedReportsTitleNamesThePerson()
        {
            string mf = System.IO.File.ReadAllText(@"src\MainForm.cs");
            string t = MethodBody(mf, "string ReportsTitle()");
            Ok(t != null && t.Contains("dayPop != null") && t.Contains("DashPeople().Count > 0") && t.Contains("I18n.T(\"Informes\") + \" - \" + ViewName"),
                "PVIEW: the enlarged Reports card's title is 'Reports - <name>' with several people set up");
            Ok(mf.Contains("TextRenderer.DrawText(g, ReportsTitle(), Theme.Section,") && mf.Contains("dayPdf.Left - Theme.S(8)") && !mf.Contains("Txt(g, I18n.T(\"Informes\")"),
                "PVIEW: the card draws that title, cut short before the PDF button");
        }


        /// <summary>Would fail if clicking a line of the overlay didn't pick whose mini chart is shown, if a click outside every
        /// line picked someone, or if the choice weren't kept, checked and drawn.</summary>
        static void Test_Overlay_ClickANameToShowTheirMiniChart()
        {
            var rows = new List<KeyValuePair<System.Drawing.RectangleF, string>>
            {
                new KeyValuePair<System.Drawing.RectangleF, string>(new System.Drawing.RectangleF(10, 10, 200, 40), ""),
                new KeyValuePair<System.Drawing.RectangleF, string>(new System.Drawing.RectangleF(10, 56, 200, 30), "p1"),
                new KeyValuePair<System.Drawing.RectangleF, string>(new System.Drawing.RectangleF(10, 92, 200, 30), "p2"),
            };
            Eq("p1", OverlayForm.HitPerson(rows, new System.Drawing.Point(50, 70)), "OVPICK: a click on a person's line picks them");
            Eq("", OverlayForm.HitPerson(rows, new System.Drawing.Point(50, 20)), "OVPICK: a click on the main line picks the main person");
            Eq("p2", OverlayForm.HitPerson(rows, new System.Drawing.Point(50, 89)), "OVPICK: a click in the gap goes to the nearest line below");
            Ok(OverlayForm.HitPerson(rows, new System.Drawing.Point(50, 140)) == null, "OVPICK: a click on the mini chart picks no one");
            Eq("", new AppSettings().OvChartPerson, "OVPICK: a fresh settings file charts the main person");
            string set = System.IO.File.ReadAllText(@"src\Settings.cs");
            Ok(set.Contains("if (OvChartPerson == null || OvChartPerson != \"\" && !Safe.IsPersonId(OvChartPerson)) OvChartPerson = \"\";"), "OVPICK: a bad stored choice goes back to the main person");
            string ov = System.IO.File.ReadAllText(@"src\Overlay.cs");
            Ok(ov.Contains("string chartId = MainForm.ViewId(S.OvChartPerson, others.Select(p => p.P.Id), true);"), "OVPICK: the chart falls back to the main person if that person is no longer shown");
            Ok(ov.Contains("var vals = chartStore.Range(now - S.OvChartHours * 3600000L, now);") && !ov.Contains("var vals = main.Engine.Store.Range("), "OVPICK: the mini chart draws the chosen person's history");
            Ok(ov.Contains("PickChartPerson(e.Location)"), "OVPICK: a click (not a drag) on the overlay picks the person");
            Ok(ov.Contains("nameEl.Underline = true;") && ov.Contains("mn.Underline = true;"), "OVPICK: the charted person's name is underlined");
        }

    }
}
