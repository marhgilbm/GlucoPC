using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;
using System.Runtime.InteropServices;

namespace GlucoPC
{
    static class Native
    {
        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int x, y; public POINT(int a, int b) { x = a; y = b; } }
        [StructLayout(LayoutKind.Sequential)] public struct SIZE { public int cx, cy; public SIZE(int a, int b) { cx = a; cy = b; } }
        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        public struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize, IntPtr hdcSrc, ref POINT pprSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);
        [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr hDC);
        [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr hdc);
        [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr hDC, IntPtr hObject);
        [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr hObject);
        [DllImport("user32.dll")] public static extern bool ReleaseCapture();
        [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr hWnd, int nIndex);
        [DllImport("user32.dll")] public static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint mods, uint vk);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr hWnd, int id);
        [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr handle);
        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        /// <summary>Lets another process bring its window to the front (Windows blocks that unless the foreground app allows it).</summary>
        [DllImport("user32.dll")] public static extern bool AllowSetForegroundWindow(int processId);
    }

    /// <summary>Where Draw.Chart put things, so a mouse position can be matched to a reading: plot area, time and glucose
    /// scales, and the points drawn (averages on long ranges, with each one's lowest and highest reading in Lo / Hi).</summary>
    class ChartMap
    {
        public float Left, Right, Top, Bottom;
        public long From, To;
        public int YMin, YMax;
        public List<GlucoseValue> Points, Lo, Hi;
        public float X(long t) { return Left + (float)((t - From) / (double)(To - From)) * (Right - Left); }
        public float Y(int v) { return Bottom - (v - YMin) / (float)(YMax - YMin) * (Bottom - Top); }
        /// <summary>GW-CALC-19: for an averaged graph, the exact mean (mg/dL) of each point's readings, aligned with Points; null
        /// when every reading is drawn. Points keep a whole mg/dL for colours only; position and text use the mean.</summary>
        public List<double> Means;
        public float YD(double v) { return Bottom - (float)((v - YMin) / (YMax - YMin)) * (Bottom - Top); }
        /// <summary>Point i's value as shown: an averaged point from its exact mean, converted before rounding (Gl.FmtAvg);
        /// a reading as stored.</summary>
        public string ValueText(int i, bool mmol) { return Means != null && i < Means.Count ? Gl.FmtAvg(Means[i], mmol) : Gl.Fmt(Points[i].Mgdl, mmol); }
        /// <summary>Where point i sits: its exact mean for an averaged point.</summary>
        public float PointY(int i) { return Means != null && i < Means.Count ? YD(Means[i]) : Y(Points[i].Mgdl); }
    }

    static class Draw
    {
        public static Color C(int argb) { return Color.FromArgb(argb); }

        /// <summary>Trend arrow drawn as vector (fonts often lack the double arrows).</summary>
        public static void Arrow(Graphics g, RectangleF box, float rate, Color c, bool outline)
        {
            int lvl = Gl.TrendLevel(rate);
            if (lvl == int.MinValue) return;
            float angle;
            switch (lvl)
            {
                case 3: case 2: angle = -90; break;
                case 1: angle = -45; break;
                case 0: angle = 0; break;
                case -1: angle = 45; break;
                default: angle = 90; break;
            }
            bool dbl = lvl == 3 || lvl == -3;
            float cx = box.X + box.Width / 2, cy = box.Y + box.Height / 2;
            float L = Math.Min(box.Width, box.Height) * 0.92f;
            float t = L * 0.17f, h = L * 0.42f;
            var offsets = dbl ? new[] { -L * 0.2f, L * 0.2f } : new[] { 0f };
            if (dbl) { t *= 0.8f; }
            var oldMode = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            foreach (var off in offsets)
            {
                using (var p = new GraphicsPath())
                {
                    float hl = L / 2;
                    p.AddPolygon(new[] {
                        new PointF(-hl, -t / 2), new PointF(hl - h, -t / 2), new PointF(hl - h, -h * 0.62f), new PointF(hl, 0),
                        new PointF(hl - h, h * 0.62f), new PointF(hl - h, t / 2), new PointF(-hl, t / 2) });
                    using (var m = new Matrix())
                    {
                        m.Translate(cx, cy);
                        m.Rotate(angle);
                        m.Translate(0, off);
                        p.Transform(m);
                    }
                    if (outline)
                        using (var pen = new Pen(Color.FromArgb(Math.Min(200, (int)c.A), 0, 0, 0), Math.Max(2f, L * 0.1f)) { LineJoin = LineJoin.Round })
                            g.DrawPath(pen, p);
                    using (var b = new SolidBrush(c)) g.FillPath(b, p);
                }
            }
            g.SmoothingMode = oldMode;
        }

        public static Color ValueColor(AppSettings s, int mg)
        {
            if (mg <= s.Alarm(AlarmTypes.Low).Threshold || mg >= s.Alarm(AlarmTypes.High).Threshold) return C(s.ColorAlarm);
            if (mg < s.TargetMin || mg > s.TargetMax) return C(s.ColorOut);
            return C(s.ColorOk);
        }

        /// <summary>Glucose chart (target range band, alarm lines, coloured dots).</summary>
        public static void Chart(Graphics g, RectangleF rc, List<GlucoseValue> vals, long from, long to, AppSettings s,
            bool axes, Font font, Color grid, Color text, ChartMap map = null, bool average = true)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float left = rc.Left, right = rc.Right, top = rc.Top, bottom = rc.Bottom;
            if (axes) { left += font.Height * 2.2f; bottom -= font.Height * 1.3f; }
            float w = right - left, hgt = bottom - top;
            if (w < 10 || hgt < 10) return;
            // Long ranges: average the readings into about one point every 3 px, so months of data stay fast and readable.
            // Each point also keeps its lowest and highest reading, drawn as a faint line, so lows and highs stay visible.
            long gapMs = 20 * 60000;
            int maxPts = Math.Max(60, (int)(w / 3));
            List<GlucoseValue> spanLo = null, spanHi = null;
            List<double> means = null; // GW-CALC-19: each averaged point's exact mean, rounded only when shown
            if (average && vals.Count > maxPts * 2 && to > from)
            {
                double bucket = (to - from) / (double)maxPts;
                var pts = new List<GlucoseValue>(maxPts);
                spanLo = new List<GlucoseValue>(maxPts);
                spanHi = new List<GlucoseValue>(maxPts);
                means = new List<double>(maxPts);
                int i = 0;
                while (i < vals.Count && vals[i].Time < from) i++;
                for (int k = 0; k < maxPts && i < vals.Count; k++)
                {
                    long end = from + (long)((k + 1) * bucket);
                    long sumT = 0, sumM = 0; int n = 0, lo = int.MaxValue, hi = int.MinValue;
                    for (; i < vals.Count && vals[i].Time < end; i++)
                    {
                        sumT += vals[i].Time; sumM += vals[i].Mgdl; n++;
                        lo = Math.Min(lo, vals[i].Mgdl); hi = Math.Max(hi, vals[i].Mgdl);
                    }
                    if (n == 0) continue;
                    double mean = sumM / (double)n;
                    pts.Add(new GlucoseValue(sumT / n, (int)Math.Round(mean)));
                    means.Add(mean);
                    spanLo.Add(new GlucoseValue(sumT / n, lo));
                    spanHi.Add(new GlucoseValue(sumT / n, hi));
                }
                vals = pts;
                gapMs = Math.Max(gapMs, (long)(bucket * 2.5));
            }
            int low = s.Alarm(AlarmTypes.Low).Threshold, high = s.Alarm(AlarmTypes.High).Threshold;
            int yMin = 40, yMax = Math.Max(high + 20, 250);
            if (vals.Count > 0)
            {
                yMin = Math.Min(yMin, (spanLo ?? vals).Min(v => v.Mgdl) - 5);
                yMax = Math.Max(yMax, (spanHi ?? vals).Max(v => v.Mgdl) + 10);
            }
            Func<long, float> X = t => left + (float)((t - from) / (double)(to - from)) * w;
            Func<int, float> Y = v => bottom - (v - yMin) / (float)(yMax - yMin) * hgt;
            Func<int, float> PY = k => means != null ? bottom - (float)((means[k] - yMin) / (yMax - yMin)) * hgt : Y(vals[k].Mgdl);
            if (map != null)
            {
                map.Left = left; map.Right = right; map.Top = top; map.Bottom = bottom; map.From = from; map.To = to;
                map.YMin = yMin; map.YMax = yMax; map.Points = vals; map.Lo = spanLo; map.Hi = spanHi; map.Means = means;
            }

            using (var band = new SolidBrush(Color.FromArgb(45, C(s.ColorOk))))
                g.FillRectangle(band, left, Y(s.TargetMax), w, Math.Max(1, Y(s.TargetMin) - Y(s.TargetMax)));
            using (var pen = new Pen(Color.FromArgb(150, C(s.ColorAlarm)), 1) { DashStyle = DashStyle.Dash })
            {
                g.DrawLine(pen, left, Y(low), right, Y(low));
                g.DrawLine(pen, left, Y(high), right, Y(high));
            }
            if (axes)
            {
                using (var gp = new Pen(grid, 1))
                using (var tb = new SolidBrush(text))
                {
                    var marks = new SortedSet<int> { low, s.TargetMin, s.TargetMax, high };
                    foreach (var m in marks)
                    {
                        string lbl = Gl.Fmt(m, s.UseMmol);
                        var sz = g.MeasureString(lbl, font);
                        g.DrawString(lbl, font, tb, left - sz.Width - 2, Y(m) - sz.Height / 2);
                    }
                    double hours = (to - from) / 3600000.0;
                    var t0 = Gl.Local(from);
                    // grid lines: hours up to a day, days up to 8 days, every 2/7/14 days up to ~3 months, then months (1/3) or years
                    var ticks = new List<DateTime>();
                    int step = 24;
                    string fmt = "dd/MM";
                    if (hours <= 8 * 24)
                    {
                        step = hours <= 6 ? 1 : hours <= 12 ? 2 : hours <= 24 ? 4 : 24;
                        var tick = new DateTime(t0.Year, t0.Month, t0.Day, t0.Hour, 0, 0, DateTimeKind.Local).AddHours(1);
                        while (tick.Hour % step != 0) tick = tick.AddHours(1);
                        for (; Gl.FromDate(tick) < to; tick = tick.AddHours(step)) ticks.Add(tick);
                    }
                    else if (hours <= 100 * 24)
                    {
                        int days = hours <= 16 * 24 ? 2 : hours <= 35 * 24 ? 7 : 14;
                        for (var tick = t0.Date.AddDays(1); Gl.FromDate(tick) < to; tick = tick.AddDays(days)) ticks.Add(tick);
                    }
                    else
                    {
                        int months = hours <= 400 * 24 ? 1 : hours <= 1200 * 24 ? 3 : 12;
                        var tick = new DateTime(t0.Year, t0.Month, 1).AddMonths(1);
                        while ((tick.Month - 1) % months != 0) tick = tick.AddMonths(1);
                        for (; Gl.FromDate(tick) < to; tick = tick.AddMonths(months)) ticks.Add(tick);
                        fmt = months == 12 ? "yyyy" : months == 1 ? "MMM" : "MMM yy";
                    }
                    foreach (var tick in ticks)
                    {
                        float x = X(Gl.FromDate(tick));
                        g.DrawLine(gp, x, top, x, bottom);
                        string lbl = step >= 24 ? tick.ToString(fmt) : (Gl.Use24 ? tick.ToString("HH:mm") : (tick.ToString("%h") + " " + (tick.Hour < 12 ? I18n.T("a. m.") : I18n.T("p. m."))));
                        var sz = g.MeasureString(lbl, font);
                        g.DrawString(lbl, font, tb, x - sz.Width / 2, bottom + 1);
                    }
                }
            }
            float r = Math.Max(1.4f, Math.Min(3.2f, w / Math.Max(60f, vals.Count) * 0.9f));
            if (hgt < 60) r = Math.Max(1.2f, hgt / 30f);
            if (spanLo != null)
                using (var sp = new Pen(Color.Empty, Math.Max(1f, r * 0.6f)))
                    for (int k = 0; k < spanLo.Count; k++)
                    {
                        int lo = spanLo[k].Mgdl, hi = spanHi[k].Mgdl;
                        if (hi <= lo) continue;
                        float x = X(spanLo[k].Time);
                        // below, inside and above the target range, each in its own colour
                        Action<int, int, Color> seg = (a, b, c) => { if (b > a) { sp.Color = Color.FromArgb(80, c); g.DrawLine(sp, x, Y(a), x, Y(b)); } };
                        seg(lo, Math.Min(hi, s.TargetMin), ValueColor(s, lo));
                        seg(Math.Max(lo, s.TargetMin), Math.Min(hi, s.TargetMax), C(s.ColorOk));
                        seg(Math.Max(lo, s.TargetMax), hi, ValueColor(s, hi));
                    }
            using (var lp = new Pen(Color.FromArgb(110, C(s.ColorOk)), Math.Max(1.2f, r * 0.7f)))
                for (int i = 1; i < vals.Count; i++)
                {
                    var a = vals[i - 1]; var bb = vals[i];
                    if (bb.Time - a.Time > gapMs || a.Time < from) continue;
                    lp.Color = Color.FromArgb(120, ValueColor(s, bb.Mgdl));
                    g.DrawLine(lp, X(a.Time), PY(i - 1), X(bb.Time), PY(i));
                }
            for (int k = 0; k < vals.Count; k++)
            {
                var v = vals[k];
                if (v.Time < from || v.Time > to) continue;
                using (var b = new SolidBrush(ValueColor(s, v.Mgdl)))
                    g.FillEllipse(b, X(v.Time) - r, PY(k) - r, r * 2, r * 2);
            }
        }

        /// <summary>Tray icon showing the glucose value (like GDH status bar icon).</summary>
        public static Icon ValueIcon(string text, Color c, out IntPtr handle)
        {
            using (var bmp = new Bitmap(32, 32))
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                float size = 26;
                SizeF sz;
                Font f = null;
                while (true)
                {
                    if (f != null) f.Dispose();
                    f = new Font("Segoe UI", size, FontStyle.Bold, GraphicsUnit.Pixel);
                    sz = g.MeasureString(text, f, PointF.Empty, StringFormat.GenericTypographic);
                    if (sz.Width <= 32 || size <= 9) break;
                    size -= 1;
                }
                using (var b = new SolidBrush(c))
                    g.DrawString(text, f, b, (32 - sz.Width) / 2, (32 - sz.Height) / 2, StringFormat.GenericTypographic);
                f.Dispose();
                handle = bmp.GetHicon();
                return Icon.FromHandle(handle);
            }
        }

        static Image logo;
        /// <summary>High resolution logo (embedded logo.png).</summary>
        public static Image Logo
        {
            get
            {
                if (logo == null)
                {
                    try { using (var st = typeof(Draw).Assembly.GetManifestResourceStream("GlucoPC.logo.png")) if (st != null) logo = new Bitmap(Image.FromStream(st)); } catch { }
                    if (logo == null) logo = AppIcon.ToBitmap();
                }
                return logo;
            }
        }

        static Icon appIcon;
        public static Icon AppIcon
        {
            get
            {
                if (appIcon == null)
                {
                    try
                    {
                        using (var st = typeof(Draw).Assembly.GetManifestResourceStream("GlucoPC.app.ico"))
                            if (st != null) appIcon = new Icon(st);
                    }
                    catch { }
                }
                if (appIcon == null)
                {
                    using (var bmp = new Bitmap(64, 64))
                    using (var g = Graphics.FromImage(bmp))
                    {
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        g.Clear(Color.Transparent);
                        using (var p = new GraphicsPath())
                        {
                            p.AddBezier(32, 4, 26, 18, 10, 30, 10, 42);
                            p.AddArc(10, 20, 44, 44, 180, -180);
                            p.AddBezier(54, 42, 54, 30, 38, 18, 32, 4);
                            using (var b = new LinearGradientBrush(new Rectangle(0, 0, 64, 64), Color.FromArgb(255, 255, 90, 90), Color.FromArgb(255, 190, 20, 40), 90f))
                                g.FillPath(b, p);
                        }
                        using (var pen = new Pen(Color.White, 5) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                            g.DrawLines(pen, new[] { new Point(18, 44), new Point(26, 44), new Point(30, 34), new Point(35, 52), new Point(39, 42), new Point(46, 42) });
                        appIcon = Icon.FromHandle(bmp.GetHicon());
                    }
                }
                return appIcon;
            }
        }
    }
}
