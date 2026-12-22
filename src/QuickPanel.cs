using System;
using System.Drawing;
using System.Windows.Forms;

namespace GlucoPC
{
    /// <summary>"Modo ajuste": compact quick-settings panel opened from the tray or the overlay.
    /// While it is open the overlay is highlighted, can always be dragged and never ignores clicks.</summary>
    class QuickPanel : Form
    {
        readonly MainForm m;
        readonly AppSettings S;
        readonly float d = OverlayForm.Dpi;
        readonly Label value;
        readonly Timer timer;

        public QuickPanel(MainForm main, bool nearTray)
        {
            ScreenCapture.Track(this);
            m = main;
            S = main.S;
            Text = "GlucoWin - " + I18n.T("Modo ajuste");
            Icon = Draw.AppIcon;
            FormBorderStyle = FormBorderStyle.FixedToolWindow;
            TopMost = true;
            ShowInTaskbar = false;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            BackColor = MainForm.Bg;
            ForeColor = MainForm.Fg;
            Font = new Font("Segoe UI", 9f);
            Padding = new Padding(10);
            Anim.FadeIn(this);

            var lay = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false };
            value = new Label { AutoSize = true, Font = new Font("Segoe UI", 14f, FontStyle.Bold), Margin = new Padding(3, 0, 3, 4) };
            lay.Controls.Add(value);
            lay.Controls.Add(Hint(I18n.T("Arrastra el overlay (borde amarillo) a donde quieras.")));

            lay.Controls.Add(Chk(I18n.T("Mostrar overlay"), S.OvEnabled, v => S.OvEnabled = v));
            lay.Controls.Add(Slider(I18n.T("Opacidad general"), 10, 100, S.OvOpacity, "%", v => S.OvOpacity = v));
            lay.Controls.Add(Slider(I18n.T("Opacidad del fondo"), 0, 100, S.OvBgOpacity, "%", v => S.OvBgOpacity = v));
            lay.Controls.Add(Slider(I18n.T("Tamaño"), 50, 400, S.OvScale, "%", v => S.OvScale = v));
            lay.Controls.Add(Slider(I18n.T("Esquinas"), 0, 30, S.OvCorner, "px", v => S.OvCorner = v));

            var grid = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Margin = new Padding(0, 6, 0, 0) };
            grid.Controls.Add(Chk(I18n.T("Reloj"), S.OvShowClock, v => S.OvShowClock = v));
            grid.Controls.Add(Chk(I18n.T("Segundos"), S.OvClockSeconds, v => S.OvClockSeconds = v));
            grid.Controls.Add(Chk(I18n.T("Flecha"), S.OvShowArrow, v => S.OvShowArrow = v));
            grid.Controls.Add(Chk(I18n.T("Delta"), S.OvShowDelta, v => S.OvShowDelta = v));
            grid.Controls.Add(Chk(I18n.T("Tiempo"), S.OvShowTime, v => S.OvShowTime = v));
            grid.Controls.Add(Chk(I18n.T("IOB / COB"), S.OvShowIobCob, v => S.OvShowIobCob = v));
            grid.Controls.Add(Chk(I18n.T("Mini gráfico"), S.OvShowChart, v => S.OvShowChart = v));
            grid.Controls.Add(Chk(I18n.T("Vertical"), S.OvVertical, v => S.OvVertical = v));
            grid.Controls.Add(Chk(I18n.T("Contorno"), S.OvOutline, v => S.OvOutline = v));
            grid.Controls.Add(Chk("mmol/L", S.UseMmol, v => S.UseMmol = v));
            lay.Controls.Add(grid);

            lay.Controls.Add(Chk(I18n.T("Bloquear posición al salir"), S.OvLocked, v => S.OvLocked = v));
            lay.Controls.Add(Chk(I18n.T("Ignorar clics al salir (el ratón lo atraviesa)"), S.OvClickThrough, v => S.OvClickThrough = v));
            lay.Controls.Add(Chk(I18n.T("Iniciar al encender el PC"), S.StartWithWindows, v => { S.StartWithWindows = v; Autostart.Set(v); }));

            var btns = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 8, 0, 0) };
            btns.Controls.Add(Btn(I18n.T("Listo"), delegate { Close(); }));
            btns.Controls.Add(Btn(I18n.T("Posición inicial"), delegate { m.ResetOverlayPosition(); }));
            btns.Controls.Add(Btn(I18n.T("Más opciones..."), delegate { m.ShowSettings(3); Close(); }));
            lay.Controls.Add(btns);
            Controls.Add(lay);

            StartPosition = FormStartPosition.Manual;
            Load += delegate
            {
                var wa = Screen.PrimaryScreen.WorkingArea;
                if (nearTray) Location = new Point(wa.Right - Width - 12, wa.Bottom - Height - 12);
                else
                {
                    var c = Cursor.Position;
                    var sc = Screen.FromPoint(c).WorkingArea;
                    Location = new Point(Math.Max(sc.Left, Math.Min(c.X + 16, sc.Right - Width)), Math.Max(sc.Top, Math.Min(c.Y + 16, sc.Bottom - Height)));
                }
            };

            timer = new Timer { Interval = 1000 };
            timer.Tick += delegate { UpdateValue(); };
            timer.Start();
            UpdateValue();
        }

        void UpdateValue()
        {
            var r = m.Engine.Store.Current;
            if (r == null) { Strike(false); value.Text = I18n.T("Sin datos"); value.ForeColor = MainForm.Dim; return; }
            long now = Gl.Now();
            bool old = now - r.Time >= S.ObsoleteMin * 60000L;
            value.Text = Gl.Fmt(r.Mgdl, S.UseMmol) + " " + Gl.Unit(S.UseMmol) + "  " + Gl.ArrowChar(r.Rate) + "  " + Gl.FmtDelta(r.Delta, S.UseMmol) + "  ·  " + Gl.Ago(r.Time, now);
            // FA02: an old value is grey and struck through, as on the dashboard, so it never reads as fresh
            value.ForeColor = old ? Draw.C(S.ColorObsolete) : Draw.ValueColor(S, r.Mgdl);
            Strike(old);
        }

        void Strike(bool on)
        {
            var f = value.Font;
            if (f.Strikeout == on) return;
            value.Font = new Font(f, on ? f.Style | FontStyle.Strikeout : f.Style & ~FontStyle.Strikeout);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            timer.Stop();
            S.Save();
            base.OnFormClosed(e);
        }

        void Apply() { m.SettingsChanged(false); }

        Label Hint(string t)
        {
            return new Label { Text = t, AutoSize = true, ForeColor = MainForm.Dim, Margin = new Padding(3, 0, 3, 6) };
        }

        CheckBox Chk(string text, bool val, Action<bool> set)
        {
            var c = new CheckBox { Text = text, Checked = val, AutoSize = true, Margin = new Padding(3, 2, 12, 2) };
            c.CheckedChanged += delegate { set(c.Checked); Apply(); };
            return c;
        }

        Control Slider(string label, int min, int max, int val, string suffix, Action<int> set)
        {
            var p = new TableLayoutPanel { ColumnCount = 3, AutoSize = true, Margin = Padding.Empty };
            var l = new Label { Text = label, AutoSize = false, Width = (int)(120 * d), Height = (int)(24 * d), TextAlign = ContentAlignment.MiddleLeft };
            var tb = new TrackBar { Minimum = min, Maximum = max, Value = Math.Max(min, Math.Min(max, val)), Width = (int)(200 * d), TickStyle = TickStyle.None, AutoSize = false, Height = (int)(28 * d) };
            var v = new Label { Text = tb.Value + " " + suffix, AutoSize = false, Width = (int)(56 * d), Height = (int)(24 * d), TextAlign = ContentAlignment.MiddleLeft };
            tb.ValueChanged += delegate { v.Text = tb.Value + " " + suffix; set(tb.Value); Apply(); };
            p.Controls.Add(l); p.Controls.Add(tb); p.Controls.Add(v);
            return p;
        }

        static Button Btn(string text, EventHandler h)
        {
            var b = new Button { Text = text, AutoSize = true, FlatStyle = FlatStyle.Flat, BackColor = MainForm.Panel2, ForeColor = MainForm.Fg, Margin = new Padding(3) };
            b.FlatAppearance.BorderColor = Color.FromArgb(70, 75, 85);
            b.Click += h;
            return b;
        }
    }
}
