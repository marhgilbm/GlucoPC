using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace GlucoPC.Tests
{
    // Owner decisions on the v2.10.1 comprehensive hardening (D04-c, D05, G09, GW-12, GW-13): regression tests.
    // Synthetic readings and settings only; no network, no real accounts.
    partial class Runner
    {
        // ---------- D05: the GMI is shown only with enough data ----------

        const long H5Now = 1800000000000L; // a fixed instant, so the tests don't depend on the clock
        const long Day = 86400000L;

        /// <summary>A reading every 5 minutes from <paramref name="from"/> to <paramref name="to"/>.</summary>
        static List<GlucoseValue> Every5Min(long from, long to, int mgdl = 140)
        {
            var l = new List<GlucoseValue>();
            for (long t = from; t <= to; t += 300000) l.Add(new GlucoseValue(t, mgdl));
            return l;
        }

        static void Test_H5_D05_GmiNeedsEnoughData()
        {
            long from = H5Now - 14 * Day;
            Eq(14, Stats.GmiMinDays, "the GMI needs 14 days, the same rule as the GMI by day report");
            Eq(0.7, Stats.GmiMinCoverage, "and readings standing for 70 % of the window's time");
            string mf = File.ReadAllText(@"src\MainForm.cs");
            // GW-CALC-04 changed how this is checked, not the thresholds: 14 days and 70 % stay, but coverage is now
            // real elapsed time (Calc.Gmi) rather than 15-minute periods, and both GMI views call the same function, so
            // the two rules agree by construction instead of by two copies of the same numbers.
            // GW-CALC-10 moved the per-day loop into ReportCalc, the path the export shares
            string rc = File.ReadAllText(@"src\ReportCalc.cs");
            Ok(mf.Contains("gmiDays = ReportCalc.GmiByDay(")
                && rc.Contains("var r = Calc.Gmi(Between(sorted, from - Calc.ContextMs, to + Calc.ContextMs), from, to, now, cadenceMs);")
                && rc.Contains("long from = Calc.DayWindowStart(day), to = Calc.DayWindowEnd(day);"), "the GMI by day report uses the shared rule over each day's 14 calendar days");

            Ok(Stats.GmiSufficient(Every5Min(from, H5Now), from, H5Now), "14 full days: the GMI is shown");
            // the shortest window is the GMI by day report's: 13 full calendar days plus today so far
            long edge = Stats.GmiLatestStart(H5Now);
            Eq(Gl.FromDate(Gl.Local(H5Now).Date.AddDays(-13)), edge, "the shortest window starts at midnight 13 days before today");
            Ok(Stats.GmiSufficient(Every5Min(edge, H5Now), edge, H5Now), "13 full days plus today so far, fully covered: shown, as in the GMI by day report");
            Ok(!Stats.GmiSufficient(Every5Min(edge + 900000, H5Now), edge + 900000, H5Now), "starting 15 minutes later: Insufficient data");
            Ok(!Stats.GmiSufficient(Every5Min(H5Now - 12 * Day, H5Now), H5Now - 12 * Day, H5Now), "12 full days: not enough (Insufficient data)");
            Ok(!Stats.GmiSufficient(Every5Min(H5Now - 7 * Day, H5Now), H5Now - 7 * Day, H5Now), "the 7-day range never shows a GMI");
            // coverage: 10 of 14 days (71 %) is enough, 9.5 of 14 days (68 %) is not
            Ok(Stats.GmiSufficient(Every5Min(H5Now - 10 * Day, H5Now), from, H5Now), "readings in 71 % of the window: shown");
            Ok(!Stats.GmiSufficient(Every5Min(H5Now - 9 * Day - Day / 2, H5Now), from, H5Now), "readings in 68 % of the window: Insufficient data");
            // repeated readings in the same 15 minutes count once
            var dup = Every5Min(H5Now - 9 * Day - Day / 2, H5Now);
            dup.AddRange(dup.ToList()); dup.AddRange(dup.ToList());
            Ok(!Stats.GmiSufficient(dup, from, H5Now), "repeating readings doesn't turn too little data into enough");
            // one reading per hour over 14 days covers only a quarter of the periods
            var hourly = new List<GlucoseValue>();
            for (long t = from; t <= H5Now; t += 3600000) hourly.Add(new GlucoseValue(t, 140));
            Ok(!Stats.GmiSufficient(hourly, from, H5Now), "a reading an hour (25 % of the periods) is not enough");
            // order does not matter
            var shuffled = Every5Min(from, H5Now);
            var rnd = new Random(7);
            shuffled = shuffled.OrderBy(x => rnd.Next()).ToList();
            Ok(Stats.GmiSufficient(shuffled, from, H5Now), "readings out of order are counted the same");
            // readings outside the window, or not valid glucose values, don't count
            var outside = Every5Min(from - 30 * Day, from - 1);
            outside.AddRange(Every5Min(H5Now - 9 * Day, H5Now));
            Ok(!Stats.GmiSufficient(outside, from, H5Now), "readings before the window don't make up for missing ones in it");
            var invalid = Every5Min(from, H5Now, 0);
            Ok(!Stats.GmiSufficient(invalid, from, H5Now), "invalid glucose values are not counted as data");
            // bad windows
            Ok(!Stats.GmiSufficient(null, from, H5Now), "no readings: not enough");
            Ok(!Stats.GmiSufficient(new List<GlucoseValue>(), from, H5Now), "an empty history: not enough");
            Ok(!Stats.GmiSufficient(Every5Min(from, H5Now), 0, H5Now), "a window without a start (no stored reading): not enough");
            Ok(!Stats.GmiSufficient(Every5Min(from, H5Now), H5Now, from), "a window that ends before it starts: not enough");

            // the GMI formula itself is unchanged
            var st = Stats.Compute(new List<GlucoseValue> { new GlucoseValue(H5Now, 100), new GlucoseValue(H5Now + 300000, 200) }, 70, 180);
            Ok(Math.Abs(st.Gmi - (3.31 + 0.02392 * 150)) < 1e-9, "the GMI formula is unchanged (3.31 + 0.02392 × mean mg/dL)");
            Ok(!st.GmiOk, "Compute alone never claims there is enough data");

            // the Statistics card applies the rule and shows "Insufficient data" otherwise
            Ok(mf.Contains("statsCache = ReportCalc.Statistics(") && rc.Contains("var g = Calc.Gmi(clean, from, now, now, cadenceMs);") && rc.Contains("st.GmiOk = g.Ok;")
                && mf.Contains("long from = Calc.StatsWindowStart(S.StatsHours, now, Engine.Store.FirstTime);"), "the Statistics card checks the data with the shared rule before showing the GMI, its window not moved to the first reading");
            Ok(mf.Contains("st.GmiOk ? new[] { \"GMI\"") && mf.Contains(": new[] { \"GMI\", I18n.T(\"Datos insuficientes\"), \"\" }"), "without enough data it shows Insufficient data instead of a number");
        }

        // ---------- D04-c: a visual-only alarm can be seen when the overlay is off ----------

        static IEnumerable<Control> AllControls(Control c)
        {
            foreach (Control x in c.Controls) { yield return x; foreach (var y in AllControls(x)) yield return y; }
        }

        static void Test_H5_D04c_VisualAlarmFallback()
        {
            var s = new AppSettings();
            var cfg = s.Alarm(AlarmTypes.Low);
            string saved = cfg.Mode;
            cfg.Mode = "both"; s.AlarmSilent = false;
            Eq("both", MainForm.AlarmMode(s, cfg), "an alarm set to sound and animation");
            cfg.Mode = "sound";
            Eq("sound", MainForm.AlarmMode(s, cfg), "an alarm set to sound only");
            cfg.Mode = "";
            Eq("both", MainForm.AlarmMode(s, cfg), "an alarm without a mode uses sound and animation");
            s.AlarmSilent = true; cfg.Mode = "both";
            Eq("visual", MainForm.AlarmMode(s, cfg), "the general silent setting makes every alarm visual only");
            s.AlarmSilent = false; cfg.Mode = saved;

            // the real fallback logic, with a pretend overlay and windows that are created but never put on screen
            bool overlayOn = false;
            int made = 0, userClosed = 0;
            Form last = null;
            var rd = new Reading { Time = Gl.Now(), Mgdl = 62, Rate = -1 };
            var fb = new VisualAlarmFallback(() => overlayOn,
                (t, rr, n) => { made++; last = new Form { Text = t + "|" + rr.Mgdl + "|" + n }; return last; },
                w => { var h = w.Handle; },
                () => userClosed++);
            fb.Start(AlarmTypes.Low, rd, "Ana");
            Eq(1, made, "overlay off: a visual-only alarm opens the window");
            Ok(fb.WindowOpen && last.Text == AlarmTypes.Low + "|62|Ana", "for that alarm, reading and person");
            fb.Update(); fb.Update();
            Eq(1, made, "never a second window for the same alarm (settings changes call Update)");
            var w1 = last;
            fb.End();
            Ok(!fb.WindowOpen && w1.IsDisposed && fb.Alarm == null, "when the alarm condition ends, its window closes (like the animation stops)");
            Eq(0, userClosed, "an alarm ending by itself is not counted as the user's close");
            fb.End();
            Ok(!fb.WindowOpen, "ending twice is harmless");

            overlayOn = true;
            fb.Start(AlarmTypes.High, rd, null);
            Eq(1, made, "overlay on: no window, the animation shows the alarm");
            Eq(AlarmTypes.High, fb.Alarm, "the alarm is still in progress");
            overlayOn = false;
            fb.Update();
            Eq(2, made, "turning the overlay off during the alarm opens the window");
            last.Close();
            Eq(1, userClosed, "closing the window yourself ends the alarm, once");
            Ok(fb.Alarm == null && !fb.WindowOpen, "and forgets it");
            fb.Update();
            Eq(2, made, "a dismissed alarm doesn't come back when settings change");

            fb.Start(AlarmTypes.Low, rd, null);
            var w3 = last;
            fb.Start(AlarmTypes.VeryLow, rd, null);
            Eq(4, made, "a new alarm opens its own window");
            Ok(w3.IsDisposed && fb.WindowOpen && fb.Alarm == AlarmTypes.VeryLow, "and replaces the earlier one");
            Eq(1, userClosed, "replacing a window is not counted as the user's close");
            fb.End();

            // the window that is shown: the alarm, the reading and why it appears; snoozing still works
            int snoozed = 0;
            var r = new Reading { Time = Gl.Now(), Mgdl = 62, Rate = -1 };
            using (var f = new AlarmForm(s, m => snoozed = m, AlarmTypes.Low, r, s.Alarm(AlarmTypes.Low), null, "NOTE-TEXT"))
            {
                var all = AllControls(f).ToList();
                var note = all.FirstOrDefault(c => c.Name == "note");
                Ok(note != null && note.Text == "NOTE-TEXT", "the fallback window says why it appears");
                Ok(all.Any(c => c is Label && c.Text.Contains(Gl.Fmt(62, s.UseMmol))), "it shows the reading");
                var btn = all.FirstOrDefault(c => c.Text == "1 h");
                Ok(btn != null, "it has the snooze buttons");
                if (btn != null) { btn.GetType().GetMethod("OnClick", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(btn, new object[] { EventArgs.Empty }); }
                Eq(60, snoozed, "snoozing from the window snoozes for the time chosen");
            }
            using (var f = new AlarmForm(s, m => { }, AlarmTypes.Low, r, s.Alarm(AlarmTypes.Low), null, null))
                Ok(!AllControls(f).Any(c => c.Name == "note"), "an ordinary alarm window has no note");

            string mf = File.ReadAllText(@"src\MainForm.cs");
            int visual = mf.IndexOf("if (mode == \"visual\")", StringComparison.Ordinal);
            int fallback = mf.IndexOf("Fallback.Start(type, r, name);", StringComparison.Ordinal);
            int sound = mf.IndexOf("AlarmSound.Play(cfg);", StringComparison.Ordinal);
            Ok(visual > 0 && fallback > visual && fallback < sound, "a visual-only alarm starts the fallback before returning, without playing a sound");
            Ok(mf.Contains("            Fallback.Update();\r\n") || mf.Contains("            Fallback.Update();\n"), "settings changes (turning the overlay off) update the fallback");
            Ok(mf.Contains("if (a != null && !mgr.Active.Contains(a)) { Fallback.End(); AlarmDone(); }"), "the window closes when the alarm condition ends");
            Ok(mf.Contains("if (Fallback.Alarm != null) { Fallback.End(); AlarmDone(); }"), "snoozing ends the visual alarm and its window");
            Ok(mf.Contains("bool OverlayShowing { get { return S.OvEnabled && overlay != null && overlay.Visible; } }"), "the overlay counts as showing only when it is on and visible");
        }

        // ---------- G09: the website runs only its own script ----------

        static void Test_H5_G09_WebsiteContentSecurityPolicy()
        {
            var pages = Directory.GetFiles("docs", "*.html", SearchOption.AllDirectories);
            Ok(pages.Length >= 7, "the website pages are found (" + pages.Length + ")");
            foreach (var p in pages)
            {
                string t = File.ReadAllText(p, Encoding.UTF8).Replace("\r\n", "\n");
                var csp = Regex.Matches(t, "<meta http-equiv=\"Content-Security-Policy\" content=\"([^\"]*)\">");
                Eq(1, csp.Count, p + ": one Content-Security-Policy");
                if (csp.Count != 1) continue;
                string pol = csp[0].Groups[1].Value;
                int firstScript = t.IndexOf("<script", StringComparison.Ordinal);
                Ok(firstScript < 0 || csp[0].Index < firstScript, p + ": the policy comes before any script");
                foreach (var d in new[] { "default-src 'none'", "base-uri 'none'", "form-action 'none'", "img-src 'self'" })
                    Ok(pol.Contains(d), p + ": the policy has " + d);
                string scriptSrc = Regex.Match(pol, "script-src ([^;]*)").Groups[1].Value;
                Ok(scriptSrc.Length > 0 && !scriptSrc.Contains("unsafe") && !scriptSrc.Contains("http") && !scriptSrc.Contains("*"), p + ": scripts are allowed only by fingerprint");
                foreach (Match m in Regex.Matches(t, "<script([^>]*)>(.*?)</script>", RegexOptions.Singleline))
                {
                    Ok(!m.Groups[1].Value.Contains("src"), p + ": no script is loaded from a file or another site");
                    string h = "'sha256-" + Convert.ToBase64String(SHA256.Create().ComputeHash(new UTF8Encoding(false).GetBytes(m.Groups[2].Value))) + "'";
                    Ok(scriptSrc.Contains(h), p + ": the policy allows its script (its fingerprint is " + h + ")");
                }
                Ok(!Regex.IsMatch(t, "<[a-z][^>]*\\son[a-z]+\\s*=", RegexOptions.IgnoreCase), p + ": no inline event handlers (the policy would block them)");
                Ok(!Regex.IsMatch(t, "<(script|img|iframe|object|embed|video|audio|source)[^>]*src=\"(https?:)?//", RegexOptions.IgnoreCase), p + ": no pictures, frames or scripts from other sites");
                Ok(!Regex.IsMatch(t, "<link[^>]*rel=\"stylesheet\"[^>]*href=\"(https?:)?//", RegexOptions.IgnoreCase), p + ": no style sheets from other sites");
            }
            Ok(File.ReadAllText(@"tools\build-legal-pages.ps1").Contains("Content-Security-Policy"), "the legal page generator writes the policy");
        }

        // ---------- GW-12: Privacy Policy 1.2 ----------

        static void Test_H5_GW12_PrivacyPolicy12()
        {
            const string h12 = "184019b00dde2cac09ded99897bc94b403c049ea9dc6ce75eaa318240e68fe2b";
            Eq(h12, LegalDoc.Hash(File.ReadAllBytes(@"legal\privacy\v1.2\en.md")), "the approved Privacy Policy 1.2 text");
            string m = File.ReadAllText(@"legal\manifest.json");
            Ok(Regex.IsMatch(m, "\"version\": \"1.2\", \"language\": \"en\", \"status\": \"approved\", \"effectiveDate\": \"2026-12-21\", \"current\": false"), "1.2 stays listed, approved, no longer current (1.3 replaced it)");
            Ok(Regex.IsMatch(m, "\"version\": \"1.1\", \"language\": \"en\", \"status\": \"approved\", \"effectiveDate\": \"2026-12-21\", \"current\": false"), "1.1 stays listed, approved, no longer current");
            Ok(Regex.IsMatch(m, "\"version\": \"1.0\", \"language\": \"en\", \"status\": \"approved\", \"effectiveDate\": \"2026-12-21\", \"current\": false"), "1.0 stays listed");
            // every approved version keeps its own page and exact text on the website
            foreach (var v in new[] { new[] { "1.0", "01f962d5675c3e44779f37cb26933f151525dddcc03f9f935cdecfe1c87e8c5a" },
                                      new[] { "1.1", "23f28b6dff07554f6f47ee8b177e1b721c4dd00eea831be66ffb41d3119a4cb5" },
                                      new[] { "1.2", h12 } })
            {
                Eq(v[1], LegalDoc.Hash(File.ReadAllBytes(@"docs\privacy\v" + v[0] + @"\en.md")), "the website's exact text of Privacy " + v[0]);
                Ok(File.ReadAllText(@"docs\privacy\v" + v[0] + @"\index.html").Contains("data-sha256=\"" + v[1] + "\""), "the page of Privacy " + v[0] + " shows that text");
            }
            string t = File.ReadAllText(@"legal\privacy\v1.2\en.md");
            Ok(!t.Contains("DRAFT FOR OWNER APPROVAL") && !t.Contains("(draft)") && !t.Contains("[set when approved]"), "no draft markers are left");
        }

        // ---------- GW-13: intended use instead of a classification claim ----------

        static void Test_H5_GW13_IntendedUseWording()
        {
            const string en = "GlucoWin is an independent, supplementary informational display.";
            const string enRest = "It is not designed or intended for diagnosis, treatment decisions, primary glucose monitoring or emergency alerts. Keep using your official CGM app, receiver or meter.";
            const string es = "GlucoWin es una pantalla informativa complementaria e independiente.";
            const string enShort = "Supplementary informational display only. Not for diagnosis, treatment decisions, primary monitoring or emergency alerts.";
            var files = new Dictionary<string, string[]> {
                { "README.md", new[] { en, enRest } }, { "README.es.md", new[] { es } }, { "LEEME.md", new[] { es } },
                { @"docs\index.html", new[] { en, enRest } }, { @"docs\SOURCES.md", new[] { en } }, { @"docs\PHONEBOX.md", new[] { en } },
                { @"docs\PHONEBOX.es.md", new[] { es } },
                { "SECURITY.md", new[] { "GlucoWin is a supplementary informational display, not a primary monitoring or alerting system." } },
                { @"tools\build-legal-pages.ps1", new[] { enShort } }, { @"docs\terms\index.html", new[] { enShort } }, { @"docs\privacy\index.html", new[] { enShort } },
                { @"src\Pages.cs", new[] { "Solo es una pantalla informativa complementaria. No sirve para diagnosticar, decidir tratamientos, monitorizar la glucosa como sistema principal ni dar alertas de emergencia." } } };
            foreach (var f in files)
            {
                string t = File.ReadAllText(f.Key, Encoding.UTF8);
                Ok(t.IndexOf("medical device", StringComparison.OrdinalIgnoreCase) < 0 && t.IndexOf("dispositivo médico", StringComparison.OrdinalIgnoreCase) < 0, f.Key + ": no longer claims a medical-device classification");
                foreach (var want in f.Value) Ok(t.Contains(want), f.Key + ": has the approved intended-use wording");
            }
            // the warnings to keep using the official app stay, and the approved legal texts are untouched (pinned elsewhere)
            Ok(File.ReadAllText("README.md").Contains("Don't use GlucoWin as your only alarm, especially at night."), "the README still warns not to rely on GlucoWin's alarms");
            string en781 = File.ReadAllLines(@"lang\en.txt").FirstOrDefault(l => l.StartsWith("781|"));
            Eq("781|" + enShort, en781, "the About text in English is the approved short wording");
        }
    }
}
