// Statistics "80 of 90 days" (user feedback, 2026-12-24): how many days of the chosen period have readings, as the
// LibreLink app shows for its averages, so a short history is obvious without dividing the reading count by 288.
using System;
using System.Collections.Generic;
using System.Linq;

namespace GlucoPC.Tests
{
    static partial class Runner
    {
        /// <summary>Would fail if days without readings were counted, if a day with a single reading were not, or if the
        /// number of days in the period were off by one (a 90-day period is 90 days, not 91 calendar dates).</summary>
        static void Test_StatsDays_CountsDaysWithData()
        {
            long now = Gl.FromDate(new DateTime(2026, 4, 1, 12, 0, 0)), day = 86400000L;
            long from = now - 90 * day;
            // readings every 5 minutes in the last 80 days only
            var v = Run(now - 80 * day, now, 5, 120);
            var st = ReportCalc.Statistics(v, from, now, 70, 180, 0);
            Eq(80, st.DaysWithData, "DAYS: 80 of the last 90 days have readings");
            Eq(90, st.DaysTotal, "DAYS: a 90-day period has 90 days");
            // a single reading makes a day count; a gap of 10 whole days doesn't
            var sparse = new List<GlucoseValue>();
            for (int k = 0; k < 90; k++) if (k < 30 || k >= 40) sparse.Add(new GlucoseValue(now - k * day - 3600000L, 120));
            var s2 = ReportCalc.Statistics(sparse, from, now, 70, 180, 0);
            Eq(80, s2.DaysWithData, "DAYS: one reading a day counts; 10 empty days don't");
            // no readings
            var s3 = ReportCalc.Statistics(new List<GlucoseValue>(), from, now, 70, 180, 0);
            Ok(s3.DaysWithData == 0 && s3.DaysTotal == 90, "DAYS: no readings: 0 of 90 days");
            // a partial last block still counts as a day of the period ("All" from a first day's midnight)
            var s4 = ReportCalc.Statistics(v, now - 90 * day - 6 * 3600000L, now, 70, 180, 0);
            Eq(91, s4.DaysTotal, "DAYS: 90 days and 6 hours make 91 days");

            Eq("80 / 90", ReportCalc.DaysText(80, 90, "{0} / {1}"), "DAYS: the text puts days with data first");
            string mf = System.IO.File.ReadAllText(@"src\MainForm.cs");
            Ok(mf.Contains("I18n.T(\"{0} de {1} días\")") && mf.Contains("S.StatsHours <= 0 || S.StatsHours >= 48"),
                "DAYS: the Readings row shows days with data for periods of 2 days or more");
            string lang = I18n.Lang;
            try
            {
                foreach (var code in new[] { "en", "de", "fil", "fr", "it", "ja", "nl", "pl", "pt", "ru", "tr", "zh" })
                {
                    I18n.Init(code);
                    Ok(I18n.T("{0} de {1} días") != "{0} de {1} días" && I18n.T(MainForm.DaysNote) != MainForm.DaysNote, "DAYS: texts translated to " + code);
                }
            }
            finally { I18n.Init(lang); }
        }
    }
}
