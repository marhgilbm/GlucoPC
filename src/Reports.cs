using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace GlucoPC
{
    // Reports card views that work over a date range (dayStart to dayEnd, both included): stacked in-range bars (by day,
    // by hour of day, by day of the week), the glucose profile (AGP) and lows and highs by day.
    partial class MainForm
    {
        /// <summary>Where a report's graph goes: under the drop-down (and date) rows, inside the card's margins.</summary>
        RectangleF DayPlotRect()
        {
            return new RectangleF(Theme.S(16), dayTop, DayW - Theme.S(36), DayH - dayTop - Theme.S(14));
        }

        void DayNoData(Graphics g, RectangleF rc, string es)
        {
            string s = I18n.T(es);
            Txt(g, s, Theme.Base, Theme.Dim, rc.X + rc.Width / 2 - TextW(s, Theme.Base) / 2, rc.Y + rc.Height / 2 - Theme.S(10));
        }

        List<GlucoseValue> DayRangeValues()
        {
            return RRange(Gl.FromDate(dayStart), Gl.FromDate(dayEnd.AddDays(1)) - 1);
        }

        /// <summary>Key for a report's cache: the dates, the store's key (it changes with every change to the readings and
        /// differs between people, GW-CALC-07), the time zone and the target range. Read before the readings.</summary>
        string DayDataKey()
        {
            return dayStart.Ticks + "|" + dayEnd.Ticks + "|" + RKey + "|" + Gl.ZoneKey() + "|" + S.TargetMin + "|" + S.TargetMax;
        }

        /// <summary>Label spacing that does not overlap: every k-th of n slots, k a "round" step (1, 2, 3, 4, 6, 12...).</summary>
        static int LabelEvery(float slot, float labelW, int[] steps)
        {
            foreach (int s in steps) if (slot * s >= labelW) return s;
            return steps[steps.Length - 1];
        }

        /// <summary>Stacked bars of the share of covered time below (bottom), within (middle) and above (top) the target
        /// range, one per slot (an hour, a weekday) (GW-CALC-03: time, so a stretch with a reading every minute doesn't
        /// outweigh one with a reading every 15). label: the axis text of a slot; every: how many slots between labels
        /// (fromEnd: counted back from the last slot, which always shows). Hovering a bar shows its split, when, an optional
        /// extra line, the exact number of readings and the slot's time with no data.</summary>
        void PaintStacked(Graphics g, Calc.TimeBands[] slots, Func<int, string> label, Func<float, float, int> every,
            bool fromEnd, Func<int, string> when, Func<int, string> extra)
        {
            var rc = DayPlotRect();
            int n = slots.Length;
            Func<int, long> tLow = k => slots[k].BandMs[0] + slots[k].BandMs[1], tIn = k => slots[k].BandMs[2],
                tHigh = k => slots[k].BandMs[3] + slots[k].BandMs[4];
            if (!Stats.TargetsValid(S.TargetMin, S.TargetMax)) { DayNoData(g, rc, "Rango objetivo no válido"); return; }
            if (!Enumerable.Range(0, n).Any(k => slots[k].CoveredMs > 0)) { DayNoData(g, rc, "Sin datos en este periodo"); return; }
            Color ok = Draw.C(S.ColorOk), lowC = Draw.C(S.ColorAlarm), highC = Draw.C(S.ColorOut);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var f = Theme.F(8.5f, FontStyle.Regular))
            {
                float fh = f.GetHeight(g);
                float left = rc.X + TextW("100 %", f) + Theme.S(8), right = rc.Right - Theme.S(4);
                float slot = (right - left) / n;
                float ptop = rc.Y + fh / 2 + Theme.S(2), bottom = rc.Bottom - fh - Theme.S(8);
                Func<double, float> Y = p => bottom - (float)(p / 100) * (bottom - ptop);
                Func<int, float> X = k => left + slot * (k + 0.5f);
                float bw = Math.Max(1f, Math.Min(Theme.S(dayPop != null ? 72 : 28), slot * (dayPop != null ? 0.6f : 0.7f)));

                // 0–100 % scale, in steps of 25 (50 or just 0 and 100 when the graph is short)
                float h = bottom - ptop;
                int pstep = h / 4 >= fh * 1.3f ? 25 : h / 2 >= fh * 1.3f ? 50 : 100;
                using (var pen = new Pen(Theme.Border))
                    for (int p = 0; p <= 100; p += pstep)
                    {
                        float y = Y(p);
                        g.DrawLine(pen, left, y, right, y);
                        string s = p + " %";
                        Txt(g, s, f, Theme.Dim, left - Theme.S(6) - TextW(s, f), y - fh / 2);
                    }
                int step = every(slot, 0);
                for (int i = 0; i < n; i += step)
                {
                    int k = fromEnd ? n - 1 - i : i;
                    string s = label(k);
                    float w = TextW(s, f), x = Math.Max(rc.X, Math.Min(X(k) - w / 2, rc.Right - w));
                    Txt(g, s, f, Theme.Dim, x, bottom + Theme.S(6));
                }

                int hover = dayReveal >= 1 && dayHoverX >= left && dayHoverX < right ? Math.Min(n - 1, (int)((dayHoverX - left) / slot)) : -1;
                for (int k = 0; k < n; k++)
                {
                    long tot = slots[k].CoveredMs;
                    if (tot == 0) continue;
                    float x = X(k) - bw / 2, y0 = bottom;
                    foreach (var sg in new[] { Tuple.Create(tLow(k), lowC), Tuple.Create(tIn(k), ok), Tuple.Create(tHigh(k), highC) })
                    {
                        if (sg.Item1 == 0) continue;
                        float y1 = y0 - (float)(sg.Item1 * (double)dayReveal / tot) * (bottom - ptop);
                        using (var b = new SolidBrush(k == hover ? ControlPaint.Light(sg.Item2, 0.3f) : sg.Item2)) g.FillRectangle(b, x, y1, bw, y0 - y1);
                        y0 = y1;
                    }
                }

                if (hover >= 0)
                {
                    long tot = slots[hover].CoveredMs;
                    float px = X(hover);
                    var bounds = RectangleF.FromLTRB(rc.X, rc.Y, rc.Right, rc.Bottom);
                    if (tot > 0)
                    {
                        double pIn = tIn(hover) * 100.0 / tot, pLow = tLow(hover) * 100.0 / tot, pHigh = tHigh(hover) * 100.0 / tot;
                        using (var pen = new Pen(Theme.Fg, Theme.S(1.5f))) g.DrawRectangle(pen, px - bw / 2, ptop, bw, bottom - ptop);
                        var lines = new List<string> { I18n.T("En rango") + " " + pIn.ToString("0") + " %", when(hover),
                            I18n.T("Alto") + " " + pHigh.ToString("0") + " %  ·  " + I18n.T("Bajo") + " " + pLow.ToString("0") + " %" };
                        lines.Add(I18n.T("Porcentaje del tiempo con datos"));
                        string more = extra != null ? extra(hover) : null;
                        if (!string.IsNullOrEmpty(more)) lines.Add(more);
                        lines.Add(I18n.T("{0} lecturas", slots[hover].Samples));
                        long w = slots[hover].WindowMs, unknown = slots[hover].UnknownMs;
                        if (w > 0) lines.Add(ReportCalc.CoverageLabel(slots[hover].CoveredMs / (double)w, ReportCalc.BasisOf(slots[hover].Estimated, slots[hover].CoveredMs)));
                        if (w > 0 && unknown > 0) lines.Add(I18n.T("Sin datos: {0} del periodo", (unknown * 100.0 / w).ToString("0") + " %"));
                        DrawTip(g, px, ptop + Theme.S(4), bounds, ok, lines.ToArray());
                    }
                    else DrawTip(g, px, (ptop + bottom) / 2, bounds, Theme.Dim, I18n.T("Sin datos en este periodo"), when(hover));
                }
            }
        }

        static readonly int[] DateSteps = Enumerable.Range(1, 400).ToArray();
        static readonly int[] HourSteps = { 1, 2, 3, 4, 6, 12 };

        // ------------------------------------------------------------------ In range by hour of day

        Calc.TimeBands[] tirHour;
        string tirHourKey;

        void PaintTirHourCard(Graphics g)
        {
            ComputeStackedTables();
            PaintStacked(g, tirHour, k => k.ToString("00"),
                (slot, _) => LabelEvery(slot, TextW("00", Theme.Small) + Theme.S(14), HourSteps),
                false, k => k.ToString("00") + ":00 – " + ((k + 1) % 24).ToString("00") + ":00", null);
        }

        // ------------------------------------------------------------------ By day of the week

        /// <summary>By weekday, slot k = WeekdayAt(k): covered time per band, and the reading-based mean (sum, count).</summary>
        Calc.TimeBands[] wdTime;
        double[] wdSum;
        int[] wdN;
        string wdKey;

        /// <summary>Weekday of slot k, the week starting on the region's first day.</summary>
        static DayOfWeek WeekdayAt(int k)
        {
            return (DayOfWeek)(((int)CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek + k) % 7);
        }

        void PaintWeekdayCard(Graphics g)
        {
            ComputeStackedTables();
            var dtf = CultureInfo.CurrentCulture.DateTimeFormat;
            PaintStacked(g, wdTime, k => dtf.GetAbbreviatedDayName(WeekdayAt(k)), (slot, _) => 1, false,
                k => dtf.GetDayName(WeekdayAt(k)),
                k =>
                {
                    int tot = wdN[k];
                    return tot == 0 ? null : I18n.T("Media") + " " + Gl.FmtAvg(wdSum[k] / tot, S.UseMmol) + " " + Gl.Unit(S.UseMmol);
                });
        }

        // ------------------------------------------------------------------ Glucose profile (AGP)

        const int AgpBins = 48; // half hours
        double[,] agp;          // [bin, percentile 5/25/50/75/95]; NaN where there are too few readings
        bool agpAny;            // any reading in the range at all
        string agpKey;
        /// <summary>Readings and distinct days behind each half hour, and whether that is limited (GW-CALC-09).</summary>
        Calc.AgpResult agpRes;

        /// <summary>The profile from Calc.Agp: the same percentiles and smoothing as before, now with how much data each half
        /// hour rests on.</summary>
        void ComputeAgp()
        {
            string key = DayDataKey();
            if (key == agpKey && agp != null) return;
            long from = Gl.FromDate(dayStart), to = Gl.FromDate(dayEnd.AddDays(1));
            agpRes = Calc.Agp(DayRangeValues(), from, to);
            agp = agpRes.P;
            agpAny = agpRes.Any;
            agpKey = key;
        }

        /// <summary>The half hours a point of the profile is computed from: the half hour before it to the one after it.</summary>
        static string AgpWindow(int b)
        {
            Func<int, string> at = k => { k = (k % AgpBins + AgpBins) % AgpBins; return (k / 2).ToString("00") + ":" + (k % 2 * 30).ToString("00"); };
            return at(b - 1) + " – " + at(b + 2);
        }

        void PaintAgpCard(Graphics g)
        {
            ComputeAgp();
            var rc = DayPlotRect();
            bool any = Enumerable.Range(0, AgpBins).Any(b => !double.IsNaN(agp[b, 2]));
            if (!any) { DayNoData(g, rc, agpAny ? "Datos insuficientes" : "Sin datos en este periodo"); return; }
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var f = Theme.Small;
            string lo = Gl.Fmt(S.TargetMin, S.UseMmol), hi = Gl.Fmt(S.TargetMax, S.UseMmol);
            float fh = f.GetHeight(g), lab = Math.Max(TextW(lo, f), TextW(hi, f)) + Theme.S(8);
            var plot = new RectangleF(rc.X + lab, rc.Y + fh / 2 + Theme.S(4), rc.Width - lab, rc.Height - fh - fh / 2 - Theme.S(12));
            double min = 40, max = 250;
            for (int b = 0; b < AgpBins; b++) if (!double.IsNaN(agp[b, 4])) max = Math.Max(max, agp[b, 4] + 20);
            Func<double, float> Y = v => plot.Bottom - (float)((Math.Max(min, Math.Min(max, v)) - min) / (max - min)) * plot.Height;
            Func<int, float> X = b => plot.X + (b + 0.5f) * plot.Width / AgpBins;

            using (var br = new SolidBrush(Color.FromArgb(30, Draw.C(S.ColorOk))))
                g.FillRectangle(br, plot.X, Y(S.TargetMax), plot.Width, Y(S.TargetMin) - Y(S.TargetMax));
            using (var pen = new Pen(Theme.Border)) g.DrawLine(pen, plot.X, plot.Bottom, plot.Right, plot.Bottom);
            Txt(g, hi, f, Theme.Dim, rc.X, Y(S.TargetMax) - fh / 2);
            Txt(g, lo, f, Theme.Dim, rc.X, Y(S.TargetMin) - fh / 2);
            int every = LabelEvery(plot.Width / 24, TextW("00", f) + Theme.S(14), HourSteps);
            for (int h = 0; h < 24; h += every)
                Txt(g, h.ToString("00"), f, Theme.Dim, plot.X + h * plot.Width / 24 - TextW("00", f) / 2 + Theme.S(2), plot.Bottom + Theme.S(3));

            if (dayReveal < 1) g.SetClip(new RectangleF(0, 0, plot.X + plot.Width * dayReveal, DayH));
            // bands over each run of half hours with enough readings, one shape per run (no seams): 5–95 % light, 25–75 % darker
            Color acc = Theme.Accent;
            foreach (var band in new[] { Tuple.Create(0, 4, 45), Tuple.Create(1, 3, 110) })
                using (var br = new SolidBrush(Color.FromArgb(band.Item3, acc)))
                    for (int b = 0; b < AgpBins; )
                    {
                        if (double.IsNaN(agp[b, 0])) { b++; continue; }
                        int e = b;
                        while (e + 1 < AgpBins && !double.IsNaN(agp[e + 1, 0])) e++;
                        if (e > b)
                        {
                            var pts = new List<PointF>();
                            for (int k = b; k <= e; k++) pts.Add(new PointF(X(k), Y(agp[k, band.Item2])));
                            for (int k = e; k >= b; k--) pts.Add(new PointF(X(k), Y(agp[k, band.Item1])));
                            g.FillPolygon(br, pts.ToArray());
                        }
                        b = e + 1;
                    }
            using (var pen = new Pen(acc, Theme.S(2.2f)) { LineJoin = LineJoin.Round })
                for (int b = 0; b + 1 < AgpBins; b++)
                    if (!double.IsNaN(agp[b, 2]) && !double.IsNaN(agp[b + 1, 2]))
                        g.DrawLine(pen, X(b), Y(agp[b, 2]), X(b + 1), Y(agp[b + 1, 2]));
            g.ResetClip();

            // hover: the half hour under the mouse
            if (dayReveal >= 1 && dayHoverX >= plot.X && dayHoverX < plot.Right)
            {
                int b = Math.Min(AgpBins - 1, (int)((dayHoverX - plot.X) / plot.Width * AgpBins));
                float px = X(b);
                using (var pen = new Pen(Color.FromArgb(120, Theme.Fg)) { DashStyle = DashStyle.Dash }) g.DrawLine(pen, px, plot.Y, px, plot.Bottom);
                string when = (b / 2).ToString("00") + ":" + (b % 2 * 30).ToString("00") + " – " + ((b + 1) / 2 % 24).ToString("00") + ":" + ((b + 1) % 2 * 30).ToString("00");
                var bounds = RectangleF.FromLTRB(rc.X, rc.Y, rc.Right, rc.Bottom);
                // GW-CALC-09: how much data the point rests on, the half hours it is computed from, and a flag when it comes
                // from fewer than 2 days (not a typical day)
                int rangeDays = (int)(dayEnd - dayStart).TotalDays + 1;
                string data = I18n.T("Datos de {0} de {1} días", agpRes.Days[b], rangeDays) + " · " + I18n.T("{0} lecturas", agpRes.N[b]);
                string window = I18n.T("Ventana de cálculo: {0}", AgpWindow(b));
                if (double.IsNaN(agp[b, 2])) DrawTip(g, px, (plot.Y + plot.Bottom) / 2, bounds, Theme.Dim, I18n.T("Datos insuficientes"), when, data);
                else
                {
                    int med = (int)Math.Round(agp[b, 2]);
                    Color c = Draw.ValueColor(S, med);
                    using (var br = new SolidBrush(c)) g.FillEllipse(br, px - Theme.S(4), Y(med) - Theme.S(4), Theme.S(8), Theme.S(8));
                    Func<int, string> F = p => Gl.FmtAvg(agp[b, p], S.UseMmol);
                    DrawTip(g, px, Y(med), bounds, c, I18n.T("Mediana") + " " + Gl.FmtAvg(agp[b, 2], S.UseMmol) + " " + Gl.Unit(S.UseMmol), when,
                        "25–75 %:  " + F(1) + " – " + F(3), "5–95 %:  " + F(0) + " – " + F(4), data, window,
                        agpRes.Limited[b] ? agpRes.LimitNote(b) : null);
                }
            }
        }

        // ------------------------------------------------------------------ Lows and highs by day

        int[] evLowN, evHighN;
        long[] evLowMs, evHighMs;
        bool[] evClipped, evOngoing;
        string evKey;

        /// <summary>Episodes below or above the target range lasting at least 15 minutes, counted on the day they start
        /// (GW-CALC-01, Calc.EpisodesByDay): measured from the time each reading stands for, never a fixed extra 5 minutes;
        /// unknown gaps end an episode. A day of context on each side lets an episode already going on at the start be
        /// recognised, and one running past the end be judged on its full length while only its part inside is counted.</summary>
        void ComputeEvents()
        {
            long now = RNow();
            string key = DayDataKey() + "|" + now / 60000;
            if (key == evKey && evLowN != null) return;
            int days = (int)(dayEnd - dayStart).TotalDays + 1;
            long from = Gl.FromDate(dayStart.AddDays(-1)), to = Gl.FromDate(dayEnd.AddDays(2));
            var e = Calc.EpisodesByDay(RRange(from, Math.Min(to, now)), dayStart, days, S.TargetMin, S.TargetMax, now, ReportCalc.CoverageCadenceMs);
            evLowN = e.LowN; evHighN = e.HighN; evLowMs = e.LowMs; evHighMs = e.HighMs; evClipped = e.Clipped; evOngoing = e.Ongoing;
            evKey = key;
        }

        /// <summary>"(ongoing)" or "(continues after the period)" for a day whose episode time is cut at now or at the end.</summary>
        string EpisodeNote(int k)
        {
            return evClipped[k] ? I18n.T("(continúa después del periodo)") : evOngoing[k] ? I18n.T("(en curso)") : "";
        }

        /// <summary>"Low episodes: 2 (1 h 05 min)"; just "Low episodes: 0" when there were none.</summary>
        static string Episodes(string es, int n, long ms)
        {
            string s = I18n.T(es, n, Duration(ms));
            return n > 0 ? s : s.Substring(0, s.IndexOf(n.ToString(), StringComparison.Ordinal) + 1).TrimEnd();
        }

        static string Duration(long ms)
        {
            long min = ms / 60000;
            return min >= 60 ? (min / 60) + " h " + (min % 60).ToString("00") + " min" : min + " min";
        }

        void PaintEventsCard(Graphics g)
        {
            var rc = DayPlotRect();
            if (!Stats.TargetsValid(S.TargetMin, S.TargetMax)) { DayNoData(g, rc, "Rango objetivo no válido"); return; }
            ComputeEvents();
            if (DayRangeValues().Count == 0) { DayNoData(g, rc, "Sin datos en este periodo"); return; }
            int days = evLowN.Length;
            Color lowC = Draw.C(S.ColorAlarm), highC = Draw.C(S.ColorOut);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var f = Theme.F(8.5f, FontStyle.Regular))
            {
                float fh = f.GetHeight(g);
                int top = Math.Max(1, Math.Max(evLowN.Max(), evHighN.Max()));
                float left = rc.X + TextW(top.ToString(), f) + Theme.S(10), right = rc.Right - Theme.S(4);
                float slot = (right - left) / days;
                float ptop = rc.Y + fh / 2 + Theme.S(2), bottom = rc.Bottom - fh - Theme.S(8);
                // whole-number scale with a few lines
                float h = bottom - ptop;
                int lines = Math.Max(1, Math.Min(top, (int)(h / (fh * 1.4f))));
                int step = Math.Max(1, (int)Math.Ceiling(top / (double)lines));
                int ymax = (int)Math.Ceiling(top / (double)step) * step;
                Func<double, float> Y = c => bottom - (float)(c / ymax) * h;
                using (var pen = new Pen(Theme.Border))
                    for (int c = 0; c <= ymax; c += step)
                    {
                        g.DrawLine(pen, left, Y(c), right, Y(c));
                        Txt(g, c.ToString(), f, Theme.Dim, left - Theme.S(6) - TextW(c.ToString(), f), Y(c) - fh / 2);
                    }
                Func<int, float> X = k => left + slot * (k + 0.5f);
                int every = LabelEvery(slot, TextW(new DateTime(2000, 9, 30).ToString("d MMM"), f) + Theme.S(14), DateSteps);
                for (int k = days - 1; k >= 0; k -= every)
                {
                    string s = dayStart.AddDays(k).ToString("d MMM");
                    float w = TextW(s, f), x = Math.Max(rc.X, Math.Min(X(k) - w / 2, rc.Right - w));
                    Txt(g, s, f, Theme.Dim, x, bottom + Theme.S(6));
                }

                // two bars per day: lows on the left, highs on the right
                float bw = Math.Max(1f, Math.Min(Theme.S(dayPop != null ? 36 : 14), slot * 0.35f));
                int hover = dayReveal >= 1 && dayHoverX >= left && dayHoverX < right ? Math.Min(days - 1, (int)((dayHoverX - left) / slot)) : -1;
                for (int k = 0; k < days; k++)
                {
                    foreach (var bar in new[] { Tuple.Create(evLowN[k], lowC, -1f), Tuple.Create(evHighN[k], highC, 0f) })
                    {
                        if (bar.Item1 == 0) continue;
                        float y = Y(bar.Item1 * (double)dayReveal), x = X(k) + bar.Item3 * bw + (bar.Item3 < 0 ? -Theme.S(1) : Theme.S(1));
                        using (var b = new SolidBrush(k == hover ? ControlPaint.Light(bar.Item2, 0.3f) : bar.Item2)) g.FillRectangle(b, x, y, bw, bottom - y);
                    }
                }
                if (hover >= 0)
                {
                    float px = X(hover);
                    using (var pen = new Pen(Theme.Fg, Theme.S(1.5f)))
                        g.DrawRectangle(pen, px - bw - Theme.S(3), ptop, 2 * bw + Theme.S(6), bottom - ptop);
                    string note = EpisodeNote(hover);
                    DrawTip(g, px, ptop + Theme.S(4), RectangleF.FromLTRB(rc.X, rc.Y, rc.Right, rc.Bottom), Theme.Fg,
                        dayStart.AddDays(hover).ToString("ddd d MMM") + (note != "" ? "  " + note : ""),
                        Episodes("Episodios bajos: {0} ({1})", evLowN[hover], evLowMs[hover]),
                        Episodes("Episodios altos: {0} ({1})", evHighN[hover], evHighMs[hover]));
                }
            }
        }

        // ------------------------------------------------------------------ Daily range

        int[] drMin, drMax, drN;
        double[] drSum;
        string drKey;

        void ComputeDailyRange()
        {
            string key = DayDataKey();
            if (key == drKey && drMin != null) return;
            int days = (int)(dayEnd - dayStart).TotalDays + 1;
            drMin = new int[days]; drMax = new int[days]; drN = new int[days]; drSum = new double[days];
            foreach (var v in DayRangeValues())
            {
                int d = (int)(Gl.Local(v.Time).Date - dayStart).TotalDays;
                if (d < 0 || d >= days) continue;
                if (drN[d] == 0 || v.Mgdl < drMin[d]) drMin[d] = v.Mgdl;
                if (drN[d] == 0 || v.Mgdl > drMax[d]) drMax[d] = v.Mgdl;
                drN[d]++; drSum[d] += v.Mgdl;
            }
            drKey = key;
        }

        /// <summary>One bar per day from its lowest to its highest reading, coloured by range (below / within / above the
        /// target), with a mark at the day's average. Hover: date, lowest and highest, average, readings.</summary>
        void PaintDailyRangeCard(Graphics g)
        {
            ComputeDailyRange();
            var rc = DayPlotRect();
            int days = drN.Length;
            if (drN.All(n => n == 0)) { DayNoData(g, rc, "Sin datos en este periodo"); return; }
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color ok = Draw.C(S.ColorOk), lowC = Draw.C(S.ColorAlarm), highC = Draw.C(S.ColorOut);
            using (var f = Theme.F(8.5f, FontStyle.Regular))
            {
                float fh = f.GetHeight(g);
                double min = 40, max = Math.Max(250, drMax.Max() + 15);
                string lo = Gl.Fmt(S.TargetMin, S.UseMmol), hi = Gl.Fmt(S.TargetMax, S.UseMmol);
                float left = rc.X + Math.Max(TextW(lo, f), TextW(hi, f)) + Theme.S(8), right = rc.Right - Theme.S(4);
                float ptop = rc.Y + fh / 2 + Theme.S(2), bottom = rc.Bottom - fh - Theme.S(8);
                Func<double, float> Y = v => bottom - (float)((Math.Max(min, Math.Min(max, v)) - min) / (max - min)) * (bottom - ptop);
                float slot = (right - left) / days;
                Func<int, float> X = k => left + slot * (k + 0.5f);

                using (var br = new SolidBrush(Color.FromArgb(30, ok))) g.FillRectangle(br, left, Y(S.TargetMax), right - left, Y(S.TargetMin) - Y(S.TargetMax));
                using (var pen = new Pen(Theme.Border)) g.DrawLine(pen, left, bottom, right, bottom);
                Txt(g, hi, f, Theme.Dim, rc.X, Y(S.TargetMax) - fh / 2);
                Txt(g, lo, f, Theme.Dim, rc.X, Y(S.TargetMin) - fh / 2);
                int every = LabelEvery(slot, TextW(new DateTime(2000, 9, 30).ToString("d MMM"), f) + Theme.S(14), DateSteps);
                for (int k = days - 1; k >= 0; k -= every)
                {
                    string s = dayStart.AddDays(k).ToString("d MMM");
                    float w = TextW(s, f), x = Math.Max(rc.X, Math.Min(X(k) - w / 2, rc.Right - w));
                    Txt(g, s, f, Theme.Dim, x, bottom + Theme.S(6));
                }

                float bw = Math.Max(2f, Math.Min(Theme.S(dayPop != null ? 26 : 12), slot * 0.5f));
                int hover = dayReveal >= 1 && dayHoverX >= left && dayHoverX < right ? Math.Min(days - 1, (int)((dayHoverX - left) / slot)) : -1;
                for (int k = 0; k < days; k++)
                {
                    if (drN[k] == 0) continue;
                    float x = X(k) - bw / 2, yTop = Y(drMax[k]), yBot = Y(drMin[k]);
                    if (dayReveal < 1) { float mid = (yTop + yBot) / 2; yTop = mid - (mid - yTop) * dayReveal; yBot = mid + (yBot - mid) * dayReveal; }
                    if (yBot - yTop < Theme.S(2)) { yTop -= Theme.S(1); yBot += Theme.S(1); }
                    var state = g.Save();
                    using (var path = Theme.Round(new RectangleF(x, yTop, bw, yBot - yTop), Math.Min(bw / 2, Theme.S(4)))) g.SetClip(path);
                    // the parts above, within and below the target range in their colours
                    float yHi = Y(S.TargetMax), yLo = Y(S.TargetMin);
                    foreach (var seg in new[] { Tuple.Create(yTop, yHi, highC), Tuple.Create(yHi, yLo, ok), Tuple.Create(yLo, yBot, lowC) })
                    {
                        float a = Math.Max(yTop, seg.Item1), b = Math.Min(yBot, seg.Item2);
                        if (b <= a) continue;
                        using (var br = new SolidBrush(k == hover ? ControlPaint.Light(seg.Item3, 0.3f) : seg.Item3)) g.FillRectangle(br, x, a, bw, b - a);
                    }
                    g.Restore(state);
                    if (dayReveal >= 1)
                    {
                        float ya = Y(drSum[k] / drN[k]);
                        using (var pen = new Pen(Theme.Fg, Theme.S(2f))) g.DrawLine(pen, x - Theme.S(3), ya, x + bw + Theme.S(3), ya);
                    }
                }
                if (hover >= 0)
                {
                    float px = X(hover);
                    var bounds = RectangleF.FromLTRB(rc.X, rc.Y, rc.Right, rc.Bottom);
                    string when = dayStart.AddDays(hover).ToString("ddd d MMM");
                    if (drN[hover] == 0) DrawTip(g, px, (ptop + bottom) / 2, bounds, Theme.Dim, I18n.T("Sin datos en este periodo"), when);
                    else
                    {
                        int avg = (int)Math.Round(drSum[hover] / drN[hover]);
                        string u = " " + Gl.Unit(S.UseMmol);
                        DrawTip(g, px, Y(drMax[hover]), bounds, Draw.ValueColor(S, avg),
                            Gl.Fmt(drMin[hover], S.UseMmol) + " – " + Gl.Fmt(drMax[hover], S.UseMmol) + u, when,
                            I18n.T("Media") + " " + Gl.FmtAvg(drSum[hover] / drN[hover], S.UseMmol) + u, I18n.T("{0} lecturas", drN[hover]));
                    }
                }
            }
        }

        // ------------------------------------------------------------------ Distribution

        int[] distN;
        int distTotal;
        double distStart, distW;
        string distKey;

        /// <summary>Readings counted in value bins (GW-CALC-08: Calc.Distribution): 10 mg/dL wide, or 0.5 mmol/L with mmol/L,
        /// from 40 (lower when needed) to the highest reading. A bin holds its lower edge and not its upper one.</summary>
        void ComputeDistribution()
        {
            string key = DayDataKey() + "|" + S.UseMmol;
            if (key == distKey && distN != null) return;
            distHist = Calc.Distribution(DayRangeValues(), S.UseMmol);
            distN = distHist.N;
            distTotal = distHist.Total;
            distStart = distHist.LowerMg(0);
            distW = distHist.UpperMg(0) - distHist.LowerMg(0);
            distKey = key;
        }

        Calc.Histogram distHist;

        /// <summary>A bin as the user reads it: mg/dL "40 – 49" (whole values), mmol/L "3.5 – &lt;4.0" (upper edge excluded).</summary>
        string BinLabel(int b)
        {
            if (!distHist.Mmol) return Gl.FmtEdge(distHist.LowerMg(b), false) + " – " + Gl.FmtEdge(distHist.UpperMg(b) - 1, false);
            return Gl.FmtEdge(distHist.LowerMg(b), true) + " – <" + Gl.FmtEdge(distHist.UpperMg(b), true);
        }

        /// <summary>A histogram: the share of the range's readings in each value band, coloured like the values, with the
        /// target range marked. Hover: the band, its share and number of readings.</summary>
        void PaintDistributionCard(Graphics g)
        {
            ComputeDistribution();
            var rc = DayPlotRect();
            if (distTotal == 0) { DayNoData(g, rc, "Sin datos en este periodo"); return; }
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int bins = distN.Length;
            using (var f = Theme.F(8.5f, FontStyle.Regular))
            {
                float fh = f.GetHeight(g);
                double topPct = distN.Max() * 100.0 / distTotal;
                // percent scale in round steps
                double[] steps = { 1, 2, 5, 10, 20, 25, 50 };
                float left = rc.X + TextW("100 %", f) + Theme.S(8), right = rc.Right - Theme.S(4);
                float ptop = rc.Y + fh / 2 + Theme.S(2), bottom = rc.Bottom - fh - Theme.S(8);
                float h = bottom - ptop;
                int lines = Math.Max(1, (int)(h / (fh * 1.6f)));
                double pstep = steps.FirstOrDefault(st => st * lines >= topPct);
                if (pstep == 0) pstep = 50;
                double pmax = Math.Max(pstep, Math.Ceiling(topPct / pstep) * pstep);
                Func<double, float> Y = p => bottom - (float)(p / pmax) * h;
                using (var pen = new Pen(Theme.Border))
                    for (double p = 0; p <= pmax + 1e-9; p += pstep)
                    {
                        g.DrawLine(pen, left, Y(p), right, Y(p));
                        string s = p.ToString("0") + " %";
                        Txt(g, s, f, Theme.Dim, left - Theme.S(6) - TextW(s, f), Y(p) - fh / 2);
                    }
                float slot = (right - left) / bins;
                Func<double, float> Xv = mg => left + (float)((mg - distStart) / distW) * slot;

                // target range: a light band behind the bars
                using (var br = new SolidBrush(Color.FromArgb(26, Draw.C(S.ColorOk))))
                    g.FillRectangle(br, Xv(S.TargetMin), ptop, Xv(S.TargetMax) - Xv(S.TargetMin), h);
                // value labels on the band edges, as round as the unit allows
                string probe = Gl.Fmt(250, S.UseMmol);
                int every = Math.Max(1, (int)Math.Ceiling((TextW(probe, f) + Theme.S(12)) / slot));
                foreach (int k in new[] { 2, 5, 10 }) if (k >= every) { every = k; break; }
                int first = (int)Math.Round(distStart / distW);
                for (int b = 0; b <= bins; b++)
                {
                    if ((first + b) % every != 0) continue;
                    string s = Gl.FmtEdge(distStart + b * distW, S.UseMmol); // exact edges, labelled even below 40
                    float x = left + b * slot - TextW(s, f) / 2;
                    if (x < rc.X || x + TextW(s, f) > rc.Right) continue;
                    Txt(g, s, f, Theme.Dim, x, bottom + Theme.S(6));
                }

                float gap = slot > Theme.S(6) ? Math.Max(1f, slot * 0.15f) : 0;
                int hover = dayReveal >= 1 && dayHoverX >= left && dayHoverX < right ? Math.Min(bins - 1, (int)((dayHoverX - left) / slot)) : -1;
                for (int b = 0; b < bins; b++)
                {
                    if (distN[b] == 0) continue;
                    float y = Y(distN[b] * 100.0 / distTotal * dayReveal);
                    Color c = Draw.ValueColor(S, (int)Math.Round(distStart + (b + 0.5) * distW));
                    using (var br = new SolidBrush(b == hover ? ControlPaint.Light(c, 0.3f) : c))
                        g.FillRectangle(br, left + b * slot + gap / 2, y, slot - gap, bottom - y);
                }
                if (hover >= 0)
                {
                    double a = distStart + hover * distW, z = a + distW;
                    string band = BinLabel(hover) + " " + Gl.Unit(S.UseMmol);
                    float px = left + (hover + 0.5f) * slot;
                    double pct = distN[hover] * 100.0 / distTotal;
                    DrawTip(g, px, Y(pct), RectangleF.FromLTRB(rc.X, rc.Y, rc.Right, rc.Bottom),
                        Draw.ValueColor(S, (int)Math.Round((a + z) / 2)),
                        pct.ToString(pct < 1 && pct > 0 ? "0.0" : "0") + " %", band, I18n.T("{0} lecturas", distN[hover]));
                }
            }
        }

        // ------------------------------------------------------------------ Export to CSV

        static readonly string[] DayViewTags = { "readings", "readings", "gmi-by-day", "in-range-by-day", "average-by-hour", "agp",
            "lows-highs-by-day", "in-range-by-hour", "by-weekday", "daily-range", "distribution" };

        /// <summary>The figures behind the report on show, for the dates chosen: header row and data rows. Values are in the
        /// unit in use (readings also in both units, like the History export); null when there is nothing to export.</summary>
        List<string[]> ReportTable(CultureInfo ci)
        {
            var inv = CultureInfo.InvariantCulture;
            string u = " (" + Gl.Unit(S.UseMmol) + ")";
            // GW-CALC-11/13: the formatters the screen uses too (ReportCalc): convert before rounding, the region's decimal mark
            Func<double, string> V = mg => ReportCalc.Mean(mg, S.UseMmol, ci);
            Func<double, string> P = p => ReportCalc.Pct(p, ci);
            Func<int, string> Day = k => dayStart.AddDays(k).ToString("yyyy-MM-dd", inv);
            Func<int, string> Hour = h => h.ToString("00") + ":00";
            var t = new List<string[]>();
            switch (DayView)
            {
                case 0:
                case 1:
                    {
                        t.Add(new[] { I18n.T("Fecha y hora"), "mg/dL", "mmol/L" });
                        foreach (var v in DayRangeValues())
                            t.Add(new[] { Gl.Local(v.Time).ToString("yyyy-MM-dd HH:mm:ss", inv), v.Mgdl.ToString(inv), (v.Mgdl / Gl.Factor).ToString("0.0", ci) });
                        break;
                    }
                case 2:
                    {
                        ComputeGmi();
                        // GW-CALC-04/10: every day of the range, with the share of its 14 days that readings cover and what
                        // that rests on; the same figures as on screen (ReportCalc)
                        t.AddRange(ReportCalc.GmiRows(gmiDays, dayStart, S.UseMmol, ci));
                        break;
                    }
                case 4:
                    {
                        ComputeHours();
                        t.Add(new[] { I18n.T("Hora"), I18n.T("Media") + u, I18n.T("Lecturas") });
                        for (int h = 0; h < 24; h++) if (hourCnt[h] > 0) t.Add(new[] { Hour(h), V(hourAvg[h]), hourCnt[h].ToString(inv) });
                        break;
                    }
                case 5:
                    {
                        ComputeAgp();
                        // GW-CALC-09: the same meaning as on screen: no percentiles where there is too little data (blank,
                        // never 0), and the days and readings behind each half hour, flagged when limited
                        t.Add(new[] { I18n.T("Hora"), "5 %" + u, "25 %" + u, I18n.T("Mediana") + u, "75 %" + u, "95 %" + u, I18n.T("Días"), I18n.T("Lecturas"), I18n.T("Nota") });
                        for (int b = 0; b < AgpBins; b++)
                            if (agpRes.N[b] > 0)
                                t.Add(new[] { (b / 2).ToString("00") + ":" + (b % 2 * 30).ToString("00"), V(agp[b, 0]), V(agp[b, 1]), V(agp[b, 2]), V(agp[b, 3]), V(agp[b, 4]),
                                    agpRes.Days[b].ToString(inv), agpRes.N[b].ToString(inv),
                                    double.IsNaN(agp[b, 2]) ? I18n.T("Datos insuficientes") : agpRes.LimitNote(b) });
                        if (!agpRes.Any) return null;
                        break;
                    }
                case 6:
                    {
                        if (!Stats.TargetsValid(S.TargetMin, S.TargetMax)) return null;
                        ComputeEvents();
                        t.Add(new[] { I18n.T("Fecha"), I18n.T("Episodios bajos"), I18n.T("Minutos bajo el rango"), I18n.T("Episodios altos"), I18n.T("Minutos sobre el rango"), I18n.T("Nota") });
                        for (int k = 0; k < evLowN.Length; k++)
                            t.Add(new[] { Day(k), evLowN[k].ToString(inv), (evLowMs[k] / 60000).ToString(inv), evHighN[k].ToString(inv), (evHighMs[k] / 60000).ToString(inv), EpisodeNote(k) });
                        if (DayRangeValues().Count == 0) return null;
                        break;
                    }
                case 7:
                case 8:
                    {
                        bool hours = DayView == 7;
                        if (!Stats.TargetsValid(S.TargetMin, S.TargetMax)) return null;
                        ComputeStackedTables();
                        // GW-CALC-03/10: shares of covered time, the exact number of readings, the slot's coverage and what it
                        // rests on (ReportCalc, the same figures as on screen)
                        var dtf = CultureInfo.CurrentCulture.DateTimeFormat;
                        t.AddRange(ReportCalc.StackedRows(hours ? I18n.T("Hora") : I18n.T("Día de la semana"), hours ? tirHour : wdTime,
                            k => hours ? Hour(k) : dtf.GetDayName(WeekdayAt(k)),
                            hours ? (Func<int, double>)null : k => wdN[k] > 0 ? wdSum[k] / wdN[k] : double.NaN, S.UseMmol, ci));
                        break;
                    }
                case 9:
                    {
                        ComputeDailyRange();
                        t.Add(new[] { I18n.T("Fecha"), I18n.T("Mínimo") + u, I18n.T("Máximo") + u, I18n.T("Media") + u, I18n.T("Lecturas") });
                        for (int k = 0; k < drN.Length; k++)
                            if (drN[k] > 0) t.Add(new[] { Day(k), V(drMin[k]), V(drMax[k]), V(drSum[k] / drN[k]), drN[k].ToString(inv) });
                        break;
                    }
                case 10:
                    {
                        ComputeDistribution();
                        t.Add(new[] { I18n.T("Desde") + u, I18n.T("Hasta (sin incluir)") + u, "%", I18n.T("Lecturas") });
                        for (int b = 0; b < distN.Length; b++)
                        {
                            t.Add(new[] { V(distHist.LowerMg(b)), V(distHist.UpperMg(b)), P(distTotal > 0 ? distN[b] * 100.0 / distTotal : 0), distN[b].ToString(inv) });
                        }
                        if (distTotal == 0) return null;
                        break;
                    }
            }
            return t.Count > 1 ? t : null;
        }

        /// <summary>Fills the in-range-by-hour and by-weekday tables without drawing.</summary>
        void ComputeStackedTables()
        {
            // GW-CALC-03/05: time per band, cut at local hour and day boundaries in real elapsed time (a repeated hour at a
            // clock change gets both of its hours). Refreshed each minute while the range reaches today.
            long from = Gl.FromDate(dayStart), to = Gl.FromDate(dayEnd.AddDays(1)), now = RNow();
            string key = DayDataKey() + "|" + (to > now ? now / 60000 : 0) + "|" + ReportCalc.CoverageCadenceMs;
            if (key == tirHourKey && key == wdKey && tirHour != null && wdTime != null) return;
            var ctx = RRange(from - Calc.ContextMs, Math.Min(to + Calc.ContextMs, now));
            tirHour = Calc.TimeByLocalHour(ctx, from, to, now, S.TargetMin, S.TargetMax, ReportCalc.CoverageCadenceMs);
            var byDay = Calc.TimeByWeekday(ctx, from, to, now, S.TargetMin, S.TargetMax, ReportCalc.CoverageCadenceMs);
            wdTime = new Calc.TimeBands[7]; wdSum = new double[7]; wdN = new int[7];
            for (int k = 0; k < 7; k++) wdTime[k] = byDay[(int)WeekdayAt(k)];
            int first = (int)CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek;
            foreach (var v in Calc.Clean(DayRangeValues().Where(x => x.Time < now)))
            {
                int k = ((int)Gl.Local(v.Time).DayOfWeek - first + 7) % 7;
                wdSum[k] += v.Mgdl; wdN[k]++;
            }
            tirHourKey = wdKey = key;
        }

        /// <summary>Saves the report on show as a CSV file (the list separator of the region, UTF-8 so Excel reads accents).</summary>
        void ExportReport()
        {
            var ci = CultureInfo.CurrentCulture;
            var table = ReportTable(ci);
            var owner = (IWin32Window)dayCard.FindForm() ?? this;
            if (table == null) { MessageBox.Show(owner, I18n.T("No hay lecturas para exportar."), "GlucoWin"); return; }
            string csv = ReportCalc.Csv(table, ci); // quoted, and text that looks like a formula stays text
            string dates = dayStart == dayEnd ? dayStart.ToString("yyyy-MM-dd") : dayStart.ToString("yyyy-MM-dd") + "_" + dayEnd.ToString("yyyy-MM-dd");
            using (var dlg = new SaveFileDialog { Filter = "CSV (*.csv)|*.csv", Title = I18n.T("Guardar una copia SIN CIFRAR del informe"), FileName = "GlucoWin" + ViewFileTag + "-" + DayViewTags[DayView] + "-" + dates + ".csv" })
            {
                if (dlg.ShowDialog(owner) != DialogResult.OK) return;
                try
                {
                    SafeExport.WriteText(dlg.FileName, csv);
                    Log.I("Informe exportado a CSV: " + DayViewTags[DayView] + ", " + (table.Count - 1) + " filas");
                    MessageBox.Show(owner, I18n.T("Informe exportado a:\n{0}", dlg.FileName), "GlucoWin");
                }
                catch (ExportRefusedException ex) { MessageBox.Show(owner, ex.UserMessage, "GlucoWin", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
                catch (Exception ex)
                {
                    Log.E("Export report CSV: " + ex.GetType().Name);
                    MessageBox.Show(owner, I18n.T("No se pudo exportar: ") + ex.Message, "GlucoWin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }

        /// <summary>Saves the report as a PDF: page 1 the graph (always white with print colours, whatever the theme, at print
        /// resolution), with the report's name, dates and person above it and the informational-use note below it; then the
        /// report's data table (the CSV's rows) from page 2 on.</summary>
        // ------------------------------------------------------------------ GW-CALC-18: one snapshot per PDF

        /// <summary>The snapshot a PDF is being built from, and the thread building it; null otherwise.</summary>
        ReportSnapshot rsnap;
        int rsnapThread;
        ReportSnapshot Snap { get { var r = rsnap; return r != null && rsnapThread == System.Threading.Thread.CurrentThread.ManagedThreadId ? r : null; } }
        // The report code reads readings, their key, the clock and today's date only through these: from the snapshot while
        // a PDF is built, live otherwise.
        List<GlucoseValue> RRange(long a, long b) { var r = Snap; return r != null ? r.Range(a, b) : ViewStore.Range(a, b); }
        string RKey { get { var r = Snap; return r != null ? r.Key : ViewStore.Key; } }
        /// <summary>The name for the PDF header: the one captured with the data while a PDF is built, otherwise the person shown.</summary>
        string RPersonName { get { var r = Snap; return r != null ? r.PersonName : ViewName; } }
        long RNow() { var r = Snap; return r != null ? r.Now : Gl.Now(); }
        DateTime RToday { get { var r = Snap; return r != null ? r.Today : DateTime.Today; } }
        DateTime RLocalNow { get { var r = Snap; return r != null ? r.LocalNow : DateTime.Now; } }

        /// <summary>Tests only (never set by GlucoWin): called while a PDF is built, after its table ("table") and after its graph
        /// ("graph"), so a test can change the live data at an exact point and see what each page used.</summary>
        internal static Action<string> ReportExportHook;

        ReportRequest CurrentReportRequest() { return new ReportRequest(DayView, dayStart, dayEnd, ViewStore, dayFollowsToday, DateTime.Today); }

        /// <summary>GW-CALC-18: the PDF of the report shown. Where to save is asked first; then one snapshot of the readings and
        /// settings is taken and every page is built from it. If the person, the history, the report or its dates changed
        /// in the meantime, nothing is written.</summary>
        void ExportReportPdf()
        {
            var ci = CultureInfo.CurrentCulture;
            var owner = (IWin32Window)dayCard.FindForm() ?? this;
            var req = CurrentReportRequest();
            // nothing at all to export: said before asking where to save (the PDF itself is built from the snapshot below)
            if (ReportTable(ci) == null) { MessageBox.Show(owner, I18n.T("No hay lecturas para exportar."), "GlucoWin"); return; }
            string dates = req.Start == req.End ? req.Start.ToString("yyyy-MM-dd") : req.Start.ToString("yyyy-MM-dd") + "_" + req.End.ToString("yyyy-MM-dd");
            using (var dlg = new SaveFileDialog { Filter = "PDF (*.pdf)|*.pdf", Title = I18n.T("Guardar una copia SIN CIFRAR del informe"), FileName = "GlucoWin" + ViewFileTag + "-" + DayViewTags[req.View] + "-" + dates + ".pdf" })
            {
                if (dlg.ShowDialog(owner) != DialogResult.OK) return;
                if (ReportChanged(owner, req)) return;
                ReportSnapshot snap = null;
                try
                {
                    byte[] pdf;
                    int rows;
                    var old = Cursor.Current; Cursor.Current = Cursors.WaitCursor;
                    try
                    {
                        snap = ReportSnapshot.Capture(ViewStore, S, req.Start, req.End, Gl.Now(), DateTime.Now, ci, Gl.Zone ?? TimeZoneInfo.Local);
                        snap.PersonName = ViewName;
                        pdf = BuildReportPdf(snap, out rows);
                    }
                    finally { Cursor.Current = old; }
                    if (pdf == null) { MessageBox.Show(owner, I18n.T("No hay lecturas para exportar."), "GlucoWin"); return; }
                    if (ReportChanged(owner, ReportRequest.Changed(req, CurrentReportRequest()))) return;
                    SafeExport.Write(dlg.FileName, pdf);
                    Log.I("Informe exportado a PDF: " + DayViewTags[req.View] + ", " + rows + " filas");
                    MessageBox.Show(owner, I18n.T("Informe exportado a:\n{0}", dlg.FileName), "GlucoWin");
                }
                catch (ExportRefusedException ex) { MessageBox.Show(owner, ex.UserMessage, "GlucoWin", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
                catch (Exception ex)
                {
                    Log.E("Export report PDF: " + ex.GetType().Name);
                    MessageBox.Show(owner, I18n.T("No se pudo exportar: ") + ex.Message, "GlucoWin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                finally { if (snap != null) snap.Clear(); }
            }
        }

        Bitmap GraphPage(CultureInfo ci)
        {
            var b = ReportImage(ci);
            var hook = ReportExportHook;
            if (hook != null) hook("graph");
            return b;
        }

        bool ReportChanged(IWin32Window owner, ReportRequest req) { return ReportChanged(owner, ReportRequest.Changed(req, CurrentReportRequest())); }

        /// <summary>True (and says so) when the report asked for is no longer the one shown: nothing is exported.</summary>
        bool ReportChanged(IWin32Window owner, string why)
        {
            if (why == null) return false;
            Log.I("Exportación del informe en PDF cancelada: el informe cambió (" + why + ")");
            MessageBox.Show(owner, I18n.T("El informe cambió mientras se exportaba (otra persona, otras fechas u otros datos). No se guardó nada: vuelve a exportarlo."),
                "GlucoWin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return true;
        }

        /// <summary>GW-CALC-18: every page of the PDF from one snapshot: its table (the CSV's rows) and its graph, with the
        /// snapshot's readings, settings, clock, date, zone and culture. Null when there's nothing to export. The screen
        /// goes back to the live data afterwards, even after an error.</summary>
        internal byte[] BuildReportPdf(ReportSnapshot snap, out int rows)
        {
            rows = 0;
            var ci = snap.Culture;
            var keepZone = Gl.Zone;
            rsnap = snap; rsnapThread = System.Threading.Thread.CurrentThread.ManagedThreadId; Gl.Zone = snap.Zone;
            try
            {
                var table = ReportTable(ci);
                if (table == null) return null;
                rows = table.Count - 1;
                var hook = ReportExportHook;
                if (hook != null) hook("table");
                var data = new TablePages(table, I18n.T("{0}: datos", DayViewName(DayView)), I18n.T("Página {0} de {1}"));
                int total = 1 + data.Count;
                return ReportPdf.Build(total, i => i == 0 ? GraphPage(ci) : data.Render(i - 1, total), b => b.Dispose(), ci, i => i == 0 ? pageLinks : null);
            }
            finally
            {
                rsnap = null; Gl.Zone = keepZone;
                // what was worked out from the snapshot carries its key, so the screen recomputes from the live store anyway;
                // drop it now so no hover uses it in between
                hourKey = gmiKey = dayPicKey = tirHourKey = wdKey = agpKey = evKey = drKey = distKey = null;
                dayMap = null;
                if (dayCard != null) dayCard.Invalidate();
            }
        }

        /// <summary>Page 1: the report's graph as the card paints it (no hover label, no buttons) at a fixed landscape size with
        /// print colours, drawn k times larger than on screen so text and lines stay sharp on paper; the header and footer are in the picture too.</summary>
        /// <summary>Clickable areas on the last report picture made (the website text and its QR code), in its pixels.</summary>
        List<PdfLink> pageLinks = new List<PdfLink>();

        Bitmap ReportImage(CultureInfo ci)
        {
            // always a landscape graph, whatever the card's shape on screen (the dashboard card is taller than wide)
            int w = Theme.S(1000), h = Theme.S(560);
            int k = Math.Max(2, Math.Min(4, 3300 / Math.Max(1, w))); // about 3300 pixels across: sharp on Letter or A4
            float dpi = 96f * Theme.D; // the screen's: fonts get the same size in card units as on screen
            int top = Theme.S(8); // the graph starts at dayTop, set to S(16) below; the title and dates are drawn above it
            int bottom = Math.Max(top + 1, h - Theme.S(12)); // above the card's rounded bottom edge (the graph ends 14 px above it)
            int pad = Theme.S(18), head = Theme.S(64), ph = 0;
            string note = I18n.T("Creado con GlucoWin el {0}. Solo informativo, no validado clínicamente: tu app del MCG, receptor o glucómetro sigue siendo la referencia.", RLocalNow.ToString("g", ci));
            string when = dayStart == dayEnd ? dayStart.ToString("D", ci) : dayStart.ToString("d", ci) + " \u2013 " + dayEnd.ToString("d", ci);
            string who = RPersonName;
            if (!string.IsNullOrEmpty(who)) when = who + " \u00b7 " + when;
            Bitmap page = null;
            int hx = dayHoverX; Point hp = dayHoverPt; float rv = dayReveal; int dt = dayTop;
            dayHoverX = -1; dayHoverPt = new Point(-1, -1); dayReveal = 1;
            dayPrintSize = new Size(Theme.S(1000), Theme.S(560)); dayTop = Theme.S(16);
            Printing = true;
            try
            {
                Theme.Print(() =>
                {
                    using (var card = new Bitmap(w * k, h * k, PixelFormat.Format24bppRgb))
                    {
                        card.SetResolution(dpi, dpi); // fonts measured as on screen; the scaling below makes everything k times larger
                        using (var g = Graphics.FromImage(card))
                        {
                            g.Clear(Color.White);
                            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                            g.ScaleTransform(k, k);
                            PaintDayCardBody(g);
                        }
                        // footer: the note and the website on the left, the website's QR code on the right
                        var qr = QrCode.Encode(Legal.Site);
                        string site = Legal.Site.TrimEnd('/');
                        int qrSize = Theme.S(84), textW = w - 2 * pad - qrSize - Theme.S(20);
                        float noteH, siteH, siteW;
                        using (var mg = Graphics.FromImage(card))
                        {
                            noteH = mg.MeasureString(note, Theme.Small, textW, StringFormat.GenericTypographic).Height;
                            siteH = mg.MeasureString(site, Theme.Base, textW, StringFormat.GenericTypographic).Height;
                            siteW = mg.MeasureString(site, Theme.Base, textW, StringFormat.GenericTypographic).Width;
                        }
                        int footTop = head + (bottom - top) + pad;
                        int footH = Math.Max(qrSize, (int)Math.Ceiling(noteH + Theme.S(8) + siteH));
                        ph = footTop + footH + pad;
                        page = new Bitmap(w * k, ph * k, PixelFormat.Format24bppRgb);
                        page.SetResolution(dpi, dpi);
                        using (var g = Graphics.FromImage(page))
                        {
                            g.Clear(Color.White);
                            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                            g.DrawImage(card, new Rectangle(0, head * k, w * k, (bottom - top) * k), new Rectangle(0, top * k, w * k, (bottom - top) * k), GraphicsUnit.Pixel);
                            g.ScaleTransform(k, k);
                            // no frame: a clean white page; the card's own side edges are painted over
                            g.FillRectangle(Brushes.White, 0, head, Theme.S(3), bottom - top);
                            g.FillRectangle(Brushes.White, w - Theme.S(3), head, Theme.S(3), bottom - top);
                            Txt(g, DayViewName(DayView), Theme.Section, Theme.Fg, pad, Theme.S(14));
                            Txt(g, when, Theme.Base, Theme.Dim, pad, Theme.S(40));
                            using (var b = new SolidBrush(Theme.Dim))
                                g.DrawString(note, Theme.Small, b, new RectangleF(pad, footTop, textW, noteH + 2), StringFormat.GenericTypographic);
                            Txt(g, site, Theme.Base, Theme.Accent, pad, footTop + noteH + Theme.S(8));
                            // the QR code in whole device pixels per module (sharp edges), with its 4-module light border
                            g.ResetTransform();
                            int mods = qr.GetLength(0) + 8, px = Math.Max(1, qrSize * k / mods);
                            int qx = (w - pad) * k - px * mods, qy = footTop * k + (footH * k - px * mods) / 2;
                            g.FillRectangle(Brushes.White, qx, qy, px * mods, px * mods);
                            for (int r = 0; r < qr.GetLength(0); r++)
                                for (int c = 0; c < qr.GetLength(1); c++)
                                    if (qr[r, c]) g.FillRectangle(Brushes.Black, qx + (c + 4) * px, qy + (r + 4) * px, px, px);
                            // both open the website when the PDF is clicked
                            pageLinks = new List<PdfLink>();
                            pageLinks.Add(new PdfLink(new RectangleF(pad * k, (footTop + noteH + Theme.S(8)) * k, siteW * k, siteH * k), Legal.Site));
                            pageLinks.Add(new PdfLink(new RectangleF(qx, qy, px * mods, px * mods), Legal.Site));
                        }
                    }
                });
            }
            catch { if (page != null) page.Dispose(); throw; }
            finally { Printing = false; dayPrintSize = Size.Empty; dayTop = dt; dayHoverX = hx; dayHoverPt = hp; dayReveal = rv; }
            return page;
        }
    }
}
