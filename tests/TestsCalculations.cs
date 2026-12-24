// Calculation accuracy tests (GW-CALC-01 ... GW-CALC-09): units, ranges, episodes, time and coverage, GMI eligibility,
// report freshness, histogram bins and AGP limits. Synthetic readings only; times are built from local dates on this PC
// (the machine's time zone is never changed: zone-specific cases use TimeZoneInfo directly).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace GlucoPC.Tests
{
    static partial class Runner
    {
        const long Min1 = 60000L;

        static long LocalMs(int y, int mo, int d, int h, int mi)
        {
            return Gl.FromDate(new DateTime(y, mo, d, h, mi, 0, DateTimeKind.Local));
        }

        /// <summary>Readings of one value from start (inclusive) to end (exclusive), one every stepMin minutes.</summary>
        static List<GlucoseValue> Run(long start, long end, int stepMin, int mg)
        {
            var l = new List<GlucoseValue>();
            for (long t = start; t < end; t += stepMin * Min1) l.Add(new GlucoseValue(t, mg));
            return l;
        }

        static bool Near(double a, double b, double tol) { return Math.Abs(a - b) <= tol; }

        // ------------------------------------------------------------------ GW-CALC-06: explicit units

        static void Test_Calc06_ExplicitUnitsNeverGuess()
        {
            Eq(90, Gl.FromMmol(5.0), "CALC06: explicit 5.0 mmol/L is 90 mg/dL");
            Eq(360, Gl.FromMmol(20.0), "CALC06: explicit 20.0 mmol/L is 360 mg/dL");
            Eq(36, Gl.FromMmol(2.0), "CALC06: a valid low mmol/L value is kept (2.0 = 36)");
            Ok(!Gl.Valid(Gl.FromMgdl(20)), "CALC06: explicit 20 mg/dL fails the validity check");
            Eq(120, Gl.FromMgdl(120), "CALC06: explicit 120 mg/dL stays 120");
            Eq(0, Gl.FromMgdl(double.NaN), "CALC06: NaN mg/dL is not a reading");
            Eq(0, Gl.FromMmol(double.PositiveInfinity), "CALC06: infinite mmol/L is not a reading");
            Eq(0, Gl.FromMmol(-3), "CALC06: negative mmol/L is not a reading");
            Eq(0, Gl.FromMgdl(0), "CALC06: zero is not a reading");
            var gl = typeof(Gl);
            Ok(gl.GetMethod("ToMg", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static) == null
                && gl.GetMethod("IsMmol", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static) == null,
                "CALC06: no converter guesses the unit from the size of a value");
        }

        /// <summary>A fake Nightscout: /pebble answers pebble, the current entry answers current, the history answers history.</summary>
        static Reading NsFetch(string pebble, string current, string history, DataStore st, out List<string> reqs, bool iob = false)
        {
            using (var srv = new FakeServer(req =>
            {
                string path = req.Split(' ')[1];
                if (path.StartsWith("/pebble")) return pebble == null ? FakeServer.Reply(404, "{}") : FakeServer.Reply(200, pebble);
                if (path.StartsWith("/api/v1/entries/current.json")) return current == null ? FakeServer.Reply(404, "{}") : FakeServer.Reply(200, current);
                if (path.StartsWith("/api/v1/entries/sgv.json")) return FakeServer.Reply(200, history ?? "[]");
                return FakeServer.Reply(404, "{}");
            }))
            {
                var s = new AppSettings();
                s.NsUrl = "http://127.0.0.1:" + srv.Port;
                s.NsIobCob = iob;
                var src = new NightscoutSource();
                var r = src.Fetch(s, st);
                lock (srv.Requests) reqs = srv.Requests.ToList();
                if (r != null) Eq(src.Name, r.Source, "CALC06: the reading names its own source");
                return r;
            }
        }

        static void Test_Calc06_NightscoutPebbleUnits()
        {
            long t = Gl.Now() - 2 * Min1;
            List<string> reqs;
            // a known mg/dL error code (5 = sensor not ready) never becomes 90 mg/dL
            var r = NsFetch("{\"bgs\":[{\"sgv\":\"5\",\"datetime\":" + t + "}]}", "[]", "[]", new DataStore(), out reqs);
            Ok(r == null, "CALC06: Pebble error code 5 is not turned into a reading");
            Ok(reqs.Any(x => x.StartsWith("GET /pebble?units=mg")), "CALC06: GlucoWin asks Nightscout's Pebble endpoint for mg/dL");
            // a server that answers in mmol/L anyway (xDrip+ ignores the request): never read as mg/dL or guessed; the
            // entries API (mg/dL by contract) supplies the value, and IOB from the same moment is kept
            r = NsFetch("{\"bgs\":[{\"sgv\":\"5.9\",\"datetime\":" + t + ",\"iob\":1.5}]}", "[{\"sgv\":110,\"date\":" + t + "}]", "[]", new DataStore(), out reqs, true);
            Ok(r != null && r.Mgdl == 110, "CALC06: a non-mg/dL Pebble value falls back to the mg/dL entry");
            Ok(r != null && Near(r.Iob, 1.5, 1e-6), "CALC06: IOB of the same moment is kept on the fallback");
            // valid mg/dL Pebble value
            r = NsFetch("{\"bgs\":[{\"sgv\":\"120\",\"datetime\":" + t + "}]}", "[]", "[]", new DataStore(), out reqs);
            Ok(r != null && r.Mgdl == 120 && r.Time == t, "CALC06: a valid mg/dL Pebble value is read as is");
            // stale timestamp kept as the server's time, never re-stamped as now
            long old = Gl.Now() - 3 * 3600000L;
            r = NsFetch("{\"bgs\":[{\"sgv\":\"130\",\"datetime\":" + old + "}]}", "[]", "[]", new DataStore(), out reqs);
            Ok(r != null && r.Time == old, "CALC06: a stale reading keeps its own time");
            // missing, malformed, non-finite and conflicting values: no reading from them
            foreach (var bad in new[] { "{\"bgs\":[{\"datetime\":" + t + "}]}", "{\"bgs\":[{\"sgv\":\"abc\",\"datetime\":" + t + "}]}",
                "{\"bgs\":[{\"sgv\":\"NaN\",\"datetime\":" + t + "}]}", "{\"bgs\":[{\"sgv\":\"Infinity\",\"datetime\":" + t + "}]}", "not json" })
            {
                r = NsFetch(bad, "[{\"sgv\":3,\"date\":" + t + "}]", "[]", new DataStore(), out reqs);
                Ok(r == null, "CALC06: no reading from a bad Pebble value plus an error-code entry: " + bad);
            }
            // through storage: history entries with error codes or mmol/L numbers are not stored, valid ones are
            var st = new DataStore();
            NsFetch("{\"bgs\":[]}", "[{\"sgv\":110,\"date\":" + t + "}]",
                "[{\"sgv\":5,\"date\":" + (t - 10 * Min1) + "},{\"sgv\":5.5,\"date\":" + (t - 9 * Min1) + "},{\"sgv\":110,\"date\":" + (t - 8 * Min1) + "}]", st, out reqs);
            var stored = st.Range(0, long.MaxValue);
            Ok(stored.Count == 1 && stored[0].Mgdl == 110, "CALC06: only the valid mg/dL history entry is stored");
        }

        static object JsonOf(string s) { return Json.Parse(s); }

        static void Test_Calc06_MedtrumUnits()
        {
            var m = new MedtrumSource();
            var parse = typeof(MedtrumSource).GetMethod("ParseMonitor", BindingFlags.Instance | BindingFlags.NonPublic);
            Func<string, Reading> P = g => (Reading)parse.Invoke(m, new object[] {
                JsonOf("{\"monitorlist\":[{\"username\":\"p1\",\"sensor_status\":{\"glucose\":" + g + ",\"updateTime\":1767225600}}]}"), "p1" });
            var r = P("5.0");
            Ok(r != null && r.Mgdl == 90, "CALC06: Medtrum 5.0 (mmol/L) is 90 mg/dL");
            r = P("2.0");
            Ok(r != null && r.Mgdl == 36, "CALC06: Medtrum low 2.0 mmol/L kept");
            Ok(P("120") == null && m.LastError != "", "CALC06: Medtrum 120 is not guessed to be mg/dL: shown unavailable with a reason");
            Ok(P("1.9") == null, "CALC06: Medtrum below the valid range: not a reading");
            Ok(P("0") == null, "CALC06: Medtrum 0 (no value) is not a reading");
            Ok(P("-4") == null, "CALC06: Medtrum negative: not a reading");
            Ok(P("\"x\"") == null, "CALC06: Medtrum malformed: not a reading");

            var rows = Json.Arr(JsonOf("{\"data\":[[0,1767225600,0,5.5],[0,1767225660,0,120],[0,1767225720,0,0],[0,1767225780,0,\"x\"],[0,1767225840]]}"), "data");
            var list = MedtrumSource.ParseGraph(rows, 0);
            Ok(list.Count == 1 && list[0].Mgdl == 99 && list[0].Time == 1767225600000L, "CALC06: Medtrum history keeps only valid mmol/L values (5.5 = 99)");
        }

        // ------------------------------------------------------------------ GW-CALC-02: mutually exclusive ranges

        static readonly int[] Controls = { 50, 54, 69, 70, 140, 180, 181, 250, 275 };

        static List<GlucoseValue> Vals(params int[] mg)
        {
            long t0 = LocalMs(2026, 1, 10, 8, 0);
            return mg.Select((x, i) => new GlucoseValue(t0 + i * 5 * Min1, x)).ToList();
        }

        static void Test_Calc02_EveryValueInOneBand()
        {
            int[] at = { 53, 54, 69, 70, 180, 181, 250, 251 };
            int[] want = { -2, -1, -1, 0, 0, 1, 1, 2 };
            for (int i = 0; i < at.Length; i++) Eq(want[i], Stats.Band(at[i], 70, 180), "CALC02: band of " + at[i] + " at 70-180");
            Eq(0, Stats.Band(52, 50, 180), "CALC02: 52 at 50-180 is in range only");
            Eq(0, Stats.Band(275, 70, 300), "CALC02: 275 at 70-300 is in range only");
            foreach (var tg in new[] { new[] { 70, 180 }, new[] { 50, 180 }, new[] { 70, 300 } })
            {
                var s = Stats.Compute(Vals(Controls), tg[0], tg[1]);
                double sum = s.VeryLow + s.Low + s.InRange + s.High + s.VeryHigh;
                Ok(Near(sum, 100, 1e-9), "CALC02: percentages add up to 100 at " + tg[0] + "-" + tg[1] + " (got " + sum + ")");
                Eq(9, s.Counts.Sum(), "CALC02: every value counted once at " + tg[0] + "-" + tg[1]);
            }
            var s5 = Stats.Compute(Vals(Controls), 50, 180);
            Eq(6, s5.Counts[2], "CALC02: at 50-180, 50 54 69 70 140 180 are in range");
        }

        static void Test_Calc02_RegressionControls()
        {
            var s = Stats.Compute(Vals(Controls), 70, 180);
            Ok(Near(s.Avg, 141, 1e-6), "CALC: control mean 141");
            Ok(Near(s.Sd, 80.98971128, 1e-6), "CALC: control population SD");
            Ok(Near(s.Cv, 57.43951155, 1e-6), "CALC: control CV");
            Ok(Near(s.Gmi, 6.68272, 1e-6), "CALC: control raw GMI before eligibility");
            Eq("1/2/3/2/1", string.Join("/", s.Counts), "CALC: control counts very low ... very high at 70-180");
            Ok(Near(Stats.GmiMmolMol(6.68272), 10.929 * (6.68272 - 2.15), 1e-9), "CALC: IFCC conversion unchanged");
            Ok(Near(Gl.Factor, 18.0182, 1e-4), "CALC: conversion factor 18.0182");
            var d = new DataStore();
            long t0 = LocalMs(2026, 1, 10, 8, 0);
            d.Add(new[] { new GlucoseValue(t0, 100) });
            Ok(Near(d.Delta(t0 + 6 * Min1, 112, true), 10, 1e-4), "CALC: 100 to 112 in 6 minutes = +10 per 5 minutes");
        }

        static void Test_Calc02_InvalidTargetsAndEmpty()
        {
            Ok(!Stats.TargetsValid(160, 120), "CALC02: reversed targets are invalid");
            Ok(!Stats.TargetsValid(120, 120), "CALC02: equal targets are invalid");
            Ok(Stats.TargetsValid(70, 180), "CALC02: ordered targets are valid");
            var s = Stats.Compute(Vals(Controls), 160, 120);
            Ok(!s.TargetsOk && !s.Available, "CALC02: statistics with reversed targets are unavailable");
            Ok(double.IsNaN(s.InRange) && s.Counts.Sum() == 0, "CALC02: no band percentages with reversed targets (never 111 %)");
            Ok(Near(s.Avg, 141, 1e-6), "CALC02: the mean does not depend on the targets");
            var e = Stats.Compute(new List<GlucoseValue>(), 70, 180);
            Ok(!e.Available && double.IsNaN(e.InRange), "CALC02: empty data is unavailable, not 0 %");
            var bad = new AppSettings(); bad.TargetMin = 160; bad.TargetMax = 120;
            Ok(Safe.SettingsProblems(bad).Any(x => x.StartsWith("TargetMin")), "CALC02: an imported file with reversed targets is refused");
            bad.TargetMin = 120; bad.TargetMax = 120;
            Ok(Safe.SettingsProblems(bad).Any(x => x.StartsWith("TargetMin")), "CALC02: an imported file with equal targets is refused");
            Ok(!Safe.SettingsProblems(new AppSettings()).Any(), "CALC02: default settings still import");
        }

        static void Test_Calc02_LabelsShowRealIntervals()
        {
            Eq("< 54|54 – 69|70 – 180|181 – 250|> 250", string.Join("|", Enumerable.Range(-2, 5).Select(b => Stats.BandLabel(b, 70, 180, false))), "CALC02: labels at 70-180");
            Ok(Stats.BandEmpty(-1, 50, 180) && !Stats.BandEmpty(-2, 50, 180), "CALC02: at 50-180 the low band is empty, very low is below 50");
            Eq("< 50", Stats.BandLabel(-2, 50, 180, false), "CALC02: very low label at 50-180");
            Ok(Stats.BandEmpty(1, 70, 300) && Stats.BandLabel(2, 70, 300, false) == "> 300", "CALC02: at 70-300 the high band is empty, very high is above 300");
            var c0 = System.Threading.Thread.CurrentThread.CurrentCulture;
            System.Threading.Thread.CurrentThread.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
            try { Eq("3.0 – 3.8", Stats.BandLabel(-1, 70, 180, true), "CALC02: low label in mmol/L uses the values shown"); }
            finally { System.Threading.Thread.CurrentThread.CurrentCulture = c0; }
        }

        static readonly string[] CalcTexts = {
            "Nota", "(en curso)", "(continúa después del periodo)", "Rango objetivo no válido",
            "El mínimo debe ser menor que el máximo. Este cambio no se guarda hasta corregirlo.",
            "El rango objetivo guardado no es válido: el mínimo no es menor que el máximo. Corrígelo aquí; mientras tanto no se muestran porcentajes por rango." };

        static void Test_Calc_NewTextsTranslated()
        {
            string lang = I18n.Lang;
            var cul = System.Threading.Thread.CurrentThread.CurrentCulture; var ui = System.Threading.Thread.CurrentThread.CurrentUICulture; var dcul = System.Globalization.CultureInfo.DefaultThreadCurrentCulture;
            try
            {
                foreach (var code in new[] { "en", "de", "fil", "fr", "it", "ja", "nl", "pl", "pt", "ru", "tr", "zh" })
                {
                    I18n.Init(code);
                    foreach (var es in CalcTexts)
                        Ok(I18n.T(es) != es || code == "it" && es == "Nota" || code == "pt" && es == "Nota", "CALC: \"" + es + "\" is translated in " + code);
                }
            }
            finally { I18n.Init(lang); System.Threading.Thread.CurrentThread.CurrentCulture = cul; System.Threading.Thread.CurrentThread.CurrentUICulture = ui; System.Globalization.CultureInfo.DefaultThreadCurrentCulture = dcul; }
        }

        // ------------------------------------------------------------------ GW-CALC-01: episodes from actual intervals

        static Calc.DayEpisodes EpDays(List<GlucoseValue> v, DateTime first, int days, long now)
        {
            return Calc.EpisodesByDay(v, first, days, 70, 180, now, 0);
        }

        static void Test_Calc01_EpisodeLengthFromIntervals()
        {
            var day = new DateTime(2026, 1, 10);
            long a = LocalMs(2026, 1, 10, 8, 0), b = LocalMs(2026, 1, 10, 8, 30), c = LocalMs(2026, 1, 10, 8, 46);
            foreach (int mg in new[] { 60, 220 })
                foreach (int step in new[] { 1, 5, 15 })
                {
                    var v = Run(a, b, step, mg).Concat(Run(b, c, step, 100)).ToList();
                    var e = EpDays(v, day, 1, LocalMs(2026, 1, 10, 12, 0));
                    bool low = mg < 70;
                    Eq(1, low ? e.LowN[0] : e.HighN[0], "CALC01: one episode at " + mg + " every " + step + " min");
                    Eq(30L, (low ? e.LowMs[0] : e.HighMs[0]) / Min1, "CALC01: 30 minutes at " + mg + " every " + step + " min");
                    Eq(0, low ? e.HighN[0] : e.LowN[0], "CALC01: no episode in the other direction");
                }
        }

        static void Test_Calc01_FifteenMinuteMinimum()
        {
            var day = new DateTime(2026, 1, 10);
            long a = LocalMs(2026, 1, 10, 8, 0);
            foreach (int len in new[] { 14, 15, 16 })
            {
                var v = Run(a, a + len * Min1, 1, 60).Concat(Run(a + len * Min1, a + (len + 20) * Min1, 1, 100)).ToList();
                var e = EpDays(v, day, 1, LocalMs(2026, 1, 10, 12, 0));
                Eq(len >= 15 ? 1 : 0, e.LowN[0], "CALC01: " + len + " minutes low " + (len >= 15 ? "is" : "is not") + " an episode");
            }
        }

        static void Test_Calc01_GapsAreUnknown()
        {
            var day = new DateTime(2026, 1, 10);
            long t7 = LocalMs(2026, 1, 10, 7, 0), t8 = LocalMs(2026, 1, 10, 8, 0), t830 = LocalMs(2026, 1, 10, 8, 30);
            var v = Run(t7, t8, 5, 100);
            v.Add(new GlucoseValue(t8, 60));
            v.Add(new GlucoseValue(t830, 60));
            v.AddRange(Run(t830 + 5 * Min1, t830 + 60 * Min1, 5, 100));
            var e = EpDays(v, day, 1, LocalMs(2026, 1, 10, 12, 0));
            Eq(0, e.LowN[0], "CALC01: two isolated lows 30 min apart on a 5-minute stream are no 35-minute episode");
            // a direct jump from low to high ends the low episode; the high one starts
            long t9 = LocalMs(2026, 1, 10, 9, 0);
            v = Run(t9, t9 + 20 * Min1, 1, 60).Concat(Run(t9 + 20 * Min1, t9 + 40 * Min1, 1, 260)).Concat(Run(t9 + 40 * Min1, t9 + 50 * Min1, 1, 100)).ToList();
            e = EpDays(v, day, 1, LocalMs(2026, 1, 10, 12, 0));
            Ok(e.LowN[0] == 1 && e.LowMs[0] == 20 * Min1 && e.HighN[0] == 1 && e.HighMs[0] == 20 * Min1, "CALC01: low then high directly: 20 min each, nothing counted as normal");
            // missing recovery: the last low reading counts one interval, never up to now
            v = Run(t9, t9 + 21 * Min1, 1, 60);
            e = EpDays(v, day, 1, LocalMs(2026, 1, 10, 12, 0));
            Ok(e.LowN[0] == 1 && e.LowMs[0] == 21 * Min1 && !e.Ongoing[0], "CALC01: missing recovery: 21 min, not extended to now");
            // still low at the latest reading, now 30 s later: ongoing, never past now
            e = EpDays(v, day, 1, t9 + 20 * Min1 + 30000);
            Ok(e.LowN[0] == 1 && e.LowMs[0] == 20 * Min1 + 30000 && e.Ongoing[0], "CALC01: ongoing episode ends at now and is marked ongoing");
            // a final isolated low point is no episode
            v = Run(t9, t9 + 30 * Min1, 5, 100);
            v.Add(new GlucoseValue(t9 + 30 * Min1, 60));
            e = EpDays(v, day, 1, LocalMs(2026, 1, 10, 12, 0));
            Eq(0, e.LowN[0], "CALC01: a final isolated low point is not an episode");
        }

        static void Test_Calc01_Midnight()
        {
            long a = LocalMs(2026, 1, 10, 23, 50), b = LocalMs(2026, 1, 11, 0, 20);
            var v = Run(a - 30 * Min1, a, 1, 100).Concat(Run(a, b, 1, 60)).Concat(Run(b, b + 30 * Min1, 1, 100)).ToList();
            long now = LocalMs(2026, 1, 11, 12, 0);
            var e = EpDays(v, new DateTime(2026, 1, 10), 2, now);
            Ok(e.LowN[0] == 1 && e.LowMs[0] == 30 * Min1 && e.LowN[1] == 0, "CALC01: 23:50-00:20 counts once, 30 min, on the day it starts");
            e = EpDays(v, new DateTime(2026, 1, 11), 1, now);
            Eq(0, e.LowN[0], "CALC01: a report starting at midnight does not count an episode that started the day before");
            e = EpDays(v, new DateTime(2026, 1, 10), 1, now);
            Ok(e.LowN[0] == 1 && e.LowMs[0] == 10 * Min1 && e.Clipped[0], "CALC01: a report ending at midnight shows 10 min, marked as continuing");
        }
    }
}
