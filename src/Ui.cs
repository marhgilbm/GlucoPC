using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace GlucoPC
{
    /// <summary>Colours, fonts and background of the current theme (all customisable).</summary>
    static class Theme
    {
        public static Color Bg, Side, Card, Border, Input, Fg, Dim, Accent, AccentDark;
        public static int CardAlpha = 255;
        public static readonly Color Danger = Color.FromArgb(239, 83, 80);
        public static readonly Color Ok = Color.FromArgb(46, 204, 113);
        public static readonly Color Warn = Color.FromArgb(241, 196, 15);
        public static bool IsDark { get { return Bg.GetBrightness() < 0.5f; } }

        /// <summary>Runs draw with fixed print colours (white page, near-black text, readable grey labels, visible grid lines),
        /// whatever the theme, and puts the theme back afterwards, also after an error. For the report PDF.</summary>
        public static void Print(Action draw)
        {
            Color bg = Bg, side = Side, card = Card, border = Border, input = Input, fg = Fg, dim = Dim, acc = Accent, accd = AccentDark;
            int alpha = CardAlpha; bool mecha = Mecha;
            try
            {
                Bg = Side = Card = Color.White; Input = Color.FromArgb(242, 243, 245);
                Border = Color.FromArgb(196, 201, 209); Fg = Color.FromArgb(17, 17, 17); Dim = Color.FromArgb(64, 70, 80);
                Accent = Color.FromArgb(37, 99, 235); AccentDark = Color.FromArgb(29, 78, 216);
                CardAlpha = 255; Mecha = false;
                draw();
            }
            finally
            {
                Bg = bg; Side = side; Card = card; Border = border; Input = input; Fg = fg; Dim = dim; Accent = acc; AccentDark = accd;
                CardAlpha = alpha; Mecha = mecha;
            }
        }

        public static float D { get { return OverlayForm.Dpi; } }
        public static int S(float v) { return (int)Math.Round(v * D); }

        public const string IconFont = "Segoe MDL2 Assets";
        public static string UiFont = "Segoe UI";
        public static float FontScale = 1f;
        public static Font Base, Small, Bold, Section, Title;
        public static Font Icon(float size) { return new Font(IconFont, size); }
        public static Font F(float size, FontStyle st)
        {
            try { return new Font(UiFont, size * FontScale, st); }
            catch { return new Font("Segoe UI", size * FontScale, st); }
        }
        public static Font Semi(float size)
        {
            if (UiFont == "Segoe UI") return new Font("Segoe UI Semibold", size * FontScale);
            if (UiFont == MechaFont) { var f = Named("Bahnschrift SemiBold", size * FontScale); if (f != null) return f; }
            return F(size, FontStyle.Bold);
        }

        /// <summary>Font by exact family name, or null if it is not installed.</summary>
        public static Font Named(string family, float size)
        {
            try
            {
                var f = new Font(family, size);
                if (string.Equals(f.Name, family, StringComparison.OrdinalIgnoreCase)) return f;
                f.Dispose();
            }
            catch { }
            return null;
        }

        // ---- background image
        static Image bgImage;
        static string bgPath;
        public static int BgDim = 60;
        public static string BgMode = "cover";
        public static Image BgImage { get { return bgImage; } }

        // Bg, Side, Card, Border, Input, Fg, Dim, Accent
        public static readonly string[] PresetNames = { "Oscuro", "Medianoche", "Grafito", "Océano", "Bosque", "Morado", "Rosa", "Claro", "Arena", "Cielo", "Niebla", "Lavanda", "Papel", "Alto contraste", "Neón Mecha" };
        public const string MechaName = "Neón Mecha";
        /// <summary>Mecha style active: cut corners, hex background, terminal look and extra animations.</summary>
        public static bool Mecha;
        public static readonly Color Orange = Color.FromArgb(255, 138, 0);
        public const string MechaFont = "Bahnschrift";
        static readonly int[][] Presets = {
            new[] { 0x111317, 0x0C0E11, 0x1B1E24, 0x2C313A, 0x242830, 0xECEFF4, 0x969EAC, 0x4F8CFF },
            new[] { 0x0D111C, 0x090C14, 0x161C2C, 0x262E44, 0x1E2538, 0xE6ECF8, 0x8C98B2, 0x6366F1 },
            new[] { 0x181818, 0x121212, 0x242424, 0x363636, 0x2E2E2E, 0xF0F0F0, 0xA0A0A0, 0xFF9F0A },
            new[] { 0x0A1920, 0x071218, 0x102630, 0x1E3E4C, 0x16323E, 0xE1F5FA, 0x82AAB6, 0x00BCD4 },
            new[] { 0x0E1611, 0x0A100C, 0x16231B, 0x24382B, 0x1E2E24, 0xE6F2EA, 0x8CA696, 0x2ECC71 },
            new[] { 0x140E1E, 0x0E0A16, 0x201830, 0x34284C, 0x2A203E, 0xF0EAFA, 0xA596BE, 0xA855F7 },
            new[] { 0x1C0E16, 0x140A10, 0x2A1622, 0x442636, 0x361E2C, 0xFAEAF2, 0xBE96AA, 0xEC4899 },
            new[] { 0xF3F5F8, 0xFFFFFF, 0xFFFFFF, 0xDEE2E8, 0xF0F2F5, 0x181C24, 0x646E7D, 0x2563EB },
            new[] { 0xF5F0E8, 0xFBF8F2, 0xFFFDF8, 0xE4DCCD, 0xF1EBE0, 0x2B2419, 0x7C705E, 0xD97706 },
            // Four colour-blind friendly light themes (2026-12-24): text at least 7:1 and secondary text at least 4.5:1 (WCAG) on every
            // surface; accents from the Okabe-Ito safe set (blue, reddish purple) or deep violet and navy, never red, green or orange, so
            // they cannot be mistaken for the fixed glucose colours (red, green, yellow) with any colour vision deficiency.
            new[] { 0xEDF3F9, 0xF6F9FC, 0xFFFFFF, 0xCBD8E6, 0xE6EEF6, 0x0E1C2B, 0x46596E, 0x005A9C },  // Cielo (sky): pale blue, Okabe-Ito blue
            new[] { 0xEFEFF1, 0xF8F8F9, 0xFFFFFF, 0xD3D3D8, 0xE9E9EC, 0x1A1A1F, 0x55555F, 0x8E2C6C },  // Niebla (mist): neutral grey, plum
            new[] { 0xF2EFF8, 0xFAF8FD, 0xFFFFFF, 0xDCD4EA, 0xECE7F5, 0x1E1630, 0x5A4F70, 0x5B3A9E },  // Lavanda (lavender): soft violet, deep violet
            new[] { 0xFAF8F3, 0xFFFFFF, 0xFFFFFF, 0x8C8579, 0xF2EFE7, 0x000000, 0x3D3A33, 0x1A3A6B },  // Papel (paper): black on warm white, strong borders, navy
            new[] { 0x000000, 0x000000, 0x0C0C0C, 0x5A5A5A, 0x181818, 0xFFFFFF, 0xD0D0D0, 0xFFD600 },
            new[] { 0x0B0713, 0x07040D, 0x150D22, 0x4B2A78, 0x1D1330, 0xE9FFE2, 0x9C8BB8, 0x6BFF3A } };

        public static void LoadPreset(AppSettings s, int i)
        {
            i = Math.Max(0, Math.Min(Presets.Length - 1, i));
            var p = Presets[i];
            Func<int, int> c = v => unchecked((int)0xFF000000) | v;
            bool wasMecha = s.UiStyle == "mecha";
            s.UiTheme = PresetNames[i];
            s.UiBg = c(p[0]); s.UiSide = c(p[1]); s.UiCard = c(p[2]); s.UiBorder = c(p[3]);
            s.UiInput = c(p[4]); s.UiText = c(p[5]); s.UiDim = c(p[6]); s.UiAccent = c(p[7]);
            s.UiStyle = PresetNames[i] == MechaName ? "mecha" : "";
            if (s.UiStyle == "mecha") { s.UiFont = MechaFont; s.UiCardAlpha = 100; }
            else if (wasMecha && s.UiFont == MechaFont) s.UiFont = "Segoe UI";
        }

        /// <summary>Chosen from the theme list: also gives the overlay the matching look.</summary>
        public static void PickPreset(AppSettings s, int i)
        {
            bool wasMecha = s.UiStyle == "mecha";
            LoadPreset(s, i);
            if (s.UiStyle == "mecha")
            {
                s.OvStyle = "mecha";
                s.OvBgColor = unchecked((int)0xFF120A1E); s.OvTextColor = unchecked((int)0xFFE9FFE2);
                s.OvFont = MechaFont; s.OvFontText = MechaFont; s.OvFontClock = MechaFont;
                s.OvBold = true; s.OvOutline = true; s.OvCorner = 8;
                if (s.OvBgOpacity < 55) s.OvBgOpacity = 70;
                s.OvAlarmStyle = "hazard";
            }
            else if (wasMecha)
            {
                s.OvStyle = "";
                if (s.OvFont == MechaFont) s.OvFont = "Segoe UI";
                if (s.OvFontText == MechaFont) s.OvFontText = "Segoe UI";
                if (s.OvFontClock == MechaFont) s.OvFontClock = "Segoe UI";
                if (s.OvAlarmStyle == "hazard") s.OvAlarmStyle = "flash";
            }
        }

        /// <summary>Neon corner brackets used by mecha cards.</summary>
        public static void MechaCorners(Graphics g, RectangleF r, float c)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float L = Math.Min(S(46), Math.Min(r.Width, r.Height) * 0.4f), w = Math.Max(1.5f, S(2));
            using (var pen = new Pen(Accent, w))
            {
                g.DrawLines(pen, new[] { new PointF(r.X + 1, r.Y + c + L * 0.5f), new PointF(r.X + 1, r.Y + c), new PointF(r.X + c, r.Y + 1), new PointF(r.X + c + L, r.Y + 1) });
                g.DrawLines(pen, new[] { new PointF(r.Right - 1, r.Bottom - c - L * 0.5f), new PointF(r.Right - 1, r.Bottom - c), new PointF(r.Right - c, r.Bottom - 1), new PointF(r.Right - c - L, r.Bottom - 1) });
            }
            using (var b = new SolidBrush(Orange))
                g.FillRectangle(b, r.Right - c - S(26), r.Y + S(4), S(18), S(3));
        }

        /// <summary>Rectangle with cut (chamfered) corners.</summary>
        public static GraphicsPath Chamfer(RectangleF r, float c)
        {
            var p = new GraphicsPath();
            c = Math.Max(0, Math.Min(c, Math.Min(r.Width, r.Height) / 2));
            if (c < 1) { p.AddRectangle(r); return p; }
            p.AddPolygon(new[] {
                new PointF(r.X + c, r.Y), new PointF(r.Right - c, r.Y), new PointF(r.Right, r.Y + c), new PointF(r.Right, r.Bottom - c),
                new PointF(r.Right - c, r.Bottom), new PointF(r.X + c, r.Bottom), new PointF(r.X, r.Bottom - c), new PointF(r.X, r.Y + c) });
            return p;
        }

        public static void Apply(AppSettings s)
        {
            Bg = Color.FromArgb(s.UiBg); Side = Color.FromArgb(s.UiSide); Card = Color.FromArgb(s.UiCard);
            Border = Color.FromArgb(s.UiBorder); Input = Color.FromArgb(s.UiInput); Fg = Color.FromArgb(s.UiText);
            Dim = Color.FromArgb(s.UiDim); Accent = Color.FromArgb(s.UiAccent);
            AccentDark = Mix(Accent, Color.Black, 0.18f);
            CardAlpha = Math.Max(30, Math.Min(255, s.UiCardAlpha * 255 / 100));
            UiFont = string.IsNullOrEmpty(s.UiFont) ? "Segoe UI" : s.UiFont;
            FontScale = Math.Max(0.8f, Math.Min(1.4f, s.UiFontScale / 100f));
            Base = F(9.75f, FontStyle.Regular);
            Small = F(8.5f, FontStyle.Regular);
            Bold = Semi(9.75f);
            Mecha = s.UiStyle == "mecha";
            Section = Semi(11f);
            Title = Semi(18f);
            if (Mecha)
            {
                Title = Named("Bahnschrift SemiBold Condensed", 24f * FontScale) ?? Semi(20f);
                Section = Named("Bahnschrift SemiBold Condensed", 12.5f * FontScale) ?? Semi(11f);
            }
            bgCache = null;
            BgDim = s.UiBgDim;
            BgMode = s.UiBgMode ?? "cover";
            if (bgPath != s.UiBgImage)
            {
                bgPath = s.UiBgImage;
                if (bgImage != null) { bgImage.Dispose(); bgImage = null; }
                try { bgImage = Media.LoadImage(bgPath); } // a local picture only, checked (GW-11, B16)
                catch (Exception ex) { Log.E("Fondo: " + ex.Message); }
            }
            Anim.Enabled = s.UiAnimations;
            Anim.Speed = Math.Max(0.25, s.UiAnimSpeed / 100.0);
            Gl.Use24 = s.OvClock24;
        }

        /// <summary>Loads an image without keeping the file locked.</summary>
        public static Image LoadImage(string path)
        {
            using (var ms = new MemoryStream(File.ReadAllBytes(path)))
            using (var img = Image.FromStream(ms))
                return new Bitmap(img);
        }

        public static Color Mix(Color a, Color b, float t)
        {
            t = Math.Max(0, Math.Min(1, t));
            return Color.FromArgb((int)(a.A + (b.A - a.A) * t), (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }

        public static Color CardFill { get { return Color.FromArgb(CardAlpha, Card); } }
        public static Color OnAccent { get { return Accent.GetBrightness() > 0.72f ? Color.Black : Color.White; } }

        /// <summary>Paints the page background (colour + optional image + dim layer).</summary>
        public static void PaintBackground(Graphics g, Rectangle r)
        {
            using (var b = new SolidBrush(Bg)) g.FillRectangle(b, r);
            if (Mecha && bgImage == null && r.Width > 0 && r.Height > 0)
            {
                if (bgCache == null || bgCache.Width < r.Width || bgCache.Height < r.Height)
                {
                    if (bgCache != null) bgCache.Dispose();
                    bgCache = MechaBackground(Math.Max(r.Width, S(1400)), Math.Max(r.Height, S(1000)));
                }
                g.DrawImageUnscaledAndClipped(bgCache, new Rectangle(r.X, r.Y, r.Width, r.Height));
                return;
            }
            if (bgImage == null || r.Width <= 0 || r.Height <= 0) return;
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            if (BgMode == "tile")
                using (var tb = new TextureBrush(bgImage)) g.FillRectangle(tb, r);
            else if (BgMode == "stretch")
                g.DrawImage(bgImage, r);
            else
            {
                float iw = bgImage.Width, ih = bgImage.Height;
                float sc = BgMode == "fit" ? Math.Min(r.Width / iw, r.Height / ih) : BgMode == "center" ? 1f : Math.Max(r.Width / iw, r.Height / ih);
                float w = iw * sc, h = ih * sc;
                g.DrawImage(bgImage, r.X + (r.Width - w) / 2, r.Y + (r.Height - h) / 2, w, h);
            }
            if (BgDim > 0)
                using (var b = new SolidBrush(Color.FromArgb(BgDim * 255 / 100, Bg))) g.FillRectangle(b, r);
        }

        static Bitmap bgCache;

        /// <summary>Mecha page background: hexagon grid, scanlines, warning stripes and system text.</summary>
        static Bitmap MechaBackground(int w, int h)
        {
            var bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Bg);
                // soft purple glow from the top-left
                using (var gp = new GraphicsPath())
                {
                    gp.AddEllipse(-w * 0.4f, -h * 0.6f, w * 1.2f, h * 1.3f);
                    using (var pb = new PathGradientBrush(gp) { CenterColor = Color.FromArgb(70, 120, 50, 190), SurroundColors = new[] { Color.FromArgb(0, Bg) } })
                        g.FillPath(pb, gp);
                }
                // hexagon grid
                float R = S(26), hw = (float)(Math.Sqrt(3) * R);
                using (var pen = new Pen(Color.FromArgb(34, Border.R, Border.G, Border.B), 1))
                using (var hot = new Pen(Color.FromArgb(70, Accent), 1))
                {
                    var rnd = new Random(7);
                    int row = 0;
                    for (float y = -R; y < h + R; y += R * 1.5f, row++)
                        for (float x = (row % 2 == 0 ? 0 : hw / 2) - hw; x < w + hw; x += hw)
                        {
                            var pts = new PointF[6];
                            for (int k = 0; k < 6; k++)
                            {
                                double a = Math.PI / 180 * (60 * k - 30);
                                pts[k] = new PointF(x + R * (float)Math.Cos(a), y + R * (float)Math.Sin(a));
                            }
                            g.DrawPolygon(rnd.Next(40) == 0 ? hot : pen, pts);
                        }
                }
                // scanlines
                using (var pen = new Pen(Color.FromArgb(14, 0, 0, 0), 1))
                    for (int y = 0; y < h; y += 3) g.DrawLine(pen, 0, y, w, y);
                // warning stripes (bottom-right) and system text
                float sw = S(14), bandH = S(18), bx = w - S(520), by = h - S(60);
                using (var clip = new GraphicsPath())
                {
                    clip.AddRectangle(new RectangleF(bx, by, S(480), bandH));
                    g.SetClip(clip);
                    using (var yb = new SolidBrush(Color.FromArgb(60, Orange)))
                        for (float x = bx - bandH; x < bx + S(500); x += sw * 2)
                            g.FillPolygon(yb, new[] { new PointF(x, by + bandH), new PointF(x + sw, by + bandH), new PointF(x + sw + bandH, by), new PointF(x + bandH, by) });
                    g.ResetClip();
                }
                using (var f = Named("Bahnschrift SemiBold Condensed", 22f) ?? new Font("Segoe UI", 18f, FontStyle.Bold))
                using (var b = new SolidBrush(Color.FromArgb(26, Accent)))
                    g.DrawString("GLUCOSE MONITORING SYSTEM", f, b, bx, by - f.Height - S(4));
                using (var f = new Font("Consolas", S(9), GraphicsUnit.Pixel))
                using (var b = new SolidBrush(Color.FromArgb(48, Orange)))
                    g.DrawString("SYS.STATUS: NOMINAL   LINK: ACTIVE   CODE 0x" + (Accent.ToArgb() & 0xFFFFFF).ToString("X6"), f, b, bx, by + bandH + S(6));
            }
            return bmp;
        }

        public static GraphicsPath Round(RectangleF r, float rad)
        {
            if (Mecha) return Chamfer(r, Math.Min(rad, Math.Min(r.Width, r.Height) / 2f));
            var p = new GraphicsPath();
            float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
            if (d < 1) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr h, string app, string id);
        public static void DarkScroll(Control c) { try { SetWindowTheme(c.Handle, IsDark ? "DarkMode_Explorer" : "Explorer", null); } catch { } }
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int val, int size);
        /// <summary>Title bar matching the theme (Windows 10 2004+/11).</summary>
        public static void DarkTitle(Form f)
        {
            try
            {
                int on = IsDark ? 1 : 0;
                DwmSetWindowAttribute(f.Handle, 20, ref on, 4);
                int color = Side.R | (Side.G << 8) | (Side.B << 16);
                DwmSetWindowAttribute(f.Handle, 35, ref color, 4);
                int text = Fg.R | (Fg.G << 8) | (Fg.B << 16);
                DwmSetWindowAttribute(f.Handle, 36, ref text, 4);
            }
            catch { }
        }
    }

    /// <summary>Tiny animation engine (ease-out), respects the "animations" setting.</summary>
    static class Anim
    {
        public static bool Enabled = true;
        public static double Speed = 1;
        class Job { public DateTime Start; public double Ms; public Action<double> Step; public Action Done; public object Key; }
        static readonly List<Job> jobs = new List<Job>();
        static Timer timer;

        public static double Ease(double t) { return 1 - Math.Pow(1 - t, 3); }

        /// <summary>Runs step(0..1) over ms. A new animation with the same key replaces the old one.</summary>
        public static void Run(object key, double ms, Action<double> step, Action done)
        {
            if (key != null) jobs.RemoveAll(j => Equals(j.Key, key));
            if (!Enabled || ms <= 0)
            {
                step(1);
                if (done != null) done();
                return;
            }
            jobs.Add(new Job { Start = DateTime.Now, Ms = ms / Speed, Step = step, Done = done, Key = key });
            if (timer == null)
            {
                timer = new Timer { Interval = 15 };
                timer.Tick += Tick;
            }
            timer.Start();
        }

        static void Tick(object sender, EventArgs e)
        {
            var now = DateTime.Now;
            foreach (var j in jobs.ToArray())
            {
                double p = Math.Min(1, (now - j.Start).TotalMilliseconds / j.Ms);
                try { j.Step(Ease(p)); } catch { }
                if (p >= 1)
                {
                    jobs.Remove(j);
                    try { if (j.Done != null) j.Done(); } catch { }
                }
            }
            if (jobs.Count == 0) timer.Stop();
        }

        public static void FadeIn(Form f)
        {
            if (!Enabled) return;
            f.Opacity = 0;
            f.Shown += delegate { Run(f, 220, p => { if (!f.IsDisposed) f.Opacity = p; }, null); };
        }
    }

    /// <summary>Base for owner-drawn controls, with animated hover (0..1).</summary>
    class Owner : Control
    {
        protected bool hover;
        protected float hv;
        public Owner()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.SupportsTransparentBackColor | ControlStyles.ResizeRedraw, true);
            BackColor = Color.Transparent;
            ForeColor = Theme.Fg;
            Font = Theme.Base;
        }
        void HoverTo(float target)
        {
            float start = hv;
            Anim.Run(this, 160, p => { hv = start + (target - start) * (float)p; if (!IsDisposed) Invalidate(); }, null);
        }
        protected override void OnMouseEnter(EventArgs e) { hover = true; HoverTo(1); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; HoverTo(0); base.OnMouseLeave(e); }
    }

    /// <summary>On/off switch with sliding knob.</summary>
    class Toggle : Owner
    {
        bool on;
        float pos;
        public event EventHandler CheckedChanged;
        public bool Checked
        {
            get { return on; }
            set
            {
                if (on == value) return;
                on = value;
                float start = pos, target = on ? 1 : 0;
                Anim.Run("tg" + GetHashCode(), 180, p => { pos = start + (target - start) * (float)p; if (!IsDisposed) Invalidate(); }, null);
                var h = CheckedChanged; if (h != null) h(this, EventArgs.Empty);
            }
        }
        public Toggle(bool val)
        {
            on = val; pos = val ? 1 : 0;
            Size = new Size(Theme.S(46), Theme.S(24));
            Cursor = Cursors.Hand;
            Anchor = AnchorStyles.Right;
        }
        protected override void OnClick(EventArgs e) { Checked = !Checked; base.OnClick(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new RectangleF(1, 1, Width - 3, Height - 3);
            Color off = Theme.Mix(Theme.Border, Theme.Fg, 0.12f + hv * 0.1f);
            Color onc = Theme.Mix(Theme.Accent, Theme.AccentDark, hv);
            using (var p = Theme.Round(r, r.Height / 2))
            using (var b = new SolidBrush(Theme.Mix(off, onc, pos))) g.FillPath(b, p);
            float k = r.Height - Theme.S(8);
            float x = r.X + Theme.S(4) + (r.Width - k - Theme.S(8)) * pos;
            using (var b = new SolidBrush(Color.White)) g.FillEllipse(b, x, r.Y + Theme.S(4), k, k);
        }
    }

    /// <summary>Flat slider with value text.</summary>
    class Slider : Owner
    {
        int min, max, val;
        readonly string suffix;
        bool drag;
        public event EventHandler ValueChanged;
        public event EventHandler Released;
        public int Value
        {
            get { return val; }
            set
            {
                int v = Math.Max(min, Math.Min(max, value));
                if (v == val) return;
                val = v; Invalidate();
                var h = ValueChanged; if (h != null) h(this, EventArgs.Empty);
            }
        }
        public Slider(int min, int max, int val, string suffix)
        {
            this.min = min; this.max = max; this.val = Math.Max(min, Math.Min(max, val)); this.suffix = suffix;
            Size = new Size(Theme.S(300), Theme.S(28));
            Cursor = Cursors.Hand;
            Anchor = AnchorStyles.Right;
        }
        float TrackW { get { return Width - Theme.S(64); } }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float pad = Theme.S(9), cy = Height / 2f, tw = TrackW - pad * 2;
            float frac = max > min ? (val - min) / (float)(max - min) : 0;
            using (var p = Theme.Round(new RectangleF(pad, cy - Theme.S(2), tw, Theme.S(4)), Theme.S(2)))
            using (var b = new SolidBrush(Theme.Mix(Theme.Border, Theme.Fg, 0.1f))) g.FillPath(b, p);
            using (var p = Theme.Round(new RectangleF(pad, cy - Theme.S(2), Math.Max(1, tw * frac), Theme.S(4)), Theme.S(2)))
            using (var b = new SolidBrush(Theme.Accent)) g.FillPath(b, p);
            float kr = Theme.S(8) + Theme.S(2) * (drag ? 1 : hv);
            float kx = pad + tw * frac;
            using (var b = new SolidBrush(Color.White)) g.FillEllipse(b, kx - kr, cy - kr, kr * 2, kr * 2);
            using (var pen = new Pen(Theme.Mix(Theme.Border, Color.Black, 0.2f))) g.DrawEllipse(pen, kx - kr, cy - kr, kr * 2, kr * 2);
            using (var b = new SolidBrush(Theme.Accent)) g.FillEllipse(b, kx - kr / 2.2f, cy - kr / 2.2f, kr / 1.1f, kr / 1.1f);
            TextRenderer.DrawText(g, val + suffix, Theme.Base, new Rectangle((int)TrackW, 0, Width - (int)TrackW, Height), Theme.Fg,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Right);
        }
        void SetFromX(int x)
        {
            float pad = Theme.S(9), tw = TrackW - pad * 2;
            float f = Math.Max(0, Math.Min(1, (x - pad) / tw));
            Value = (int)Math.Round(min + f * (max - min));
        }
        protected override void OnMouseDown(MouseEventArgs e) { drag = true; SetFromX(e.X); base.OnMouseDown(e); }
        protected override void OnMouseMove(MouseEventArgs e) { if (drag) SetFromX(e.X); base.OnMouseMove(e); }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            drag = false; Invalidate(); base.OnMouseUp(e);
            var h = Released; if (h != null) h(this, EventArgs.Empty);
        }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            Value += e.Delta > 0 ? 1 : -1; base.OnMouseWheel(e);
            var h = Released; if (h != null) h(this, EventArgs.Empty);
        }
    }

    /// <summary>Rounded button (primary = accent).</summary>
    class FlatBtn : Owner
    {
        readonly bool primary;
        readonly string icon;
        public FlatBtn(string text, bool primary, EventHandler click) : this(text, primary, null, click) { }
        public FlatBtn(string text, bool primary, string icon, EventHandler click)
        {
            Text = text; this.primary = primary; this.icon = icon;
            Font = Theme.Bold;
            Cursor = Cursors.Hand;
            var sz = TextRenderer.MeasureText(text, Font);
            Size = new Size(sz.Width + Theme.S(icon != null ? 52 : 32), Math.Max(Theme.S(34), sz.Height + Theme.S(14)));
            Margin = new Padding(0, Theme.S(4), Theme.S(8), Theme.S(4));
            if (click != null) Click += click;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color bg = primary ? Theme.Mix(Theme.Accent, Theme.AccentDark, hv) : Theme.Mix(Theme.Input, Theme.Mix(Theme.Input, Theme.Fg, 0.12f), hv);
            if (!Enabled) bg = Theme.Mix(Theme.Input, Theme.Bg, 0.5f);
            Color fg = primary ? Theme.OnAccent : Theme.Fg;
            if (!Enabled) fg = Theme.Dim;
            using (var p = Theme.Round(new RectangleF(0, 0, Width - 1, Height - 1), Theme.S(6)))
            {
                using (var b = new SolidBrush(bg)) g.FillPath(b, p);
                if (!primary) using (var pen = new Pen(Theme.Border)) g.DrawPath(pen, p);
            }
            int x = Theme.S(16);
            if (icon != null)
            {
                using (var f = Theme.Icon(10f))
                    TextRenderer.DrawText(g, icon, f, (string.IsNullOrEmpty(Text) ? new Rectangle(0, 0, Width, Height) : new Rectangle(Theme.S(12), 0, Theme.S(20), Height)), fg, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
                x = Theme.S(36);
            }
            TextRenderer.DrawText(g, Text, Font, new Rectangle(x, 0, Width - x - Theme.S(8), Height), fg, TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
        }
    }

    /// <summary>Text box with rounded border and optional "show password" eye.</summary>
    class InputBox : Panel
    {
        public readonly TextBox Box;
        bool focused;
        public InputBox(string text, bool password)
        {
            SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
            BackColor = Color.Transparent;
            Size = new Size(Theme.S(320), Math.Max(Theme.S(34), Theme.Base.Height + Theme.S(14)));
            Anchor = AnchorStyles.Right;
            Box = new TextBox { BorderStyle = BorderStyle.None, BackColor = Theme.Input, ForeColor = Theme.Fg, Font = Theme.Base, Text = text ?? "", UseSystemPasswordChar = password };
            int top = (Height - Box.PreferredHeight) / 2;
            Padding = new Padding(Theme.S(10), top, Theme.S(8), 0);
            Box.Dock = DockStyle.Fill;
            if (password)
            {
                var eye = new Label { Text = "", Font = Theme.Icon(11f), ForeColor = Theme.Dim, Dock = DockStyle.Right, Width = Theme.S(28), TextAlign = ContentAlignment.TopCenter, Cursor = Cursors.Hand, BackColor = Theme.Input };
                new ToolTip().SetToolTip(eye, I18n.T("Mostrar u ocultar la contraseña"));
                eye.Click += delegate
                {
                    Box.UseSystemPasswordChar = !Box.UseSystemPasswordChar;
                    eye.Text = Box.UseSystemPasswordChar ? "" : "";
                    eye.ForeColor = Box.UseSystemPasswordChar ? Theme.Dim : Theme.Accent;
                };
                Controls.Add(Box);
                Controls.Add(eye);
            }
            else Controls.Add(Box);
            Box.GotFocus += delegate { focused = true; Invalidate(); };
            Box.LostFocus += delegate { focused = false; Invalidate(); };
            Click += delegate { Box.Focus(); };
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var p = Theme.Round(new RectangleF(0, 0, Width - 1, Height - 1), Theme.S(6)))
            {
                using (var b = new SolidBrush(Theme.Input)) g.FillPath(b, p);
                using (var pen = new Pen(focused ? Theme.Accent : Theme.Border, focused ? 1.5f : 1f)) g.DrawPath(pen, p);
            }
        }
    }

    /// <summary>Themed drop-down list; optional preview of each item in its own font.</summary>
    class DarkCombo : ComboBox
    {
        public bool FontPreview;
        readonly Dictionary<string, Font> fonts = new Dictionary<string, Font>();
        public DarkCombo()
        {
            DropDownStyle = ComboBoxStyle.DropDownList;
            FlatStyle = FlatStyle.Flat;
            DrawMode = DrawMode.OwnerDrawFixed;
            BackColor = Theme.Input;
            ForeColor = Theme.Fg;
            Font = Theme.Base;
            ItemHeight = Math.Max(Theme.S(24), Theme.Base.Height + Theme.S(8));
            Width = Theme.S(320);
            Anchor = AnchorStyles.Right;
            MaxDropDownItems = 14;
        }
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == 0xF)
            {
                int bw = SystemInformation.VerticalScrollBarWidth + 2;
                using (var g = Graphics.FromHwnd(Handle))
                {
                    var r = new Rectangle(Width - bw - 1, 1, bw, Height - 2);
                    using (var b = new SolidBrush(Theme.Input)) g.FillRectangle(b, r);
                    using (var f = Theme.Icon(8f))
                        TextRenderer.DrawText(g, "", f, r, Theme.Dim, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
                    using (var pen = new Pen(Focused ? Theme.Accent : Theme.Border)) g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
                }
            }
        }
        Font ItemFont(string name)
        {
            Font f;
            if (fonts.TryGetValue(name, out f)) return f;
            try { f = new Font(name, 11f); } catch { f = Font; }
            fonts[name] = f;
            return f;
        }
        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0) return;
            bool sel = (e.State & DrawItemState.Selected) != 0 && (e.State & DrawItemState.ComboBoxEdit) == 0;
            using (var b = new SolidBrush(sel ? Theme.Accent : Theme.Input)) e.Graphics.FillRectangle(b, e.Bounds);
            var item = Items[e.Index];
            string text = item.ToString();
            var f = Font;
            if (FontPreview && (e.State & DrawItemState.ComboBoxEdit) == 0)
            {
                var it = item as UiItem;
                f = ItemFont(it != null ? it.Key : text);
            }
            TextRenderer.DrawText(e.Graphics, text, f, new Rectangle(e.Bounds.X + Theme.S(6), e.Bounds.Y, e.Bounds.Width - Theme.S(6), e.Bounds.Height),
                sel ? Theme.OnAccent : Theme.Fg, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
        }
    }

    class UiItem
    {
        public string Key, Text;
        public UiItem(string k, string t) { Key = k; Text = t; }
        public override string ToString() { return Text; }
    }

    /// <summary>Colour swatch that opens the colour picker.</summary>
    class Swatch : Owner
    {
        Color c;
        public event Action<int> Picked;
        public Swatch(int argb)
        {
            c = Color.FromArgb(argb);
            Size = new Size(Theme.S(64), Theme.S(30));
            Cursor = Cursors.Hand;
            Anchor = AnchorStyles.Right;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var p = Theme.Round(new RectangleF(1, 1, Width - 3, Height - 3), Theme.S(6)))
            {
                using (var b = new SolidBrush(c)) g.FillPath(b, p);
                using (var pen = new Pen(Theme.Mix(Theme.Border, Theme.Fg, hv), 1.5f)) g.DrawPath(pen, p);
            }
        }
        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            using (var dlg = new ColorDialog { Color = c, FullOpen = true })
                if (dlg.ShowDialog(FindForm()) == DialogResult.OK)
                {
                    c = dlg.Color;
                    Invalidate();
                    var h = Picked;
                    if (h != null) h(c.ToArgb() | unchecked((int)0xFF000000));
                }
        }
    }

    /// <summary>A settings card: rows of (title + description) | control, with separators.
    /// Transparent corners and (optionally) semi-transparent fill over a background image.</summary>
    class Card : TableLayoutPanel
    {
        public Card()
        {
            SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
            ColumnCount = 2;
            ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            BackColor = Color.Transparent;
            Padding = new Padding(Theme.S(18), Theme.S(4), Theme.S(18), Theme.S(4));
            Margin = new Padding(0, 0, 0, Theme.S(22));
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            base.OnPaintBackground(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var p = Theme.Round(new RectangleF(0, 0, Width - 1, Height - 1), Theme.S(10)))
            {
                using (var b = new SolidBrush(Theme.CardFill)) e.Graphics.FillPath(b, p);
                using (var pen = new Pen(Theme.Border)) e.Graphics.DrawPath(pen, p);
            }
            if (Theme.Mecha) Theme.MechaCorners(e.Graphics, new RectangleF(0, 0, Width - 1, Height - 1), Theme.S(10));
        }

        protected override void OnCellPaint(TableLayoutCellPaintEventArgs e)
        {
            base.OnCellPaint(e);
            if (e.Row > 0)
                using (var pen = new Pen(Theme.Border))
                    e.Graphics.DrawLine(pen, e.CellBounds.Left, e.CellBounds.Top, e.CellBounds.Right, e.CellBounds.Top);
        }

        public void Row(string title, string desc, Control c)
        {
            var left = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, BackColor = Color.Transparent,
                Margin = new Padding(0, Theme.S(12), Theme.S(16), Theme.S(12)), Anchor = AnchorStyles.Left };
            left.Controls.Add(new Label { Text = title, AutoSize = true, ForeColor = Theme.Fg, Font = Theme.Base, Margin = new Padding(0), BackColor = Color.Transparent });
            if (!string.IsNullOrEmpty(desc))
                left.Controls.Add(new Label { Text = desc, AutoSize = true, ForeColor = Theme.Dim, Font = Theme.Small, MaximumSize = new Size(Theme.S(440), 0), Margin = new Padding(0, Theme.S(2), 0, 0), BackColor = Color.Transparent });
            Controls.Add(left, 0, RowCount);
            if (c == null) c = new Label { AutoSize = true };
            c.Margin = new Padding(0, Theme.S(8), 0, Theme.S(8));
            Controls.Add(c, 1, RowCount);
            RowCount++;
        }

        public void Full(Control c)
        {
            c.Margin = new Padding(0, Theme.S(10), 0, Theme.S(10));
            Controls.Add(c, 0, RowCount);
            SetColumnSpan(c, 2);
            RowCount++;
        }

        public void Note(string text)
        {
            Full(new Label { Text = text, AutoSize = true, ForeColor = Theme.Dim, Font = Theme.Small, MaximumSize = new Size(Theme.S(760), 0), BackColor = Color.Transparent });
        }

        /// <summary>A note in the given colour that the caller can change or hide later (e.g. a validation message).</summary>
        public Label LiveNote(string text, Color color)
        {
            var l = new Label { Text = text, AutoSize = true, ForeColor = color, Font = Theme.Small, MaximumSize = new Size(Theme.S(760), 0), BackColor = Color.Transparent };
            Full(l);
            return l;
        }
    }

    /// <summary>Sidebar navigation entry with animated highlight.</summary>
    class NavButton : Owner
    {
        bool selected;
        float sel;
        readonly string icon;
        public bool Selected
        {
            get { return selected; }
            set
            {
                if (selected == value) return;
                selected = value;
                float start = sel, target = value ? 1 : 0;
                Anim.Run("nav" + GetHashCode(), 220, p => { sel = start + (target - start) * (float)p; if (!IsDisposed) Invalidate(); }, null);
            }
        }
        public NavButton(string icon, string text)
        {
            this.icon = icon;
            Text = text;
            Font = Theme.F(10.5f, FontStyle.Regular);
            Height = Math.Max(Theme.S(44), Font.Height + Theme.S(22));
            Cursor = Cursors.Hand;
            Dock = DockStyle.Top;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new RectangleF(Theme.S(10), Theme.S(3), Width - Theme.S(20), Height - Theme.S(6));
            float a = Math.Max(sel, hv * 0.6f);
            if (a > 0.01f)
                using (var p = Theme.Round(r, Theme.S(8)))
                using (var b = new SolidBrush(Color.FromArgb((int)(255 * a), Theme.Mix(Theme.Side, Theme.Input, 0.5f + sel * 0.5f))))
                    g.FillPath(b, p);
            if (sel > 0.01f)
            {
                float h = r.Height * 0.5f * sel;
                using (var p = Theme.Round(new RectangleF(r.X, r.Y + (r.Height - h) / 2, Theme.S(3), Math.Max(1, h)), Theme.S(2)))
                using (var b = new SolidBrush(Theme.Accent)) g.FillPath(b, p);
            }
            Color fg = Theme.Mix(Theme.Dim, Theme.Fg, Math.Max(sel, hv));
            bool compact = Width < Theme.S(150);
            using (var f = Theme.Icon(12f))
                TextRenderer.DrawText(g, icon, f, new Rectangle(compact ? (Width - Theme.S(24)) / 2 : Theme.S(24), 0, Theme.S(24), Height), Theme.Mix(fg, Theme.Accent, sel), TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
            if (!compact)
            TextRenderer.DrawText(g, Theme.Mecha ? Text.ToUpperInvariant() : Text, Font, new Rectangle(Theme.S(58) + (int)(Theme.S(3) * hv), 0, Width - Theme.S(60), Height), fg, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
            if (Theme.Mecha && sel > 0.01f && !compact)
                using (var b = new SolidBrush(Color.FromArgb((int)(255 * sel), Theme.Orange)))
                    g.FillRectangle(b, Width - Theme.S(22), Height / 2f - Theme.S(3), Theme.S(6), Theme.S(6));
        }
    }

    /// <summary>Square icon button with a rounded hover background (e.g. the sidebar menu toggle).</summary>
    class IconBtn : Owner
    {
        public string Icon;
        public IconBtn(string icon, EventHandler click)
        {
            Icon = icon;
            Size = new Size(Theme.S(36), Theme.S(36));
            Cursor = Cursors.Hand;
            if (click != null) Click += click;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (hv > 0.01f)
                using (var p = Theme.Round(new RectangleF(0, 0, Width - 1, Height - 1), Theme.S(8)))
                using (var b = new SolidBrush(Color.FromArgb((int)(255 * hv), Theme.Input))) g.FillPath(b, p);
            using (var f = Theme.Icon(12f))
                TextRenderer.DrawText(g, Icon, f, ClientRectangle, Theme.Mix(Theme.Dim, Theme.Fg, hv), TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
        }
    }

    /// <summary>Month calendar drawn in the theme colours (the Windows one ignores them): month and arrows on top, the week's
    /// day names, then the days. Days outside Min..Max are faded and can't be chosen; days in Marked (with readings) are bright
    /// with a small dot; the selected day is filled with the accent colour and today has an accent ring. Picked is raised with
    /// the chosen day. The mouse wheel changes the month.</summary>
    class DayCalendar : Control
    {
        public event Action<DateTime> Picked;
        /// <summary>Optional date range to shade (when RangeEnd is after RangeStart).</summary>
        public DateTime RangeStart, RangeEnd;
        readonly DateTime min, max, selected;
        readonly HashSet<DateTime> marked;
        DateTime month;
        int hoverCell = -1, hoverNav;
        readonly int pad = Theme.S(12), head = Theme.S(44), dow = Theme.S(26), cellH = Theme.S(34);

        public DayCalendar(DateTime min, DateTime max, DateTime selected, IEnumerable<DateTime> marked)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            this.min = min.Date; this.max = max.Date; this.selected = selected.Date;
            this.marked = new HashSet<DateTime>();
            foreach (var d in marked) this.marked.Add(d.Date);
            month = new DateTime(this.selected.Year, this.selected.Month, 1);
            BackColor = Color.FromArgb(255, Theme.Card);
            Font = Theme.Base;
            Size = new Size(Theme.S(296), pad + head + dow + 6 * cellH + pad);
        }

        float CellW { get { return (Width - 2f * pad) / 7; } }
        bool CanPrev { get { return month > new DateTime(min.Year, min.Month, 1); } }
        bool CanNext { get { return month < new DateTime(max.Year, max.Month, 1); } }
        Rectangle PrevRect { get { return new Rectangle(pad, pad + Theme.S(4), Theme.S(32), Theme.S(32)); } }
        Rectangle NextRect { get { return new Rectangle(Width - pad - Theme.S(32), pad + Theme.S(4), Theme.S(32), Theme.S(32)); } }

        /// <summary>First day shown in the grid: the start of the week that holds the 1st of the month.</summary>
        DateTime GridStart()
        {
            int first = (int)System.Globalization.CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek;
            int back = ((int)month.DayOfWeek - first + 7) % 7;
            return month.AddDays(-back);
        }

        RectangleF CellRect(int i) { return new RectangleF(pad + (i % 7) * CellW, pad + head + dow + (i / 7) * cellH, CellW, cellH); }

        int CellAt(Point p)
        {
            float x = p.X - pad, y = p.Y - pad - head - dow;
            if (x < 0 || y < 0 || x >= 7 * CellW || y >= 6 * cellH) return -1;
            return (int)(y / cellH) * 7 + (int)(x / CellW);
        }

        bool Allowed(DateTime d) { return d >= min && d <= max; }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);
            using (var pen = new Pen(Theme.Border)) g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            var cc = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;

            // month title and arrows
            string title = month.ToString("MMMM yyyy");
            if (title.Length > 0) title = char.ToUpper(title[0]) + title.Substring(1);
            using (var f = Theme.Semi(11f))
                TextRenderer.DrawText(g, title, f, new Rectangle(0, pad + Theme.S(4), Width, Theme.S(32)), Theme.Fg, cc);
            Action<Rectangle, string, bool, bool> nav = (r, icon, on, hot) =>
            {
                if (on && hot)
                    using (var p = Theme.Round(r, Theme.S(8)))
                    using (var b = new SolidBrush(Theme.Input)) g.FillPath(b, p);
                using (var f = Theme.Icon(10f))
                    TextRenderer.DrawText(g, icon, f, r, on ? (hot ? Theme.Fg : Theme.Dim) : Theme.Mix(Theme.Dim, BackColor, 0.6f), cc);
            };
            nav(PrevRect, "\uE76B", CanPrev, hoverNav < 0);
            nav(NextRect, "\uE76C", CanNext, hoverNav > 0);

            // day names, starting with the culture's first day of the week
            var names = System.Globalization.CultureInfo.CurrentCulture.DateTimeFormat.ShortestDayNames;
            int firstDow = (int)System.Globalization.CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek;
            for (int i = 0; i < 7; i++)
                TextRenderer.DrawText(g, names[(firstDow + i) % 7], Theme.Small,
                    new Rectangle((int)(pad + i * CellW), pad + head, (int)CellW, dow), Theme.Dim, cc);

            // days
            var start = GridStart();
            using (var bold = Theme.Semi(9.5f))
                for (int i = 0; i < 42; i++)
                {
                    var d = start.AddDays(i);
                    var rc = CellRect(i);
                    float dia = Math.Min(rc.Width, rc.Height) - Theme.S(4);
                    var circle = new RectangleF(rc.X + (rc.Width - dia) / 2, rc.Y + (rc.Height - dia) / 2, dia, dia);
                    bool inMonth = d.Month == month.Month, on = Allowed(d), sel = d == selected, has = marked.Contains(d);
                    // the chosen date range: a soft band from the start day to the end day, both ends marked
                    if (RangeEnd > RangeStart && d >= RangeStart && d <= RangeEnd)
                    {
                        float bx0 = d == RangeStart ? rc.X + rc.Width / 2 : rc.X, bx1 = d == RangeEnd ? rc.X + rc.Width / 2 : rc.Right;
                        using (var b = new SolidBrush(Color.FromArgb(50, Theme.Accent))) g.FillRectangle(b, bx0, circle.Y, bx1 - bx0, dia);
                        if ((d == RangeStart || d == RangeEnd) && !sel)
                            using (var b = new SolidBrush(Color.FromArgb(110, Theme.Accent))) g.FillEllipse(b, circle);
                    }
                    if (sel) using (var b = new SolidBrush(Theme.Accent)) g.FillEllipse(b, circle);
                    else if (on && i == hoverCell) using (var b = new SolidBrush(Theme.Mix(Theme.Input, Theme.Fg, 0.15f))) g.FillEllipse(b, circle);
                    if (d == DateTime.Today && !sel) using (var pen = new Pen(Theme.Accent, Theme.S(1.5f))) g.DrawEllipse(pen, circle);
                    Color c = sel ? Theme.OnAccent : !on ? Theme.Mix(Theme.Dim, BackColor, 0.65f) : has ? Theme.Fg : Theme.Dim;
                    if (!inMonth && !sel) c = Theme.Mix(c, BackColor, 0.45f);
                    TextRenderer.DrawText(g, d.Day.ToString(), has || sel ? bold : Theme.Small, Rectangle.Round(rc), c, cc);
                    if (has && !sel)
                    {
                        float r = Theme.S(1.6f);
                        using (var b = new SolidBrush(on ? Theme.Accent : c)) g.FillEllipse(b, rc.X + rc.Width / 2 - r, circle.Bottom - Theme.S(5) - r, 2 * r, 2 * r);
                    }
                }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int cell = CellAt(e.Location);
            int navHot = PrevRect.Contains(e.Location) ? -1 : NextRect.Contains(e.Location) ? 1 : 0;
            bool clickable = (navHot < 0 && CanPrev) || (navHot > 0 && CanNext) || (cell >= 0 && Allowed(GridStart().AddDays(cell)));
            Cursor = clickable ? Cursors.Hand : Cursors.Default;
            if (cell != hoverCell || navHot != hoverNav) { hoverCell = cell; hoverNav = navHot; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e) { hoverCell = -1; hoverNav = 0; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (PrevRect.Contains(e.Location)) { if (CanPrev) { month = month.AddMonths(-1); Invalidate(); } return; }
            if (NextRect.Contains(e.Location)) { if (CanNext) { month = month.AddMonths(1); Invalidate(); } return; }
            int cell = CellAt(e.Location);
            if (cell < 0) return;
            var d = GridStart().AddDays(cell);
            if (Allowed(d) && Picked != null) Picked(d);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (e.Delta > 0 && CanPrev) month = month.AddMonths(-1);
            else if (e.Delta < 0 && CanNext) month = month.AddMonths(1);
            Invalidate();
        }
    }

    /// <summary>Drop-down renderer that draws no border (the hosted control draws its own in the theme colours).</summary>
    class PlainDropRenderer : ToolStripProfessionalRenderer
    {
        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e) { }
    }

    /// <summary>Segmented selector (e.g. chart range) with sliding highlight.</summary>
    class Segmented : Owner
    {
        readonly string[] items;
        int sel;
        float pos;
        public event Action<int> Changed;
        public Segmented(string[] items, int sel)
        {
            this.items = items; this.sel = sel; pos = sel; // sel -1 = none highlighted
            Font = Theme.Small;
            int w = 0;
            foreach (var s in items) w += TextRenderer.MeasureText(s, Font).Width + Theme.S(22);
            Size = new Size(w + Theme.S(8), Math.Max(Theme.S(32), Font.Height + Theme.S(16)));
            Cursor = Cursors.Hand;
        }
        /// <summary>Selects item i without raising Changed; -1 = none highlighted.</summary>
        public void SetSelected(int i) { sel = i; pos = i; Invalidate(); }
        int[] Edges()
        {
            var x = new int[items.Length + 1];
            x[0] = Theme.S(4);
            for (int i = 0; i < items.Length; i++) x[i + 1] = x[i] + TextRenderer.MeasureText(items[i], Font).Width + Theme.S(22);
            return x;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var p = Theme.Round(new RectangleF(0, 0, Width - 1, Height - 1), Theme.S(8)))
            using (var b = new SolidBrush(Theme.Input)) g.FillPath(b, p);
            var x = Edges();
            int i0 = Math.Max(0, Math.Min(items.Length - 1, (int)Math.Floor(pos)));
            int i1 = Math.Min(items.Length - 1, i0 + 1);
            float f = pos - i0;
            float hx = x[i0] + (x[i1] - x[i0]) * f;
            float w0 = x[i0 + 1] - x[i0], w1 = x[i1 + 1] - x[i1];
            float hw = w0 + (w1 - w0) * f;
            if (pos >= 0)
                using (var p = Theme.Round(new RectangleF(hx, Theme.S(4), hw, Height - Theme.S(8)), Theme.S(6)))
                using (var b = new SolidBrush(Theme.Accent)) g.FillPath(b, p);
            for (int i = 0; i < items.Length; i++)
            {
                var r = new Rectangle(x[i], Theme.S(4), x[i + 1] - x[i], Height - Theme.S(8));
                float near = Math.Max(0, 1 - Math.Abs(pos - i));
                TextRenderer.DrawText(g, items[i], Font, r, Theme.Mix(Theme.Dim, Theme.OnAccent, near), TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
            }
        }
        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            var x = Edges();
            for (int i = 0; i < items.Length; i++)
                if (e.X >= x[i] && e.X < x[i + 1] && i != sel)
                {
                    float start = sel < 0 ? i : pos, target = i;
                    sel = i;
                    Anim.Run(this, 220, p => { pos = start + (target - start) * (float)p; if (!IsDisposed) Invalidate(); }, null);
                    var h = Changed; if (h != null) h(i);
                }
        }
    }

    /// <summary>Scrollable page: title + sections of cards over the theme background; widths follow the window.</summary>
    class Page : FlowLayoutPanel
    {
        public Page(string title, string subtitle)
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
            FlowDirection = FlowDirection.TopDown;
            WrapContents = false;
            AutoScroll = true;
            Dock = DockStyle.Fill;
            BackColor = Theme.Bg;
            Padding = new Padding(Theme.S(36), Theme.S(26), Theme.S(36), Theme.S(30));
            Controls.Add(new Label { Text = Theme.Mecha ? title.ToUpperInvariant() : title, AutoSize = true, Font = Theme.Title, ForeColor = Theme.Fg, BackColor = Color.Transparent, Margin = new Padding(0, 0, 0, Theme.S(2)) });
            if (Theme.Mecha) Controls.Add(new MechaRule());
            if (!string.IsNullOrEmpty(subtitle))
                Controls.Add(new Label { Text = Theme.Mecha ? "> " + subtitle : subtitle, AutoSize = true, Font = Theme.Mecha ? new Font("Consolas", 9.5f * Theme.FontScale) : Theme.Base,
                    ForeColor = Theme.Mecha ? Theme.Accent : Theme.Dim, BackColor = Color.Transparent, Margin = new Padding(0, 0, 0, Theme.S(18)) });
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Theme.PaintBackground(e.Graphics, ClientRectangle);
        }

        protected override void OnScroll(ScrollEventArgs se) { base.OnScroll(se); if (Theme.BgImage != null || Theme.Mecha) Invalidate(true); }
        protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); if (Theme.BgImage != null || Theme.Mecha) Invalidate(true); }

        public Card Section(string title)
        {
            if (title != null)
                Controls.Add(new Label { Text = Theme.Mecha ? "▌ " + title.ToUpperInvariant() : title, AutoSize = true, Font = Theme.Section,
                    ForeColor = Theme.Mecha ? Theme.Orange : Theme.Fg, BackColor = Color.Transparent, Margin = new Padding(Theme.S(2), Theme.S(4), 0, Theme.S(8)) });
            var c = new Card();
            Controls.Add(c);
            Fit();
            return c;
        }

        /// <summary>Widest the page content gets, before scaling (the Dashboard allows more for its side column).</summary>
        public int MaxContent = 980;

        public int ContentWidth { get { return Math.Min(Theme.S(MaxContent), Math.Max(Theme.S(300), ClientSize.Width - Padding.Horizontal - SystemInformation.VerticalScrollBarWidth)); } }

        public void Fit()
        {
            int w = ContentWidth;
            foreach (Control c in Controls)
            {
                if (c is Label) { c.MaximumSize = new Size(w, 0); continue; }
                if (c.AutoSize) { c.MinimumSize = new Size(w, 0); c.MaximumSize = new Size(w, 100000); }
                else c.Width = w;
            }
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Theme.DarkScroll(this); }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            SuspendLayout();
            Fit();
            ResumeLayout(true);
        }
    }

    /// <summary>Mecha start-up sequence: hexagon, system lines typing in, progress bar, then it fades away.</summary>
    class MechaBoot : Control
    {
        readonly Timer timer = new Timer { Interval = 30 };
        readonly DateTime start = DateTime.Now;
        const double Total = 2.1;
        static readonly string[] Lines = {
            "GLUCOWIN SYSTEM BOOT ........ OK",
            "NEURAL LINK ................ OK",
            "SENSOR FEED ................ OK",
            "OVERLAY MODULE ............. OK",
            "ALARM SUBSYSTEM ............ ARMED" };

        public MechaBoot()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            Dock = DockStyle.Fill;
            timer.Tick += delegate
            {
                if ((DateTime.Now - start).TotalSeconds > Total) { timer.Stop(); var p = Parent; if (p != null) p.Controls.Remove(this); Dispose(); return; }
                Invalidate();
            };
            timer.Start();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            double t = (DateTime.Now - start).TotalSeconds;
            float fade = t > Total - 0.35 ? (float)Math.Max(0, (Total - t) / 0.35) : 1f;
            using (var b = new SolidBrush(Color.FromArgb((int)(255 * fade), 6, 3, 10))) g.FillRectangle(b, ClientRectangle);
            if (fade <= 0.01f) return;
            Func<float, int> A = a => (int)(Math.Max(0, Math.Min(1, a)) * fade * 255);
            float cx = Width / 2f, cy = Height * 0.36f;

            // rotating hexagon rings
            for (int ring = 0; ring < 3; ring++)
            {
                float R = Theme.S(46 + ring * 22);
                double rot = t * (ring % 2 == 0 ? 60 : -40) + ring * 20;
                var pts = new PointF[6];
                for (int k = 0; k < 6; k++)
                {
                    double a = Math.PI / 180 * (60 * k + rot);
                    pts[k] = new PointF(cx + R * (float)Math.Cos(a), cy + R * (float)Math.Sin(a));
                }
                float grow = (float)Math.Min(1, t * 2.2 - ring * 0.25);
                using (var pen = new Pen(Color.FromArgb(A(grow), ring == 1 ? Theme.Orange : Theme.Accent), Theme.S(ring == 0 ? 3 : 1.5f)))
                    g.DrawPolygon(pen, pts);
            }
            using (var f = Theme.Named("Bahnschrift SemiBold Condensed", 30f) ?? new Font("Segoe UI", 24f, FontStyle.Bold))
            using (var b = new SolidBrush(Color.FromArgb(A((float)(t * 2 - 0.3)), Theme.Fg)))
            {
                var sz = g.MeasureString("GLUCOWIN", f);
                g.DrawString("GLUCOWIN", f, b, cx - sz.Width / 2, cy + Theme.S(98));
            }
            // logo in the middle of the rings
            float lg = Theme.S(52);
            var cm = new ColorMatrix { Matrix33 = Math.Max(0, Math.Min(1, (float)(t * 2 - 0.2))) * fade };
            using (var ia = new ImageAttributes())
            {
                ia.SetColorMatrix(cm);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(Draw.Logo, new Rectangle((int)(cx - lg / 2), (int)(cy - lg / 2), (int)lg, (int)lg), 0, 0, Draw.Logo.Width, Draw.Logo.Height, GraphicsUnit.Pixel, ia);
            }

            // system lines typing in
            using (var f = new Font("Consolas", Theme.S(12), GraphicsUnit.Pixel))
            {
                float lx = cx - Theme.S(170), ly = cy + Theme.S(160);
                for (int i = 0; i < Lines.Length; i++)
                {
                    double lt = t - 0.35 - i * 0.18;
                    if (lt <= 0) break;
                    string s = Lines[i].Substring(0, Math.Min(Lines[i].Length, (int)(lt * 90)));
                    bool done = s.Length == Lines[i].Length;
                    using (var b = new SolidBrush(Color.FromArgb(A(1), done && i == Lines.Length - 1 ? Theme.Orange : Theme.Accent)))
                        g.DrawString(s, f, b, lx, ly + i * Theme.S(18));
                }
                // progress bar
                float p = (float)Math.Min(1, t / (Total - 0.45));
                float bx = lx, by = ly + Lines.Length * Theme.S(18) + Theme.S(14), bw = Theme.S(340), bh = Theme.S(10);
                using (var pen = new Pen(Color.FromArgb(A(1), Theme.Accent))) g.DrawRectangle(pen, bx, by, bw, bh);
                using (var b = new SolidBrush(Color.FromArgb(A(1), Theme.Accent))) g.FillRectangle(b, bx + 2, by + 2, (bw - 4) * p, bh - 4);
                using (var b = new SolidBrush(Color.FromArgb(A(1), Theme.Orange)))
                    g.DrawString(((int)(p * 100)).ToString("000") + "%  SYNC", f, b, bx + bw + Theme.S(10), by - Theme.S(4));
            }
            // scanlines
            using (var pen = new Pen(Color.FromArgb(A(0.12f), 0, 0, 0)))
                for (int y = 0; y < Height; y += 3) g.DrawLine(pen, 0, y, Width, y);
        }

        protected override void Dispose(bool disposing) { if (disposing) timer.Dispose(); base.Dispose(disposing); }
    }

    /// <summary>Mecha title underline: scale ticks with a light that sweeps across.</summary>
    class MechaRule : Control
    {
        readonly Timer timer = new Timer { Interval = 40 };
        readonly DateTime start = DateTime.Now;
        public MechaRule()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Height = Theme.S(14);
            Margin = new Padding(0, Theme.S(2), 0, Theme.S(8));
            timer.Tick += delegate { if (Visible && Anim.Enabled) Invalidate(); };
            timer.Start();
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            float y = Height / 2f, w = Width;
            using (var b = new SolidBrush(Theme.Orange)) g.FillRectangle(b, 0, y - Theme.S(3), Theme.S(36), Theme.S(6));
            using (var pen = new Pen(Color.FromArgb(150, Theme.Accent), 1)) g.DrawLine(pen, Theme.S(42), y, w, y);
            using (var pen = new Pen(Color.FromArgb(110, Theme.Accent), 1))
                for (float x = Theme.S(42); x < w; x += Theme.S(24)) g.DrawLine(pen, x, y - Theme.S(3), x, y + Theme.S(3));
            // sweeping light
            double t = (DateTime.Now - start).TotalSeconds;
            float sx = Theme.S(42) + (float)((t * 0.45) % 1.0) * (w - Theme.S(42));
            var band = new RectangleF(sx - Theme.S(70), y - Theme.S(2), Theme.S(140), Theme.S(4));
            using (var lb = new LinearGradientBrush(band, Color.Transparent, Color.Transparent, 0f))
            {
                lb.InterpolationColors = new ColorBlend(3) { Colors = new[] { Color.FromArgb(0, Theme.Accent), Color.FromArgb(255, Theme.Mix(Theme.Accent, Color.White, 0.5f)), Color.FromArgb(0, Theme.Accent) }, Positions = new[] { 0f, 0.5f, 1f } };
                g.FillRectangle(lb, band);
            }
        }
        protected override void Dispose(bool disposing) { if (disposing) timer.Dispose(); base.Dispose(disposing); }
    }

    /// <summary>Cross-fade + slide used when switching pages.</summary>
    class Transition : Control
    {
        readonly Bitmap from, to;
        float p;
        public Transition(Bitmap from, Bitmap to)
        {
            this.from = from; this.to = to;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            Dock = DockStyle.Fill;
        }
        public float Progress { set { p = value; Invalidate(); } }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            if (from != null) g.DrawImageUnscaled(from, 0, 0); else Theme.PaintBackground(g, ClientRectangle);
            if (Theme.Mecha)
            {
                // scanner wipe: the new page appears behind a neon line, with interference slices
                int H = to.Height, y = (int)(p * (H + Theme.S(40)));
                int cut = Math.Min(H, y);
                if (cut > 0) g.DrawImage(to, new Rectangle(0, 0, to.Width, cut), new Rectangle(0, 0, to.Width, cut), GraphicsUnit.Pixel);
                var rnd = new Random((int)(p * 1000));
                for (int i = 0; i < 5 && p < 0.97f; i++)
                {
                    int sy = Math.Max(0, Math.Min(H - 1, y - rnd.Next(Theme.S(90)))), sh = Math.Max(1, Math.Min(H - sy, Theme.S(2) + rnd.Next(Theme.S(10))));
                    int dx = rnd.Next(-Theme.S(18), Theme.S(18));
                    g.DrawImage(to, new Rectangle(dx, sy, to.Width, sh), new Rectangle(0, sy, to.Width, sh), GraphicsUnit.Pixel);
                }
                if (p < 0.99f)
                {
                    var band = new Rectangle(0, y - Theme.S(30), Width, Theme.S(30));
                    using (var lb = new LinearGradientBrush(new Rectangle(0, band.Y - 1, Width, band.Height + 2), Color.FromArgb(0, Theme.Accent), Color.FromArgb(90, Theme.Accent), 90f))
                        g.FillRectangle(lb, band);
                    using (var pen = new Pen(Theme.Mix(Theme.Accent, Color.White, 0.4f), Math.Max(2, Theme.S(2)))) g.DrawLine(pen, 0, y, Width, y);
                    using (var b = new SolidBrush(Theme.Orange)) g.FillRectangle(b, Width - Theme.S(80), y - Theme.S(4), Theme.S(60), Theme.S(8));
                }
                return;
            }
            var cm = new ColorMatrix { Matrix33 = p };
            using (var ia = new ImageAttributes())
            {
                ia.SetColorMatrix(cm);
                int dy = (int)((1 - p) * Theme.S(26));
                g.DrawImage(to, new Rectangle(0, dy, to.Width, to.Height), 0, 0, to.Width, to.Height, GraphicsUnit.Pixel, ia);
            }
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing) { if (from != null) from.Dispose(); to.Dispose(); }
            base.Dispose(disposing);
        }
    }

    /// <summary>Clickable miniature of a theme.</summary>
    class ThemePreview : Owner
    {
        readonly Color bg, side, card, fg, dim, accent;
        readonly string name;
        readonly bool current;
        public ThemePreview(AppSettings t, string name, bool current)
        {
            bg = Color.FromArgb(t.UiBg); side = Color.FromArgb(t.UiSide); card = Color.FromArgb(t.UiCard);
            fg = Color.FromArgb(t.UiText); dim = Color.FromArgb(t.UiDim); accent = Color.FromArgb(t.UiAccent);
            this.name = name; this.current = current;
            Size = new Size(Theme.S(128), Theme.S(104));
            Margin = new Padding(0, 0, Theme.S(10), Theme.S(10));
            Cursor = Cursors.Hand;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float lift = Theme.S(3) * hv;
            var r = new RectangleF(Theme.S(2), Theme.S(2) + Theme.S(3) - lift, Width - Theme.S(5), Theme.S(70));
            using (var p = Theme.Round(r, Theme.S(8)))
            {
                using (var b = new SolidBrush(bg)) g.FillPath(b, p);
                g.SetClip(p);
                using (var b = new SolidBrush(side)) g.FillRectangle(b, r.X, r.Y, r.Width * 0.28f, r.Height);
                using (var b = new SolidBrush(accent)) g.FillRectangle(b, r.X + Theme.S(6), r.Y + Theme.S(12), r.Width * 0.28f - Theme.S(12), Theme.S(5));
                using (var b = new SolidBrush(dim)) for (int i = 0; i < 3; i++) g.FillRectangle(b, r.X + Theme.S(6), r.Y + Theme.S(24 + i * 11), r.Width * 0.2f, Theme.S(3));
                using (var cp = Theme.Round(new RectangleF(r.X + r.Width * 0.34f, r.Y + Theme.S(10), r.Width * 0.6f, r.Height - Theme.S(20)), Theme.S(5)))
                using (var b = new SolidBrush(card)) g.FillPath(b, cp);
                using (var b = new SolidBrush(fg)) g.FillRectangle(b, r.X + r.Width * 0.4f, r.Y + Theme.S(18), r.Width * 0.3f, Theme.S(6));
                using (var b = new SolidBrush(accent)) g.FillEllipse(b, r.X + r.Width * 0.4f, r.Y + Theme.S(34), Theme.S(18), Theme.S(10));
                if (name == Theme.MechaName)
                {
                    // warning stripes and a hexagon in the preview
                    float sy = r.Bottom - Theme.S(9), sw = Theme.S(5);
                    using (var b = new SolidBrush(Theme.Orange))
                        for (float x = r.X; x < r.Right; x += sw * 2)
                            g.FillPolygon(b, new[] { new PointF(x, sy + Theme.S(5)), new PointF(x + sw, sy + Theme.S(5)), new PointF(x + sw + Theme.S(5), sy), new PointF(x + Theme.S(5), sy) });
                    var hx = new PointF[6];
                    float hcx = r.Right - Theme.S(20), hcy = r.Y + Theme.S(42), hr = Theme.S(9);
                    for (int k = 0; k < 6; k++) { double a = Math.PI / 3 * k; hx[k] = new PointF(hcx + hr * (float)Math.Cos(a), hcy + hr * (float)Math.Sin(a)); }
                    using (var pen = new Pen(accent, Theme.S(1.5f))) g.DrawPolygon(pen, hx);
                }
                g.ResetClip();
                using (var pen = new Pen(current ? Theme.Accent : Theme.Mix(Theme.Border, Theme.Fg, hv * 0.6f), current ? Theme.S(2) : 1)) g.DrawPath(pen, p);
            }
            TextRenderer.DrawText(g, I18n.T(name), Theme.Small, new Rectangle(0, (int)r.Bottom + Theme.S(6), Width, Theme.S(22)), current ? Theme.Fg : Theme.Dim, TextFormatFlags.HorizontalCenter);
        }
    }
}
