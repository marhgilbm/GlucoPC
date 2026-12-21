using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace GlucoPC
{
    /// <summary>The Terms agreement screen, shown before GlucoWin starts anything (LEG-02). Nothing is accepted unless
    /// both boxes are checked and Agree &amp; Continue is pressed; Escape, closing the window or Decline accept nothing.
    /// Standard controls only, so keyboard, scaling and screen readers work.</summary>
    class TermsDialog : Form
    {
        readonly LegalDoc terms, privacy;
        readonly AppSettings s;
        public readonly CheckBox AgreeBox, SafetyBox;
        readonly TableLayoutPanel safetyText;
        readonly Panel safetyPanel;
        public readonly Button AgreeButton, DeclineButton;
        public readonly Button ExportButton;
        readonly Timer signals;
        /// <summary>The acceptance was saved.</summary>
        public bool Accepted { get; private set; }
        /// <summary>Closed because GlucoWin was asked to exit (uninstall or update), not by the user.</summary>
        public bool ClosedBySignal { get; private set; }

        public TermsDialog(LegalDoc terms, LegalDoc privacy, TermsGate.Result why, AppSettings s, bool minimized)
        {
            this.terms = terms; this.privacy = privacy; this.s = s;
            Text = I18n.T("GlucoWin: Términos y condiciones");
            Icon = Draw.AppIcon;
            StartPosition = FormStartPosition.CenterScreen;
            ShowInTaskbar = true;
            MinimizeBox = true; MaximizeBox = true;
            BackColor = Theme.Bg; ForeColor = Theme.Fg; Font = Theme.Base;
            MinimumSize = new Size(Theme.S(560), Theme.S(520));
            var wa = Screen.PrimaryScreen.WorkingArea;
            Size = new Size(Math.Min(Theme.S(820), wa.Width - 40), Math.Min(Theme.S(860), wa.Height - 40));
            Padding = new Padding(Theme.S(20));

            var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, BackColor = Theme.Bg };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            Controls.Add(t);
            Action<Control> add = c => { t.RowCount++; t.RowStyles.Add(new RowStyle(SizeType.AutoSize)); t.Controls.Add(c, 0, t.RowCount - 1); };

            add(Lbl(I18n.T("Bienvenido a GlucoWin"), Theme.Title, Theme.Fg));
            if (why == TermsGate.Result.Reacceptance)
                add(Lbl(I18n.T("Los Términos y condiciones han cambiado. Lee la versión nueva y acéptala para seguir usando GlucoWin. Tu aceptación anterior se conserva como estaba."), Theme.Base, Theme.Fg));
            else if (why == TermsGate.Result.RecordUnreadable)
                add(Lbl(I18n.T("No se pudo leer el registro de tu aceptación anterior en este PC, así que hay que aceptar los Términos de nuevo. El registro se guarda aparte; tu configuración y tu historial no cambian."), Theme.Base, Theme.Fg));
            if (Legal.Preview)
                add(Box(I18n.T("VERSIÓN DE PRUEBA: estos Términos son un borrador sin validez y no se han publicado. No es una versión para distribuir."), Color.FromArgb(150, 40, 40), Color.White));

            // the safety notice: prominent, always readable offline, separate from the binding text
            var safety = new Panel { Dock = DockStyle.Fill, AutoSize = true, BackColor = Theme.Card, Padding = new Padding(Theme.S(14), Theme.S(10), Theme.S(14), Theme.S(10)), Margin = new Padding(0, Theme.S(8), 0, Theme.S(8)) };
            safety.Paint += (o, e) => { using (var p = new Pen(Theme.Accent, Theme.S(2))) e.Graphics.DrawRectangle(p, 1, 1, safety.Width - 3, safety.Height - 3); };
            var st = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, BackColor = Theme.Card };
            safetyText = st; safetyPanel = safety;
            st.Controls.Add(Lbl(I18n.T("Aviso importante de seguridad médica"), Theme.Bold, Theme.Fg));
            st.Controls.Add(Lbl(I18n.T("GlucoWin es solo una pantalla complementaria de glucosa. Las lecturas y las alertas pueden ser inexactas, llegar tarde, faltar o no estar disponibles. No dependas de GlucoWin para decisiones médicas, para vigilancia de emergencias ni como tu único monitor o alarma de glucosa. Usa siempre tu dispositivo de glucosa oficial y su app, y sigue las indicaciones de tu profesional de la salud."), Theme.Base, Theme.Fg));
            safety.Controls.Add(st);
            safety.AccessibleName = I18n.T("Aviso importante de seguridad médica");
            add(safety);

            // which text: title, version, effective date, language, and where else to read it
            string date = terms.Approved && !string.IsNullOrEmpty(terms.EffectiveDate) ? terms.EffectiveDate : I18n.T("borrador, sin fecha de entrada en vigor");
            add(Lbl(I18n.T("Términos y condiciones de GlucoWin") + "  ·  " + I18n.T("Versión {0}", terms.Version) + "  ·  "
                + I18n.T("En vigor desde: {0}", date) + "  ·  " + I18n.T("Idioma: {0}", terms.LanguageName), Theme.Small, Theme.Dim));
            if (terms.Language != I18n.Lang && I18n.Lang != null)
                add(Lbl(I18n.T("Los Términos solo están disponibles en el idioma indicado; no hay una traducción revisada."), Theme.Small, Theme.Dim));
            var links = new FlowLayoutPanel { AutoSize = true, WrapContents = true, BackColor = Theme.Bg, Margin = new Padding(0, 0, 0, Theme.S(6)) };
            links.Controls.Add(Link(I18n.T("Leer la Política de privacidad"), delegate { LegalViewer.Open(this, privacy); }));
            if (terms.Approved) links.Controls.Add(Link(I18n.T("Versión publicada de estos Términos"), delegate { OpenUrl(terms.Url); }));
            if (privacy.Approved) links.Controls.Add(Link(I18n.T("Política de privacidad en el sitio web"), delegate { OpenUrl(privacy.Url); }));
            add(links);

            var text = new RichTextBox
            {
                // an explicit font: inheriting the dialog's font later would reset the headings and bold text to plain
                Font = Theme.Base, Dock = DockStyle.Fill, ReadOnly = true, BorderStyle = BorderStyle.FixedSingle, BackColor = Theme.Input, ForeColor = Theme.Fg,
                ScrollBars = RichTextBoxScrollBars.Vertical, DetectUrls = false, TabStop = true, ShortcutsEnabled = true,
                AccessibleName = I18n.T("Texto completo de los Términos y condiciones"), MinimumSize = new Size(0, Theme.S(160))
            };
            Render(text, terms.Text);
            t.RowCount++; t.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); t.Controls.Add(text, 0, t.RowCount - 1);

            if (Beta.PublicBeta) add(Box(Beta.Notice, Theme.Card, Theme.Fg));

            AgreeBox = Check(I18n.T("He leído y acepto los Términos y condiciones de GlucoWin."));
            SafetyBox = Check(I18n.T("Entiendo que GlucoWin es solo complementario y que nunca debe ser mi único monitor ni mi única alarma de glucosa."));
            add(AgreeBox); add(SafetyBox);

            var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = true, BackColor = Theme.Bg, Margin = new Padding(0, Theme.S(8), 0, 0) };
            AgreeButton = Btn(I18n.T("Aceptar y continuar"), true);
            DeclineButton = Btn(I18n.T("Rechazar y salir"), false);
            AgreeButton.Enabled = false;
            AgreeButton.Click += delegate { TryAccept(); };
            DeclineButton.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            buttons.Controls.Add(AgreeButton);
            buttons.Controls.Add(DeclineButton);
            if (HistoryReader.Any(s))
            {
                // the user's own readings stay theirs, whether or not they accept
                ExportButton = Btn(I18n.T("Guardar una copia de mi historial..."), false);
                ExportButton.Click += delegate { ExportHistory(); };
                buttons.Controls.Add(ExportButton);
            }
            add(buttons);

            EventHandler changed = delegate { AgreeButton.Enabled = AgreeBox.Checked && SafetyBox.Checked; };
            AgreeBox.CheckedChanged += changed;
            SafetyBox.CheckedChanged += changed;
            // no default button: Enter never accepts by itself; Escape declines (which accepts nothing)
            AcceptButton = null;
            CancelButton = DeclineButton;

            // keep answering GlucoWin's own signals while waiting: "show the window" and "exit" (uninstall, update)
            signals = new Timer { Interval = 300 };
            signals.Tick += delegate
            {
                try
                {
                    if (Program.ExitSignal != null && Program.ExitSignal.WaitOne(0)) { ClosedBySignal = true; DialogResult = DialogResult.Cancel; Close(); return; }
                    if (Program.ShowSignal != null && Program.ShowSignal.WaitOne(0)) BringUp();
                }
                catch { }
            };
            Shown += delegate
            {
                signals.Start();
                // started with Windows: still shown, never hidden, so it is clear that GlucoWin is not running yet
                BringUp();
                AgreeBox.Focus();
            };
            Resize += delegate { Fit(); };
            Load += delegate { Fit(); };
        }

        void BringUp()
        {
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            TopMost = true; TopMost = false;
            Activate();
        }

        /// <summary>Saves the acceptance, only with both boxes checked. On failure nothing is accepted and the user can
        /// try again or exit.</summary>
        internal bool TryAccept()
        {
            if (!AgreeBox.Checked || !SafetyBox.Checked) return false;
            try
            {
                TermsRecord.Record(terms, AgreeBox.Checked, SafetyBox.Checked);
            }
            catch (Exception ex)
            {
                Log.E("Terms: the acceptance could not be saved (" + ex.GetType().Name + ")");
                TermsGate.Message(I18n.T("No se pudo guardar tu aceptación en este PC, así que GlucoWin no puede iniciarse. Comprueba que hay espacio libre y que la carpeta de datos de GlucoWin se puede escribir, y vuelve a intentarlo, o pulsa Rechazar y salir."));
                return false;
            }
            Accepted = true;
            if (Beta.PublicBeta && s.PublicBetaNoticeSeen < Beta.NoticeRevision)
            {
                // the notice was on this screen: shown and handled (this is not consent to anything)
                s.PublicBetaNoticeSeen = Beta.NoticeRevision;
                try { s.Save(); } catch (Exception ex) { Log.E("Public Beta notice: " + ex.GetType().Name); }
            }
            DialogResult = DialogResult.OK;
            Close();
            return true;
        }

        /// <summary>Saves every person's history as a backup file, read as it is: no sign-in, no network, no conversion,
        /// nothing written in GlucoWin's data folder.</summary>
        void ExportHistory()
        {
            using (var dlg = new SaveFileDialog { Filter = I18n.T("Historial") + " (*.csv)|*.csv", FileName = "GlucoWin-backup-" + DateTime.Now.ToString("yyyy-MM-dd") + ".csv" })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    var r = HistoryReader.ReadAll(s);
                    File.WriteAllText(dlg.FileName, HistoryBackup.Build(r.People), new UTF8Encoding(true));
                    Log.I("History export without accepting the Terms: " + r.Count + " readings");
                    string msg = I18n.T("Copia guardada: {0} lecturas.", r.Count) + "\n\n" + I18n.T("El archivo no está cifrado: guárdalo en un lugar seguro.");
                    if (r.Unreadable > 0) msg += "\n\n" + I18n.T("Algunos archivos del historial no se pudieron leer en este PC (por ejemplo, porque se cifraron con otra cuenta de Windows). No se han modificado.");
                    MessageBox.Show(this, msg, "GlucoWin", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                catch (Exception ex) { MessageBox.Show(this, I18n.T("No se pudo guardar la copia: ") + ex.Message, "GlucoWin", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            }
        }

        void Fit()
        {
            // wrap the long check box texts to the width available
            int w = Math.Max(Theme.S(200), ClientSize.Width - Padding.Horizontal - Theme.S(8));
            foreach (var c in new[] { AgreeBox, SafetyBox })
            {
                if (c == null) continue;
                var sz = TextRenderer.MeasureText(c.Text, c.Font, new Size(w - Theme.S(28), int.MaxValue), TextFormatFlags.WordBreak);
                c.Size = new Size(w, sz.Height + Theme.S(10));
            }
            foreach (Control c in Controls.OfType<TableLayoutPanel>().SelectMany(x => x.Controls.OfType<Label>()))
                c.MaximumSize = new Size(w, 0);
            // the safety notice sits inside a bordered panel: wrap it to the panel's inside width
            if (safetyText != null)
                foreach (Control c in safetyText.Controls.OfType<Label>())
                    c.MaximumSize = new Size(Math.Max(Theme.S(150), w - safetyPanel.Padding.Horizontal - Theme.S(8)), 0);
        }

        static Label Lbl(string text, Font f, Color fg)
        {
            return new Label { Text = text, Font = f, ForeColor = fg, AutoSize = true, MaximumSize = new Size(Theme.S(760), 0), Margin = new Padding(0, Theme.S(2), 0, Theme.S(4)), BackColor = Color.Transparent };
        }

        static Label Box(string text, Color bg, Color fg)
        {
            return new Label { Text = text, Font = Theme.Bold, ForeColor = fg, BackColor = bg, AutoSize = true, MaximumSize = new Size(Theme.S(760), 0), Padding = new Padding(Theme.S(10), Theme.S(6), Theme.S(10), Theme.S(6)), Margin = new Padding(0, Theme.S(6), 0, Theme.S(6)) };
        }

        static LinkLabel Link(string text, EventHandler click)
        {
            var l = new LinkLabel { Text = text, AutoSize = true, LinkColor = Theme.Accent, ActiveLinkColor = Theme.Accent, VisitedLinkColor = Theme.Accent, BackColor = Theme.Bg, Margin = new Padding(0, 0, Theme.S(16), 0), TabStop = true };
            l.LinkClicked += (o, e) => click(o, e);
            return l;
        }

        static CheckBox Check(string text)
        {
            return new CheckBox { Text = text, Checked = false, AutoSize = false, ForeColor = Theme.Fg, BackColor = Theme.Bg, Font = Theme.Base, TextAlign = ContentAlignment.MiddleLeft, CheckAlign = ContentAlignment.TopLeft, Margin = new Padding(0, Theme.S(4), 0, 0), AccessibleName = text };
        }

        internal static Button Btn(string text, bool primary)
        {
            var b = new Button
            {
                Text = text, AutoSize = true, FlatStyle = FlatStyle.Flat, Font = Theme.Bold, Padding = new Padding(Theme.S(10), Theme.S(4), Theme.S(10), Theme.S(4)),
                BackColor = primary ? Theme.Accent : Theme.Input, ForeColor = primary ? Theme.OnAccent : Theme.Fg, Margin = new Padding(Theme.S(8), 0, 0, 0), UseVisualStyleBackColor = false
            };
            b.FlatAppearance.BorderColor = primary ? Theme.Accent : Theme.Border;
            b.EnabledChanged += delegate
            {
                b.BackColor = b.Enabled ? (primary ? Theme.Accent : Theme.Input) : Theme.Mix(Theme.Input, Theme.Bg, 0.5f);
                b.ForeColor = b.Enabled ? (primary ? Theme.OnAccent : Theme.Fg) : Theme.Dim;
            };
            return b;
        }

        static void OpenUrl(string url)
        {
            try { Process.Start(url); } catch (Exception ex) { Log.E("Open link: " + ex.GetType().Name); }
        }

        /// <summary>Shows a legal document's Markdown as formatted text: headings, bold, lists and line breaks. The words
        /// are shown exactly as written; only the Markdown marks are left out.</summary>
        internal static void Render(RichTextBox box, string md)
        {
            box.Clear();
            var regular = box.Font;
            using (var bold = new Font(regular, FontStyle.Bold))
            using (var h1 = new Font(regular.FontFamily, regular.Size * 1.45f, FontStyle.Bold))
            using (var h2 = new Font(regular.FontFamily, regular.Size * 1.15f, FontStyle.Bold))
            {
                var lines = (md ?? "").Replace("\r\n", "\n").Split('\n');
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i];
                    bool brk = line.EndsWith("  ");
                    line = line.TrimEnd();
                    if (line == "---") { Append(box, "\n", regular); continue; }
                    Font f = regular;
                    if (line.StartsWith("# ")) { f = h1; line = line.Substring(2); }
                    else if (line.StartsWith("## ")) { f = h2; line = line.Substring(3); Append(box, "\n", regular); }
                    else if (line.StartsWith("- ")) line = "  •  " + line.Substring(2);
                    // **bold** spans
                    var parts = line.Split(new[] { "**" }, StringSplitOptions.None);
                    for (int k = 0; k < parts.Length; k++)
                        Append(box, parts[k].Replace("`", ""), k % 2 == 1 && f == regular ? bold : f);
                    Append(box, "\n", regular);
                    if (!brk && line.Length > 0 && i + 1 < lines.Length && lines[i + 1].Trim().Length == 0) { }
                }
            }
            box.SelectionStart = 0;
            box.ScrollToCaret();
        }

        static void Append(RichTextBox box, string text, Font f)
        {
            if (text.Length == 0) return;
            box.SelectionStart = box.TextLength;
            box.SelectionLength = 0;
            box.SelectionFont = f;
            box.SelectionColor = box.ForeColor;
            box.AppendText(text);
        }
    }

    /// <summary>Read-only window for a built-in legal document (General > About, and the agreement screen). Works offline.</summary>
    class LegalViewer : Form
    {
        LegalViewer(LegalDoc d)
        {
            string title = d.Kind == "privacy" ? I18n.T("Política de privacidad de GlucoWin") : I18n.T("Términos y condiciones de GlucoWin");
            Text = "GlucoWin: " + title;
            Icon = Draw.AppIcon;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Theme.Bg; ForeColor = Theme.Fg; Font = Theme.Base;
            var wa = Screen.PrimaryScreen.WorkingArea;
            Size = new Size(Math.Min(Theme.S(760), wa.Width - 40), Math.Min(Theme.S(800), wa.Height - 40));
            MinimumSize = new Size(Theme.S(420), Theme.S(360));
            Padding = new Padding(Theme.S(16));
            string date = d.Approved && !string.IsNullOrEmpty(d.EffectiveDate) ? d.EffectiveDate : I18n.T("borrador, sin fecha de entrada en vigor");
            var info = new Label
            {
                Dock = DockStyle.Top, AutoSize = true, ForeColor = Theme.Dim, Font = Theme.Small, Padding = new Padding(0, 0, 0, Theme.S(8)),
                Text = title + "  ·  " + I18n.T("Versión {0}", d.Version) + "  ·  " + I18n.T("En vigor desde: {0}", date) + "  ·  " + I18n.T("Idioma: {0}", d.LanguageName)
                    + (d.Valid ? "" : "\n" + I18n.T("No se pudo verificar este documento.")) + "\nSHA-256: " + (d.Sha256 ?? "")
            };
            var box = new RichTextBox { Font = Theme.Base, Dock = DockStyle.Fill, ReadOnly = true, BorderStyle = BorderStyle.FixedSingle, BackColor = Theme.Input, ForeColor = Theme.Fg, DetectUrls = false, AccessibleName = title };
            if (d.Valid) TermsDialog.Render(box, d.Text);
            var close = TermsDialog.Btn(I18n.T("Cerrar"), true);
            close.Click += delegate { Close(); };
            var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, BackColor = Theme.Bg, Padding = new Padding(0, Theme.S(8), 0, 0) };
            bottom.Controls.Add(close);
            if (d.Approved)
            {
                var online = TermsDialog.Btn(I18n.T("Abrir la versión publicada"), false);
                online.Click += delegate { try { Process.Start(d.Url); } catch (Exception ex) { Log.E("Open link: " + ex.GetType().Name); } };
                bottom.Controls.Add(online);
            }
            Controls.Add(box); Controls.Add(info); Controls.Add(bottom);
            CancelButton = close;
        }

        public static void Open(IWin32Window owner, LegalDoc d)
        {
            using (var v = new LegalViewer(d)) v.ShowDialog(owner);
        }
    }
}
