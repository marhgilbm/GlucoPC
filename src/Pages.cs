using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace GlucoPC
{
    /// <summary>Settings pages shown inside the main window. Every change is saved immediately.</summary>
    class Pages
    {
        const string DonateEmail = "marhgilca@macuha.com"; // PayPal account that receives donations
        const string DonateUrl = "https://www.paypal.com/paypalme/marhgilca"; // its PayPal.Me page: the donor types the amount
        readonly MainForm m;
        AppSettings S { get { return m.S; } }
        public bool SourceDirty, DataDirty;
        public Label SourceStatus;

        public Pages(MainForm main) { m = main; }

        void Changed() { m.SettingsChanged(false); }
        // while changes are not applied, the main person is not polled: a new account's readings never reach the old history (D01)
        void SrcChanged(bool clear) { SourceDirty = true; if (clear) DataDirty = true; m.Engine.Paused = true; S.Save(); UpdateSourceStatus(); }

        /// <summary>Applies the source page's changes. When the account or service changed and readings are saved for the
        /// main person, the user decides (D01): delete them (they belong to the old account) or keep them (the same
        /// person, e.g. a new email). exiting = GlucoWin is closing (no Cancel then).</summary>
        public void ApplySource() { ApplySource(false); }

        /// <returns>false = the user chose to keep editing (the changes stay unapplied, polling stays paused).</returns>
        public bool ApplySource(bool exiting)
        {
            if (!SourceDirty && !DataDirty) return true;
            bool clear = DataDirty;
            int n = clear ? m.Engine.Store.CountBefore(long.MaxValue) : 0;
            if (clear && n > 0)
            {
                var ans = MessageBox.Show(m, I18n.T("Has cambiado la cuenta o el servicio de la persona principal. Hay {0} lecturas guardadas de la cuenta anterior.\n\nSí: borrarlas de este PC, para no mezclarlas con las de la cuenta nueva (si es otra persona).\nNo: conservarlas (si es la misma persona, por ejemplo con otro email).", n)
                    + (exiting ? "" : "\n" + I18n.T("Cancelar: no aplicar los cambios todavía.")),
                    "GlucoWin", exiting ? MessageBoxButtons.YesNo : MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question, exiting ? MessageBoxDefaultButton.Button2 : MessageBoxDefaultButton.Button3);
                if (ans == DialogResult.Cancel) return false;
                clear = ans == DialogResult.Yes;
            }
            m.SourceReset(clear);
            SourceDirty = DataDirty = false;
            UpdateSourceStatus();
            return true;
        }

        public void UpdateSourceStatus()
        {
            if (SourceStatus == null || SourceStatus.IsDisposed) return;
            var r = m.Engine.Store.Current;
            if (SourceDirty || DataDirty) { SourceStatus.Text = I18n.T("Cambios sin aplicar: pulsa \"Guardar y conectar\"."); SourceStatus.ForeColor = Color.FromArgb(241, 196, 15); }
            else if (m.Engine.LastError != "") { SourceStatus.Text = m.Engine.LastError; SourceStatus.ForeColor = Theme.Danger; }
            else if (r != null) { SourceStatus.Text = I18n.T("Conectado · {0} hace {1} ({2})", Gl.Fmt(r.Mgdl, S.UseMmol) + " " + Gl.Unit(S.UseMmol), Gl.Ago(r.Time, Gl.Now()), r.Source); SourceStatus.ForeColor = Theme.Ok; }
            else { SourceStatus.Text = I18n.T("Sin datos todavía"); SourceStatus.ForeColor = Theme.Dim; }
        }

        // ------------------------------------------------------------------ control helpers
        static Toggle T(bool v, Action<bool> set)
        {
            var t = new Toggle(v);
            t.CheckedChanged += delegate { set(t.Checked); };
            return t;
        }

        static Slider Sl(int min, int max, int val, string suffix, Action<int> set)
        {
            var s = new Slider(min, max, val, suffix);
            s.ValueChanged += delegate { set(s.Value); };
            return s;
        }

        static NumericUpDown Num(decimal min, decimal max, decimal val, int dec, Action<decimal> set)
        {
            var n = new NumericUpDown { Minimum = min, Maximum = max, DecimalPlaces = dec, Width = Theme.S(90), Increment = dec > 0 ? 0.1m : 1,
                BackColor = Theme.Input, ForeColor = Theme.Fg, BorderStyle = BorderStyle.FixedSingle, Font = Theme.Base, TextAlign = HorizontalAlignment.Center };
            n.Value = Math.Max(min, Math.Min(max, val));
            n.ValueChanged += delegate { set(n.Value); };
            return n;
        }

        static Control WithUnit(Control c, string unit)
        {
            var p = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty, BackColor = Color.Transparent, Anchor = AnchorStyles.Right };
            c.Margin = new Padding(0, Theme.S(2), 0, 0);
            p.Controls.Add(c);
            p.Controls.Add(new Label { Text = unit, AutoSize = true, ForeColor = Theme.Dim, Margin = new Padding(Theme.S(6), Theme.S(6), 0, 0), BackColor = Color.Transparent });
            return p;
        }

        Control GlucoseNum(int mg, int minMg, int maxMg, Action<int> set)
        {
            if (!S.UseMmol) return WithUnit(Num(minMg, maxMg, mg, 0, v => set((int)v)), "mg/dL");
            var n = Num(Math.Round((decimal)(minMg / Gl.Factor), 1), Math.Round((decimal)(maxMg / Gl.Factor), 1),
                Math.Round((decimal)(mg / Gl.Factor), 1), 1, v => set((int)Math.Round((double)v * Gl.Factor)));
            return WithUnit(n, "mmol/L");
        }

        static InputBox Inp(string val, bool password, Action<string> set)
        {
            var i = new InputBox(val, password);
            i.Box.TextChanged += delegate { set(i.Box.Text); };
            return i;
        }

        static DarkCombo Cmb(UiItem[] items, string key, Action<string> set)
        {
            var c = new DarkCombo();
            c.Items.AddRange(items);
            var sel = items.FirstOrDefault(i => i.Key == key);
            if (sel != null) c.SelectedItem = sel; else if (items.Length > 0) c.SelectedIndex = 0;
            c.SelectedIndexChanged += delegate { var it = c.SelectedItem as UiItem; if (it != null) set(it.Key); };
            return c;
        }

        static Swatch Sw(int argb, Action<int> set)
        {
            var s = new Swatch(argb);
            s.Picked += v => set(v);
            return s;
        }

        static FlowLayoutPanel Flow(params Control[] cs)
        {
            var p = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty, BackColor = Color.Transparent, Anchor = AnchorStyles.Right };
            foreach (var c in cs) p.Controls.Add(c);
            return p;
        }

        // ------------------------------------------------------------------ source
        public Page Source()
        {
            var p = new Page(I18n.T("Fuente de datos"), I18n.T("De dónde obtiene GlucoWin tus valores de glucosa."));
            var groups = new Dictionary<string, Control[]>();

            var c = p.Section(I18n.T("Conexión"));
            var srcItems = new[] {
                new UiItem("", I18n.T("Ninguna")),
                new UiItem("libre", I18n.T("LibreLinkUp (FreeStyle Libre)")),
                new UiItem("dexcom", I18n.T("Dexcom Share")),
                new UiItem("medtrum", I18n.T("Medtrum EasyFollow")),
                new UiItem("nightscout", I18n.T("Nightscout / Juggluco / xDrip+")),
                new UiItem("demo", I18n.T("Demostración (valores de prueba)")) };
            Action show = () =>
            {
                foreach (var kv in groups) foreach (var ctl in kv.Value) ctl.Visible = kv.Key == (S.Source ?? "");
                p.Fit();
            };
            c.Row(I18n.T("Fuente"), I18n.T("El servicio en la nube o servidor del que se leen los datos."), Cmb(srcItems, S.Source, v => { S.Source = v; show(); SrcChanged(true); }));
            c.Row(I18n.T("Intervalo de consulta"), I18n.T("Cada cuánto se piden datos nuevos."), WithUnit(Num(1, 60, S.IntervalMin, 0, v => { S.IntervalMin = (int)v; S.Save(); }), "min"));
            c.Row(I18n.T("Retraso tras un valor nuevo"), I18n.T("Espera antes de pedir el siguiente valor (como en GlucoDataHandler)."), WithUnit(Num(0, 120, S.DelaySec, 0, v => { S.DelaySec = (int)v; S.Save(); }), "s"));
            c.Note(I18n.T("LibreLinkUp, Dexcom y Medtrum no ofrecen una conexión oficial para PC: GlucoWin usa la de sus apps, que pueden cambiarla o bloquearla sin aviso. No uses GlucoWin como tu única alarma."));

            // LibreLinkUp
            int before = p.Controls.Count;
            var lg = p.Section(I18n.T("Cuenta LibreLinkUp"));
            lg.Row(I18n.T("Email"), null, Inp(S.LibreUser, false, v => { S.LibreUser = v.Trim(); S.LibreStateEnc = ""; SrcChanged(true); }));
            lg.Row(I18n.T("Contraseña"), I18n.T("Pulsa el ojo para ver lo que escribes."), Inp(Crypto.Unprotect(S.LibrePassEnc), true, v => { S.LibrePassEnc = Crypto.Protect(v); S.LibreStateEnc = ""; SrcChanged(false); }));
            lg.Row(I18n.T("Servidor"), null, Cmb(new[] { new UiItem("io", I18n.T("Global (libreview.io)")), new UiItem("ru", I18n.T("Rusia (libreview.ru)")) }, S.LibreTld, v => { S.LibreTld = v; S.LibreStateEnc = ""; SrcChanged(false); }));
            lg.Row(I18n.T("Aceptar términos y privacidad por mí"), I18n.T("Si LibreLinkUp pide aceptar nuevos términos de uso o su política de privacidad, GlucoWin los acepta en tu nombre. Desactivado: acéptalos tú en la app LibreLinkUp."), T(S.LibreAcceptTerms, v => { S.LibreAcceptTerms = v; SrcChanged(false); }));
            lg.Row(I18n.T("Paciente"), I18n.T("Si sigues a varias personas, elige a quién mostrar."), PatientPicker("libre", () => S.LibrePatientId, v => S.LibrePatientId = v));
            lg.Note(I18n.T("Usa una cuenta de LibreLinkUp (seguidor). Si el sensor es tuyo, invita a una cuenta LibreLinkUp desde la app Libre (Compartir / Apps conectadas)."));
            groups["libre"] = Take(p, before);

            // Dexcom
            before = p.Controls.Count;
            var dg = p.Section(I18n.T("Cuenta Dexcom Share"));
            dg.Row(I18n.T("Usuario"), I18n.T("Si es un teléfono, incluye el prefijo del país."), Inp(S.DexUser, false, v => { S.DexUser = v.Trim(); SrcChanged(true); }));
            dg.Row(I18n.T("Contraseña"), I18n.T("Pulsa el ojo para ver lo que escribes."), Inp(Crypto.Unprotect(S.DexPassEnc), true, v => { S.DexPassEnc = Crypto.Protect(v); SrcChanged(false); }));
            dg.Row(I18n.T("Servidor"), null, Cmb(new[] { new UiItem("eu", I18n.T("Fuera de EE. UU.")), new UiItem("us", I18n.T("EE. UU.")), new UiItem("jp", I18n.T("Japón")) }, S.DexServer, v => { S.DexServer = v; SrcChanged(false); }));
            dg.Note(I18n.T("Cuenta Dexcom del paciente con Share activado y al menos un seguidor. No funciona con una cuenta de seguidor."));
            dg.Note(I18n.T("Dexcom solo permite entrar con la cuenta principal, así que GlucoWin necesita su contraseña (se guarda cifrada en este PC). Si prefieres no darla, usa Nightscout."));
            groups["dexcom"] = Take(p, before);

            // Medtrum
            before = p.Controls.Count;
            var mg = p.Section(I18n.T("Cuenta Medtrum EasyFollow"));
            mg.Row(I18n.T("Usuario"), null, Inp(S.MedUser, false, v => { S.MedUser = v.Trim(); SrcChanged(true); }));
            mg.Row(I18n.T("Contraseña"), I18n.T("Pulsa el ojo para ver lo que escribes."), Inp(Crypto.Unprotect(S.MedPassEnc), true, v => { S.MedPassEnc = Crypto.Protect(v); SrcChanged(false); }));
            mg.Row(I18n.T("Servidor"), null, Cmb(new[] { new UiItem("eu", I18n.T("Europa (medtrum.eu)")), new UiItem("com", I18n.T("Global (medtrum.com)")) }, S.MedTld, v => { S.MedTld = v; SrcChanged(false); }));
            mg.Row(I18n.T("Paciente"), null, PatientPicker("medtrum", () => S.MedPatientId, v => S.MedPatientId = v));
            groups["medtrum"] = Take(p, before);

            // Nightscout
            before = p.Controls.Count;
            var ng = p.Section(I18n.T("Servidor Nightscout"));
            ng.Row("URL", I18n.T("Ej.: https://misitio.herokuapp.com o http://192.168.1.50:17580 (Juggluco / xDrip+)."), Inp(S.NsUrl, false, v => { S.NsUrl = v.Trim(); SrcChanged(true); }));
            ng.Row(I18n.T("API secret"), I18n.T("Pulsa el ojo para ver lo que escribes."), Inp(Crypto.Unprotect(S.NsSecretEnc), true, v => { S.NsSecretEnc = Crypto.Protect(v); SrcChanged(false); }));
            ng.Row(I18n.T("Token de acceso"), I18n.T("Opcional."), Inp(S.NsToken, true, v => { S.NsToken = v.Trim(); SrcChanged(false); }));
            ng.Row(I18n.T("Leer IOB y COB"), null, T(S.NsIobCob, v => { S.NsIobCob = v; SrcChanged(false); }));
            ng.Row(I18n.T("Aceptar certificados no válidos"), I18n.T("Solo se aplica a servidores en este PC o en tu red local (direcciones como 192.168.1.50): desactiva allí la comprobación del certificado. Nunca se aplica a servidores en Internet."), T(S.NsTrustAll, v => { S.NsTrustAll = v; SrcChanged(false); }));
            ng.Note(I18n.T("Aviso: con una dirección http:// o con 'Aceptar certificados no válidos' activado, otros en tu red pueden ver tu API secret y tu token. Usa https:// siempre que puedas."));
            groups["nightscout"] = Take(p, before);

            before = p.Controls.Count;
            var dm = p.Section(null);
            dm.Note(I18n.T("Genera valores de prueba para ajustar el overlay y probar las alarmas sin conectar ninguna cuenta."));
            groups["demo"] = Take(p, before);

            var st = p.Section(I18n.T("Estado"));
            SourceStatus = new Label { AutoSize = true, MaximumSize = new Size(Theme.S(520), 0), Font = Theme.Base, BackColor = Color.Transparent, Anchor = AnchorStyles.Right };
            st.Row(I18n.T("Conexión"), null, SourceStatus);
            st.Full(Flow(new FlatBtn(I18n.T("Guardar y conectar"), true, "", delegate { SourceDirty = true; ApplySource(); }),
                         new FlatBtn(I18n.T("Actualizar ahora"), false, delegate { m.Engine.PollNow(false); })));
            st.Note(I18n.T("Las fuentes locales de Android (Juggluco, xDrip+, AAPS o leer notificaciones) no existen en el PC: usa la nube del fabricante, Nightscout, ")
                + I18n.T("o el servidor web de Juggluco / xDrip+ en la misma red Wi-Fi."));
            show();
            UpdateSourceStatus();
            return p;
        }

        static Control[] Take(Page p, int from)
        {
            var list = new List<Control>();
            for (int i = from; i < p.Controls.Count; i++) list.Add(p.Controls[i]);
            return list.ToArray();
        }

        Control PatientPicker(string key, Func<string> get, Action<string> set) { return PatientPicker(key, get, set, null, null); }

        /// <summary>settingsFor/changed: used for another person (their own credentials, nothing of the main source touched).</summary>
        Control PatientPicker(string key, Func<string> get, Action<string> set, Func<AppSettings> settingsFor, Action changed)
        {
            var c = new DarkCombo { Width = Theme.S(220) };
            c.Items.Add(new UiItem("", I18n.T("Automático (el primero)")));
            if (!string.IsNullOrEmpty(get())) c.Items.Add(new UiItem(get(), I18n.T("Paciente guardado")));
            c.SelectedIndex = c.Items.Count - 1;
            c.SelectedIndexChanged += delegate
            {
                var it = c.SelectedItem as UiItem;
                if (it != null && it.Key != get()) { set(it.Key); if (changed != null) changed(); else SrcChanged(true); }
            };
            FlatBtn b = null;
            b = new FlatBtn(I18n.T("Buscar"), false, "", delegate
            {
                b.Enabled = false; b.Invalidate();
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    var ss = settingsFor != null ? settingsFor() : S;
                    GlucoPC.Source src = settingsFor == null && S.Source == key ? m.Engine.GetSource() : GlucoPC.Source.Create(key);
                    Dictionary<string, string> res = null;
                    string err = "";
                    try { res = src.GetPatients(ss); err = src.LastError; } catch (Exception ex) { err = ex.Message; }
                    try
                    {
                        m.BeginInvoke(new Action(() =>
                        {
                            b.Enabled = true; b.Invalidate();
                            if (res == null || res.Count == 0) { MessageBox.Show(m, err == "" ? "No se encontraron pacientes." : err, "GlucoWin"); return; }
                            string cur = get();
                            c.Items.Clear();
                            c.Items.Add(new UiItem("", I18n.T("Automático (el primero)")));
                            foreach (var kv in res) c.Items.Add(new UiItem(kv.Key, kv.Value));
                            var sel = c.Items.Cast<UiItem>().FirstOrDefault(i => i.Key == cur);
                            c.SelectedItem = sel ?? c.Items[0];
                            c.DroppedDown = true;
                        }));
                    }
                    catch { }
                });
            });
            b.Margin = new Padding(Theme.S(8), 0, 0, 0);
            c.Margin = new Padding(0, Theme.S(4), 0, 0);
            return Flow(c, b);
        }

        // ------------------------------------------------------------------ several people
        bool peopleDirty;

        /// <summary>Leaving the People page with unapplied changes: connect them (like "Save and connect").</summary>
        public void ApplyPeopleIfDirty() { if (peopleDirty) { peopleDirty = false; S.Save(); m.RebuildPeople(); } }

        void ApplyPeople()
        {
            peopleDirty = false;
            S.Save();
            m.RebuildPeople();
            m.RebuildPages(true);
        }

        public Page People()
        {
            var p = new Page(I18n.T("Personas"), I18n.T("Sigue la glucosa de varias personas a la vez (familia, hijos, pareja...)."));
            var g = p.Section(I18n.T("Varias personas"));
            g.Row(I18n.T("Seguir a varias personas"), S.MultiEnabled ? null : I18n.T("Desactivado: GlucoWin solo muestra a la persona de \"Fuente de datos\"."),
                T(S.MultiEnabled, v => { S.MultiEnabled = v; ApplyPeople(); }));
            if (!S.MultiEnabled)
            {
                g.Note(I18n.T("Actívalo para añadir tantas personas como quieras. Cada una tiene su propia cuenta o servidor, su historial y sus alarmas."));
                return p;
            }
            g.Row(I18n.T("Nombre de la persona principal"), I18n.T("La de \"Fuente de datos\". Opcional."), Inp(S.MainName, false, v => { S.MainName = v.Trim(); S.Save(); m.SettingsChanged(false); }));
            g.Row(I18n.T("Mostrar a todas en el overlay"), I18n.T("Una línea por persona debajo del valor principal."), T(S.MultiOverlay, v => { S.MultiOverlay = v; Changed(); }));

            int n = 0;
            foreach (var person in S.People.ToList())
            {
                var pc = person;
                n++;
                string title = string.IsNullOrEmpty(pc.Name) ? I18n.T("Persona {0}", n) : pc.Name;
                var c = p.Section(title);
                Action dirty = () => { peopleDirty = true; S.Save(); };
                c.Row(I18n.T("Nombre"), null, Inp(pc.Name, false, v => { pc.Name = v.Trim(); dirty(); }));
                c.Row(I18n.T("Activada"), null, T(pc.Enabled, v => { pc.Enabled = v; dirty(); }));
                c.Row(I18n.T("Alarmas para esta persona"), I18n.T("Usa los mismos niveles y avisos de la página Alarmas."), T(pc.UseAlarms, v => { pc.UseAlarms = v; dirty(); }));

                var srcItems = new[] {
                    new UiItem("", I18n.T("Ninguna")),
                    new UiItem("libre", I18n.T("LibreLinkUp (FreeStyle Libre)")),
                    new UiItem("dexcom", I18n.T("Dexcom Share")),
                    new UiItem("medtrum", I18n.T("Medtrum EasyFollow")),
                    new UiItem("nightscout", I18n.T("Nightscout / Juggluco / xDrip+")),
                    new UiItem("demo", I18n.T("Demostración (valores de prueba)")) };
                // rows of each source live in their own card so they can be shown/hidden together
                var fields = new Dictionary<string, Card>();
                Action show = () => { foreach (var kv in fields) kv.Value.Visible = kv.Key == (pc.Source ?? ""); p.Fit(); };
                c.Row(I18n.T("Fuente"), null, Cmb(srcItems, pc.Source, v => { pc.Source = v; pc.LibreStateEnc = ""; dirty(); show(); }));

                Func<AppSettings> temp = () => { var t = new AppSettings(); pc.ApplyTo(t); t.SaveHook = () => pc.ReadBack(t); return t; };

                var lg = p.Section(null);
                lg.Row(I18n.T("Email"), null, Inp(pc.LibreUser, false, v => { pc.LibreUser = v.Trim(); pc.LibreStateEnc = ""; dirty(); }));
                lg.Row(I18n.T("Contraseña"), I18n.T("Pulsa el ojo para ver lo que escribes."), Inp(Crypto.Unprotect(pc.LibrePassEnc), true, v => { pc.LibrePassEnc = Crypto.Protect(v); pc.LibreStateEnc = ""; dirty(); }));
                lg.Row(I18n.T("Servidor"), null, Cmb(new[] { new UiItem("io", I18n.T("Global (libreview.io)")), new UiItem("ru", I18n.T("Rusia (libreview.ru)")) }, pc.LibreTld, v => { pc.LibreTld = v; pc.LibreStateEnc = ""; dirty(); }));
                lg.Row(I18n.T("Paciente"), I18n.T("Si sigues a varias personas, elige a quién mostrar."), PatientPicker("libre", () => pc.LibrePatientId, v => pc.LibrePatientId = v, temp, dirty));
                fields["libre"] = lg;

                var dg = p.Section(null);
                dg.Row(I18n.T("Usuario"), I18n.T("Si es un teléfono, incluye el prefijo del país."), Inp(pc.DexUser, false, v => { pc.DexUser = v.Trim(); dirty(); }));
                dg.Row(I18n.T("Contraseña"), I18n.T("Pulsa el ojo para ver lo que escribes."), Inp(Crypto.Unprotect(pc.DexPassEnc), true, v => { pc.DexPassEnc = Crypto.Protect(v); dirty(); }));
                dg.Row(I18n.T("Servidor"), null, Cmb(new[] { new UiItem("eu", I18n.T("Fuera de EE. UU.")), new UiItem("us", I18n.T("EE. UU.")), new UiItem("jp", I18n.T("Japón")) }, pc.DexServer, v => { pc.DexServer = v; dirty(); }));
                fields["dexcom"] = dg;

                var mg = p.Section(null);
                mg.Row(I18n.T("Usuario"), null, Inp(pc.MedUser, false, v => { pc.MedUser = v.Trim(); dirty(); }));
                mg.Row(I18n.T("Contraseña"), I18n.T("Pulsa el ojo para ver lo que escribes."), Inp(Crypto.Unprotect(pc.MedPassEnc), true, v => { pc.MedPassEnc = Crypto.Protect(v); dirty(); }));
                mg.Row(I18n.T("Servidor"), null, Cmb(new[] { new UiItem("eu", I18n.T("Europa (medtrum.eu)")), new UiItem("com", I18n.T("Global (medtrum.com)")) }, pc.MedTld, v => { pc.MedTld = v; dirty(); }));
                mg.Row(I18n.T("Paciente"), null, PatientPicker("medtrum", () => pc.MedPatientId, v => pc.MedPatientId = v, temp, dirty));
                fields["medtrum"] = mg;

                var ng = p.Section(null);
                ng.Row("URL", I18n.T("Ej.: https://misitio.herokuapp.com o http://192.168.1.50:17580 (Juggluco / xDrip+)."), Inp(pc.NsUrl, false, v => { pc.NsUrl = v.Trim(); dirty(); }));
                ng.Row(I18n.T("API secret"), I18n.T("Pulsa el ojo para ver lo que escribes."), Inp(Crypto.Unprotect(pc.NsSecretEnc), true, v => { pc.NsSecretEnc = Crypto.Protect(v); dirty(); }));
                ng.Row(I18n.T("Token de acceso"), I18n.T("Opcional."), Inp(pc.NsToken, true, v => { pc.NsToken = v.Trim(); dirty(); }));
                ng.Row(I18n.T("Leer IOB y COB"), null, T(pc.NsIobCob, v => { pc.NsIobCob = v; dirty(); }));
                ng.Row(I18n.T("Aceptar certificados no válidos"), I18n.T("Solo se aplica a servidores en este PC o en tu red local (direcciones como 192.168.1.50): desactiva allí la comprobación del certificado. Nunca se aplica a servidores en Internet."), T(pc.NsTrustAll, v => { pc.NsTrustAll = v; dirty(); }));
                ng.Note(I18n.T("Aviso: con una dirección http:// o con 'Aceptar certificados no válidos' activado, otros en tu red pueden ver tu API secret y tu token. Usa https:// siempre que puedas."));
                fields["nightscout"] = ng;

                // status and actions
                var run = m.People.FirstOrDefault(x => x.P == pc);
                var stl = new Label { AutoSize = true, MaximumSize = new Size(Theme.S(520), 0), Font = Theme.Base, BackColor = Color.Transparent, Anchor = AnchorStyles.Right };
                var cur = run == null ? null : run.Engine.Store.Current;
                if (run == null) { stl.Text = pc.Enabled && !string.IsNullOrEmpty(pc.Source) ? I18n.T("Cambios sin aplicar: pulsa \"Guardar y conectar\".") : I18n.T("Desactivada"); stl.ForeColor = Theme.Dim; }
                else if (run.Engine.LastError != "" && cur == null) { stl.Text = run.Engine.LastError; stl.ForeColor = Theme.Danger; }
                else if (cur != null) { stl.Text = I18n.T("Conectado · {0} hace {1} ({2})", Gl.Fmt(cur.Mgdl, S.UseMmol) + " " + Gl.Unit(S.UseMmol), Gl.Ago(cur.Time, Gl.Now()), cur.Source); stl.ForeColor = Theme.Ok; }
                else { stl.Text = I18n.T("Conectando..."); stl.ForeColor = Theme.Dim; }
                var act = p.Section(null);
                act.Row(I18n.T("Estado"), null, stl);
                act.Full(Flow(
                    new FlatBtn(I18n.T("Usar la cuenta de la persona principal"), false, "", delegate { pc.CopyFrom(S); pc.LibrePatientId = ""; pc.MedPatientId = ""; peopleDirty = true; S.Save(); m.RebuildPages(); }),
                    new FlatBtn(I18n.T("Quitar persona"), false, "", delegate
                    {
                        int copies = HistoryIntegrity.Archives(System.IO.Path.GetFileNameWithoutExtension(pc.HistoryFile)).Count;
                        bool archives = true;
                        if (copies == 0)
                        {
                            if (MessageBox.Show(m, I18n.T("¿Quitar a {0}? Se borra su configuración y su historial en este PC.", title), "GlucoWin", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                        }
                        else
                        {
                            var ans = MessageBox.Show(m, I18n.T("¿Quitar a {0}? Se borra su configuración y su historial en este PC.", title) + "\n\n"
                                + I18n.T("También hay {0} copias de recuperación de historial dañado o ilegible.\n\nSí: borrar el historial y las copias de recuperación.\nNo: borrar el historial y conservar las copias.\nCancelar: no borrar nada.", copies),
                                "GlucoWin", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button3);
                            if (ans == DialogResult.Cancel) return;
                            archives = ans == DialogResult.Yes;
                        }
                        S.People.Remove(pc);
                        ApplyPeople();
                        // after its engine stopped: only this person's files (GW-09); the result says what is left
                        var del = DataStore.DeleteFiles(pc.HistoryFile, archives);
                        if (!del.Complete)
                            MessageBox.Show(m, I18n.T("{0} archivos del historial no se pudieron borrar y siguen en la carpeta de datos de GlucoWin. Cierra los programas que puedan estar usándolos y vuelve a intentarlo.", del.Failed + del.Refused), "GlucoWin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    })));
                act.Note(I18n.T("\"Usar la cuenta de la persona principal\" sirve si sigues a varias personas con la misma cuenta: después pulsa \"Buscar\" y elige el paciente."));
                show();
            }

            var add = p.Section(null);
            add.Full(Flow(
                new FlatBtn(I18n.T("Añadir persona"), true, "", delegate
                {
                    S.People.Add(new PersonConfig { Name = I18n.T("Persona {0}", S.People.Count + 1) });
                    S.Save();
                    m.RebuildPages();
                }),
                new FlatBtn(I18n.T("Guardar y conectar"), false, "", delegate { ApplyPeople(); })));
            add.Note(I18n.T("Puedes añadir tantas personas como quieras. Las contraseñas se guardan cifradas con tu usuario de Windows."));
            return p;
        }

        // ------------------------------------------------------------------ display
        public Page Display()
        {
            var p = new Page(I18n.T("Pantalla"), I18n.T("Unidades, rango objetivo y colores (ventana, overlay e icono de la bandeja)."));
            var c = p.Section(I18n.T("Valores"));
            c.Row(I18n.T("Unidad"), null, Cmb(new[] { new UiItem("mg", "mg/dL"), new UiItem("mmol", "mmol/L") }, S.UseMmol ? "mmol" : "mg", v => { S.UseMmol = v == "mmol"; Changed(); m.RebuildPages(); }));
            c.Row(I18n.T("Formato de hora"), I18n.T("Para toda la aplicación, el overlay y el reloj."), Cmb(new[] { new UiItem("24", I18n.T("24 horas (14:30)")), new UiItem("12", I18n.T("12 horas (2:30 p. m.)")) },
                S.OvClock24 ? "24" : "12", v => { S.OvClock24 = v == "24"; Gl.Use24 = S.OvClock24; Changed(); }));
            c.Row(I18n.T("Mostrar también la otra unidad"), I18n.T("En el panel principal."), T(S.ShowOtherUnit, v => { S.ShowOtherUnit = v; Changed(); }));
            c.Row(I18n.T("Delta de 5 minutos"), I18n.T("Si está desactivado, se muestra el delta por minuto."), T(S.FiveMinDelta, v => { S.FiveMinDelta = v; Changed(); }));
            c.Row(I18n.T("Tiempo relativo"), I18n.T("\"3 min\" en vez de la hora del valor."), T(S.RelativeTime, v => { S.RelativeTime = v; Changed(); }));
            c.Row(I18n.T("Valor antiguo tras"), I18n.T("Después de este tiempo el valor se muestra gris y tachado."), WithUnit(Num(2, 60, S.ObsoleteMin, 0, v => { S.ObsoleteMin = (int)v; Changed(); }), "min"));

            var r = p.Section(I18n.T("Rango objetivo"));
            r.Row(I18n.T("Mínimo"), null, GlucoseNum(S.TargetMin, 40, 200, v => { S.TargetMin = v; Changed(); }));
            r.Row(I18n.T("Máximo"), null, GlucoseNum(S.TargetMax, 100, 400, v => { S.TargetMax = v; Changed(); }));
            r.Note(I18n.T("El color de alarma se usa cuando la glucosa es igual o menor que el umbral de la alarma \"Baja\", o igual o mayor que el de \"Alta\"."));

            var k = p.Section(I18n.T("Colores"));
            k.Row(I18n.T("En rango"), null, Sw(S.ColorOk, v => { S.ColorOk = v; Changed(); }));
            k.Row(I18n.T("Fuera de rango"), null, Sw(S.ColorOut, v => { S.ColorOut = v; Changed(); }));
            k.Row(I18n.T("Alarma"), null, Sw(S.ColorAlarm, v => { S.ColorAlarm = v; Changed(); }));
            k.Row(I18n.T("Valor antiguo"), null, Sw(S.ColorObsolete, v => { S.ColorObsolete = v; Changed(); }));
            return p;
        }

        // ------------------------------------------------------------------ overlay
        static readonly string[] Preferred = {
            "Segoe UI", "Segoe UI Semibold", "Segoe UI Black", "Segoe UI Variable Display", "Bahnschrift", "Bahnschrift SemiBold", "Bahnschrift Condensed",
            "Arial", "Arial Black", "Arial Narrow", "Impact", "Verdana", "Tahoma", "Trebuchet MS", "Calibri", "Century Gothic", "Franklin Gothic Medium",
            "Gill Sans MT", "Rockwell", "Georgia", "Cambria", "Consolas", "Cascadia Code", "Cascadia Mono", "Courier New", "Lucida Console",
            "OCR A Extended", "Agency FB", "Comic Sans MS", "Segoe Print", "Segoe Script" };

        static UiItem[] fontItems;
        static UiItem[] FontItems()
        {
            if (fontItems != null) return fontItems;
            var installed = new InstalledFontCollection().Families.Select(f => f.Name).ToList();
            var list = new List<UiItem>();
            foreach (var n in Preferred) if (installed.Contains(n)) list.Add(new UiItem(n, n));
            foreach (var n in installed.OrderBy(x => x)) if (!Preferred.Contains(n) && !n.StartsWith("@")) list.Add(new UiItem(n, n));
            fontItems = list.ToArray();
            return fontItems;
        }

        DarkCombo FontCombo(string cur, Action<string> set)
        {
            var c = Cmb(FontItems(), cur, set);
            c.FontPreview = true;
            c.ItemHeight = Theme.S(28);
            c.MaxDropDownItems = 12;
            return c;
        }

        public Page Overlay()
        {
            var p = new Page(I18n.T("Overlay"), I18n.T("El indicador flotante que se ve encima de todo, como un contador de FPS."));
            var c = p.Section(I18n.T("Visibilidad y aspecto"));
            c.Row(I18n.T("Mostrar overlay"), I18n.T("Atajo: Ctrl+Alt+G."), T(S.OvEnabled, v => { S.OvEnabled = v; Changed(); }));
            c.Row(I18n.T("Modo ajuste"), I18n.T("Panel rápido con vista previa; el overlay se puede arrastrar."), new FlatBtn(I18n.T("Abrir modo ajuste"), true, "", delegate { m.ShowQuick(false); }) { Anchor = AnchorStyles.Right });
            c.Row(I18n.T("Diseño"), null, Cmb(new[] { new UiItem("h", I18n.T("Horizontal (una línea, tipo FPS)")), new UiItem("v", I18n.T("Vertical (varias líneas)")) }, S.OvVertical ? "v" : "h", v => { S.OvVertical = v == "v"; Changed(); }));
            c.Row(I18n.T("Tamaño"), null, Sl(50, 400, S.OvScale, " %", v => { S.OvScale = v; Changed(); }));
            c.Row(I18n.T("Opacidad general"), I18n.T("Transparencia de todo el overlay."), Sl(10, 100, S.OvOpacity, " %", v => { S.OvOpacity = v; Changed(); }));
            c.Row(I18n.T("Opacidad del fondo"), I18n.T("0 % = solo los números, sin caja."), Sl(0, 100, S.OvBgOpacity, " %", v => { S.OvBgOpacity = v; Changed(); }));
            c.Row(I18n.T("Esquinas redondeadas"), null, Sl(0, 30, S.OvCorner, I18n.T(" px"), v => { S.OvCorner = v; Changed(); }));
            c.Row(I18n.T("Color de fondo"), null, Sw(S.OvBgColor, v => { S.OvBgColor = v; Changed(); }));
            c.Row(I18n.T("Color del texto"), null, Sw(S.OvTextColor, v => { S.OvTextColor = v; Changed(); }));
            c.Row(I18n.T("Colorear el valor según el rango"), I18n.T("Verde, amarillo o rojo según tus límites."), T(S.OvColored, v => { S.OvColored = v; Changed(); }));
            c.Row(I18n.T("Contorno oscuro"), I18n.T("Mejora la lectura encima de juegos y vídeos."), T(S.OvOutline, v => { S.OvOutline = v; Changed(); }));

            var f = p.Section(I18n.T("Tipos de letra"));
            f.Row(I18n.T("Números (valor de glucosa)"), null, FontCombo(S.OvFont, v => { S.OvFont = v; Changed(); }));
            f.Row(I18n.T("Negrita en los números"), null, T(S.OvBold, v => { S.OvBold = v; Changed(); }));
            f.Row(I18n.T("Letras y datos (delta, tiempo, IOB...)"), null, FontCombo(S.OvFontText, v => { S.OvFontText = v; Changed(); }));
            f.Row(I18n.T("Negrita en las letras"), null, T(S.OvBoldText, v => { S.OvBoldText = v; Changed(); }));
            f.Row(I18n.T("Reloj"), null, FontCombo(S.OvFontClock, v => { S.OvFontClock = v; Changed(); }));
            f.Row(I18n.T("Negrita en el reloj"), null, T(S.OvBoldClock, v => { S.OvBoldClock = v; Changed(); }));

            var e = p.Section(I18n.T("Qué mostrar"));
            e.Row(I18n.T("Flecha de tendencia"), null, T(S.OvShowArrow, v => { S.OvShowArrow = v; Changed(); }));
            e.Row(I18n.T("Unidad"), null, T(S.OvShowUnit, v => { S.OvShowUnit = v; Changed(); }));
            e.Row(I18n.T("Delta"), null, T(S.OvShowDelta, v => { S.OvShowDelta = v; Changed(); }));
            e.Row(I18n.T("Tiempo desde el último valor"), null, T(S.OvShowTime, v => { S.OvShowTime = v; Changed(); }));
            e.Row(I18n.T("Otra unidad"), null, T(S.OvShowOtherUnit, v => { S.OvShowOtherUnit = v; Changed(); }));
            e.Row(I18n.T("IOB / COB"), I18n.T("Si la fuente lo proporciona."), T(S.OvShowIobCob, v => { S.OvShowIobCob = v; Changed(); }));
            e.Row(I18n.T("Mini gráfico"), null, T(S.OvShowChart, v => { S.OvShowChart = v; Changed(); }));
            e.Row(I18n.T("Horas en el mini gráfico"), null, WithUnit(Num(1, 24, S.OvChartHours, 0, v => { S.OvChartHours = (int)v; Changed(); }), "h"));

            var k = p.Section(I18n.T("Reloj"));
            k.Row(I18n.T("Mostrar reloj"), I18n.T("Atajo: Ctrl+Alt+R."), T(S.OvShowClock, v => { S.OvShowClock = v; Changed(); }));
            k.Row(I18n.T("Formato 24 horas"), null, T(S.OvClock24, v => { S.OvClock24 = v; Gl.Use24 = v; Changed(); }));
            k.Row(I18n.T("Mostrar segundos"), null, T(S.OvClockSeconds, v => { S.OvClockSeconds = v; Changed(); }));
            k.Row(I18n.T("Reloj delante del valor"), null, T(S.OvClockFirst, v => { S.OvClockFirst = v; Changed(); }));

            var fxItems = OverlayForm.FxKeys.Select(fk => new UiItem(fk, OverlayForm.FxName(fk))).ToArray();
            var fl = p.Section(I18n.T("Animaciones por nivel de glucosa"));
            fl.Note(I18n.T("El overlay se anima cuando la glucosa pasa de los niveles que elijas. Puedes combinar dos animaciones."));
            fl.Row(I18n.T("Qué se anima"), null, Cmb(new[] { new UiItem("number", I18n.T("Solo el número de glucosa")), new UiItem("all", I18n.T("Todo el overlay")) },
                S.OvFxTarget, v => { S.OvFxTarget = v; Changed(); m.TestOverlayFx(S.OvFxHighEnabled ? "high" : "low"); }));
            fl.Row(I18n.T("Animar cuando la glucosa baja"), null, T(S.OvFxLowEnabled, v => { S.OvFxLowEnabled = v; Changed(); }));
            fl.Row(I18n.T("Nivel bajo: igual o menor que"), null, GlucoseNum(S.OvFxLowLevel, 40, 180, v => { S.OvFxLowLevel = v; Changed(); }));
            fl.Row(I18n.T("Animación 1"), null, Cmb(fxItems, S.OvFxLow1, v => { S.OvFxLow1 = v; Changed(); m.TestOverlayFx("low"); }));
            fl.Row(I18n.T("Animación 2 (combinada)"), null, Cmb(fxItems, S.OvFxLow2, v => { S.OvFxLow2 = v; Changed(); m.TestOverlayFx("low"); }));
            fl.Row(I18n.T("Color de la animación"), I18n.T("Para Resplandor y Color pulsante."), Sw(S.OvFxLowColor, v => { S.OvFxLowColor = v; Changed(); m.TestOverlayFx("low"); }));
            fl.Row(I18n.T("Probar"), null, new FlatBtn(I18n.T("Probar animación de glucosa baja"), false, "", delegate { m.TestOverlayFx("low"); }) { Anchor = AnchorStyles.Right });
            fl.Row(I18n.T("Animar cuando la glucosa sube"), null, T(S.OvFxHighEnabled, v => { S.OvFxHighEnabled = v; Changed(); }));
            fl.Row(I18n.T("Nivel alto: igual o mayor que"), null, GlucoseNum(S.OvFxHighLevel, 120, 450, v => { S.OvFxHighLevel = v; Changed(); }));
            fl.Row(I18n.T("Animación 1"), null, Cmb(fxItems, S.OvFxHigh1, v => { S.OvFxHigh1 = v; Changed(); m.TestOverlayFx("high"); }));
            fl.Row(I18n.T("Animación 2 (combinada)"), null, Cmb(fxItems, S.OvFxHigh2, v => { S.OvFxHigh2 = v; Changed(); m.TestOverlayFx("high"); }));
            fl.Row(I18n.T("Color de la animación"), I18n.T("Para Resplandor y Color pulsante."), Sw(S.OvFxHighColor, v => { S.OvFxHighColor = v; Changed(); m.TestOverlayFx("high"); }));
            fl.Row(I18n.T("Probar"), null, new FlatBtn(I18n.T("Probar animación de glucosa alta"), false, "", delegate { m.TestOverlayFx("high"); }) { Anchor = AnchorStyles.Right });
            fl.Row(I18n.T("Intensidad"), null, Sl(10, 100, S.OvFxIntensity, " %", v => { S.OvFxIntensity = v; S.Save(); }));
            fl.Row(I18n.T("Velocidad"), null, Sl(30, 250, S.OvFxSpeed, " %", v => { S.OvFxSpeed = v; S.Save(); }));

            var b = p.Section(I18n.T("Comportamiento"));
            b.Row(I18n.T("Parpadear con una alarma"), null, T(S.OvFlash, v => { S.OvFlash = v; Changed(); }));
            var alItems = OverlayForm.AlarmStyles.Select(ak => new UiItem(ak, OverlayForm.AlarmStyleName(ak))).ToArray();
            b.Row(I18n.T("Animación de alarma"), I18n.T("Cómo se anima el overlay mientras suena o se muestra una alarma."),
                Cmb(alItems, string.IsNullOrEmpty(S.OvAlarmStyle) ? "flash" : S.OvAlarmStyle, v => { S.OvAlarmStyle = v; Changed(); m.TestOverlayAlarm(v); }));
            b.Row(I18n.T("Probar"), null, new FlatBtn(I18n.T("Probar animación de alarma"), false, "", delegate { m.TestOverlayAlarm(S.OvAlarmStyle); }) { Anchor = AnchorStyles.Right });
            b.Row(I18n.T("Estilo del marco"), null, Cmb(new[] { new UiItem("", I18n.T("Redondeado")), new UiItem("mecha", I18n.T("Mecha (esquinas cortadas y neón)")) },
                S.OvStyle ?? "", v => { S.OvStyle = v; Changed(); }));
            b.Row(I18n.T("Bloquear posición"), I18n.T("Atajo: Ctrl+Alt+L."), T(S.OvLocked, v => { S.OvLocked = v; Changed(); }));
            b.Row(I18n.T("Ignorar clics"), I18n.T("El ratón atraviesa el overlay. Atajo: Ctrl+Alt+T."), T(S.OvClickThrough, v => { S.OvClickThrough = v; Changed(); }));
            b.Row(I18n.T("Posición"), null, new FlatBtn(I18n.T("Volver a la esquina superior izquierda"), false, delegate { S.OvEnabled = true; Changed(); m.ResetOverlayPosition(); }) { Anchor = AnchorStyles.Right });
            b.Note(I18n.T("Arrastra el overlay con el ratón. Encima del overlay: rueda = opacidad, Shift+rueda = fondo, Ctrl+rueda = tamaño, clic derecho = menú. ")
                + I18n.T("Se ve encima de los juegos en modo \"ventana sin bordes\"; en pantalla completa exclusiva Windows no permite dibujar encima."));
            return p;
        }

        // ------------------------------------------------------------------ appearance
        static readonly string[] BgModes = { "cover", "fit", "stretch", "center", "tile" };
        static readonly string[] BgModeNames = { I18n.T("Cubrir"), I18n.T("Ajustar"), I18n.T("Estirar"), I18n.T("Centrar"), I18n.T("Mosaico") };

        void Theme2(Action change) { change(); S.UiTheme = "Personalizado"; m.ApplyTheme(); }

        /// <summary>Copies the picked image into the app folder so it survives if the original moves.</summary>
        string ImportImage()
        {
            using (var dlg = new OpenFileDialog { Filter = I18n.T("Imágenes (*.jpg;*.jpeg;*.png;*.bmp;*.gif)|*.jpg;*.jpeg;*.png;*.bmp;*.gif|Todos|*.*") })
            {
                if (dlg.ShowDialog(m) != DialogResult.OK) return null;
                // read once, checked, and exactly the checked bytes saved under a new name (GW-11)
                try { return Media.ImportImage(dlg.FileName); }
                catch (Exception ex) { MessageBox.Show(m, I18n.T("No se pudo abrir la imagen: ") + ex.Message, "GlucoWin"); return null; }
            }
        }

        /// <summary>Whose history a file stem is, in words.</summary>
        string HistoryOwner(string stem)
        {
            if (stem == "history") return string.IsNullOrEmpty(S.MainName) ? I18n.T("Persona principal") : S.MainName;
            var p = S.People.FirstOrDefault(x => x != null && "history_" + x.Id == stem);
            return p != null ? (string.IsNullOrEmpty(p.Name) ? I18n.T("Otra persona") : p.Name) : I18n.T("Persona que ya no está en la configuración");
        }

        static string ProblemReason(string reason)
        {
            switch (reason)
            {
                case "damaged": return I18n.T("partes del archivo cifrado estaban dañadas");
                case "unreadable": return I18n.T("el archivo no se podía leer (otra clave o cuenta de Windows)");
                case "malformed": return I18n.T("filas no válidas en el archivo sin cifrar");
                case "key-reset": return I18n.T("apartado al empezar con una clave nueva");
                case "context": return I18n.T("el archivo pertenecía a otra persona");
                default: return "?";
            }
        }

        /// <summary>General > Data > Recovery copies (GW-08, GW-09): what is missing from each history and why. The user
        /// marks it as reviewed (the copies stay) or deletes the copies (the histories themselves are never touched).</summary>
        void RecoveryCopies()
        {
            var open = HistoryIntegrity.OpenProblems();
            var stems = new SortedSet<string>(HistoryIntegrity.StemsWithArchives().Concat(open.Keys), StringComparer.Ordinal);
            if (stems.Count == 0)
            {
                MessageBox.Show(m, I18n.T("No hay copias de recuperación: no se ha encontrado ningún historial dañado."), "GlucoWin", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            var sb = new System.Text.StringBuilder();
            foreach (var s in stems)
            {
                var all = HistoryIntegrity.All(s);
                int copies = HistoryIntegrity.Archives(s).Count, waiting = all.Count(x => !x.Acknowledged);
                sb.Append("• ").Append(HistoryOwner(s)).Append(": ")
                  .Append(I18n.T("{0} copias de recuperación", copies));
                if (waiting > 0) sb.Append(", ").Append(I18n.T("{0} sin revisar", waiting));
                var reasons = all.Select(x => ProblemReason(x.Reason)).Distinct().ToList();
                if (reasons.Count > 0) sb.Append(" (").Append(string.Join("; ", reasons)).Append(")");
                sb.Append('\n');
            }
            var ans = MessageBox.Show(m, I18n.T("Lecturas que GlucoWin no pudo leer. Las copias de recuperación están en la carpeta de datos de GlucoWin, tal como estaban; las lecturas que se pudieron leer siguen en tu historial.") + "\n\n" + sb
                + "\n" + I18n.T("Sí: marcar como revisado (las copias se conservan).\nNo: borrar las copias de recuperación (tu historial no se toca).\nCancelar: no cambiar nada."),
                "GlucoWin", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Information, MessageBoxDefaultButton.Button3);
            if (ans == DialogResult.Cancel) return;
            int failed = 0;
            if (ans == DialogResult.No)
            {
                if (MessageBox.Show(m, I18n.T("¿Borrar las copias de recuperación? Las lecturas que contienen y que no se pudieron leer se perderán."), "GlucoWin",
                        MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                foreach (var s in stems) { var r = HistoryIntegrity.DeleteArchives(s); failed += r.Failed + r.Refused; }
            }
            foreach (var s in stems) if (!HistoryIntegrity.Acknowledge(s)) failed++;
            m.RefreshHistoryStatus();
            m.UpdateAll();
            if (failed > 0)
                MessageBox.Show(m, I18n.T("{0} archivos del historial no se pudieron borrar y siguen en la carpeta de datos de GlucoWin. Cierra los programas que puedan estar usándolos y vuelve a intentarlo.", failed), "GlucoWin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        /// <summary>The history key cannot be used here: the user chooses to start again with a new one (A03). Nothing is
        /// deleted: the old key and the encrypted files are set aside as recovery copies, then GlucoWin restarts.</summary>
        void NewHistoryKey()
        {
            if (MessageBox.Show(m, I18n.T("¿Empezar con una clave de cifrado nueva?\n\nTus archivos de historial cifrados actuales no se borran: se apartan como copias de recuperación, por si recuperas la cuenta de Windows o el PC donde se crearon. El historial de este PC empezará de nuevo (las lecturas recientes se volverán a descargar). GlucoWin se reiniciará."),
                    "GlucoWin", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            try { HistoryCrypto.ResetKey(); }
            catch (Exception ex)
            {
                Log.E("Clave nueva: " + ex.Message);
                MessageBox.Show(m, I18n.T("No se pudo crear la clave nueva:") + " " + ex.Message, "GlucoWin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            Program.Restart = true;
            Program.RestartArgs = "/pagina:6";
            m.BeginInvoke(new Action(m.ExitApp));
        }

        /// <summary>A picture GlucoWin saved earlier that neither background uses any more is deleted.</summary>
        void DropImage(string old)
        {
            if (!string.IsNullOrEmpty(old) && old != S.UiBgImage && old != S.OvBgImage) Media.DeleteOwned(old, Media.ImageFolder);
        }

        public Page Appearance()
        {
            var p = new Page(I18n.T("Apariencia"), I18n.T("Temas, colores, letras, fondos y animaciones de la aplicación."));

            var t = p.Section(I18n.T("Tema"));
            var names = Theme.PresetNames.ToList();
            var items = names.Select(n => new UiItem(n, I18n.T(n))).ToList();
            if (!names.Contains(S.UiTheme)) items.Add(new UiItem(S.UiTheme ?? "Personalizado", I18n.T(S.UiTheme ?? "Personalizado")));
            t.Row(I18n.T("Tema"), I18n.T("Elige un tema y luego cambia lo que quieras."), Cmb(items.ToArray(), S.UiTheme, v =>
            {
                int i = names.IndexOf(v);
                if (i < 0) return;
                Theme.PickPreset(S, i);
                m.ApplyTheme();
            }));
            t.Full(ThemeStrip());

            var c = p.Section(I18n.T("Colores"));
            c.Row(I18n.T("Color de acento"), I18n.T("Botones, interruptores y selección."), Sw(S.UiAccent, v => Theme2(() => S.UiAccent = v)));
            c.Row(I18n.T("Fondo"), null, Sw(S.UiBg, v => Theme2(() => S.UiBg = v)));
            c.Row(I18n.T("Barra lateral"), null, Sw(S.UiSide, v => Theme2(() => S.UiSide = v)));
            c.Row(I18n.T("Tarjetas"), null, Sw(S.UiCard, v => Theme2(() => S.UiCard = v)));
            c.Row(I18n.T("Bordes"), null, Sw(S.UiBorder, v => Theme2(() => S.UiBorder = v)));
            c.Row(I18n.T("Campos y botones"), null, Sw(S.UiInput, v => Theme2(() => S.UiInput = v)));
            c.Row(I18n.T("Texto"), null, Sw(S.UiText, v => Theme2(() => S.UiText = v)));
            c.Row(I18n.T("Texto secundario"), null, Sw(S.UiDim, v => Theme2(() => S.UiDim = v)));
            var ca = Sl(30, 100, S.UiCardAlpha, " %", v => { S.UiCardAlpha = v; Theme.CardAlpha = Math.Max(30, v * 255 / 100); m.RepaintContent(); });
            ca.Released += delegate { S.Save(); };
            c.Row(I18n.T("Opacidad de las tarjetas"), I18n.T("Bájala para ver tu imagen de fondo a través de las tarjetas (efecto cristal)."), ca);

            var f = p.Section(I18n.T("Letra de la aplicación"));
            var fc = FontCombo(S.UiFont, v => { S.UiFont = v; m.ApplyTheme(); });
            f.Row(I18n.T("Tipo de letra"), I18n.T("Para toda la aplicación (los números del overlay se eligen en Overlay)."), fc);
            var fs = Sl(80, 130, S.UiFontScale, " %", v => S.UiFontScale = v);
            fs.Released += delegate { m.ApplyTheme(); };
            f.Row(I18n.T("Tamaño del texto"), I18n.T("Suelta el control para aplicar."), fs);

            var b = p.Section(I18n.T("Fondo de la aplicación"));
            var bl = new Label { AutoSize = true, ForeColor = Theme.Dim, BackColor = Color.Transparent, Margin = new Padding(0, Theme.S(9), Theme.S(10), 0), MaximumSize = new Size(Theme.S(220), 0),
                Text = string.IsNullOrEmpty(S.UiBgImage) ? I18n.T("Sin imagen") : Path.GetFileName(S.UiBgImage) };
            b.Row(I18n.T("Imagen de fondo"), I18n.T("JPG, PNG, BMP o GIF. Se copia a la carpeta de GlucoWin."), Flow(bl,
                new FlatBtn(I18n.T("Importar..."), true, "", delegate
                {
                    string path = ImportImage();
                    if (path == null) return;
                    string old = S.UiBgImage;
                    S.UiBgImage = path;
                    if (S.UiCardAlpha > 90) S.UiCardAlpha = 80;
                    m.ApplyTheme();
                    DropImage(old);
                }),
                new FlatBtn(I18n.T("Quitar"), false, delegate { string old = S.UiBgImage; S.UiBgImage = ""; m.ApplyTheme(); DropImage(old); })));
            int mi = Array.IndexOf(BgModes, S.UiBgMode);
            b.Row(I18n.T("Ajuste de la imagen"), null, Cmb(BgModes.Select((k, i) => new UiItem(k, BgModeNames[i])).ToArray(), mi < 0 ? "cover" : S.UiBgMode, v => { S.UiBgMode = v; m.ApplyTheme(); }));
            var dim = Sl(0, 95, S.UiBgDim, " %", v => { S.UiBgDim = v; Theme.BgDim = v; m.RepaintContent(); });
            dim.Released += delegate { S.Save(); };
            b.Row(I18n.T("Oscurecer la imagen"), I18n.T("Para que el texto se lea bien encima."), dim);

            var o = p.Section(I18n.T("Fondo del overlay"));
            var ol = new Label { AutoSize = true, ForeColor = Theme.Dim, BackColor = Color.Transparent, Margin = new Padding(0, Theme.S(9), Theme.S(10), 0), MaximumSize = new Size(Theme.S(220), 0),
                Text = string.IsNullOrEmpty(S.OvBgImage) ? I18n.T("Sin imagen") : Path.GetFileName(S.OvBgImage) };
            o.Row(I18n.T("Imagen dentro del overlay"), I18n.T("Su transparencia sigue a \"Opacidad del fondo\" del overlay."), Flow(ol,
                new FlatBtn(I18n.T("Importar..."), true, "", delegate
                {
                    string path = ImportImage();
                    if (path == null) return;
                    string old = S.OvBgImage;
                    S.OvBgImage = path;
                    if (S.OvBgOpacity < 40) S.OvBgOpacity = 70;
                    ol.Text = Path.GetFileName(path);
                    Changed();
                    DropImage(old);
                }),
                new FlatBtn(I18n.T("Quitar"), false, delegate { string old = S.OvBgImage; S.OvBgImage = ""; ol.Text = I18n.T("Sin imagen"); Changed(); DropImage(old); })));

            var a = p.Section(I18n.T("Animaciones"));
            a.Row(I18n.T("Animaciones"), I18n.T("Transiciones entre secciones, interruptores, botones y gráficos."), T(S.UiAnimations, v => { S.UiAnimations = v; Theme.Apply(S); S.Save(); }));
            a.Row(I18n.T("Velocidad"), null, Cmb(new[] { new UiItem("60", I18n.T("Lenta")), new UiItem("100", I18n.T("Normal")), new UiItem("170", I18n.T("Rápida")) },
                S.UiAnimSpeed <= 70 ? "60" : S.UiAnimSpeed >= 150 ? "170" : "100", v => { S.UiAnimSpeed = int.Parse(v); Theme.Apply(S); S.Save(); }));
            a.Row(I18n.T("Animar el valor de glucosa"), I18n.T("El número sube o baja hasta el valor nuevo."), T(S.UiValueAnim, v => { S.UiValueAnim = v; S.Save(); }));
            a.Row(I18n.T("Probar"), null, new FlatBtn(I18n.T("Ver animación"), false, "", delegate { m.Navigate(0); }) { Anchor = AnchorStyles.Right });

            var r = p.Section(I18n.T("Restablecer"));
            r.Row(I18n.T("Apariencia original"), I18n.T("Tema oscuro, letra Segoe UI, sin imagen de fondo."), new FlatBtn(I18n.T("Restablecer"), false, "", delegate
            {
                Theme.PickPreset(S, 0);
                S.UiFont = "Segoe UI"; S.UiFontScale = 100; S.UiCardAlpha = 100; S.UiBgImage = ""; S.UiBgDim = 55; S.UiBgMode = "cover";
                S.UiAnimations = true; S.UiAnimSpeed = 100;
                m.ApplyTheme();
            }) { Anchor = AnchorStyles.Right });
            return p;
        }

        /// <summary>Row of clickable theme previews.</summary>
        Control ThemeStrip()
        {
            var flow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, FlowDirection = FlowDirection.TopDown, BackColor = Color.Transparent };
            FlowLayoutPanel row = null;
            for (int i = 0; i < Theme.PresetNames.Length; i++)
            {
                int idx = i;
                var tmp = new AppSettings();
                Theme.LoadPreset(tmp, i);
                var prev = new ThemePreview(tmp, Theme.PresetNames[i], Theme.PresetNames[i] == S.UiTheme);
                prev.Click += delegate { Theme.PickPreset(S, idx); m.ApplyTheme(); };
                if (i % 5 == 0) { row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = Color.Transparent, Margin = Padding.Empty }; flow.Controls.Add(row); }
                row.Controls.Add(prev);
            }
            return flow;
        }

        // ------------------------------------------------------------------ alarms
        public Page Alarms()
        {
            var p = new Page(I18n.T("Alarmas"), I18n.T("Avisos con sonido, ventana emergente y parpadeo del overlay."));
            var g = p.Section(I18n.T("General"));
            g.Note(I18n.T("Las alarmas de GlucoWin son complementarias: pueden llegar tarde o no sonar (conexión, sonido, suspensión o configuración de Windows). Mantén activadas las alarmas de tu app o receptor oficial, también por la noche."));
            g.Row(I18n.T("Alarmas activadas"), null, T(S.AlarmsEnabled, v => { S.AlarmsEnabled = v; S.Save(); }));
            g.Row(I18n.T("Modo notificación (sin sonido)"), I18n.T("Ajuste general: cambia TODAS las alarmas a solo animación (el overlay parpadea y el número se mueve). Sin sonido ni ventanas."), T(S.AlarmSilent, v => { S.AlarmSilent = v; S.Save(); m.RebuildPages(); }));
            g.Row(I18n.T("Periodo inactivo"), I18n.T("Sin alarmas durante este horario."), T(S.InactiveEnabled, v => { S.InactiveEnabled = v; S.Save(); }));
            g.Row(I18n.T("Desde"), null, TimePick(S.InactiveStart, v => { S.InactiveStart = v; S.Save(); }));
            g.Row(I18n.T("Hasta"), null, TimePick(S.InactiveEnd, v => { S.InactiveEnd = v; S.Save(); }));
            g.Row(I18n.T("La alarma \"Muy baja\" suena siempre"), I18n.T("Ignora el periodo inactivo y posponer."), T(S.ForceVeryLow, v => { S.ForceVeryLow = v; S.Save(); }));
            if (S.AlarmSilent) g.Note("⚠ " + I18n.T("El modo notificación general está activado: todas las alarmas solo se ven, sin sonido. El tipo de aviso de cada alarma no se aplica hasta que lo desactives."));
            var modes = new[] { new UiItem("both", I18n.T("Sonido y animación")), new UiItem("sound", I18n.T("Solo sonido")), new UiItem("visual", I18n.T("Solo animación (sin sonido)")) };

            foreach (var type in new[] { AlarmTypes.VeryLow, AlarmTypes.Low, AlarmTypes.High, AlarmTypes.VeryHigh, AlarmTypes.Obsolete, AlarmTypes.Falling, AlarmTypes.Rising })
            {
                var a = S.Alarm(type);
                var c = p.Section(AlarmTypes.Name(type));
                c.Row(I18n.T("Activada"), null, T(a.Enabled, v => { a.Enabled = v; S.Save(); }));
                c.Row(I18n.T("Tipo de aviso"), S.AlarmSilent ? I18n.T("Ahora: solo animación (por el modo notificación general).") : null,
                    Cmb(modes, string.IsNullOrEmpty(a.Mode) ? "both" : a.Mode, v => { a.Mode = v; S.Save(); }));
                switch (type)
                {
                    case AlarmTypes.VeryLow:
                    case AlarmTypes.Low:
                        c.Row(I18n.T("Cuando la glucosa sea igual o menor que"), null, GlucoseNum(a.Threshold, 40, 150, v => { a.Threshold = v; Changed(); })); break;
                    case AlarmTypes.High:
                    case AlarmTypes.VeryHigh:
                        c.Row(I18n.T("Cuando la glucosa sea igual o mayor que"), null, GlucoseNum(a.Threshold, 120, 500, v => { a.Threshold = v; Changed(); })); break;
                    case AlarmTypes.Obsolete:
                        c.Row(I18n.T("Sin datos nuevos durante"), null, WithUnit(Num(5, 180, a.Threshold, 0, v => { a.Threshold = (int)v; S.Save(); }), "min")); break;
                    case AlarmTypes.Falling:
                        c.Row(I18n.T("Baja al menos (en 5 min)"), null, GlucoseNum(a.Threshold, 5, 60, v => { a.Threshold = v; S.Save(); }));
                        c.Row(I18n.T("Solo si la glucosa es menor o igual que"), null, GlucoseNum(a.Border, 40, 400, v => { a.Border = v; S.Save(); })); break;
                    case AlarmTypes.Rising:
                        c.Row(I18n.T("Sube al menos (en 5 min)"), null, GlucoseNum(a.Threshold, 5, 60, v => { a.Threshold = v; S.Save(); }));
                        c.Row(I18n.T("Solo si la glucosa es mayor o igual que"), null, GlucoseNum(a.Border, 40, 400, v => { a.Border = v; S.Save(); })); break;
                }
                c.Row(I18n.T("Repetir cada"), I18n.T("Mientras siga la condición."), WithUnit(Num(1, 240, a.RepeatMin, 0, v => { a.RepeatMin = (int)v; S.Save(); }), "min"));
                c.Row(I18n.T("Sonido"), null, SoundPicker(a));
                c.Row(I18n.T("Duración del sonido"), null, WithUnit(Num(3, 600, a.SoundSec, 0, v => { a.SoundSec = (int)v; S.Save(); }), "s"));
                c.Row(I18n.T("Ventana emergente"), null, T(a.Popup, v => { a.Popup = v; S.Save(); }));
                string tt = type;
                c.Row(I18n.T("Probar"), null, new FlatBtn(I18n.T("Probar alarma"), false, "", delegate { m.TestAlarm(tt); }) { Anchor = AnchorStyles.Right });
            }
            return p;
        }

        static Control TimePick(string val, Action<string> set)
        {
            TimeSpan ts;
            if (!TimeSpan.TryParse(val, out ts)) ts = TimeSpan.Zero;
            var p = new DateTimePicker { Format = DateTimePickerFormat.Custom, CustomFormat = "HH:mm", ShowUpDown = true, Width = Theme.S(90), Value = DateTime.Today.Add(ts),
                Font = Theme.Base, Anchor = AnchorStyles.Right };
            p.ValueChanged += delegate { set(p.Value.ToString("HH:mm")); };
            return p;
        }

        Control SoundPicker(AlarmConfig a)
        {
            var l = new Label { AutoSize = true, MaximumSize = new Size(Theme.S(200), 0), Margin = new Padding(0, Theme.S(9), Theme.S(10), 0), ForeColor = Theme.Dim, BackColor = Color.Transparent };
            Action upd = () => l.Text = string.IsNullOrEmpty(a.SoundFile) ? I18n.T("Tono predeterminado") : Path.GetFileName(a.SoundFile);
            upd();
            return Flow(l,
                new FlatBtn(I18n.T("Elegir..."), false, delegate
                {
                    using (var dlg = new OpenFileDialog { Filter = I18n.T("Audio (*.wav;*.mp3;*.wma)|*.wav;*.mp3;*.wma|Todos|*.*") })
                    {
                        if (dlg.ShowDialog(m) != DialogResult.OK) return;
                        string path;
                        // checked and copied into GlucoWin's folder, so the alarm never depends on a file that can change (GW-11)
                        try { path = Media.ImportSound(dlg.FileName); }
                        catch (Exception ex) { MessageBox.Show(m, I18n.T("No se pudo usar el sonido:") + " " + ex.Message, "GlucoWin"); return; }
                        string old = a.SoundFile;
                        a.SoundFile = path; upd(); S.Save();
                        DropSound(old);
                    }
                }),
                new FlatBtn(I18n.T("Predeterminado"), false, delegate { string old = a.SoundFile; a.SoundFile = ""; upd(); S.Save(); DropSound(old); }));
        }

        /// <summary>A sound GlucoWin saved earlier that no alarm uses any more is deleted.</summary>
        void DropSound(string old)
        {
            if (!string.IsNullOrEmpty(old) && !S.Alarms.Any(x => x.SoundFile == old)) Media.DeleteOwned(old, Media.SoundFolder);
        }

        // ------------------------------------------------------------------ general
        public Page General()
        {
            var p = new Page(I18n.T("General"), I18n.T("Inicio, bandeja del sistema, atajos y datos."));
            var lg = p.Section(I18n.T("Idioma"));
            var det = I18n.Languages.First(l => l[0] == I18n.Detect());
            var langs = new List<UiItem> { new UiItem("", I18n.T("Automático: idioma de Windows ({0})", det[1])) };
            foreach (var l in I18n.Languages.OrderBy(x => x[1], StringComparer.InvariantCultureIgnoreCase)) langs.Add(new UiItem(l[0], l[1]));
            lg.Row(I18n.T("Idioma de la aplicación"), I18n.T("GlucoWin se reiniciará para aplicar el cambio."), Cmb(langs.ToArray(), S.UiLanguage ?? "", v =>
            {
                if (v == (S.UiLanguage ?? "")) return;
                S.UiLanguage = v;
                S.Save();
                Program.Restart = true;
                Program.RestartArgs = "/pagina:6"; // reopen the window on General, even if it normally starts as overlay only
                m.BeginInvoke(new Action(m.ExitApp));
            }));
            var s = p.Section(I18n.T("Inicio"));
            s.Row(I18n.T("Iniciar al encender el PC"), I18n.T("GlucoWin arranca con Windows y muestra el overlay."), T(S.StartWithWindows, v => { S.StartWithWindows = v; Autostart.Set(v); S.Save(); }));
            s.Row(I18n.T("Abrir solo el overlay al iniciar"), I18n.T("Al abrirlo tú, sin la ventana principal (al encender el PC siempre arranca minimizado)."), T(S.StartMinimized, v => { S.StartMinimized = v; S.Save(); }));
            if (Installer.RunningInstalled)
                s.Note(I18n.T("GlucoWin está instalado en este PC. Para desinstalarlo: Configuración de Windows > Aplicaciones > Aplicaciones instaladas > GlucoWin."));
            else
                s.Row(I18n.T("Instalar en este PC"), I18n.T("Copia GlucoWin a tu carpeta de programas, crea accesos directos y lo añade a las aplicaciones instaladas de Windows."),
                    new FlatBtn(I18n.T("Instalar"), true, delegate
                    {
                        try { Program.RestartPath = Installer.Install(S); m.BeginInvoke(new Action(m.ExitApp)); }
                        catch (Exception ex) { Log.E("Install: " + ex); MessageBox.Show(m, I18n.T("No se pudo instalar: ") + ex.Message, "GlucoWin"); }
                    }) { Anchor = AnchorStyles.Right });

            if (Installer.RunningInstalled)
            {
                var up = p.Section(I18n.T("Actualizaciones"));
                up.Row(I18n.T("Buscar actualizaciones una vez al día"), I18n.T("Al abrir GlucoWin por primera vez cada día, comprueba en GitHub si hay una versión nueva y te pregunta antes de instalarla."), T(S.AutoUpdateCheck, v => { S.AutoUpdateCheck = v; S.Save(); }));
                up.Row(I18n.T("Buscar actualizaciones ahora"), I18n.T("Versión actual: {0}", Program.Version),
                    new FlatBtn(I18n.T("Comprobar"), false, delegate { Updater.Check(m, true); }) { Anchor = AnchorStyles.Right });
            }

            var pb = p.Section(I18n.T("Enviar al móvil (PhoneBox)"));
            pb.Row(I18n.T("Enviar la glucosa y las alarmas a PhoneBox"),
                I18n.T("Muestra la glucosa en un teléfono Android conectado al PC. Necesita PhoneBox abierto en este PC; si no lo está, no pasa nada."),
                T(S.PhoneBoxEnabled, v =>
                {
                    S.PhoneBoxEnabled = v;
                    S.Save();
                    if (v) PhoneBox.PushReading(S, m.Engine.Store.Current, "glucosa", S.MultiEnabled && S.MainName != "" ? S.MainName : null);
                }));

            var t = p.Section(I18n.T("Barra de notificaciones"));
            t.Row(I18n.T("El icono muestra el valor de glucosa"), I18n.T("Clic en el icono: modo ajuste. Clic derecho: menú rápido."), T(S.TrayValueIcon, v => { S.TrayValueIcon = v; Changed(); }));

            var h = p.Section(I18n.T("Atajos de teclado globales"));
            h.Row(I18n.T("Activar atajos"), null, T(S.Hotkeys, v => { S.Hotkeys = v; S.Save(); m.ReRegisterHotkeys(); }));
            h.Note(I18n.T("Ctrl+Alt+G mostrar u ocultar el overlay  ·  Ctrl+Alt+T ignorar clics  ·  Ctrl+Alt+L bloquear posición  ·  Ctrl+Alt+R reloj"));

            var d = p.Section(I18n.T("Datos"));
            d.Row(I18n.T("Copia de la configuración"), I18n.T("Las contraseñas se guardan cifradas con tu usuario de Windows y no sirven en otro PC."),
                Flow(new FlatBtn(I18n.T("Exportar..."), false, delegate { Export(); }), new FlatBtn(I18n.T("Importar..."), false, delegate { Import(); })));
            d.Row(I18n.T("Carpeta de datos y registros"), I18n.T("El registro (log.txt) ayuda a resolver problemas. Las versiones antiguas podían guardar nombres o mensajes de los servidores: puedes borrarlo cuando quieras."),
                Flow(new FlatBtn(I18n.T("Abrir carpeta"), false, "\uE838", delegate { Process.Start(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), "\"" + Paths.Dir.TrimEnd('\\') + "\"") /* full path (F10) */; }),
                    new FlatBtn(I18n.T("Borrar registros"), false, "\uE74D", delegate
                    {
                        if (MessageBox.Show(m, I18n.T("¿Borrar el registro de GlucoWin (log.txt y log.txt.old)? Tu configuración y tu historial no se tocan."), "GlucoWin", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                        try { Log.DeleteAll(); MessageBox.Show(m, I18n.T("Registro borrado."), "GlucoWin"); }
                        catch (Exception ex) { MessageBox.Show(m, I18n.T("No se pudo borrar el registro: ") + ex.Message, "GlucoWin"); }
                    })));
            // How long to keep the history: number + days/months/years, or unlimited (minimum 8 days for the 7-day chart and statistics)
            var units = new[] { new UiItem("d", I18n.T("Días")), new UiItem("m", I18n.T("Meses")), new UiItem("y", I18n.T("Años")), new UiItem("all", I18n.T("Ilimitado")) };
            NumericUpDown keepN = null;
            DarkCombo keepU = null;
            bool keepBusy = false;
            Action keepApply = () =>
            {
                if (keepBusy) return;
                keepBusy = true;
                try
                {
                    string unit = ((UiItem)keepU.SelectedItem).Key;
                    keepN.Minimum = unit == "d" ? 8 : 1;
                    keepN.Visible = unit != "all";
                    if (!m.SetHistoryKeep((int)keepN.Value, unit))
                    {
                        // the user kept the current history: put the controls back
                        keepU.SelectedItem = units.First(u => u.Key == S.HistoryUnit);
                        keepN.Minimum = S.HistoryUnit == "d" ? 8 : 1;
                        keepN.Value = Math.Max(keepN.Minimum, S.HistoryKeep);
                        keepN.Visible = S.HistoryUnit != "all";
                    }
                }
                finally { keepBusy = false; }
            };
            keepN = Num(S.HistoryUnit == "d" ? 8 : 1, 999, Math.Max(S.HistoryUnit == "d" ? 8 : 1, S.HistoryKeep), 0, v => keepApply());
            keepN.Visible = S.HistoryUnit != "all";
            keepU = Cmb(units, S.HistoryUnit, k => keepApply());
            keepU.Width = Theme.S(140);
            d.Row(I18n.T("Guardar el historial"), I18n.T("Las lecturas más antiguas se borran de este PC. Mínimo 8 días."), Flow(keepN, keepU));

            d.Row(I18n.T("Ocultar al compartir pantalla"), I18n.T("Windows intenta que GlucoWin no aparezca en Teams, Zoom, Discord, grabaciones ni capturas de pantalla, para que nadie vea tu glucosa sin querer. Algunos programas de captura pueden mostrarlo igualmente. Desactívalo si quieres mostrarla, por ejemplo en un directo.")
                + (ScreenCapture.Failed ? " " + I18n.T("Windows no lo admite en este PC.") : ""),
                T(S.HideFromCapture, v => { S.HideFromCapture = v; S.Save(); ScreenCapture.Hide = v; ScreenCapture.ApplyAll(); }));

            d.Row(I18n.T("Cifrar el historial en este PC"), I18n.T("Tus lecturas se guardan cifradas con tu cuenta de Windows y solo se pueden leer en este PC. Para pasarlas a otro ordenador, usa la copia de seguridad del historial."),
                T(S.EncryptHistory, v =>
                {
                    S.EncryptHistory = v;
                    S.Save();
                    DataStore.Encrypt = v;
                    int failed = 0;
                    Cursor.Current = Cursors.WaitCursor;
                    foreach (var st in m.HistoryStores()) if (!st.Item3.Convert()) failed++;
                    Cursor.Current = Cursors.Default;
                    if (failed > 0)
                        MessageBox.Show(m, I18n.T("No se pudo cambiar el historial de {0} personas. Se reintentará al abrir GlucoWin; tus lecturas se conservan.", failed), "GlucoWin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    m.RefreshHistoryStatus();
                }));
            // what is really happening, not just what the switch asks for (R-01)
            var hs = new Label { AutoSize = true, MaximumSize = new Size(Theme.S(420), 0), Font = Theme.Small, BackColor = Color.Transparent };
            m.HistoryStatusLabel = hs;
            m.RefreshHistoryStatus();
            d.Row(I18n.T("Estado del historial"), null, hs);
            d.Row(I18n.T("Copias de recuperación"), I18n.T("Cuando parte de un historial está dañada o no se puede leer, GlucoWin guarda una copia del archivo tal como estaba y no la borra hasta que tú lo decides."),
                new FlatBtn(I18n.T("Revisar..."), false, delegate { RecoveryCopies(); }) { Anchor = AnchorStyles.Right });
            if (HistoryCrypto.Problem == "key")
                d.Row(I18n.T("Clave de cifrado"), I18n.T("La clave de tu historial no se puede usar en esta cuenta de Windows (por ejemplo, tras restablecer la contraseña de Windows o copiar la carpeta de otro PC)."),
                    new FlatBtn(I18n.T("Empezar con una clave nueva..."), false, delegate { NewHistoryKey(); }) { Anchor = AnchorStyles.Right });
            d.Row(I18n.T("Copia de seguridad del historial"), I18n.T("Guarda todas las lecturas de todas las personas en un archivo CSV. Restaurar añade las lecturas que falten; no borra ni cambia las que ya hay."),
                Flow(new FlatBtn(I18n.T("Guardar copia..."), false, "\uE74E", delegate { BackupHistory(); }),
                    new FlatBtn(I18n.T("Restaurar..."), false, "\uE777", delegate { RestoreHistory(); })));

            d.Row(I18n.T("Historial de glucosa"), null, new FlatBtn(I18n.T("Borrar historial"), false, delegate { m.DeleteAllHistory(); }) { Anchor = AnchorStyles.Right });

            var a = p.Section(I18n.T("Acerca de"));
            a.Note(I18n.T("GlucoWin {0} — versión para Windows inspirada en GlucoDataHandler (pachi81).", Program.Version) + "\n"
                + I18n.T("Versión derivada (fork) de {0}, mantenida por {1}.", "Jaam196/GlucoPC", "Marhgil Macuha (" + DonateEmail + ")") + "\n"
                + I18n.T("Solo es una pantalla informativa complementaria. No sirve para diagnosticar, decidir tratamientos, monitorizar la glucosa como sistema principal ni dar alertas de emergencia."));
            // Donations: the title with the button under it, opening the maintainer's PayPal.Me page (no amount filled in)
            var donate = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, BackColor = Color.Transparent };
            donate.Controls.Add(new Label { Text = I18n.T("Apoyar GlucoWin"), AutoSize = true, ForeColor = Theme.Fg, Font = Theme.Base, Margin = new Padding(0, 0, 0, Theme.S(8)), BackColor = Color.Transparent });
            donate.Controls.Add(new FlatBtn(I18n.T("Donar con PayPal"), true, "\uEB51", delegate
            {
                try { Process.Start(DonateUrl); }
                catch (Exception ex) { Log.E("Abrir PayPal: " + ex.Message); }
            }) { Margin = new Padding(0) });
            a.Full(donate);
            AboutAnchor = a;

            if (Beta.PublicBeta)
            {
                // About > Public Beta: readable offline, by keyboard and screen reader (LEG-10)
                var b = p.Section(Beta.Label);
                b.Note(Beta.Notice + "\n\n" + "GlucoWin " + Beta.VersionLabel(Program.Version) + "\n"
                    + I18n.T("Límites conocidos: los servicios de glucosa pueden cambiar o bloquear su conexión sin aviso; las lecturas dependen de tu conexión, de tu PC y de esos servicios; las alarmas dependen del sonido y de la configuración de Windows. Los informes son estimaciones, no resultados de laboratorio.") + "\n"
                    + I18n.T("La ayuda se da en la medida de lo posible, en el tiempo libre del mantenedor, sin plazos de respuesta ni servicio de emergencias.") + "\n"
                    + I18n.T("Al informar de un problema, no incluyas contraseñas, datos personales, lecturas de glucosa ni capturas con información de salud."));
                var bb = new FlowLayoutPanel { AutoSize = true, WrapContents = true, BackColor = Color.Transparent };
                bb.Controls.Add(new FlatBtn(I18n.T("Problemas conocidos"), false, "\uE946", delegate { Open(Beta.KnownIssuesUrl); }));
                bb.Controls.Add(new FlatBtn(I18n.T("Enviar comentarios"), false, "\uED15", delegate { Open(Beta.FeedbackUrl); }));
                b.Full(bb);
                BetaAnchor = b;
            }

            // About > Terms and privacy (LEG-04, LEG-06): the built-in documents work offline
            var legal = p.Section(I18n.T("Términos y privacidad"));
            var acc = TermsRecord.For(Legal.Terms);
            DateTime when;
            string accepted = acc != null && DateTime.TryParse(acc.AcceptedAtUtc, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out when)
                ? I18n.T("Aceptaste la versión {0} de los Términos ({1}) el {2}.", acc.AgreementVersion, Legal.Terms.LanguageName, when.ToLocalTime().ToString("f"))
                : I18n.T("No hay una aceptación registrada de estos Términos en este PC.");
            legal.Note(accepted + "\n" + I18n.T("El registro de tu aceptación se guarda solo en este PC, en la carpeta de datos de GlucoWin. No se envía a nadie, no forma parte de las copias ni de la configuración exportada, y no identifica quién aceptó."));
            var lb = new FlowLayoutPanel { AutoSize = true, WrapContents = true, BackColor = Color.Transparent };
            lb.Controls.Add(new FlatBtn(I18n.T("Ver los Términos"), false, "\uE8A5", delegate { LegalViewer.Open(m, Legal.Terms); }));
            lb.Controls.Add(new FlatBtn(I18n.T("Ver la Política de privacidad"), false, "\uE72E", delegate { LegalViewer.Open(m, Legal.Privacy); }));
            if (acc != null)
                lb.Controls.Add(new FlatBtn(I18n.T("Guardar el comprobante de aceptación..."), false, "\uE74E", delegate { SaveReceipt(); }));
            lb.Controls.Add(new FlatBtn(I18n.T("Informar de un problema de seguridad"), false, "\uE72E", delegate { Open("https://github.com/marhgilbm/GlucoWin/security/advisories/new"); }));
            legal.Full(lb);
            if (acc != null)
            {
                var del = new FlatBtn(I18n.T("Borrar el registro de aceptación..."), false, "\uE74D", delegate { DeleteAcceptance(); });
                legal.Row(I18n.T("Registro de aceptación"), I18n.T("Al borrarlo, GlucoWin te pedirá aceptar los Términos la próxima vez que se inicie. Tu historial y tu configuración no cambian."), del);
            }
            return p;
        }

        /// <summary>Where About and Public Beta start on the General page (to scroll there from the badge and tray menu).</summary>
        internal Control AboutAnchor, BetaAnchor;

        static void Open(string url)
        {
            try { Process.Start(url); } catch (Exception ex) { Log.E("Open link: " + ex.GetType().Name); }
        }

        /// <summary>Saves the acceptance receipt where the user chooses: evidence fields only, no health data.</summary>
        void SaveReceipt()
        {
            var a = TermsRecord.For(Legal.Terms);
            if (a == null) return;
            using (var dlg = new SaveFileDialog { Filter = I18n.T("Texto") + " (*.txt)|*.txt", FileName = "GlucoWin-terms-receipt.txt" })
            {
                if (dlg.ShowDialog(m) != DialogResult.OK) return;
                try { SafeExport.WriteText(dlg.FileName, TermsRecord.Receipt(a)); }
                catch (ExportRefusedException ex) { MessageBox.Show(m, ex.UserMessage, "GlucoWin", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
                catch (Exception ex) { MessageBox.Show(m, I18n.T("No se pudo guardar: ") + ex.Message, "GlucoWin", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            }
        }

        void DeleteAcceptance()
        {
            if (MessageBox.Show(m, I18n.T("¿Borrar el registro de tu aceptación de los Términos en este PC?\n\nGlucoWin seguirá funcionando ahora, y te pedirá aceptar los Términos la próxima vez que se inicie. Tu historial y tu configuración no cambian."),
                "GlucoWin", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            try { TermsRecord.Delete(); }
            catch (Exception ex) { MessageBox.Show(m, I18n.T("No se pudo borrar: ") + ex.Message, "GlucoWin", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }

        /// <summary>Saves every person's whole history in one CSV (exact times in UTC), for moving to another PC.</summary>
        void BackupHistory()
        {
            // people not followed right now are only read: a backup never converts, rewrites or moves a history file (GW-10)
            var stores = m.HistoryStores(true);
            // a store whose file could not be read, or had damaged blocks, does not hold all of the history: say so (GW-02),
            // also when that was found at an earlier start and not reviewed yet (GW-08)
            int unread = stores.Count(x => x.Item3.FilesUnread), damaged = stores.Sum(x => x.Item3.DamagedAtLoad), malformed = stores.Sum(x => x.Item3.MalformedAtLoad);
            int gaps = stores.Sum(x => HistoryIntegrity.Open(x.Item3.StatusName).Count);
            if (stores.Sum(x => x.Item3.CountBefore(long.MaxValue)) == 0)
            {
                // an empty file is not a backup (GW-08)
                MessageBox.Show(m, I18n.T("No hay lecturas guardadas en este PC: no se ha creado ninguna copia."), "GlucoWin", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            bool partial = unread > 0 || damaged > 0 || malformed > 0 || gaps > 0;
            if (partial)
            {
                var r = new HistoryReader.Result { Unreadable = unread, DamagedLines = damaged, MalformedRows = malformed, KnownGaps = gaps };
                if (MessageBox.Show(m, I18n.T("Parte del historial no se pudo leer en este PC: {0}. La copia estará INCOMPLETA. Los archivos del historial no se modificarán.\n\n¿Guardar una copia parcial de todos modos?", HistoryExport.Missing(r)),
                    "GlucoWin", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            }
            using (var dlg = new SaveFileDialog { Filter = I18n.T("Historial") + " (*.csv)|*.csv", Title = I18n.T("Guardar una copia SIN CIFRAR del historial"),
                FileName = "GlucoWin-backup-" + DateTime.Now.ToString("yyyy-MM-dd") + (partial ? "-partial" : "") + ".csv" })
            {
                if (dlg.ShowDialog(m) != DialogResult.OK) return;
                try
                {
                    var sets = stores.Select(x => Tuple.Create(x.Item1, x.Item2, x.Item3.Range(0, long.MaxValue))).ToList();
                    int n = sets.Sum(x => x.Item3.Count);
                    SafeExport.WriteText(dlg.FileName, HistoryBackup.Build(sets));
                    Log.I("Copia del historial guardada: " + n + " lecturas" + (partial ? ", parcial" : ""));
                    MessageBox.Show(m, (partial ? I18n.T("Copia PARCIAL guardada: {0} lecturas. Faltan las partes del historial que no se pudieron leer.", n)
                        : I18n.T("Copia guardada: {0} lecturas.", n)) + "\n\n"
                        + I18n.T("El archivo no está cifrado: guárdalo en un lugar seguro."), "GlucoWin", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                catch (ExportRefusedException ex) { MessageBox.Show(m, ex.UserMessage, "GlucoWin", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
                catch (Exception ex) { MessageBox.Show(m, I18n.T("No se pudo guardar la copia: ") + ex.Message, "GlucoWin", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            }
        }

        /// <summary>Adds the readings of a backup (or of a GlucoWin CSV export) to the history. Never changes or deletes readings.</summary>
        void RestoreHistory()
        {
            using (var dlg = new OpenFileDialog { Filter = I18n.T("Historial") + " (*.csv)|*.csv" })
            {
                if (dlg.ShowDialog(m) != DialogResult.OK) return;
                try
                {
                    if (new FileInfo(dlg.FileName).Length > HistoryBackup.MaxBytes) throw new Exception(I18n.T("el archivo es demasiado grande"));
                    HistoryBackup.Parsed p;
                    try { using (var rd = new StreamReader(dlg.FileName, System.Text.Encoding.UTF8, true)) p = HistoryBackup.Parse(rd); }
                    catch (FormatException) { throw new Exception(I18n.T("no es una copia ni una exportación de GlucoWin")); }
                    var stores = m.HistoryStores();
                    string mainLabel = I18n.T("Persona principal");
                    if (p.Rows.Count == 0) throw new Exception(I18n.T("el archivo no tiene lecturas válidas ({0} filas no válidas)", p.Invalid));
                    // nothing is written until the user has seen and confirmed where every person's readings go (R-05)
                    var plan = HistoryBackup.Plan(p, stores.Select(x => Tuple.Create(x.Item1, x.Item2)).ToList(), mainLabel);
                    if (!PreviewRestore(m, plan, RestoreTargets(stores, mainLabel))) { Log.I("Restauración del historial cancelada"); return; }
                    int skipped, old, added = 0, notSaved = 0, mapped = 0;
                    var groups = HistoryBackup.Assign(p, plan, DataStore.Cutoff(Gl.Now()), out skipped, out old);
                    foreach (var g in groups)
                    {
                        var st = stores[g.Key].Item3;
                        int a = st.Merge(g.Value);
                        mapped += g.Value.Count;
                        // only readings that really reached the disk count as restored
                        if (st.Saved) added += a; else notSaved += a;
                    }
                    int already = mapped - added - notSaved;
                    Log.I("Historial restaurado: " + added + " nuevas, " + already + " ya estaban, " + notSaved + " sin guardar, "
                        + skipped + " no restauradas, " + (p.Invalid + old) + " omitidas");
                    m.UpdateAll();
                    m.RefreshHistoryStatus();
                    string msg = I18n.T("Lecturas restauradas: {0}. Ya estaban: {1}.", added, already);
                    if (notSaved > 0) msg += "\n" + I18n.T("Lecturas que no se pudieron guardar en el disco: {0}. Mira General > Datos > Estado del historial y vuelve a restaurar cuando se solucione.", notSaved);
                    if (skipped > 0) msg += "\n" + I18n.T("Lecturas de personas que elegiste no restaurar: {0}.", skipped);
                    if (p.Invalid > 0) msg += "\n" + I18n.T("Filas no válidas omitidas: {0}.", p.Invalid);
                    if (old > 0) msg += "\n" + I18n.T("Lecturas más antiguas que el tiempo que guardas el historial: {0}.", old);
                    MessageBox.Show(m, msg, "GlucoWin", MessageBoxButtons.OK, notSaved > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
                }
                catch (Exception ex) { MessageBox.Show(m, I18n.T("No se pudo restaurar: ") + ex.Message, "GlucoWin", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            }
        }

        /// <summary>How this PC's histories are named in the restore preview (same order as HistoryStores); people with
        /// the same name are numbered so they can be told apart.</summary>
        internal static List<string> RestoreTargets(List<Tuple<string, string, DataStore>> stores, string mainLabel)
        {
            var l = new List<string>();
            var seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < stores.Count; i++)
            {
                string n = (stores[i].Item2 ?? "").Trim();
                string label = i == 0 ? (n != "" ? n + " (" + mainLabel + ")" : mainLabel) : (n != "" ? n : I18n.T("(sin nombre)"));
                int c;
                seen[label] = c = (seen.TryGetValue(label, out c) ? c : 0) + 1;
                l.Add(c > 1 ? label + " (" + c + ")" : label);
            }
            return l;
        }

        /// <summary>Before anything is written: each person in the file, how many readings, and which history they go to.
        /// People that could not be matched for certain must be chosen or left out; Cancel changes nothing.</summary>
        internal static bool PreviewRestore(IWin32Window owner, List<HistoryBackup.Source> plan, List<string> targets)
        {
            using (var f = new Form { Text = I18n.T("Restaurar historial"), FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false,
                ShowInTaskbar = false, StartPosition = FormStartPosition.CenterParent, AutoScaleMode = AutoScaleMode.Font, Font = SystemFonts.MessageBoxFont,
                AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(12) })
            {
                var outer = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Fill };
                outer.Controls.Add(new Label { AutoSize = true, MaximumSize = new Size(560, 0), Margin = new Padding(0, 0, 0, 10),
                    Text = I18n.T("Elige a quién pertenecen las lecturas de este archivo. No se cambia nada hasta que pulses Restaurar.") });
                var grid = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = new Padding(0) };
                grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 310));
                grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 250));
                var combos = new List<ComboBox>();
                var ok = new Button { Text = I18n.T("Restaurar"), AutoSize = true, DialogResult = DialogResult.OK };
                Action check = () => ok.Enabled = combos.All(c => !(c.SelectedItem is ChooseItem));
                foreach (var s in plan)
                {
                    string who = s.Name == null ? I18n.T("Todas las lecturas del archivo") : (s.Name.Trim() != "" ? s.Name.Trim() : I18n.T("(sin nombre)"));
                    string text = who + "\n" + I18n.T("{0} lecturas", s.Count);
                    if (s.NameDiffers) text += "\n" + I18n.T("Mismo ID de persona, pero en este PC se llama \"{0}\".", targets[s.Dest]);
                    grid.Controls.Add(new Label { AutoSize = true, MaximumSize = new Size(296, 0), Text = text, Margin = new Padding(0, 4, 12, 10),
                        ForeColor = s.NameDiffers ? Color.FromArgb(0xB0, 0x5A, 0x00) : SystemColors.ControlText });
                    var cb = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 240, Margin = new Padding(0, 4, 0, 10), Tag = s };
                    if (s.Dest == HistoryBackup.Choose) cb.Items.Add(new ChooseItem());
                    cb.Items.Add(I18n.T("No restaurar"));
                    foreach (var t in targets) cb.Items.Add(t);
                    cb.SelectedIndex = s.Dest == HistoryBackup.Choose ? 0 : s.Dest + 1 + (cb.Items[0] is ChooseItem ? 1 : 0);
                    cb.SelectedIndexChanged += delegate { check(); };
                    combos.Add(cb);
                    grid.Controls.Add(cb);
                }
                // a long list scrolls instead of growing past the screen
                var scroll = new Panel { AutoScroll = true, Margin = new Padding(0) };
                scroll.Controls.Add(grid);
                Action fit = () =>
                {
                    var pref = grid.GetPreferredSize(Size.Empty);
                    scroll.Size = new Size(pref.Width + SystemInformation.VerticalScrollBarWidth + 4, Math.Min(pref.Height + 2, Theme.S(380)));
                };
                fit();
                f.Load += delegate { fit(); }; // again once fonts are scaled for the screen
                outer.Controls.Add(scroll);
                var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 8, 0, 0) };
                var cancel = new Button { Text = I18n.T("Cancelar"), AutoSize = true, DialogResult = DialogResult.Cancel };
                buttons.Controls.Add(cancel);
                buttons.Controls.Add(ok);
                outer.Controls.Add(buttons);
                f.Controls.Add(outer);
                f.AcceptButton = ok;
                f.CancelButton = cancel;
                check();
                if (f.ShowDialog(owner) != DialogResult.OK) return false;
                foreach (var cb in combos)
                {
                    var s = (HistoryBackup.Source)cb.Tag;
                    int i = cb.SelectedIndex - (cb.Items[0] is ChooseItem ? 1 : 0); // 0 = not restored, 1.. = histories
                    s.Dest = i <= 0 ? HistoryBackup.Skip : i - 1;
                }
                return plan.All(s => s.Dest != HistoryBackup.Choose);
            }
        }

        /// <summary>The "choose" placeholder in the restore preview; Restore stays disabled while one is selected.</summary>
        sealed class ChooseItem { public override string ToString() { return I18n.T("— Elige —"); } }

        void Export()
        {
            using (var dlg = new SaveFileDialog { Filter = I18n.T("Configuración GlucoWin") + " (*.json)|*.json", FileName = "GlucoWin-config.json" })
                if (dlg.ShowDialog(m) == DialogResult.OK)
                {
                    try
                    {
                        S.Save();
                        // never sign-in details, sessions or patient IDs in a file meant to be kept or shared (E06)
                        SafeExport.Write(dlg.FileName, new System.Text.UTF8Encoding(false).GetBytes(SettingsTransfer.ForExport(S)));
                        MessageBox.Show(m, I18n.T("Configuración guardada. Por seguridad, la copia no incluye usuarios, contraseñas ni pacientes: tendrás que escribirlos otra vez después de importarla."), "GlucoWin", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                    catch (ExportRefusedException ex) { MessageBox.Show(m, ex.UserMessage, "GlucoWin", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
                    catch (Exception ex) { MessageBox.Show(m, I18n.T("No se pudo guardar: ") + ex.Message, "GlucoWin", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
                }
        }

        void Import()
        {
            using (var dlg = new OpenFileDialog { Filter = I18n.T("Configuración GlucoWin") + " (*.json)|*.json" })
                if (dlg.ShowDialog(m) == DialogResult.OK)
                {
                    try
                    {
                        // an imported file is untrusted: check its size and every value that becomes a server or file name
                        if (new FileInfo(dlg.FileName).Length > 5L * 1024 * 1024) throw new Exception(I18n.T("archivo demasiado grande"));
                        // read once: exactly the text that is checked here is what gets saved (R-07)
                        string text = File.ReadAllText(dlg.FileName);
                        var plan = SettingsTransfer.Prepare(text, S, f => DataStore.HistoryExists(f));
                        string msg = "";
                        if (plan.Sensitive.Count > 0)
                            msg += I18n.T("Esta configuración hace GlucoWin menos privado:") + "\n• " + string.Join("\n• ", plan.Sensitive) + "\n\n";
                        if (plan.Dropped.Count > 0)
                            msg += I18n.T("Por seguridad, esto no se importa (puedes volver a elegirlo después):") + "\n• " + string.Join("\n• ", plan.Dropped.Distinct()) + "\n\n";
                        if (plan.NewIds > 0)
                            msg += I18n.T("{0} personas empiezan un historial nuevo, porque en este PC ya hay un historial con su identificador.", plan.NewIds) + "\n\n";
                        if (msg != "" && MessageBox.Show(m, msg + I18n.T("¿Importar la configuración?"), "GlucoWin", MessageBoxButtons.YesNo,
                                plan.Sensitive.Count > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                            return;
                        // exactly the checked and corrected settings are saved, not the file's own text (B15), in one atomic
                        // swap, never through a link; the current settings are kept as settings.json.bak, so a bad import can
                        // be undone by hand. A failure leaves the current settings exactly as they were.
                        Paths.WriteAtomic(AppSettings.FilePath, new System.Text.UTF8Encoding(false).GetBytes(Json.Ser(plan.Settings)), AppSettings.FilePath + ".bak");
                        MessageBox.Show(m, I18n.T("Configuración importada. GlucoWin se reiniciará."), "GlucoWin");
                        Program.Restart = true;
                        Program.RestartArgs = "/pagina:6"; // reopen the window on General, even if it normally starts as overlay only
                        m.ExitApp();
                    }
                    catch (Exception ex) { MessageBox.Show(m, I18n.T("Archivo no válido: ") + ex.Message, "GlucoWin"); }
                }
        }
    }
}
