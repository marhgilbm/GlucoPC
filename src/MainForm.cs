using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace GlucoPC
{
    class DBPanel : Panel
    {
        public DBPanel() { DoubleBuffered = true; ResizeRedraw = true; }
    }

    /// <summary>Single application window: sidebar navigation + dashboard + all settings pages.</summary>
    partial class MainForm : Form
    {
        readonly AppSettings liveS;
        /// <summary>The settings. While a PDF report is being built (GW-CALC-18), on the thread building it, the report's own copy,
        /// so a setting changed meanwhile reaches no page of it; everywhere else, always the live settings.</summary>
        public AppSettings S { get { var r = rsnap; return r != null && rsnapThread == System.Threading.Thread.CurrentThread.ManagedThreadId ? r.Settings : liveS; } }
        public Engine Engine { get; private set; }
        public readonly AlarmManager Alarms;
        public static bool OpenAdjust;

        // kept for QuickPanel / AlarmForm
        public static Color Bg { get { return Theme.Bg; } }
        public static Color Panel2 { get { return Theme.Input; } }
        public static Color Fg { get { return Theme.Fg; } }
        public static Color Dim { get { return Theme.Dim; } }

        OverlayForm overlay;
        NotifyIcon tray;
        System.Windows.Forms.Timer tick;
        AlarmForm alarmForm;
        QuickPanel quick;
        bool allowShow, exiting, started, balloonShown;
        readonly ShowGate showGate = new ShowGate(); // another copy asked to show this window (kept until the window exists)
        long visibleSince; volatile bool drawnSinceVisible = true; // the main window was drawn since it last appeared (CheckDrawn)
        IntPtr trayIconHandle = IntPtr.Zero;
        int tickCount;
        string lastTrayKey = "";

        readonly Panel side, content;
        readonly DBPanel sideStatus;
        readonly DBPanel logo;
        readonly IconBtn sideToggle;
        readonly FlatBtn adjBtn, adjMini;
        readonly ToolTip sideTip = new ToolTip();
        static int SideWide { get { return Theme.S(236); } }
        static int SideNarrow { get { return Theme.S(68); } }
        readonly List<NavButton> navs = new List<NavButton>();
        readonly Control[] pages = new Control[8];
        int current = -1;
        readonly Pages pg;

        // dashboard
        DBPanel hero, chartCard, statsCard, dayCard;
        static readonly int[] RangeHours = { 3, 6, 12, 24, 72, 168 };
        /// <summary>Longer History ranges (hours) for the "More" list; -1 = everything stored.</summary>
        static readonly int[] LongRangeHours = { 336, 720, 2160, 4380, 8760, -1 };

        static string RangeName(int h)
        {
            switch (h)
            {
                case 72: return I18n.T("3 días");
                case 168: return I18n.T("7 días");
                case 336: return I18n.T("14 días");
                case 720: return I18n.T("30 días");
                case 2160: return I18n.T("90 días");
                case 4380: return I18n.T("6 meses");
                case 8760: return I18n.T("1 año");
                case -1: return I18n.T("Todo");
                default: return h + " h";
            }
        }

        /// <summary>Short range tag for file names, e.g. 6h, 14d, 6m, 1y, all.</summary>
        static string RangeTag(int h)
        {
            return h == -1 ? "all" : h <= 24 ? h + "h" : h == 4380 ? "6m" : h == 8760 ? "1y" : (h / 24) + "d";
        }

        /// <summary>The longer ranges that fit in the history kept (plus "All" when there is any); none with the 8-day default.</summary>
        int[] LongRanges()
        {
            double max = S.HistoryHoursMax() + 24;
            var l = LongRangeHours.Where(h => h > 0 && h <= max).ToList();
            if (l.Count > 0) l.Add(-1);
            return l.ToArray();
        }

        /// <summary>Start of the History chart: the selected range back from now, or the oldest reading for "All".</summary>
        long ChartFrom(long now)
        {
            if (S.ChartHours > 0) return now - S.ChartHours * 3600000L;
            long first = ViewStore.FirstTime;
            return first > 0 ? Math.Min(first, now - 3 * 3600000L) : now - 168 * 3600000L;
        }

        public MainForm(AppSettings s, bool startHidden)
        {
            liveS = s;
            DataStore.Cutoff = S.HistoryCutoff; // history kept as long as the settings say (all people)
            DataStore.Encrypt = S.EncryptHistory; // before any history is loaded: existing plain history is converted on load
            ScreenCapture.Hide = S.HideFromCapture; ScreenCapture.Track(this);
            // the time zone or clock changed while GlucoWin runs: local times (charts, exports, reports) follow it (D07)
            // GW-14: the current values are checked against the new clock (one ahead of it is no longer shown or alarmed)
            Microsoft.Win32.SystemEvents.TimeChanged += (s2, e2) => { TimeZoneInfo.ClearCachedData(); SafeInvoke(OnClockChanged); };
            // the history's real status (R-01): shown in the tray and General > Data; the plain-text question is asked here
            DataStore.StateChanged += () => SafeInvoke(OnHistoryState);
            DataStore.NeedPlainConsent += () => SafeInvoke(AskPlainFallback);
            allowShow = !(startHidden || s.StartMinimized);
            // GW-17: deletions that were started and not confirmed finished (a crash, a locked file) are finished before any
            // history is read; one that still cannot be finished keeps its history blocked (not read, written or shown)
            try { int left = HistoryIntegrity.ResumeAll(); if (left > 0) Log.E("Borrados de historial pendientes: " + left); }
            catch (Exception ex) { Log.E("Borrados pendientes: " + ex.GetType().Name); }
            Engine = new Engine(S);
            Alarms = new AlarmManager(S);
            pg = new Pages(this);

            Text = "GlucoWin";
            Icon = Draw.AppIcon;
            BackColor = Theme.Bg;
            ForeColor = Theme.Fg;
            Font = Theme.Base;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(Theme.S(1120), Theme.S(760));
            MinimumSize = new Size(Theme.S(860), Theme.S(560));

            // ---- sidebar
            side = new Panel { Dock = DockStyle.Left, Width = s.SideCollapsed ? SideNarrow : SideWide, BackColor = Theme.Side };
            logo = new DBPanel { Dock = DockStyle.Top, Height = Theme.S(78), BackColor = Theme.Side };
            sideToggle = new IconBtn("\uE700", delegate { SetSide(!S.SideCollapsed); });
            logo.Controls.Add(sideToggle);
            logo.Resize += delegate { PlaceSide(); };
            logo.Paint += (o, e) =>
            {
                drawnSinceVisible = true;
                if (side.Width < Theme.S(150)) return; // folded: only the menu button
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                e.Graphics.DrawImage(Draw.Logo, new Rectangle(Theme.S(18), Theme.S(19), Theme.S(40), Theme.S(40)));
                if (Theme.Mecha)
                {
                    using (var f = Theme.Named("Bahnschrift SemiBold Condensed", 17f) ?? Theme.Semi(15f))
                        TextRenderer.DrawText(e.Graphics, "GLUCOWIN", f, new Point(Theme.S(62), Theme.S(14)), Theme.Fg);
                    using (var f = new Font("Consolas", 7.5f))
                        TextRenderer.DrawText(e.Graphics, "MONITOR SYSTEM // ONLINE", f, new Point(Theme.S(64), Theme.S(44)), Theme.Accent);
                    float y = Theme.S(60), x0 = Theme.S(64), sw = Theme.S(6);
                    using (var b = new SolidBrush(Theme.Orange))
                        for (float x = x0; x < x0 + Theme.S(130); x += sw * 2)
                            e.Graphics.FillPolygon(b, new[] { new PointF(x, y + Theme.S(5)), new PointF(x + sw, y + Theme.S(5)), new PointF(x + sw + Theme.S(5), y), new PointF(x + Theme.S(5), y) });
                }
                else
                using (var f = Theme.Semi(15f))
                    TextRenderer.DrawText(e.Graphics, "GlucoWin", f, new Point(Theme.S(62), Theme.S(22)), Theme.Fg);
                PaintBetaBadge(e.Graphics);
            };
            logo.MouseClick += (o, e) => { if (betaBadge.Contains(e.Location)) ShowAbout(true); };
            logo.MouseMove += (o, e) => logo.Cursor = betaBadge.Contains(e.Location) ? Cursors.Hand : Cursors.Default;
            // icon, text, page index (the "People" page is number 7 but shown after "Data source")
            string[][] nav = {
                new[] { "\uE80F", I18n.T("Panel"), "0" }, new[] { "\uE753", I18n.T("Fuente de datos"), "1" }, new[] { "\uE716", I18n.T("Personas"), "7" },
                new[] { "\uE7F4", I18n.T("Pantalla"), "2" }, new[] { "\uE81E", I18n.T("Overlay"), "3" }, new[] { "\uE790", I18n.T("Apariencia"), "4" },
                new[] { "\uEA8F", I18n.T("Alarmas"), "5" }, new[] { "\uE713", I18n.T("General"), "6" } };
            for (int i = nav.Length - 1; i >= 0; i--)
            {
                var b = new NavButton(nav[i][0], nav[i][1]);
                int idx = int.Parse(nav[i][2]);
                b.Tag = idx;
                b.Click += delegate { Navigate(idx); };
                navs.Insert(0, b);
                side.Controls.Add(b);
            }
            side.Controls.Add(logo);
            sideStatus = new DBPanel { Dock = DockStyle.Bottom, Height = Theme.S(150), BackColor = Theme.Side };
            sideStatus.Paint += PaintSideStatus;
            adjBtn = new FlatBtn(I18n.T("Modo ajuste"), true, "", delegate { ShowQuick(false); });
            adjBtn.Location = new Point(Theme.S(18), Theme.S(96));
            adjBtn.Width = Theme.S(200);
            sideStatus.Controls.Add(adjBtn);
            adjMini = new FlatBtn("", true, "", delegate { ShowQuick(false); });
            adjMini.Size = new Size(Theme.S(44), adjBtn.Height);
            adjMini.Location = new Point((SideNarrow - adjMini.Width) / 2, Theme.S(96));
            sideStatus.Controls.Add(adjMini);
            sideTip.SetToolTip(adjMini, I18n.T("Modo ajuste"));
            side.Controls.Add(sideStatus);

            content = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Bg };
            Controls.Add(content);
            Controls.Add(side);
            PlaceSide();
            AddBetaBanner();

            // ---- tray + overlay
            tray = new NotifyIcon { Icon = Draw.AppIcon, Text = "GlucoWin", Visible = true };
            tray.MouseClick += (o, e) => { if (e.Button == MouseButtons.Left) ShowQuick(true); };
            tray.DoubleClick += delegate { ShowMain(); };
            overlay = new OverlayForm(this);
            tray.ContextMenuStrip = overlay.CreateMenu(true);

            // keep autostart in sync (also repairs it after reinstalling). Only the installed copy, or the copy the entry
            // already starts: a copy opened from Downloads never takes the start-up entry over by itself (F07)
            if (S.StartWithWindows && (Installer.RunningInstalled || Autostart.PointsAt(Application.ExecutablePath))) Autostart.Set(true);
            Installer.Repair();

            WireMain(Engine);
            Alarms.Fired += OnAlarm;

            tick = new System.Windows.Forms.Timer { Interval = 500 };
            tick.Tick += OnTick;

            // another copy was started (e.g. desktop icon): show this window
            var t = new Thread(() =>
            {
                while (true)
                {
                    try { Program.ShowSignal.WaitOne(); } catch { return; }
                    showGate.Request(); // also when it arrives before the window exists (it used to be dropped then)
                }
            }) { IsBackground = true };
            t.Start();

            // "GlucoWin.exe /uninstall" asks this copy to exit normally (saving first)
            var tx = new Thread(() =>
            {
                try { if (Program.ExitSignal != null) Program.ExitSignal.WaitOne(); else return; } catch { return; }
                SafeInvoke(ExitApp);
            }) { IsBackground = true };
            tx.Start();

            Navigate(0);
            if (!allowShow) CreateHandle();
        }

        /// <summary>Listeners of the main person's engine (GW-14). Each one checks, when it runs, that this engine is still
        /// the main one and the reading is still its current value: a value of an older connection, a cleared history or a
        /// stopped engine never reaches the window, the alarms or PhoneBox, also when it was queued before the change.</summary>
        void WireMain(Engine e)
        {
            e.Updated += () => { if (ReferenceEquals(e, Engine)) SafeInvoke(UpdateAll); };
            e.NewValue += r =>
            {
                if (!ReferenceEquals(e, Engine) || !e.IsLive(r)) return;
                PhoneBox.PushReading(S, r, "glucosa", S.MultiEnabled && S.MainName != "" ? S.MainName : null, () => ReferenceEquals(e, Engine) && e.IsLive(r));
            };
            e.NewValue += r => SafeInvoke(() => { if (!ReferenceEquals(e, Engine) || !e.IsLive(r)) return; Alarms.Check(r); CheckVisualEnd(); UpdateAll(); });
        }

        /// <summary>The main person's connection changed (GW-15): the old engine is stopped (a poll still running is fenced
        /// off) and a new one is started on the history now bound to the connection. Alarm conditions of the old one end.</summary>
        internal void ReplaceMainEngine()
        {
            StopMainEngine();
            StartMainEngine();
        }

        /// <summary>Fences and stops the main engine (GW-18): a poll still running can no longer fetch, store, show or send
        /// anything, and what it had in memory is saved (or carried to the next copy of the same history).</summary>
        void StopMainEngine()
        {
            try { Engine.Stop(); } catch (Exception ex) { Log.E("Parar la conexión anterior: " + ex.GetType().Name); }
        }

        /// <summary>A new main engine on the connection and history committed now.</summary>
        void StartMainEngine()
        {
            var e = new Engine(S);
            Engine = e;
            WireMain(e);
            Alarms.Check(null);
            CheckVisualEnd();
            e.Start();
            UpdateAll();
        }

        /// <summary>The clock or time zone changed (GW-14): every current value is checked against the new time.</summary>
        void OnClockChanged()
        {
            long now = Gl.Now();
            Engine.CheckClock(now);
            foreach (var pr in people.ToArray()) pr.Engine.CheckClock(now);
            Alarms.Check(Engine.Store.Current);
            foreach (var pr in people.ToArray()) if (pr.P.UseAlarms) { pr.Sync(S); pr.Alarms.Check(pr.Engine.Store.Current); }
            CheckVisualEnd();
            UpdateAll();
        }

        void SafeInvoke(Action a)
        {
            try { if (IsHandleCreated && !IsDisposed) BeginInvoke(a); } catch { }
        }

        // ------------------------------------------------------------------ Medtrum unit check (GW-CALC-06 follow-up)

        /// <summary>Reads the value Medtrum sends now with the given connection settings (in the background), then asks the
        /// user whether it matches their Medtrum app. done gets "mmol", "mgdl", or null (not confirmed: nothing changes).</summary>
        internal void CheckMedtrumUnit(AppSettings ss, bool tellResult, Action<string> done)
        {
            ThreadPool.QueueUserWorkItem(_ =>
            {
                double g = double.NaN;
                string err;
                var src = new MedtrumSource();
                try { g = src.CurrentRawValue(ss); err = src.LastError; } catch (Exception ex) { err = ex.Message; }
                SafeInvoke(() => done(AskMedUnit(g, err, tellResult)));
            });
        }

        string AskMedUnit(double g, string err, bool tellResult)
        {
            if (double.IsNaN(g))
            {
                MessageBox.Show(this, I18n.T("No se pudo leer el valor actual de Medtrum: {0}", string.IsNullOrEmpty(err) ? "?" : err), "GlucoWin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return null;
            }
            string raw = g.ToString(System.Globalization.CultureInfo.CurrentCulture);
            string u = MedtrumSource.UnitThatFits(g);
            if (u == null)
            {
                MessageBox.Show(this, I18n.T("Medtrum envía ahora el valor {0}, que no es un valor de glucosa válido ni en mmol/L ni en mg/dL. Vuelve a comprobarlo cuando haya una lectura nueva.", raw),
                    "GlucoWin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return null;
            }
            int mg = MedtrumSource.ToMgdl(g, u);
            string asRead = raw + (u == "mmol" ? " mmol/L" : " mg/dL");
            string other = u == "mmol" ? Gl.Fmt(mg, false) + " mg/dL" : Gl.Fmt(mg, true) + " mmol/L";
            var ans = MessageBox.Show(this, I18n.T("Medtrum envía ahora el valor {0}, que GlucoWin leería como {1} ({2}).\n\n¿Coincide con lo que muestra ahora tu app de Medtrum?", raw, asRead, other),
                "GlucoWin", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (ans != DialogResult.Yes)
            {
                MessageBox.Show(this, I18n.T("Si no coincide, espera a que tu app de Medtrum muestre una lectura nueva y vuelve a comprobarlo. Mientras tanto GlucoWin mantiene la unidad actual."),
                    "GlucoWin", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return null;
            }
            if (tellResult) MessageBox.Show(this, I18n.T("Unidad comprobada: GlucoWin leerá los valores de Medtrum en {0}.", u == "mmol" ? "mmol/L" : "mg/dL"), "GlucoWin", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return u;
        }

        /// <summary>Connections whose Medtrum value didn't fit the unit set, already asked about in this session (once each).</summary>
        readonly HashSet<string> medUnitAsked = new HashSet<string>();
        bool medUnitAsking;

        /// <summary>A Medtrum value that doesn't fit the unit set, or a connection whose unit is not confirmed yet, is never shown:
        /// the user is asked, once a session per connection, to compare with their Medtrum app. For the main person the confirmed
        /// unit is saved straight away (same history). Connections set up before the check keep working and are asked once
        /// (GW-CALC-06, owner decision 2026-12-24).</summary>
        void AskMedUnitIfMismatch()
        {
            if (medUnitAsking) return;
            if (AskMedLegacyOnce()) return;
            if (Engine != null && (Engine.UnitMismatch || Engine.UnitUnconfirmed) && S.Source == "medtrum" && medUnitAsked.Add("main"))
            {
                medUnitAsking = true;
                string q = Engine.UnitUnconfirmed
                    ? I18n.T("Las lecturas de esta conexión de Medtrum no se muestran hasta que confirmes la unidad.\n\n¿Comprobarla ahora con tu app de Medtrum?")
                    : I18n.T("Medtrum ha enviado un valor que no encaja con la unidad configurada, así que no se muestra.\n\n¿Comprobar ahora la unidad con tu app de Medtrum?");
                SafeInvoke(() => ConfirmMainMedUnit(q));
                return;
            }
            foreach (var pr in people)
            {
                if ((!pr.Engine.UnitMismatch && !pr.Engine.UnitUnconfirmed) || (pr.P.Source ?? "") != "medtrum" || !medUnitAsked.Add(pr.P.Id)) continue;
                string who = pr.Name;
                string msg = pr.Engine.UnitUnconfirmed
                    ? I18n.T("Las lecturas de Medtrum de {0} no se muestran hasta que confirmes la unidad en Personas.", who)
                    : I18n.T("Medtrum ha enviado para {0} un valor que no encaja con la unidad configurada, así que no se muestra. Comprueba la unidad en Personas.", who);
                SafeInvoke(() => MessageBox.Show(this, msg, "GlucoWin", MessageBoxButtons.OK, MessageBoxIcon.Information));
            }
        }

        /// <summary>Asks the question q and, on Yes, compares Medtrum's current value with the user's app; a confirmed unit is saved
        /// for the main connection straight away. Declined or failed: nothing changes.</summary>
        void ConfirmMainMedUnit(string q)
        {
            if (MessageBox.Show(this, q, "GlucoWin", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) { medUnitAsking = false; return; }
            var t = new AppSettings();
            SourceIdentity.MainOf(S).ApplyTo(t);
            t.SaveHook = () => { };
            CheckMedtrumUnit(t, true, u =>
            {
                medUnitAsking = false;
                if (u == null || S.Source != "medtrum") return;
                var draft = SourceIdentity.MainOf(S);
                draft.MedUnit = u;
                HistoryIntegrity.DeleteResult del;
                if (!CommitMainSource(draft, SourceChange.Options, HistoryChoice.Continue, out del))
                    MessageBox.Show(this, I18n.T("No se pudo guardar la nueva conexión en el disco, así que no ha cambiado nada. Comprueba que haya espacio en el disco y vuelve a intentarlo."),
                        "GlucoWin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                else { medUnitAsked.Remove("main"); RebuildPages(); }
            });
        }

        /// <summary>Connections set up before the unit check ("" = read as mmol/L) keep working; the user is asked once, ever, to
        /// confirm the unit (the main connection here, other people in People). True if it asked now.</summary>
        bool AskMedLegacyOnce()
        {
            if (S.MedLegacyAsked) return false;
            bool main = S.Source == "medtrum" && (S.MedUnit ?? "") == "";
            var others = people.Where(pr => (pr.P.Source ?? "") == "medtrum" && (pr.P.MedUnit ?? "") == "").Select(pr => pr.Name).ToList();
            if (!main && others.Count == 0) return false;
            S.MedLegacyAsked = true;
            S.Save();
            medUnitAsking = true;
            SafeInvoke(() =>
            {
                if (others.Count > 0)
                    MessageBox.Show(this, I18n.T("GlucoWin ahora pide confirmar la unidad de Medtrum. Las conexiones de {0} siguen leyendo los valores en mmol/L mientras no la confirmes en Personas.", string.Join(", ", others)),
                        "GlucoWin", MessageBoxButtons.OK, MessageBoxIcon.Information);
                if (main) ConfirmMainMedUnit(I18n.T("GlucoWin ahora pide confirmar la unidad de Medtrum. Tu conexión sigue leyendo los valores en mmol/L mientras no la confirmes.\n\n¿Comprobarla ahora con tu app de Medtrum?"));
                else medUnitAsking = false;
            });
            return true;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.DarkTitle(this);
            RegisterHotkeys();
            showGate.Ready(() => SafeInvoke(ShowMain));
        }

        protected override void OnLoad(EventArgs e) { base.OnLoad(e); Start(); }

        void Start()
        {
            if (started) return;
            started = true;
            if (S.OvEnabled) { overlay.Show(); overlay.Render(); }
            tick.Start();
            UpdateMechaTimer();
            RebuildPeople();
            Engine.Start();
            ConvertIdleHistories();
            UpdateAll();
            var pa = Environment.GetCommandLineArgs().FirstOrDefault(a => a.StartsWith("/pagina:"));
            int pn; // a bad number only opens the window (D10)
            if (pa != null) BeginInvoke(new Action(() => { ShowMain(); if (int.TryParse(pa.Substring(8), out pn) && pn >= 0 && pn < pages.Length) Navigate(pn); }));
            if (OpenAdjust) BeginInvoke(new Action(() => ShowQuick(true)));
            else if (string.IsNullOrEmpty(S.Source)) BeginInvoke(new Action(() => { ShowMain(); Navigate(1); }));
            // daily update check, a little after start so the network is up after a PC boot
            var upd = new System.Windows.Forms.Timer { Interval = 15000 };
            upd.Tick += delegate { upd.Stop(); upd.Dispose(); EncryptNotice(); Updater.CheckDaily(this, S); };
            upd.Start();
        }

        protected override void SetVisibleCore(bool value)
        {
            if (!allowShow)
            {
                value = false;
                if (!IsHandleCreated) CreateHandle();
                if (!started) BeginInvoke(new Action(Start));
            }
            base.SetVisibleCore(value);
        }

        public void ShowMain()
        {
            allowShow = true;
            Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
            BringToFront();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!exiting && e.CloseReason == CloseReason.UserClosing)
            {
                // unapplied connection changes are never applied by closing the window (GW-15): the user applies,
                // discards or keeps editing
                if (!pg.LeaveDrafts()) { e.Cancel = true; return; }
                e.Cancel = true;
                Hide();
                if (balloonShown) return; balloonShown = true;
                tray.ShowBalloonTip(2500, I18n.T("GlucoWin sigue funcionando"), I18n.T("Está junto al reloj de Windows. Clic derecho en el icono para salir."), ToolTipIcon.Info);
                return;
            }
            base.OnFormClosing(e);
        }

        public void ExitApp()
        {
            exiting = true;
            tick.Stop();
            // drafts are discarded, never applied on the way out (GW-15): the last committed connection stays as it is.
            // After an import (Program.Restart) the settings are frozen: nothing here writes settings.json (GW-16).
            try { pg.DiscardDrafts(); Engine.Stop(); foreach (var pr in people) pr.Engine.Stop(); if (!Program.Restart) S.Save(); AlarmSound.Stop(); } catch { }
            tray.Visible = false;
            tray.Dispose();
            UnregisterHotkeys();
            Application.Exit();
        }

        // ------------------------------------------------------------------ navigation
        // ------------------------------------------------------------------ navigation
        Transition curTr;
        public void Navigate(int i)
        {
            if (i == current) return;
            // unapplied changes: apply, discard or keep editing; never applied silently (GW-15)
            if (current == 1 && !pg.LeaveSource()) return;
            if (current == 7 && !pg.LeavePeople()) return;
            if (pages[i] == null || pages[i].IsDisposed) pages[i] = BuildPage(i);
            if (curTr != null) { content.Controls.Remove(curTr); curTr.Dispose(); curTr = null; }
            bool animate = Anim.Enabled && current >= 0 && Visible && content.Width > 0 && content.Height > 0;
            Bitmap fromBmp = null;
            if (animate)
            {
                try { fromBmp = new Bitmap(content.Width, content.Height); content.DrawToBitmap(fromBmp, new Rectangle(0, 0, content.Width, content.Height)); }
                catch { animate = false; }
            }
            content.SuspendLayout();
            content.Controls.Clear();
            content.Controls.Add(pages[i]);
            content.ResumeLayout(true);
            current = i;
            for (int k = 0; k < navs.Count; k++) navs[k].Selected = (int)navs[k].Tag == i;
            var p = pages[i] as Page;
            if (p != null) p.Fit();
            if (i == 0) StartDashAnimations();
            if (animate)
            {
                try
                {
                    var toBmp = new Bitmap(content.Width, content.Height);
                    pages[i].DrawToBitmap(toBmp, new Rectangle(0, 0, content.Width, content.Height));
                    var tr = new Transition(fromBmp, toBmp);
                    curTr = tr;
                    content.Controls.Add(tr);
                    tr.BringToFront();
                    tr.Progress = 0;
                    Anim.Run("page", Theme.Mecha ? 460 : 280, x => tr.Progress = (float)x, () =>
                    {
                        if (curTr == tr) curTr = null;
                        content.Controls.Remove(tr);
                        tr.Dispose();
                    });
                }
                catch (Exception ex) { Log.E("Transición: " + ex.Message); }
            }
        }

        Control BuildPage(int i)
        {
            switch (i)
            {
                case 1: return pg.Source();
                case 2: return pg.Display();
                case 3: return pg.Overlay();
                case 4: return pg.Appearance();
                case 5: return pg.Alarms();
                case 6: return pg.General();
                case 7: return pg.People();
            }
            return Dashboard();
        }

        /// <summary>Recreate pages (unit or theme changed). all = also the dashboard.</summary>
        public void RebuildPages() { RebuildPages(false); }
        public void RebuildPages(bool all)
        {
            BeginInvoke(new Action(() =>
            {
                int keep = current;
                for (int k = all ? 0 : 1; k < pages.Length; k++)
                    if (pages[k] != null && k != keep) { pages[k].Dispose(); pages[k] = null; }
                if (keep > 0 || all)
                {
                    var old = pages[keep];
                    var scroll = old is Page ? ((Page)old).VerticalScroll.Value : 0;
                    pages[keep] = BuildPage(keep);
                    bool a = Anim.Enabled;
                    Anim.Enabled = false;
                    current = -1;
                    Navigate(keep);
                    Anim.Enabled = a;
                    if (old != null) old.Dispose();
                    var np = pages[keep] as Page;
                    if (np != null) np.AutoScrollPosition = new Point(0, scroll);
                }
            }));
        }

        /// <summary>Applies the theme (colours, fonts, background, animations) to the whole app.</summary>
        public void ApplyTheme()
        {
            Theme.Apply(S);
            S.Save();
            BackColor = Theme.Bg;
            side.BackColor = Theme.Side;
            foreach (Control c in side.Controls) if (!(c is NavButton)) c.BackColor = Theme.Side;
            foreach (var n in navs) { n.Font = Theme.F(10.5f, FontStyle.Regular); n.Height = Math.Max(Theme.S(44), n.Font.Height + Theme.S(22)); }
            content.BackColor = Theme.Bg;
            Theme.DarkTitle(this);
            side.Invalidate(true);
            RebuildPages(true);
            UpdateMechaTimer();
            overlay.Render();
            if (Theme.Mecha && !wasMecha) PlayBoot();
            wasMecha = Theme.Mecha;
        }

        bool wasMecha = Theme.Mecha;

        /// <summary>Mecha start-up sequence over the whole window.</summary>
        void PlayBoot()
        {
            if (!Theme.Mecha || !Anim.Enabled || !Visible) return;
            var boot = new MechaBoot();
            Controls.Add(boot);
            boot.BringToFront();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            PlayBoot();
        }

        /// <summary>Repaint only (e.g. card transparency or background dim while dragging).</summary>
        public void RepaintContent() { content.Invalidate(true); }

        // ------------------------------------------------------------------ hotkeys
        void RegisterHotkeys()
        {
            if (!S.Hotkeys) return;
            const uint MOD = 0x1 | 0x2 | 0x4000;
            Native.RegisterHotKey(Handle, 1, MOD, (uint)Keys.G);
            Native.RegisterHotKey(Handle, 2, MOD, (uint)Keys.T);
            Native.RegisterHotKey(Handle, 3, MOD, (uint)Keys.L);
            Native.RegisterHotKey(Handle, 4, MOD, (uint)Keys.R);
        }

        void UnregisterHotkeys() { for (int i = 1; i <= 4; i++) Native.UnregisterHotKey(Handle, i); }
        public void ReRegisterHotkeys() { UnregisterHotkeys(); RegisterHotkeys(); }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x312)
            {
                switch (m.WParam.ToInt32())
                {
                    case 1: ToggleOverlay(); break;
                    case 2: S.OvClickThrough = !S.OvClickThrough; SettingsChanged(false); break;
                    case 3: S.OvLocked = !S.OvLocked; SettingsChanged(false); break;
                    case 4: S.OvShowClock = !S.OvShowClock; SettingsChanged(false); break;
                }
            }
            base.WndProc(ref m);
        }

        // ------------------------------------------------------------------ actions
        public void ToggleOverlay() { S.OvEnabled = !S.OvEnabled; SettingsChanged(false); }

        public void Snooze(int minutes)
        {
            Alarms.SnoozeUntil = Gl.Now() + minutes * 60000L;
            foreach (var pr in people) pr.Alarms.SnoozeUntil = Alarms.SnoozeUntil;
            if (alarmForm != null && !alarmForm.IsDisposed) alarmForm.Close();
            if (Fallback.Alarm != null) { Fallback.End(); AlarmDone(); }
            tray.ShowBalloonTip(3000, "GlucoWin", I18n.T("Alarmas pospuestas {0} min.", minutes), ToolTipIcon.Info);
            UpdateAll();
        }

        public void ShowSettings(int page) { ShowMain(); Navigate(page); }

        // ---- Public Beta (LEG-10)
        Rectangle betaBadge;
        Panel betaBanner;

        /// <summary>The Public Beta notice (this revision) was not dismissed yet on this Windows account.</summary>
        public bool BetaNoticePending { get { return Beta.PublicBeta && S.PublicBetaNoticeSeen < Beta.NoticeRevision; } }

        /// <summary>A small neutral text badge under the name (never in glucose-status colours); opens About > Public Beta.</summary>
        void PaintBetaBadge(Graphics g)
        {
            betaBadge = Rectangle.Empty;
            if (!Beta.PublicBeta) return;
            using (var f = Theme.F(7.5f, FontStyle.Bold))
            {
                string t = Beta.Label.ToUpperInvariant();
                var sz = TextRenderer.MeasureText(t, f);
                int x = Theme.S(64), y = Theme.S(52);
                if (Theme.Mecha)
                {
                    // the Mecha header is full: next to the name
                    using (var nf = Theme.Named("Bahnschrift SemiBold Condensed", 17f) ?? Theme.Semi(15f))
                        x = Theme.S(62) + TextRenderer.MeasureText("GLUCOWIN", nf).Width + Theme.S(2);
                    y = Theme.S(20);
                }
                betaBadge = new Rectangle(x, y, sz.Width + Theme.S(6), sz.Height + Theme.S(2));
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var p = Theme.Round(betaBadge, Theme.S(4)))
                using (var b = new SolidBrush(Theme.Input))
                using (var pen = new Pen(Theme.Border))
                {
                    g.FillPath(b, p);
                    g.DrawPath(pen, p);
                }
                TextRenderer.DrawText(g, t, f, betaBadge, Theme.Dim, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
        }

        /// <summary>Opens General > About, at its Public Beta part when beta is true.</summary>
        public void ShowAbout(bool beta)
        {
            ShowSettings(6);
            var page = pages[6] as ScrollableControl;
            var anchor = beta ? (pg.BetaAnchor ?? pg.AboutAnchor) : pg.AboutAnchor;
            if (page != null && anchor != null)
                BeginInvoke((Action)delegate { try { page.ScrollControlIntoView(anchor); } catch { } });
        }

        /// <summary>For people who accepted the Terms but have not seen this revision of the notice: a strip across the top
        /// of the window (never over readings, alarms or warnings), until "Got it". Opening the tray or a balloon is not
        /// counted as seeing it.</summary>
        void AddBetaBanner()
        {
            if (!BetaNoticePending) return;
            betaBanner = new Panel { Dock = DockStyle.Top, BackColor = Theme.Card, Padding = new Padding(Theme.S(14), Theme.S(8), Theme.S(14), Theme.S(8)), AutoSize = true, AccessibleName = Beta.Label };
            var row = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, BackColor = Theme.Card };
            var text = new Label { Text = Beta.Notice, AutoSize = true, ForeColor = Theme.Fg, Font = Theme.Base, MaximumSize = new Size(Theme.S(760), 0), Margin = new Padding(0, Theme.S(4), Theme.S(12), Theme.S(4)) };
            var more = new LinkLabel { Text = I18n.T("Más información"), AutoSize = true, LinkColor = Theme.Accent, ActiveLinkColor = Theme.Accent, VisitedLinkColor = Theme.Accent, Margin = new Padding(0, Theme.S(8), Theme.S(12), 0) };
            more.LinkClicked += delegate { ShowAbout(true); };
            var ok = TermsDialog.Btn(I18n.T("Entendido"), true);
            ok.Click += delegate
            {
                S.PublicBetaNoticeSeen = Beta.NoticeRevision;
                try { S.Save(); } catch (Exception ex) { Log.E("Public Beta notice: " + ex.GetType().Name); }
                Controls.Remove(betaBanner);
                betaBanner.Dispose();
                betaBanner = null;
            };
            row.Controls.Add(text); row.Controls.Add(more); row.Controls.Add(ok);
            betaBanner.Controls.Add(row);
            Controls.Add(betaBanner);
            Resize += delegate { if (betaBanner != null) text.MaximumSize = new Size(Math.Max(Theme.S(200), ClientSize.Width - Theme.S(320)), 0); };
        }

        public void ShowQuick(bool nearTray)
        {
            if (!S.OvEnabled) { S.OvEnabled = true; SettingsChanged(false); }
            if (quick == null || quick.IsDisposed)
            {
                quick = new QuickPanel(this, nearTray);
                quick.FormClosed += delegate { quick = null; overlay.AdjustMode = false; RefreshPagesFromSettings(); };
                overlay.AdjustMode = true;
                quick.Show();
            }
            quick.Activate();
        }
        public void ShowQuick() { ShowQuick(false); }

        /// <summary>The quick panel changed settings: rebuild the overlay page so it shows the new values.</summary>
        void RefreshPagesFromSettings()
        {
            if (pages[3] != null && current != 3) { pages[3].Dispose(); pages[3] = null; }
            else if (current == 3) RebuildPages();
            if (pages[2] != null && current != 2) { pages[2].Dispose(); pages[2] = null; }
            if (pages[6] != null && current != 6) { pages[6].Dispose(); pages[6] = null; }
        }

        public void ResetOverlayPosition() { overlay.ResetPosition(); }
        public void TestOverlayFx(string which) { if (!S.OvEnabled) { S.OvEnabled = true; SettingsChanged(false); } overlay.TestFx(which); }
        public void TestOverlayAlarm(string style) { if (!S.OvEnabled) { S.OvEnabled = true; SettingsChanged(false); } overlay.TestAlarmStyle(string.IsNullOrEmpty(style) ? "flash" : style); }

        /// <summary>Called whenever a setting changed (live preview); always saved immediately.</summary>
        /// <summary>Changes how long the glucose history is kept (all people). When stored readings would be deleted,
        /// asks first; returns false if the user says no (nothing changes then).</summary>
        public bool SetHistoryKeep(int amount, string unit)
        {
            if (amount == S.HistoryKeep && unit == S.HistoryUnit) return true;
            // every person's history, also the ones not followed right now (E11), loaded before the limit changes
            var all = HistoryStores().Select(x => x.Item3).ToList();
            int oldKeep = S.HistoryKeep;
            string oldUnit = S.HistoryUnit;
            S.HistoryKeep = amount;
            S.HistoryUnit = unit;
            long cut = S.HistoryCutoff(Gl.Now());
            int lose = cut <= 0 ? 0 : all.Sum(st => st.CountBefore(cut));
            if (lose > 0 && MessageBox.Show(this, I18n.T("Se borrarán {0} lecturas anteriores al {1}.\n\n¿Continuar?", lose, Gl.Local(cut).ToString("d")),
                    "GlucoWin", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
            {
                S.HistoryKeep = oldKeep;
                S.HistoryUnit = oldUnit;
                return false;
            }
            S.Save();
            // the Dashboard's range list depends on this setting: build it again the next time it is shown
            if (current != 0 && pages[0] != null) { pages[0].Dispose(); pages[0] = null; }
            if (lose > 0) foreach (var st in all) if (st.CountBefore(cut) > 0) st.PruneNow();
            Log.I("Historial: se guarda " + (unit == "all" ? "sin límite" : amount + " " + unit) + (lose > 0 ? ", " + lose + " lecturas borradas" : ""));
            return true;
        }

        public void SettingsChanged(bool sourceChanged)
        {
            S.Save();
            if (S.OvEnabled)
            {
                if (!overlay.Visible) overlay.Show();
                overlay.ApplyClickThrough();
                overlay.Render();
            }
            else if (overlay.Visible) overlay.Hide();
            // D04-c: the overlay was turned off during a visual-only alarm: show it in the alarm window instead
            Fallback.Update();
            Engine.Recalc();
            SyncPeople();
            foreach (var pr in people) pr.Engine.Recalc();
            if (sourceChanged) Engine.PollNow(true);
            lastTrayKey = "";
            UpdateAll();
        }

        // ------------------------------------------------------------------ several people
        readonly List<PersonRunner> people = new List<PersonRunner>();
        /// <summary>Other followed people currently running (empty when the option is off).</summary>
        public List<PersonRunner> People { get { return people; } }

        /// <summary>Starts/stops the engines of the other people to match the settings.</summary>
        /// <summary>Stops every other person's connection before their settings are committed (GW-15): a poll still running
        /// is fenced off by its generation and can no longer write or show a reading.</summary>
        internal void StopPeople()
        {
            foreach (var pr in people) { try { pr.Engine.Stop(); } catch { } }
            people.Clear();
            UpdateAll();
        }

        public void RebuildPeople()
        {
            foreach (var pr in people) { try { pr.Engine.Stop(); } catch { } }
            people.Clear();
            if (S.MultiEnabled)
                foreach (var p in S.People.Where(x => x.Enabled && !string.IsNullOrEmpty(x.Source)))
                {
                    var pr = new PersonRunner(S, p);
                    pr.Alarms.SnoozeUntil = Alarms.SnoozeUntil;
                    pr.Engine.Updated += () => SafeInvoke(UpdateAll);
                    // a person no longer in the list (removed while a poll ran) never updates another person's PhoneBox key (D01).
                    // This runs on the poll thread and the send check on a worker: neither reads the list the window changes. The
                    // position is fixed for this runner's life (the list is only rebuilt whole), and a person is always stopped
                    // before leaving it, so IsLive is false from then on.
                    int slot = people.Count;
                    pr.Engine.NewValue += r => { if (pr.Engine.IsLive(r)) PhoneBox.PushReading(S, r, "glucosa-" + (slot + 2), pr.Name, () => pr.Engine.IsLive(r)); };
                    pr.Engine.NewValue += r => SafeInvoke(() => { if (!people.Contains(pr) || !pr.Engine.IsLive(r)) return; if (pr.P.UseAlarms) { pr.Sync(S); pr.Alarms.Check(r); CheckVisualEnd(); } UpdateAll(); });
                    pr.Alarms.Fired += (t, r) => OnAlarm(t, r, pr);
                    people.Add(pr);
                    pr.Engine.Start();
                }
            lastTrayKey = "";
            UpdateAll();
        }

        // ------------------------------------------------------------------ history status (R-01)

        /// <summary>The label in General > Data that shows the history's status (while that page exists).</summary>
        internal Label HistoryStatusLabel;
        bool historyProblemShown;

        static string HistoryReason(string r)
        {
            switch (r)
            {
                case "key": return I18n.T("la clave no se puede abrir con esta cuenta de Windows");
                case "unavailable": return I18n.T("no se pudo crear o usar la clave");
                case "unreadable": return I18n.T("un archivo del historial no se puede leer");
                case "write": return I18n.T("no se pudo escribir en el disco");
                case "deleting": return I18n.T("un borrado del historial no ha terminado; se reintentará");
                case "deletion-unknown": return I18n.T("el registro de un borrado del historial no se puede leer; revisa las copias de recuperación");
                default: return "?";
            }
        }

        /// <summary>The worst status of all histories, in words. problem = something is not as the settings say.</summary>
        internal static string HistoryStatusText(out bool problem)
        {
            var all = DataStore.Statuses();
            Func<HistoryState, int> rank = s => s == HistoryState.Holding || s == HistoryState.Failing ? 3 : s == HistoryState.PlainFallback ? 2 : s == HistoryState.Unencrypted ? 1 : 0;
            var worst = all.OrderByDescending(x => rank(x.State)).FirstOrDefault();
            problem = worst != null && worst.Problem;
            // readings that could not be read stay a visible problem until the user has looked at them (GW-08)
            if (!problem)
            {
                var open = HistoryIntegrity.OpenProblems();
                if (open.Count > 0)
                {
                    problem = true;
                    return I18n.T("⚠ Faltan lecturas en el historial: parte de un archivo estaba dañado o no se podía leer. Se guardó una copia de recuperación. Revísalo en \"Copias de recuperación\".");
                }
            }
            if (worst == null) return DataStore.Encrypt ? I18n.T("Cifrado.") : I18n.T("Sin cifrar (desactivado por ti).");
            long since = all.Where(x => x.UnsavedSince > 0).Select(x => x.UnsavedSince).DefaultIfEmpty(0).Min();
            string when = since > 0 ? DateTimeOffset.FromUnixTimeMilliseconds(since).LocalDateTime.ToString("g") : null;
            switch (worst.State)
            {
                case HistoryState.Holding:
                    return when != null
                        ? I18n.T("⚠ El cifrado no funciona: {0}. Las lecturas nuevas desde {1} solo están en memoria y se perderán si cierras GlucoWin o se apaga el PC. Tus archivos cifrados se conservan.", HistoryReason(worst.Reason), when)
                        : I18n.T("⚠ El cifrado no funciona: {0}. Tus archivos cifrados se conservan; las lecturas nuevas esperarán en memoria hasta que funcione.", HistoryReason(worst.Reason));
                case HistoryState.PlainFallback:
                    return I18n.T("⚠ El cifrado no funciona: {0}. Las lecturas nuevas se guardan sin cifrar, como permitiste, y se cifrarán cuando vuelva a funcionar.", HistoryReason(worst.Reason));
                case HistoryState.Failing:
                    return when != null
                        ? I18n.T("⚠ Problema con el historial: {0}. Las lecturas nuevas desde {1} esperan en memoria; se reintenta cada minuto.", HistoryReason(worst.Reason), when)
                        : I18n.T("⚠ Problema con el historial: {0}. El archivo no se toca; se reintenta cada minuto.", HistoryReason(worst.Reason));
                case HistoryState.Unencrypted:
                    return I18n.T("Sin cifrar (desactivado por ti).");
                default:
                    return I18n.T("Cifrado.");
            }
        }

        internal void RefreshHistoryStatus()
        {
            bool problem;
            string t = HistoryStatusText(out problem);
            var l = HistoryStatusLabel;
            if (l != null && !l.IsDisposed) { l.Text = t; l.ForeColor = problem ? Color.FromArgb(0xE5, 0x48, 0x4D) : Theme.Dim; }
        }

        /// <summary>What the history problem is, for the log: each history that can't be saved as expected and each
        /// recovery copy waiting for review (file stems, states and counts only; no readings).</summary>
        internal static string HistoryProblemDetail()
        {
            var parts = DataStore.Statuses().Where(x => x.Problem).Select(x => x.State + "/" + x.Reason).ToList();
            foreach (var kv in HistoryIntegrity.OpenProblems().OrderBy(x => x.Key, StringComparer.Ordinal))
                parts.Add(kv.Key + ": " + kv.Value + " por revisar");
            return parts.Count > 0 ? string.Join(", ", parts) : "?";
        }

        void OnHistoryState()
        {
            if (exiting) return;
            RefreshHistoryStatus();
            UpdateTray();
            bool problem;
            string t = HistoryStatusText(out problem);
            if (problem && !historyProblemShown)
            {
                historyProblemShown = true; // a balloon once per run; the tray text and General > Data keep showing it
                Log.E("Historial: " + HistoryProblemDetail());
                try { tray.ShowBalloonTip(8000, I18n.T("GlucoWin: historial"), t, ToolTipIcon.Warning); } catch { }
            }
            if (!problem) historyProblemShown = false;
            RecheckIdleHistories();
        }

        int idleRecheckAt;

        /// <summary>People not followed right now have no running history that retries, so a problem shown for them
        /// would stay after it is gone. While the followed histories are fine, check theirs again (at most once a minute).</summary>
        void RecheckIdleHistories()
        {
            var runningFiles = new HashSet<string>(new[] { Engine.Store }.Concat(people.Select(p => p.Engine.Store)).Select(s => s.StatusName), StringComparer.OrdinalIgnoreCase);
            var all = DataStore.Statuses();
            if (all.Any(x => x.Problem && runningFiles.Contains(x.File))) return;
            if (!all.Any(x => x.Problem && !runningFiles.Contains(x.File))) return;
            if (unchecked(Environment.TickCount - idleRecheckAt) < 60000 && idleRecheckAt != 0) return;
            idleRecheckAt = Environment.TickCount;
            ConvertIdleHistories();
        }

        /// <summary>Asked once per run, the first time readings wait because encryption cannot be used (R-01).</summary>
        void AskPlainFallback()
        {
            if (exiting || DataStore.PlainFallback != 0) return;
            var st = DataStore.Statuses().FirstOrDefault(x => x.State == HistoryState.Holding);
            string reason = HistoryReason(st != null ? st.Reason : "unavailable");
            DialogResult r;
            using (var top = new Form { TopMost = true, ShowInTaskbar = false, StartPosition = FormStartPosition.CenterScreen, Size = new Size(1, 1), Opacity = 0 })
            {
                top.Show();
                r = MessageBox.Show(Visible ? (IWin32Window)this : top,
                    I18n.T("GlucoWin no puede guardar tu historial cifrado ahora mismo: {0}.\n\nTus archivos cifrados no se han tocado y las alarmas siguen funcionando.\n\n¿Guardar las lecturas nuevas sin cifrar hasta que se solucione?\n\nSí: se guardan en un archivo sin cifrar y se cifran en cuanto vuelva a funcionar.\nNo: se quedan solo en memoria mientras GlucoWin esté abierto; si lo cierras o se apaga el PC, se pierden.\n\nPuedes ver el estado en General > Datos.", reason),
                    "GlucoWin", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            }
            DataStore.PlainFallback = r == DialogResult.Yes ? 1 : 2;
            Log.I("Historial sin cifrar mientras falla el cifrado: " + (r == DialogResult.Yes ? "permitido" : "rechazado"));
            var stores = new List<DataStore> { Engine.Store };
            stores.AddRange(people.Select(p => p.Engine.Store));
            System.Threading.ThreadPool.QueueUserWorkItem(_ => { foreach (var s in stores) s.Save(); });
        }

        /// <summary>Exit chosen by the user: warns first when readings are only in memory.</summary>
        public void RequestExit()
        {
            // unapplied connection changes are discarded on exit, never applied (GW-15): say so first
            if (pg.HasDrafts && MessageBox.Show(this, I18n.T("Hay cambios de conexión sin aplicar. Si cierras GlucoWin ahora, se descartan y se sigue usando la conexión actual.\n\n¿Cerrar de todos modos?"),
                "GlucoWin", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            var waiting = DataStore.Statuses().Where(x => x.UnsavedSince > 0).ToList();
            if (waiting.Count > 0 && MessageBox.Show(this, I18n.T("Algunas lecturas nuevas no se han podido guardar y solo están en memoria. Si cierras GlucoWin ahora, se perderán.\n\n¿Cerrar de todos modos?"),
                "GlucoWin", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            ExitApp();
        }

        /// <summary>Once, after existing history was converted to encrypted at start-up.</summary>
        void EncryptNotice()
        {
            if (!DataStore.ConvertedToEncrypted || S.HistoryEncryptNoticeShown) return;
            S.HistoryEncryptNoticeShown = true;
            S.Save();
            Updater.Show(this, I18n.T("Tu historial de glucosa ahora se guarda cifrado en este PC, con tu cuenta de Windows.\n\nPara pasarlo a otro ordenador, usa General > Datos > Copia de seguridad del historial."), MessageBoxIcon.Information);
        }

        /// <summary>Every history kept: the main one (ID "*") and each person's, running or not (multi-person off),
        /// with the person's ID and name.</summary>
        internal List<Tuple<string, string, DataStore>> HistoryStores() { return HistoryStores(false); }

        /// <summary>readOnly: people not followed right now are only read (for a backup copy): their files are never
        /// converted, rewritten or moved, and no key is created (GW-10: a copy never changes the history).</summary>
        internal List<Tuple<string, string, DataStore>> HistoryStores(bool readOnly)
        {
            var l = new List<Tuple<string, string, DataStore>> { Tuple.Create("*", S.MainName ?? "", Engine.Store) };
            var running = people.ToArray();
            foreach (var p in S.People.ToArray())
            {
                var pr = running.FirstOrDefault(x => x.P.Id == p.Id);
                var st = pr != null ? pr.Engine.Store : null;
                if (st == null) { st = new DataStore { FileName = p.HistoryFile, ReadOnly = readOnly }; st.Load(); }
                l.Add(Tuple.Create(p.Id, p.Name ?? "", st));
            }
            return l;
        }

        /// <summary>The history files on this PC that no connection uses (GW-21). complete = false when the data folder could
        /// not be listed completely (then there may be others).</summary>
        internal List<string> InactiveHistoryFiles(out bool complete)
        {
            var ina = HistoryIds.Inactive(S);
            complete = ina.Complete;
            return ina.Names.Select(st => st + ".csv").ToList();
        }
        internal List<string> InactiveHistoryFiles() { bool c; return InactiveHistoryFiles(out c); }

        /// <summary>History files of people not followed right now are kept in the same form (encrypted or not) as the rest.</summary>
        void ConvertIdleHistories()
        {
            var running = new HashSet<string>(people.Select(x => x.P.Id));
            var idle = S.People.Where(p => !running.Contains(p.Id)).Select(p => p.HistoryFile).ToList();
            // GW-21: also the histories no connection uses any more (an old connection's, one left after an import): they
            // are kept on this PC, so they are kept in the same form as the rest. A deletion that starts meanwhile wins.
            // The retention setting is not applied to those (NoRetention): they are never trimmed just because they were read.
            var inactive = new HashSet<string>(InactiveHistoryFiles().Where(f => !idle.Contains(f)));
            idle.AddRange(inactive);
            if (idle.Count == 0) return;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                foreach (var f in idle)
                    try { DataStore.ConvertIdle(f, inactive.Contains(f)); }
                    catch (Exception ex) { Log.E("Historial de persona: " + ex.Message); }
            });
        }

        /// <summary>Copies changed display/alarm settings to the other people.</summary>
        void SyncPeople() { foreach (var pr in people) pr.Sync(S); }

        /// <summary>Applies the main person's new connection (GW-15). change says how it differs from the committed one;
        /// choice what happens to the current history when the person followed may have changed (Identity).
        /// 1. GW-18: the old engine is stopped first (a poll still running is fenced off): no poll can pair the new connection
        ///    with the old history, or the old connection with the new one;
        /// 2. the new connection and the history it writes to are saved together in one atomic write of settings.json; if
        ///    that fails nothing changes, a new engine restarts on the old committed connection and history (readings it
        ///    could not write are carried to it), and false is returned (the draft stays for the user to retry or discard);
        /// 3. a new engine starts on the new connection and its bound history;
        /// 4. only then, and only if the user chose it, the old history is deleted (durably, reported on its own).</summary>
        internal bool CommitMainSource(PersonConfig draft, SourceChange change, HistoryChoice choice, out HistoryIntegrity.DeleteResult deleted)
        {
            deleted = null;
            string oldStem = HistoryIds.Stem(S.MainHistoryId);
            string newId = S.MainHistoryId ?? "";
            if (change == SourceChange.Identity && choice != HistoryChoice.Continue)
            {
                try { newId = HistoryIds.NewUnused(S, null); }
                catch (Exception ex) { Log.E("Nuevo historial: " + ex.GetType().Name); return false; }
            }
            bool resetSession = change == SourceChange.Identity || change == SourceChange.Credentials;
            StopMainEngine();
            bool ok = S.CommitSource(() =>
            {
                string state = S.LibreStateEnc, version = S.LibreVersion;
                string libreBound = S.LibreBoundEnc, medBound = S.MedBoundEnc;
                draft.ApplyTo(S);
                S.LibreStateEnc = resetSession ? "" : state; // the session of another account is never kept
                S.LibreVersion = version;
                // GW-20: the patient the provider bound is the committed one's; another person (or one not proven the same)
                // starts unbound, and the provider binds it again before any reading is taken in
                S.LibreBoundEnc = change == SourceChange.Identity ? "" : libreBound;
                S.MedBoundEnc = change == SourceChange.Identity ? "" : medBound;
                S.MainHistoryId = newId;
            });
            if (!ok)
            {
                StartMainEngine(); // the old committed connection and history, never the draft
                return false;
            }
            Log.I(HistoryIds.Stem(newId) != oldStem ? "Conexión cambiada: historial nuevo" : "Conexión cambiada: mismo historial");
            StartMainEngine();
            if (choice == HistoryChoice.SeparateAndDelete && HistoryIds.Stem(newId) != oldStem)
                deleted = DataStore.DeleteFiles(oldStem + ".csv", false);
            RefreshHistoryStatus();
            return true;
        }

        /// <summary>"Delete history" in General > Data: every history on this PC (GW-09, GW-17), the ones in use and the ones
        /// no connection uses any more, and, if the user says so, the recovery copies of damaged or unreadable history.
        /// Readings already measured are not downloaded again. Says exactly what was, was not, or may not have been deleted.</summary>
        internal void DeleteAllHistory()
        {
            var stores = HistoryStores();
            var stems = new HashSet<string>(stores.Select(x => x.Item3.StatusName), StringComparer.Ordinal);
            var inactive = HistoryIds.Inactive(S);
            var withArchives = HistoryIntegrity.HistoryStems();
            int copies = 0;
            bool copiesKnown = withArchives.Complete;
            foreach (var st in stems.Concat(withArchives.Names.Where(x => !stems.Contains(x))))
            {
                var a = HistoryIntegrity.ArchivesChecked(st);
                if (!a.Complete) copiesKnown = false;
                copies += a.Names.Count;
            }
            string q = I18n.T("¿Borrar todo el historial de glucosa guardado en este PC ({0} personas)?\n\nLas lecturas ya medidas no se volverán a descargar; las nuevas se guardarán a partir de ahora. Las copias que hayas exportado y las copias de seguridad de Windows o de la nube no se borran.", stores.Count);
            if (inactive.Names.Count > 0) q += "\n\n" + I18n.T("También se borran {0} historiales anteriores que ya no usa ninguna conexión.", inactive.Names.Count);
            if (!inactive.Complete || !withArchives.Complete) q += "\n\n" + I18n.T("No se ha podido leer entera la carpeta de datos: puede que algunos archivos no se borren.");
            bool archives;
            if (copiesKnown && copies == 0)
            {
                if (MessageBox.Show(this, q, "GlucoWin", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                archives = true;
            }
            else
            {
                // a count that could not be made is never taken as "none": the user still chooses (GW-17)
                string c = copiesKnown
                    ? I18n.T("También hay {0} copias de recuperación de historial dañado o ilegible.\n\nSí: borrar el historial y las copias de recuperación.\nNo: borrar el historial y conservar las copias.\nCancelar: no borrar nada.", copies)
                    : I18n.T("Puede haber copias de recuperación de historial dañado o ilegible (no se han podido contar).\n\nSí: borrar el historial y las copias de recuperación.\nNo: borrar el historial y conservar las copias.\nCancelar: no borrar nada.");
                var r = MessageBox.Show(this, q + "\n\n" + c, "GlucoWin", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button3);
                if (r == DialogResult.Cancel) return;
                archives = r == DialogResult.Yes;
            }
            var total = new HistoryIntegrity.DeleteResult();
            foreach (var st in stores) total.Add(st.Item3.Clear(archives));
            // histories no connection uses (their own files), and the recovery copies of ones that only left copies
            var others = new SortedSet<string>(inactive.Names, StringComparer.Ordinal);
            if (archives) foreach (var s in HistoryIntegrity.StemsWithArchives()) if (!stems.Contains(s)) others.Add(s);
            foreach (var o in others) total.Add(DataStore.DeleteFiles(o + ".csv", archives));
            if (!inactive.Complete || !withArchives.Complete) total.ListingIncomplete = true;
            Engine.PollNow(false);
            UpdateAll();
            RefreshHistoryStatus();
            ShowDeleteResult(total);
        }

        /// <summary>What a deletion did, in words, without paths or readings (GW-17): never "deleted" unless it was confirmed.</summary>
        internal void ShowDeleteResult(HistoryIntegrity.DeleteResult r)
        {
            var lines = new List<string>();
            if (r.MarkerFailed)
                lines.Add(I18n.T("No se pudo guardar en el disco el registro del borrado, así que parte del historial no se ha borrado. Comprueba que haya espacio en el disco y vuelve a intentarlo."));
            if (r.Problems > 0)
                lines.Add(I18n.T("{0} archivos del historial no se pudieron borrar y siguen en la carpeta de datos de GlucoWin. Cierra los programas que puedan estar usándolos y vuelve a intentarlo.", r.Problems));
            if (r.ListingIncomplete)
                lines.Add(I18n.T("No se pudo comprobar que se hayan borrado todos los archivos, porque la carpeta de datos no se pudo leer entera."));
            if (r.Pending)
                lines.Add(I18n.T("El borrado no ha terminado: GlucoWin lo reintentará (también al volver a abrirlo) y, mientras tanto, ese historial no se muestra ni se guarda."));
            else if (r.FinalizeFailed)
                lines.Add(I18n.T("Los archivos se han borrado, pero no se pudo marcar el borrado como terminado: se comprobará al volver a abrir GlucoWin."));
            if (lines.Count == 0) lines.Add(I18n.T("Historial borrado."));
            if (r.ArchivesKept > 0) lines.Add(I18n.T("Se conservan {0} copias de recuperación.", r.ArchivesKept));
            else if (r.ArchivesKept < 0) lines.Add(I18n.T("No se pudieron contar las copias de recuperación que se conservan."));
            MessageBox.Show(this, string.Join("\n\n", lines), "GlucoWin", MessageBoxButtons.OK, r.Complete ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
        }

        /// <summary>The white window (seen twice at start on a Windows preview build, not reproduced): the window was on
        /// screen but not drawn until it was opened again. If it stays undrawn for 3 seconds it is redrawn, and logged so
        /// that the next occurrence says when it happened and how the window was opened.</summary>
        void CheckDrawn()
        {
            if (!ShowGate.NeedsRedraw(Visible, WindowState == FormWindowState.Minimized, visibleSince, Gl.Now(), drawnSinceVisible)) return;
            drawnSinceVisible = true; // once per opening
            Log.I("Ventana principal sin dibujar 3 s después de abrirse" + (allowShow ? "" : " (no la abrió GlucoWin)") + ": se vuelve a dibujar");
            try { Invalidate(true); Update(); } catch { }
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (!Visible) return;
            visibleSince = Gl.Now();
            drawnSinceVisible = false;
        }

        void OnTick(object sender, EventArgs e)
        {
            tickCount++;
            overlay.ToggleFlash();
            if (tickCount % 2 == 0) { overlay.RenderIfChanged(); pg.UpdateSourceStatus(); CheckDrawn(); }
            if (tickCount % 10 == 0) { overlay.KeepOnTop(); InvalidateDash(); UpdateTray(); }
            if (tickCount % 60 == 0)
            {
                Alarms.Check(Engine.Store.Current);
                foreach (var pr in people.ToArray()) if (pr.P.UseAlarms) { pr.Sync(S); pr.Alarms.Check(pr.Engine.Store.Current); }
                CheckVisualEnd();
            }
        }

        void InvalidateDash()
        {
            if (hero != null) hero.Invalidate();
            if (peopleCard != null && !peopleCard.IsDisposed) peopleCard.Invalidate();
            sideStatus.Invalidate();
        }

        float shownMg = float.NaN, chartReveal = 1, statsReveal = 1;
        int animMg = -1;

        /// <summary>Count-up animation of the big value when a new reading arrives.</summary>
        void AnimateValue(bool fromLow)
        {
            var r = Engine.Store.Current;
            if (r == null) { shownMg = float.NaN; animMg = -1; return; }
            if (r.Mgdl == animMg && !fromLow) return;
            float from = fromLow || float.IsNaN(shownMg) ? r.Mgdl * 0.55f : shownMg;
            float to = r.Mgdl;
            animMg = r.Mgdl;
            if (!S.UiValueAnim) { shownMg = to; return; }
            Anim.Run("value", 800, p => { shownMg = from + (to - from) * (float)p; if (hero != null && !hero.IsDisposed) hero.Invalidate(); }, null);
        }

        void StartDashAnimations()
        {
            AnimateValue(true);
            RevealChart();
            RevealStats();
        }
        void RevealChart() { chartReveal = 0; Anim.Run("chart", 750, p => { chartReveal = (float)p; if (chartCard != null && !chartCard.IsDisposed) chartCard.Invalidate(); }, null); }
        void RevealStats() { statsReveal = 0; Anim.Run("stats", 700, p => { statsReveal = (float)p; if (statsCard != null && !statsCard.IsDisposed) statsCard.Invalidate(); }, null); }

        internal void UpdateAll()
        {
            AskMedUnitIfMismatch();
            AnimateValue(false);
            overlay.Render();
            InvalidateDash();
            if (chartCard != null) chartCard.Invalidate();
            if (statsCard != null) statsCard.Invalidate();
            if (dayCard != null) dayCard.Invalidate();
            pg.UpdateSourceStatus();
            UpdateTray();
        }

        /// <summary>The tray tooltip's sign for a value older than "Old value after" (FA02): it has no strike-through.</summary>
        internal const string OldMark = "\u231B";

        void UpdateTray()
        {
            if (exiting) return;
            var r = Engine.Store.Current;
            long now = Gl.Now();
            // FA02: a value older than "Old value after" is marked with an hourglass, so an old number never reads as fresh
            Func<Reading, string> mark = x => x != null && now - x.Time >= S.ObsoleteMin * 60000L ? OldMark : "";
            string txt = r == null ? I18n.T("GlucoWin: sin datos") :
                "GlucoWin " + mark(r) + Gl.Fmt(r.Mgdl, S.UseMmol) + " " + Gl.ArrowChar(r.Rate) + " " + Gl.FmtDelta(r.Delta, S.UseMmol) + " (" + Gl.Ago(r.Time, now) + ")";
            if (Engine.LastError != "" && r == null) txt = "GlucoWin: " + Engine.LastError;
            if (people.Count > 0)
            {
                // short form for everyone: the tooltip only holds 63 characters
                var sb = new System.Text.StringBuilder(r == null ? "GlucoWin: --" : (S.MainName != "" ? S.MainName : "GlucoWin") + " " + mark(r) + Gl.Fmt(r.Mgdl, S.UseMmol) + Gl.ArrowChar(r.Rate));
                foreach (var pr in people)
                {
                    var c = pr.Engine.Store.Current;
                    sb.Append(" · ").Append(pr.Name).Append(' ').Append(c == null ? "--" : mark(c) + Gl.Fmt(c.Mgdl, S.UseMmol) + Gl.ArrowChar(c.Rate));
                }
                txt = sb.ToString();
            }
            bool histProblem;
            HistoryStatusText(out histProblem);
            if (histProblem) txt = "⚠ " + I18n.T("Historial") + " · " + txt; // first, so it is never cut off
            if (txt.Length > 63) txt = txt.Substring(0, 63);
            tray.Text = txt;
            bool old = r != null && now - r.Time >= S.ObsoleteMin * 60000L;
            string key = S.TrayValueIcon + "|" + (r == null ? "" : r.Mgdl + "|" + old + "|" + S.UseMmol + "|" + S.ColorOk + S.ColorOut + S.ColorAlarm);
            if (key == lastTrayKey) return;
            lastTrayKey = key;
            if (S.TrayValueIcon && r != null)
            {
                IntPtr h;
                var ic = Draw.ValueIcon(Gl.Fmt(r.Mgdl, S.UseMmol), old ? Draw.C(S.ColorObsolete) : Draw.ValueColor(S, r.Mgdl), out h);
                tray.Icon = ic;
                if (trayIconHandle != IntPtr.Zero) Native.DestroyIcon(trayIconHandle);
                trayIconHandle = h;
            }
            else tray.Icon = Draw.AppIcon;
        }

        // ------------------------------------------------------------------ person shown on History, Statistics and Reports

        /// <summary>The person to show: wanted if that person is followed now, otherwise "" (the main person).</summary>
        internal static string ViewId(string wanted, IEnumerable<string> running, bool multi)
        {
            wanted = wanted ?? "";
            return multi && wanted != "" && running.Contains(wanted) ? wanted : "";
        }

        /// <summary>"-Name" for export file names, without characters Windows doesn't allow; "" for no name.</summary>
        internal static string FileTag(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "";
            var bad = System.IO.Path.GetInvalidFileNameChars();
            var s = new string(name.Trim().Where(c => !bad.Contains(c)).ToArray()).Trim();
            return s == "" ? "" : "-" + s;
        }

        /// <summary>The followed person shown on History, Statistics and Reports, or null for the main person.</summary>
        PersonRunner ViewRunner
        {
            get
            {
                var running = people.ToArray();
                string id = ViewId(S.DashPerson, running.Select(p => p.P.Id), S.MultiEnabled);
                return id == "" ? null : running.FirstOrDefault(p => p.P.Id == id);
            }
        }

        /// <summary>The history the History graph, Statistics and Reports read.</summary>
        internal DataStore ViewStore { get { var pr = ViewRunner; return pr != null ? pr.Engine.Store : Engine.Store; } }

        /// <summary>The name of the person shown ("" when the main person has no name).</summary>
        internal string ViewName { get { var pr = ViewRunner; return pr != null ? pr.Name : S.MainName ?? ""; } }

        /// <summary>The person's name for export file names, only when other people are followed.</summary>
        string ViewFileTag { get { return people.Count > 0 ? FileTag(ViewName) : ""; } }

        /// <summary>The people followed, as set up (the same ones as the People card): the Dashboard is built before they start.</summary>
        List<PersonConfig> DashPeople()
        {
            return S.MultiEnabled ? S.People.Where(x => x.Enabled && !string.IsNullOrEmpty(x.Source)).ToList() : new List<PersonConfig>();
        }

        /// <summary>The "Showing:" row above the Dashboard cards, only when other people are followed.</summary>
        Control PersonPicker()
        {
            var shown = DashPeople();
            var pick = new DarkCombo { Width = Theme.S(240) };
            var items = new List<UiItem> { new UiItem("", S.MainName != "" ? S.MainName : I18n.T("Persona principal")) };
            foreach (var pc in shown) items.Add(new UiItem(pc.Id, string.IsNullOrEmpty(pc.Name) ? I18n.T("Persona") : pc.Name));
            foreach (var it in items) pick.Items.Add(it);
            string cur = ViewId(S.DashPerson, shown.Select(x => x.Id), true);
            pick.SelectedItem = items.FirstOrDefault(i => i.Key == cur) ?? items[0];
            pick.SelectedIndexChanged += delegate
            {
                var it = pick.SelectedItem as UiItem;
                if (it == null || it.Key == (S.DashPerson ?? "")) return;
                S.DashPerson = it.Key;
                S.Save();
                RevealChart();
                RevealStats();
                if (dayCard != null && !dayCard.IsDisposed) dayCard.Invalidate();
            };
            var lbl = new Label { Text = I18n.T("Mostrando:"), AutoSize = true, ForeColor = Theme.Dim, Font = Theme.Base, BackColor = Color.Transparent,
                Margin = new Padding(0, Theme.S(8), Theme.S(8), 0) };
            var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = Color.Transparent, Margin = new Padding(0) };
            row.Controls.Add(lbl);
            row.Controls.Add(pick);
            return row;
        }

        // ------------------------------------------------------------------ dashboard
        Control Dashboard()
        {
            if (dayPop != null) dayPop.Close(); // the readings card goes back before the Dashboard is built again
            var p = new Page(I18n.T("Panel"), null);
            p.MaxContent = 1400;
            if (DashPeople().Count > 0) p.Controls.Add(PersonPicker());
            // all cards sit in one panel laid out to fit the window: value, people and History on the left, Statistics on the right
            dashRow = new DBPanel { BackColor = Color.Transparent, Margin = new Padding(0, Theme.S(8), 0, 0) };
            p.Controls.Add(dashRow);
            hero = new DBPanel { Height = Theme.S(Theme.Mecha ? 236 : 196), BackColor = Color.Transparent };
            hero.Paint += PaintHero;
            dashRow.Controls.Add(hero);
            heroBase = hero.Height;
            heroNeed = 0;
            dashPage = p;

            peopleCard = null;
            int np = S.MultiEnabled ? S.People.Count(x => x.Enabled && !string.IsNullOrEmpty(x.Source)) : 0;
            if (np > 0)
            {
                peopleCard = new DBPanel { Height = Theme.S(62) + np * Theme.S(52), BackColor = Color.Transparent };
                peopleCard.Paint += PaintPeople;
                dashRow.Controls.Add(peopleCard);
            }

            chartCard = new DBPanel { Height = Theme.S(400), BackColor = Color.Transparent };
            // CSV export at the far right of the History card: the same download icon as on the Reports card
            var exp = new IconBtn("\uE896", delegate { ExportCsv(); }) { Size = new Size(Theme.S(30), Theme.S(30)) };
            new ToolTip().SetToolTip(exp, I18n.T("Exportar a CSV"));
            AddRangePicker(chartCard, I18n.T("Historial"), () => S.ChartHours, h => { S.ChartHours = h; S.Save(); RevealChart(); }, 6, new Control[] { exp });
            chartCard.Paint += PaintChartCard;
            chartCard.MouseMove += (s, e) => { if (e.X != chartHoverX) { chartHoverX = e.X; chartCard.Invalidate(); } };
            chartCard.MouseLeave += delegate { chartHoverX = -1; chartCard.Invalidate(); };
            dashRow.Controls.Add(chartCard);

            statsCard = new DBPanel { Height = Theme.S(250), BackColor = Color.Transparent };
            AddRangePicker(statsCard, I18n.T("Estadísticas"), () => S.StatsHours, h => { S.StatsHours = h; S.Save(); RevealStats(); }, 24, new Control[0]);
            statsCard.Paint += PaintStats;
            statsCard.MouseMove += (s, e) =>
            {
                if (e.Location == statsHover) return;
                statsHover = e.Location;
                statsCard.Cursor = statsInfo.Any(x => x.Item1.Contains(e.Location)) ? Cursors.Help : Cursors.Default;
                statsCard.Invalidate();
            };
            statsCard.MouseLeave += delegate { statsHover = new Point(-1, -1); statsCard.Invalidate(); };
            dashRow.Controls.Add(statsCard);
            BuildDayCard();
            p.Resize += delegate { LayoutDashboard(p); };
            // A size change can show a scrollbar for a moment (e.g. restoring from maximized while the cards still have their
            // big size), which shrinks the usable area; lay out again once it settles so no scrollbar is left behind.
            bool relayoutQueued = false;
            p.ClientSizeChanged += delegate
            {
                if (relayoutQueued || !p.IsHandleCreated) return;
                relayoutQueued = true;
                p.BeginInvoke((Action)(() =>
                {
                    relayoutQueued = false;
                    if (p.IsDisposed) return;
                    LayoutDashboard(p);
                    p.PerformLayout();
                    if (p.HorizontalScroll.Visible || p.VerticalScroll.Visible) { LayoutDashboard(p); p.PerformLayout(); }
                }));
            };
            p.Fit();
            LayoutDashboard(p);
            return p;
        }

        DBPanel dashRow;
        Page dashPage;
        int heroBase, heroNeed;

        /// <summary>Sizes the Dashboard cards to the window so nothing needs scrolling: Statistics is a full-height column on the
        /// right; on the left the value card (and people) keep their height and the History chart takes the rest. Only a window
        /// too small for the minimum sizes scrolls; a very narrow one stacks Statistics under History.</summary>
        void LayoutDashboard(Page p)
        {
            if (dashRow == null || dashRow.IsDisposed) return;
            int W = p.ContentWidth, gap = Theme.S(20);
            int top = p.Padding.Top + dashRow.Margin.Top;
            foreach (Control c in p.Controls) { if (c == dashRow) break; top += c.Height + c.Margin.Vertical; }
            int avail = p.ClientSize.Height - top - p.Padding.Bottom - Theme.S(4);
            bool side = W >= Theme.S(640);
            int sw = side ? Math.Max(Theme.S(304), Math.Min(Theme.S(440), W * 33 / 100)) : W; // wide enough for the reports header on one row
            int lw = side ? W - sw - gap : W;
            int hh = Math.Max(heroBase, heroNeed);
            hero.SetBounds(0, 0, lw, hh);
            int y = hh + gap, H;
            if (peopleCard != null && !peopleCard.IsDisposed) { peopleCard.SetBounds(0, y, lw, peopleCard.Height); y += peopleCard.Height + gap; }
            if (side)
            {
                // right column: Statistics on top and the reports card below it, about half the height each (Statistics more
                // when it needs it); below these minimums the page scrolls
                int statsMin = (int)Math.Ceiling(StatsMinHeight(sw)), dayMin = Theme.S(220);
                H = Math.Max(avail, Math.Max(y + Theme.S(240), statsMin + gap + dayMin));
                chartCard.SetBounds(0, y, lw, H - y);
                int sh = Math.Max(statsMin, (H - gap) / 2), dh = H - gap - sh;
                statsCard.SetBounds(lw + gap, 0, sw, sh);
                dayCardSlot.SetBounds(lw + gap, H - dh, sw, dh);
            }
            else
            {
                RectangleF a, b, c, d;
                int ch = Theme.S(360), need = (int)StatsLayout(W, 0, out a, out b, out c, out d), dh = Theme.S(300);
                chartCard.SetBounds(0, y, lw, ch);
                statsCard.SetBounds(0, y + ch + gap, W, need);
                dayCardSlot.SetBounds(0, y + ch + gap + need + gap, W, dh);
                H = y + ch + gap + need + gap + dh;
            }
            dashRow.Size = new Size(W, H);
        }

        /// <summary>Range picker at the top right of a Dashboard card: buttons for 3 h ... 7 days, a "More" list with the longer
        /// ranges the kept history allows, and in a narrow window one list with every range instead. get/set read and store the
        /// chosen hours (-1 = all); a stored value that is not offered becomes fallback. right: optional buttons at the far right,
        /// alternatives from widest to narrowest (the widest that fits beside the title is shown).</summary>
        void AddRangePicker(DBPanel card, string title, Func<int> get, Action<int> set, int fallback, Control[] right)
        {
            var longs = LongRanges();
            var allHours = RangeHours.Concat(longs).ToArray();
            if (Array.IndexOf(allHours, get()) < 0) set(fallback); // e.g. the old 4 h chart default, or a range longer than the history now kept
            var seg = new Segmented(RangeHours.Select(RangeName).ToArray(), Array.IndexOf(RangeHours, get()));
            card.Controls.Add(seg);
            Func<string[], DarkCombo> combo = names =>
            {
                var c = new DarkCombo { Anchor = AnchorStyles.Top | AnchorStyles.Left, Visible = false };
                c.Items.AddRange(names.Select(n => (object)new UiItem(n, n)).ToArray());
                c.Width = names.Max(n => TextRenderer.MeasureText(n, c.Font).Width) + Theme.S(48);
                card.Controls.Add(c);
                return c;
            };
            var more = longs.Length > 0 ? combo(new[] { I18n.T("Más") }.Concat(longs.Select(RangeName)).ToArray()) : null;
            var all = combo(allHours.Select(RangeName).ToArray()); // replaces buttons and "More" when the window is narrow
            bool syncing = false;
            Action sync = () =>
            {
                syncing = true;
                seg.SetSelected(Array.IndexOf(RangeHours, get()));
                if (more != null) more.SelectedIndex = Array.IndexOf(longs, get()) + 1; // 0 = "More" when a button range is chosen
                all.SelectedIndex = Array.IndexOf(allHours, get());
                syncing = false;
            };
            Action<int> choose = h =>
            {
                if (syncing) return;
                if (h != get()) set(h);
                sync();
            };
            sync();
            seg.Changed += i => choose(RangeHours[i]);
            if (more != null) more.SelectedIndexChanged += delegate { if (more.SelectedIndex > 0) choose(longs[more.SelectedIndex - 1]); else choose(get()); };
            all.SelectedIndexChanged += delegate { if (all.SelectedIndex >= 0) choose(allHours[all.SelectedIndex]); };

            foreach (var b in right) { b.Visible = false; card.Controls.Add(b); }
            int titleRight = Theme.S(22) + TextRenderer.MeasureText(title, Theme.Section).Width + Theme.S(12);
            card.Resize += delegate
            {
                int edge = card.Width - Theme.S(18), gap = Theme.S(8), mid = Theme.S(14) + seg.Height / 2;
                // widest layout that fits beside the title: [buttons][More][widest right button], narrower right buttons, then [range list][narrowest]
                int pickers = seg.Width + gap + (more != null ? more.Width + gap : 0);
                int narrowest = right.Length > 0 ? right[right.Length - 1].Width : -gap;
                bool narrow = edge - pickers - narrowest < titleRight;
                var btn = right.Length == 0 ? null : narrow ? right[right.Length - 1] : right.FirstOrDefault(b => edge - pickers - b.Width >= titleRight) ?? right[right.Length - 1];
                foreach (var b in right) b.Visible = b == btn;
                seg.Visible = !narrow;
                if (more != null) more.Visible = !narrow;
                all.Visible = narrow;
                int x = edge;
                if (btn != null) { btn.Location = new Point(edge - btn.Width, mid - btn.Height / 2); x = btn.Left - gap; }
                if (narrow) all.Location = new Point(x - all.Width, mid - all.Height / 2);
                else
                {
                    if (more != null) { more.Location = new Point(x - more.Width, mid - more.Height / 2); x = more.Left - gap; }
                    seg.Location = new Point(x - seg.Width, Theme.S(14));
                }
            };
        }

        /// <summary>Saves the readings of the range selected on the History chart (all people) as a CSV file chosen by the user.
        /// Uses the regional list separator and decimal mark so it opens directly in Excel.</summary>
        void ExportCsv()
        {
            long now = Gl.Now(), from = S.ChartHours > 0 ? now - S.ChartHours * 3600000L : 0; // "All": everything stored
            string range = RangeTag(S.ChartHours);
            bool multi = S.MultiEnabled && people.Count > 0;
            var sets = new List<KeyValuePair<string, List<GlucoseValue>>>();
            sets.Add(new KeyValuePair<string, List<GlucoseValue>>(S.MainName != "" ? S.MainName : I18n.T("Persona principal"), Engine.Store.Range(from, now)));
            if (multi) foreach (var pr in people.ToArray()) sets.Add(new KeyValuePair<string, List<GlucoseValue>>(pr.Name, pr.Engine.Store.Range(from, now)));
            int n = sets.Sum(x => x.Value.Count);
            if (n == 0) { MessageBox.Show(this, I18n.T("No hay lecturas para exportar."), "GlucoWin"); return; }

            using (var dlg = new SaveFileDialog { Filter = I18n.T("Historial") + " (*.csv)|*.csv", Title = I18n.T("Guardar una copia SIN CIFRAR del historial"), FileName = "GlucoWin-" + DateTime.Now.ToString("yyyy-MM-dd") + "-" + range + ".csv" })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    SafeExport.WriteText(dlg.FileName, BuildCsv(sets, multi, System.Globalization.CultureInfo.CurrentCulture));
                    Log.I("Historial exportado a CSV: " + n + " lecturas");
                    MessageBox.Show(this, I18n.T("Se exportaron {0} lecturas a:\n{1}", n, dlg.FileName), "GlucoWin");
                }
                catch (ExportRefusedException ex) { MessageBox.Show(this, ex.UserMessage, "GlucoWin", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
                catch (Exception ex)
                {
                    Log.E("Export CSV: " + ex.GetType().Name);
                    MessageBox.Show(this, I18n.T("No se pudo exportar: ") + ex.Message, "GlucoWin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }

        /// <summary>CSV text: date and time (local), [person], mg/dL, mmol/L; one line per reading, oldest first per person.</summary>
        internal static string BuildCsv(List<KeyValuePair<string, List<GlucoseValue>>> sets, bool withPerson, System.Globalization.CultureInfo ci)
        {
            string sep = ci.TextInfo.ListSeparator;
            if (string.IsNullOrEmpty(sep) || sep == ci.NumberFormat.NumberDecimalSeparator) sep = sep == "," || string.IsNullOrEmpty(sep) ? ";" : ",";
            Func<string, string> q = s => Safe.CsvCell(s, ci, sep); // quoted, and text that looks like a formula stays text
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var sb = new System.Text.StringBuilder();
            sb.Append(q(I18n.T("Fecha y hora")));
            if (withPerson) sb.Append(sep).Append(q(I18n.T("Persona")));
            sb.Append(sep).Append("mg/dL").Append(sep).Append("mmol/L").Append("\r\n");
            foreach (var set in sets)
                foreach (var v in set.Value)
                {
                    sb.Append(DateTimeOffset.FromUnixTimeMilliseconds(v.Time).LocalDateTime.ToString("yyyy-MM-dd HH:mm:ss", inv));
                    if (withPerson) sb.Append(sep).Append(q(set.Key));
                    sb.Append(sep).Append(v.Mgdl.ToString(inv));
                    sb.Append(sep).Append(q((v.Mgdl / Gl.Factor).ToString("0.0", ci)));
                    sb.Append("\r\n");
                }
            return sb.ToString();
        }

        DBPanel peopleCard;

        /// <summary>Dashboard card with the other followed people: value, trend, delta, age and a small chart.</summary>
        void PaintPeople(object sender, PaintEventArgs e)
        {
            var g = e.Graphics;
            CardBg(g, peopleCard);
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            Txt(g, Theme.Mecha ? I18n.T("Personas").ToUpperInvariant() : I18n.T("Personas"), Theme.Section, Theme.Fg, Theme.S(22), Theme.S(18));
            long now = Gl.Now();
            float y = Theme.S(56), rowH = Theme.S(52), w = peopleCard.Width;
            using (var fVal = Theme.Semi(17f))
            using (var div = new Pen(Theme.Border))
                foreach (var pr in people.ToArray())
                {
                    var r = pr.Engine.Store.Current;
                    bool old = r == null || now - r.Time >= S.ObsoleteMin * 60000L;
                    Color vc = r == null || old ? Draw.C(S.ColorObsolete) : Draw.ValueColor(S, r.Mgdl);
                    g.DrawLine(div, Theme.S(22), y, w - Theme.S(22), y);
                    float cy = y + rowH / 2;
                    Txt(g, pr.Name, Theme.Bold, Theme.Fg, Theme.S(24), cy - Theme.Bold.Height / 2f);
                    float vx = Math.Max(Theme.S(190), w * 0.24f);
                    string v = r == null ? "---" : Gl.Fmt(r.Mgdl, S.UseMmol);
                    Txt(g, v, fVal, vc, vx, cy - fVal.Height / 2f);
                    float vw = TextRenderer.MeasureText(v, fVal).Width;
                    if (r != null && !old && now - r.Time < 5 * 60000)
                        Draw.Arrow(g, new RectangleF(vx + vw + Theme.S(2), cy - Theme.S(11), Theme.S(22), Theme.S(22)), r.Rate, vc, false);
                    string sub = pr.Engine.LastError != "" && r == null ? pr.Engine.LastError
                        : r == null ? I18n.T("Conectando...") : Gl.FmtDelta(r.Delta, S.UseMmol) + "   ·   " + I18n.T("hace {0}", Gl.Ago(r.Time, now));
                    TextRenderer.DrawText(g, sub, Theme.Base, new Rectangle((int)(vx + vw + Theme.S(36)), (int)(cy - Theme.Base.Height / 2f), (int)(w * 0.36f), Theme.Base.Height + 2),
                        pr.Engine.LastError != "" && r == null ? Theme.Danger : Theme.Dim, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                    // mini chart of the last 3 hours
                    float cw = Math.Min(Theme.S(240), w * 0.26f), cx = w - cw - Theme.S(26);
                    var vals = pr.Engine.Store.Range(now - 3 * 3600000L, now);
                    if (vals.Count > 1 && cx > vx + vw + Theme.S(200))
                        Draw.Chart(g, new RectangleF(cx, y + Theme.S(8), cw, rowH - Theme.S(16)), vals, now - 3 * 3600000L, now, S, false, null, Color.Empty, Color.Empty);
                    y += rowH;
                }
        }

        static void CardBg(Graphics g, Control c)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var p = Theme.Round(new RectangleF(0, 0, c.Width - 1, c.Height - 1), Theme.S(12)))
            {
                using (var b = new SolidBrush(Theme.CardFill)) g.FillPath(b, p);
                using (var pen = new Pen(Theme.Border)) g.DrawPath(pen, p);
            }
            if (Theme.Mecha) Theme.MechaCorners(g, new RectangleF(0, 0, c.Width - 1, c.Height - 1), Theme.S(12));
        }

        /// <summary>Mecha: moving warning stripes with a message at the bottom of the big value card.</summary>
        void MechaAlert(Graphics g, string msg, Color col)
        {
            float bh = Theme.S(26), by = hero.Height - bh - Theme.S(14), bx = Theme.S(14), bw = hero.Width - Theme.S(28);
            double t = (DateTime.Now - mechaStart).TotalSeconds;
            using (var clip = Theme.Chamfer(new RectangleF(bx, by, bw, bh), Theme.S(8)))
            {
                g.SetClip(clip);
                using (var b = new SolidBrush(Color.FromArgb(200, 15, 10, 4))) g.FillPath(b, clip);
                float sw = Theme.S(16), off = (float)(t * Theme.S(40) % (sw * 2));
                using (var yb = new SolidBrush(Color.FromArgb(230, col)))
                    for (float x = bx - bh - sw * 2 + off; x < bx + bw + bh; x += sw * 2)
                        g.FillPolygon(yb, new[] { new PointF(x, by + bh), new PointF(x + sw, by + bh), new PointF(x + sw + bh, by), new PointF(x + bh, by) });
                g.ResetClip();
            }
            bool on = ((int)(t * 2.5)) % 2 == 0;
            using (var f = Theme.Named("Bahnschrift SemiBold Condensed", 12.5f) ?? new Font("Segoe UI", 10f, FontStyle.Bold))
            {
                var sz = g.MeasureString(msg, f);
                float tx = bx + (bw - sz.Width) / 2;
                using (var b = new SolidBrush(Color.FromArgb(235, 12, 8, 2))) g.FillRectangle(b, tx - Theme.S(12), by + Theme.S(2), sz.Width + Theme.S(24), bh - Theme.S(4));
                using (var b = new SolidBrush(on ? col : Color.FromArgb(150, col))) g.DrawString(msg, f, b, tx, by + (bh - sz.Height) / 2);
            }
        }

        readonly DateTime mechaStart = DateTime.Now;
        System.Windows.Forms.Timer mechaTimer;
        bool heroAlert;

        /// <summary>Fast repaint for the mecha animations (side signal, warning band); off in other themes.</summary>
        void UpdateMechaTimer()
        {
            bool need = Theme.Mecha && Anim.Enabled;
            if (need && mechaTimer == null)
            {
                mechaTimer = new System.Windows.Forms.Timer { Interval = 50 };
                mechaTimer.Tick += delegate
                {
                    if (!Visible || WindowState == FormWindowState.Minimized) return;
                    sideStatus.Invalidate(new Rectangle(0, Theme.S(60), sideStatus.Width, Theme.S(30)));
                    if (heroAlert && hero != null && !hero.IsDisposed && current == 0) hero.Invalidate(new Rectangle(0, hero.Height - Theme.S(46), hero.Width, Theme.S(46)));
                };
            }
            if (mechaTimer != null) mechaTimer.Enabled = need;
        }

        /// <summary>True while the report is drawn for the PDF: text is smoothed in grey and scales with the page.</summary>
        static bool Printing;

        /// <summary>The size the report is drawn at: the card's, or the PDF's fixed landscape size while printing.</summary>
        Size dayPrintSize = Size.Empty;
        int DayW { get { return dayPrintSize.IsEmpty ? dayCard.Width : dayPrintSize.Width; } }
        int DayH { get { return dayPrintSize.IsEmpty ? dayCard.Height : dayPrintSize.Height; } }

        static void Txt(Graphics g, string s, Font f, Color c, float x, float y)
        {
            if (Printing) { using (var b = new SolidBrush(c)) g.DrawString(s, f, b, x, y, StringFormat.GenericTypographic); return; }
            TextRenderer.DrawText(g, s, f, new Point((int)x, (int)y), c, TextFormatFlags.NoPadding);
        }

        void PaintHero(object sender, PaintEventArgs e)
        {
            var g = e.Graphics;
            CardBg(g, hero);
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            var r = Engine.Store.Current;
            long now = Gl.Now();
            bool old = r == null || now - r.Time >= S.ObsoleteMin * 60000L;
            Color vc = r == null || old ? Draw.C(S.ColorObsolete) : Draw.ValueColor(S, r.Mgdl);
            string val = r == null ? "---" : Gl.Fmt(float.IsNaN(shownMg) ? r.Mgdl : Math.Max(Gl.Min, (int)Math.Round(shownMg)), S.UseMmol);

            float x = Theme.S(30), y = Theme.S(26), blockRight = x;
            if (people.Count > 0 && S.MainName != "") Txt(g, S.MainName, Theme.Bold, Theme.Accent, x + Theme.S(4), Theme.S(12));
            using (var f = new Font(Theme.Semi(10f).FontFamily, Theme.S(76), Theme.UiFont == "Segoe UI" ? FontStyle.Regular : FontStyle.Bold, GraphicsUnit.Pixel))
            using (var b = new SolidBrush(vc))
            {
                var sz = g.MeasureString(val, f, PointF.Empty, StringFormat.GenericTypographic);
                g.DrawString(val, f, b, x, y, StringFormat.GenericTypographic);
                if (old && r != null)
                    using (var pen = new Pen(vc, Theme.S(4))) g.DrawLine(pen, x, y + sz.Height * 0.58f, x + sz.Width, y + sz.Height * 0.58f);
                float ax = x + sz.Width + Theme.S(14);
                blockRight = ax + Theme.S(64);
                if (r != null && !old && now - r.Time < 5 * 60000)
                    Draw.Arrow(g, new RectangleF(ax, y + Theme.S(10), Theme.S(64), Theme.S(64)), r.Rate, vc, false);
                Txt(g, Gl.Unit(S.UseMmol), Theme.Base, Theme.Dim, x + Theme.S(4), y + sz.Height + Theme.S(10));
                if (r != null)
                {
                    string sub = Gl.FmtDelta(r.Delta, S.UseMmol) + " " + Gl.Unit(S.UseMmol) + (S.FiveMinDelta ? I18n.T(" / 5 min") : I18n.T(" / min")) + "   ·   " + I18n.T("hace {0}", Gl.Ago(r.Time, now));
                    Txt(g, sub, Theme.Bold, Theme.Fg, x + Theme.S(4), y + sz.Height + Theme.S(34));
                    blockRight = Math.Max(blockRight, x + Theme.S(4) + TextW(sub, Theme.Bold));
                }
            }

            // details column; when the card is narrow (Dashboard with the Statistics column) each label goes above its value
            float labelW = Math.Max(Theme.S(130), new[] { "Hora del valor", "Fuente", "Sensor", "IOB / COB", "Estado", "Alarmas" }.Max(k => TextW(I18n.T(k), Theme.Base)) + Theme.S(18));
            float dx = Math.Max(blockRight + Theme.S(48), Math.Min(Math.Max(Theme.S(420), hero.Width * 0.48f), hero.Width - Theme.S(20) - labelW - Theme.S(260)));
            bool stack = hero.Width - dx - labelW - Theme.S(20) < Theme.S(220);
            float dy = stack ? Theme.S(20) : Theme.S(28), lh = stack ? Theme.S(42) : Theme.S(28);
            using (var div = new Pen(Theme.Border)) g.DrawLine(div, dx - Theme.S(28), Theme.S(24), dx - Theme.S(28), hero.Height - Theme.S(24));
            Action<string, string, Color> L = (k, v, c) =>
            {
                if (stack)
                {
                    // a long value (e.g. the status) wraps onto a second line rather than being cut
                    Txt(g, k, Theme.Small, Theme.Dim, dx, dy);
                    int vw = (int)(hero.Width - dx - Theme.S(16)), line = TextRenderer.MeasureText("Ag", Theme.Base, Size.Empty, TextFormatFlags.NoPadding).Height;
                    var fl = TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding;
                    int vh = Math.Min(2 * line, TextRenderer.MeasureText(v, Theme.Base, new Size(vw, 0), fl).Height);
                    TextRenderer.DrawText(g, v, Theme.Base, new Rectangle((int)dx, (int)(dy + Theme.S(17)), vw, vh), c, fl);
                    dy += vh - line;
                }
                else
                {
                    Txt(g, k, Theme.Base, Theme.Dim, dx, dy);
                    TextRenderer.DrawText(g, v, Theme.Base, new Rectangle((int)(dx + labelW), (int)dy, (int)(hero.Width - dx - labelW - Theme.S(20)), (int)lh), c, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                }
                dy += lh;
            };
            if (r != null)
            {
                L(I18n.T("Hora del valor"), Gl.T(r.Time) + (S.ShowOtherUnit ? "   ·   " + Gl.Fmt(r.Mgdl, !S.UseMmol) + " " + Gl.Unit(!S.UseMmol) : ""), Theme.Fg);
                L(I18n.T("Fuente"), r.Source + (string.IsNullOrEmpty(r.Patient) ? "" : " · " + r.Patient), Theme.Fg);
                if (r.SensorStart > 0)
                {
                    var age = TimeSpan.FromMilliseconds(now - r.SensorStart);
                    L(I18n.T("Sensor"), I18n.T("{0} días {1} h", (int)age.TotalDays, age.Hours) + (string.IsNullOrEmpty(r.Serial) ? "" : " · " + r.Serial), Theme.Fg);
                }
                if (!float.IsNaN(r.Iob) || !float.IsNaN(r.Cob))
                    L(I18n.T("IOB / COB"), (float.IsNaN(r.Iob) ? "--" : r.Iob.ToString("0.00") + " U") + "  /  " + (float.IsNaN(r.Cob) ? "--" : r.Cob.ToString("0") + " g"), Theme.Fg);
            }
            if (Engine.LastError != "") L(I18n.T("Estado"), Engine.LastError, Theme.Danger);
            else L(I18n.T("Estado"), Engine.LastPoll > 0 ? I18n.T("Conectado · última consulta {0}", Gl.T(Gl.Local(Engine.LastPoll), true)) : I18n.T("Conectando..."), Theme.Ok);
            if (Alarms.SnoozeUntil > now) L(I18n.T("Alarmas"), I18n.T("Pospuestas hasta las {0}", Gl.T(Alarms.SnoozeUntil)), Theme.Warn);

            // stacked details may need a taller card: ask the Dashboard to lay out again
            int need = stack ? (int)(dy + Theme.S(12)) : 0;
            if (need != heroNeed) { heroNeed = need; if (dashPage != null) BeginInvoke((Action)(() => LayoutDashboard(dashPage))); }

            heroAlert = false;
            if (Theme.Mecha && r != null && !old)
            {
                if (r.Mgdl <= S.Alarm(AlarmTypes.Low).Threshold) { heroAlert = true; MechaAlert(g, I18n.T("ALERTA: GLUCOSA BAJA"), Color.FromArgb(255, 70, 60)); }
                else if (r.Mgdl >= S.Alarm(AlarmTypes.High).Threshold) { heroAlert = true; MechaAlert(g, I18n.T("ALERTA: GLUCOSA ALTA"), Theme.Orange); }
            }
        }

        void PaintChartCard(object sender, PaintEventArgs e)
        {
            var g = e.Graphics;
            CardBg(g, chartCard);
            Txt(g, I18n.T("Historial"), Theme.Section, Theme.Fg, Theme.S(22), Theme.S(18));
            long now = Gl.Now();
            long from = ChartFrom(now);
            var vals = ViewStore.Range(from, now);
            var rc = new RectangleF(Theme.S(16), Theme.S(62), chartCard.Width - Theme.S(36), chartCard.Height - Theme.S(76));
            if (chartReveal < 1) g.SetClip(new RectangleF(0, 0, rc.X + Theme.S(50) + (rc.Width - Theme.S(50)) * chartReveal, chartCard.Height));
            chartMap = new ChartMap();
            using (var f = Theme.F(8.5f, FontStyle.Regular))
                Draw.Chart(g, rc, vals, from, now + 5 * 60000, S, true, f, Theme.Border, Theme.Dim, chartMap);
            g.ResetClip();
            if (vals.Count == 0)
                Txt(g, I18n.T("Sin datos en este periodo"), Theme.Base, Theme.Dim, rc.X + rc.Width / 2 - Theme.S(80), rc.Y + rc.Height / 2);
            else if (chartReveal >= 1) PaintChartHover(g, chartMap, chartHoverX);
        }

        ChartMap chartMap;
        int chartHoverX = -1;

        /// <summary>Mouse over the History chart: marks the nearest reading (line + dot) and shows its value and time.
        /// On long ranges each point is an average, so the label also gives that period's lowest and highest reading.</summary>
        void PaintChartHover(Graphics g, ChartMap m, int hoverX)
        {
            if (hoverX < 0 || m == null || m.Points == null || m.Points.Count == 0 || m.To <= m.From) return;
            if (hoverX < m.Left || hoverX > m.Right) return;
            long t = m.From + (long)((hoverX - m.Left) / (m.Right - m.Left) * (m.To - m.From));
            int lo = 0, hi = m.Points.Count - 1;
            while (lo < hi) { int mid = (lo + hi) / 2; if (m.Points[mid].Time < t) lo = mid + 1; else hi = mid; }
            int i = lo;
            if (i > 0 && Math.Abs(m.Points[i - 1].Time - t) < Math.Abs(m.Points[i].Time - t)) i--;
            var p = m.Points[i];
            float px = m.X(p.Time), py = m.PointY(i);
            if (Math.Abs(px - hoverX) > Theme.S(24)) return; // no reading near the mouse (a gap in the data)

            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var pen = new Pen(Color.FromArgb(140, Theme.Dim), 1) { DashStyle = DashStyle.Dash })
                g.DrawLine(pen, px, m.Top, px, m.Bottom);
            Color vc = Draw.ValueColor(S, p.Mgdl);
            float r = Theme.S(5);
            using (var b = new SolidBrush(vc)) g.FillEllipse(b, px - r, py - r, 2 * r, 2 * r);
            using (var pen = new Pen(Theme.CardFill, Theme.S(2))) g.DrawEllipse(pen, px - r, py - r, 2 * r, 2 * r);

            bool avg = m.Lo != null && m.Hi != null && i < m.Lo.Count;
            bool multiDay = m.To - m.From > 26 * 3600000L;
            var dt = Gl.Local(p.Time);
            string val = m.ValueText(i, S.UseMmol) + " " + Gl.Unit(S.UseMmol); // GW-CALC-19: an average from its exact mean
            if (avg) val = I18n.T("Media") + " " + val;
            string when = multiDay ? dt.ToString("ddd d MMM") + (avg && m.To - m.From > 8 * 24 * 3600000L ? "" : "  " + Gl.T(p.Time)) : Gl.T(p.Time);
            string range = avg ? Gl.Fmt(m.Lo[i].Mgdl, S.UseMmol) + " – " + Gl.Fmt(m.Hi[i].Mgdl, S.UseMmol) : null;

            DrawTip(g, px, py, RectangleF.FromLTRB(m.Left, m.Top, m.Right, m.Bottom), vc, val, when, range);
        }

        /// <summary>Hover label next to the point (ax, ay), kept inside bounds: the first line in semibold and the given colour,
        /// the others small and dim (null lines are skipped). Placed above-right; flips left or below near an edge.</summary>
        static void DrawTip(Graphics g, float ax, float ay, RectangleF bounds, Color first, params string[] lines)
        {
            var ls = lines.Where(l => l != null).ToArray();
            if (ls.Length == 0) return;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var fv = Theme.Semi(11f))
            {
                float padX = Theme.S(10), padY = Theme.S(7), lineGap = Theme.S(2);
                float h1 = fv.GetHeight(g), h2 = Theme.Small.GetHeight(g);
                float bw = ls.Select((l, i) => TextW(l, i == 0 ? fv : Theme.Small)).Max() + 2 * padX;
                float bh = h1 + (ls.Length - 1) * (h2 + lineGap) + 2 * padY;
                float bx = ax + Theme.S(14), by = ay - bh - Theme.S(10);
                if (bx + bw > bounds.Right) bx = ax - Theme.S(14) - bw;               // flip to the left near the right edge
                if (bx < bounds.Left) bx = Math.Max(bounds.Left, Math.Min(ax - bw / 2, bounds.Right - bw));
                if (by < bounds.Top) by = Math.Min(ay + Theme.S(12), bounds.Bottom - bh); // below the point near the top
                using (var path = Theme.Round(new RectangleF(bx, by, bw, bh), Theme.S(8)))
                {
                    using (var b = new SolidBrush(Color.FromArgb(235, Theme.Input))) g.FillPath(b, path);
                    using (var pen = new Pen(Theme.Border)) g.DrawPath(pen, path);
                }
                float ty = by + padY;
                for (int i = 0; i < ls.Length; i++)
                {
                    Txt(g, ls[i], i == 0 ? fv : Theme.Small, i == 0 ? first : Theme.Dim, bx + padX, ty);
                    ty += (i == 0 ? h1 : h2) + lineGap;
                }
            }
        }

        Stats statsCache;
        string statsKey;

        /// <summary>Statistics of the range chosen on the Statistics card (-1 = everything stored),; recomputed at most once a minute or when a new reading, the range or the target changes, so long ranges
        /// don't slow down repainting.</summary>
        Stats StatsFor(long now)
        {
            string key = S.StatsHours + "|" + ViewStore.Key + "|" + Gl.ZoneKey() + "|" + (now / 60000) + "|" + S.TargetMin + "|" + S.TargetMax
                + "|" + ReportCalc.CoverageCadenceMs;
            if (key != statsKey || statsCache == null)
            {
                // GW-CALC-03/04/10: the window is the chosen range (for "All", from midnight of the first stored reading's
                // day), never moved to the first reading. ReportCalc.Statistics: mean, SD, CV and the reading count from the
                // readings in it; band shares of covered time; the GMI rule every GMI view shares; the coverage basis.
                long from = Calc.StatsWindowStart(S.StatsHours, now, ViewStore.FirstTime);
                statsCache = ReportCalc.Statistics(ViewStore.Range(from - Calc.ContextMs, now), from, now, S.TargetMin, S.TargetMax, ReportCalc.CoverageCadenceMs);
                statsKey = key;
            }
            return statsCache;
        }

        /// <summary>Smallest Statistics card height (for a card w wide) that still fits the donut, its legend and the figures.</summary>
        static float StatsMinHeight(float w)
        {
            float pad = Theme.S(22), inner = w - 2 * pad, sp = Theme.S(16), head = Theme.S(62), foot = Theme.S(18);
            float legH = 5 * Theme.S(20), listH = 5 * Theme.S(24), legW = Theme.S(130);
            bool beside = inner >= Theme.S(80) + sp + legW;
            float top = beside ? Math.Max(Theme.S(80), legH) : Theme.S(60) + sp + legH;
            return head + top + sp + listH + foot + Theme.S(2);
        }

        /// <summary>Places the parts of the Statistics column: time-in-range donut, its legend and the figures list. h = card
        /// height to fit (the donut shrinks or grows within its limits, centred in the room above the figures), or 0 for
        /// natural sizes. bars is always empty (the average by hour is a report view now). Returns the height used.</summary>
        float StatsLayout(float w, float h, out RectangleF donut, out RectangleF legend, out RectangleF bars, out RectangleF list)
        {
            float pad = Theme.S(22), inner = w - 2 * pad, sp = Theme.S(16), head = Theme.S(62), foot = Theme.S(18);
            float legH = 5 * Theme.S(20), listH = 5 * Theme.S(24), legW = Theme.S(130);
            // the legend sits beside the donut when the column is wide enough
            bool beside = inner >= Theme.S(80) + sp + legW;
            float D, topH, rem;
            if (beside)
            {
                D = Math.Min(inner - legW - sp, Theme.S(170));
                rem = h - head - listH - foot - sp; // room for the donut row
                if (h > 0) D = Math.Max(Theme.S(80), Math.Min(D, rem));
                topH = Math.Max(D, legH);
            }
            else
            {
                D = Math.Min(Math.Min(inner * 0.8f, Theme.S(210)), Theme.S(170));
                rem = h - head - listH - foot - sp; // room for the donut and the legend under it
                if (h > 0) D = Math.Max(Theme.S(60), Math.Min(D, rem - sp - legH));
                topH = D + sp + legH;
            }
            float y = head + (h > 0 ? Math.Max(0, (rem - topH) / 2) : 0);
            if (beside)
            {
                donut = new RectangleF(pad, y + (topH - D) / 2, D, D);
                legend = new RectangleF(pad + D + sp, y + (topH - legH) / 2, inner - D - sp, legH);
            }
            else
            {
                donut = new RectangleF(pad + (inner - D) / 2, y, D, D);
                legend = new RectangleF(pad, y + D + sp, inner, legH);
            }
            bars = RectangleF.Empty;
            float below = y + topH + sp;
            float listY = h > 0 ? Math.Max(below, h - foot - listH) : below; // figures sit at the bottom of the card
            list = new RectangleF(pad, listY, inner, listH);
            return listY + listH + foot;
        }

        static float TextW(string s, Font f) { return TextRenderer.MeasureText(s, f, Size.Empty, TextFormatFlags.NoPadding).Width; }

        void PaintStats(object sender, PaintEventArgs e)
        {
            var g = e.Graphics;
            CardBg(g, statsCard);
            Txt(g, I18n.T("Estadísticas"), Theme.Section, Theme.Fg, Theme.S(22), Theme.S(18));
            long now = Gl.Now();
            var st = StatsFor(now);
            if (st.Count == 0) { Txt(g, I18n.T("Sin datos suficientes"), Theme.Base, Theme.Dim, Theme.S(22), Theme.S(70)); return; }
            RectangleF rd, rl, rb, rf;
            StatsLayout(statsCard.Width, statsCard.Height, out rd, out rl, out rb, out rf);
            var parts = new[] {
                new Tuple<double, Color, string>(st.VeryLow, Color.FromArgb(183, 28, 28), I18n.T("Muy bajo")),
                new Tuple<double, Color, string>(st.Low, Draw.C(S.ColorAlarm), I18n.T("Bajo")),
                new Tuple<double, Color, string>(st.InRange, Draw.C(S.ColorOk), I18n.T("En rango")),
                new Tuple<double, Color, string>(st.High, Draw.C(S.ColorOut), I18n.T("Alto")),
                new Tuple<double, Color, string>(st.VeryHigh, Color.FromArgb(230, 126, 34), I18n.T("Muy alto")) };
            g.SmoothingMode = SmoothingMode.AntiAlias;

            // time in range: donut, in-range percentage in the middle
            float thick = Math.Max(Theme.S(8), rd.Width * 0.15f);
            var ring = RectangleF.Inflate(rd, -thick / 2, -thick / 2);
            using (var pen = new Pen(Theme.Input, thick)) g.DrawEllipse(pen, ring);
            float a = -90;
            foreach (var pt in parts)
            {
                float sweep = (float)(pt.Item1 * 3.6) * statsReveal;
                if (sweep > 0.05f) using (var pen = new Pen(pt.Item2, thick)) g.DrawArc(pen, ring, a, sweep);
                a += sweep;
            }
            // invalid targets (minimum not below maximum): no split at all rather than overlapping ranges (GW-CALC-02)
            string big = st.Available ? st.InRange.ToString("0") + " %" : "—", sub = I18n.T(st.TargetsOk ? "En rango" : "Rango objetivo no válido");
            using (var f = Theme.Semi(rd.Width >= Theme.S(130) ? 20f : 13f))
            {
                float bh = f.GetHeight(g), sh = Theme.Small.GetHeight(g), cy = rd.Y + rd.Height / 2 - (bh + sh) / 2;
                Txt(g, big, f, Theme.Fg, rd.X + rd.Width / 2 - TextW(big, f) / 2, cy);
                Txt(g, sub, Theme.Small, Theme.Dim, rd.X + rd.Width / 2 - TextW(sub, Theme.Small) / 2, cy + bh);
            }

            // legend: one row per range, highest first (Very high at the top, Very low at the bottom), percentage on the right;
            // a range that no reading can fall in with these targets (e.g. "low" when the minimum is 54 or less) is left out
            int row = 0;
            for (int i = parts.Length - 1; i >= 0; i--)
            {
                if (st.TargetsOk && Stats.BandEmpty(i - 2, S.TargetMin, S.TargetMax)) continue;
                var pt = parts[i];
                float ry = rl.Y + row++ * Theme.S(20);
                using (var b = new SolidBrush(pt.Item2)) g.FillEllipse(b, rl.X, ry + Theme.S(5), Theme.S(9), Theme.S(9));
                Txt(g, pt.Item3, Theme.Small, Theme.Dim, rl.X + Theme.S(16), ry);
                string pc = st.Available ? pt.Item1.ToString("0") + " %" : "—";
                Txt(g, pc, Theme.Small, Theme.Fg, rl.Right - TextW(pc, Theme.Small), ry);
            }

            statsDonut = rd; statsThick = thick; statsParts = parts;

            // figures
            var rows = new[] {
                new[] { I18n.T("Media"), Gl.FmtAvg(st.Avg, S.UseMmol), Gl.Unit(S.UseMmol) },
                st.GmiOk ? new[] { "GMI", st.Gmi.ToString("0.0") + " %", Stats.GmiMmolMol(st.Gmi).ToString("0") + " mmol/mol" }
                         : new[] { "GMI", I18n.T("Datos insuficientes"), "" },
                new[] { I18n.T("Variabilidad (CV)"), st.Cv.ToString("0") + " %", st.Cv <= 36 ? I18n.T("estable") : I18n.T("alta") },
                new[] { I18n.T("Desv. estándar"), S.UseMmol ? (st.Sd / Gl.Factor).ToString("0.0") : st.Sd.ToString("0"), Gl.Unit(S.UseMmol) },
                new[] { I18n.T("Lecturas"), st.Count.ToString(),
                    // how much of the period has readings, as LibreLink shows: "80 of 90 days" for 2 days or more, "3 of 24 h" below
                    S.StatsHours <= 0 || S.StatsHours >= 48 ? ReportCalc.DaysText(st.DaysWithData, st.DaysTotal, I18n.T("{0} de {1} días"))
                        : ReportCalc.DaysText(st.HoursWithData, st.HoursTotal, I18n.T("{0} de {1} h")) } };
            statsInfo.Clear();
            using (var fv = Theme.Semi(11f))
            using (var fi = Theme.Icon(8f))
            using (var line = new Pen(Theme.Border))
                for (int i = 0; i < rows.Length; i++)
                {
                    float ry = rf.Y + i * Theme.S(24);
                    if (i > 0) g.DrawLine(line, rf.X, ry, rf.Right, ry);
                    // "Insufficient data" in place of the GMI: small and dim, so long translations fit beside the label
                    bool quiet = i == 1 && !st.GmiOk;
                    var vf = quiet ? Theme.Small : fv;
                    float uw = TextW(rows[i][2], Theme.Small), vw = TextW(rows[i][1], vf);
                    Txt(g, rows[i][0], Theme.Small, Theme.Dim, rf.X, ry + Theme.S(5));
                    // info icon after the name; hovering the name or the icon explains the figure
                    var ic = new RectangleF(rf.X + TextW(rows[i][0], Theme.Small) + Theme.S(5), ry + Theme.S(5), Theme.S(14), Theme.S(14));
                    bool hot = ic.Contains(statsHover) || (statsHover.X >= rf.X && statsHover.X < ic.Right && statsHover.Y >= ry && statsHover.Y < ry + Theme.S(24));
                    TextRenderer.DrawText(g, "\uE946", fi, Rectangle.Round(ic), hot ? Theme.Accent : Theme.Mix(Theme.Dim, Theme.Card, 0.25f),
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                    statsInfo.Add(Tuple.Create(new RectangleF(rf.X, ry, ic.Right + Theme.S(4) - rf.X, Theme.S(24)), rows[i][0], StatsInfoText[i]));
                    Txt(g, rows[i][2], Theme.Small, Theme.Dim, rf.Right - uw, ry + Theme.S(5));
                    Txt(g, rows[i][1], vf, quiet ? Theme.Dim : Theme.Fg, rf.Right - uw - (quiet ? 0 : Theme.S(6)) - vw, ry + Theme.S(quiet ? 5 : 3));
                }
            if (statsReveal >= 1) PaintStatsHover(g, st);
        }

        RectangleF statsDonut;
        float statsThick;
        /// <summary>Hover areas of the figures (name + info icon), with the figure's name and its explanation key.</summary>
        readonly List<Tuple<RectangleF, string, string>> statsInfo = new List<Tuple<RectangleF, string, string>>();
        static readonly string[] StatsInfoText = {
            "La media de todas las lecturas del periodo elegido.",
            "Indicador de gestión de la glucosa: estima tu HbA1c de laboratorio a partir de la media del sensor, en % y en mmol/mol. Puede diferir de un análisis de laboratorio. Solo se muestra cuando el periodo abarca al menos 14 días naturales y las lecturas cubren al menos el 70 % de su tiempo; si no, aparece \"Datos insuficientes\".",
            "Coeficiente de variación: cuánto oscila la glucosa alrededor de la media (desviación estándar ÷ media). Un 36 % o menos se considera estable.",
            "Desviación estándar: cuánto se alejan normalmente las lecturas de la media, en tus unidades. Cuanto más baja, más estable.",
            "Número de lecturas del sensor en el periodo elegido. Con una lectura cada 5 minutos, un día completo tiene 288." };

        /// <summary>Where PaintInfoTip puts its box.</summary>
        static RectangleF InfoTipBox(Graphics g, RectangleF row, RectangleF bounds, string text)
        {
            float padX = Theme.S(12), padY = Theme.S(9);
            int w = (int)Math.Min(bounds.Width - Theme.S(8), Theme.S(300));
            int tw = w - (int)(2 * padX);
            var sz = TextRenderer.MeasureText(g, text, Theme.Small, new Size(tw, 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
            using (var fv = Theme.Semi(10f))
            {
                float th = fv.GetHeight(g), bh = padY * 2 + th + Theme.S(4) + sz.Height;
                float bx = Math.Max(bounds.Left + Theme.S(4), Math.Min(row.X - Theme.S(6), bounds.Right - w - Theme.S(4)));
                float by = row.Y - bh - Theme.S(6);
                if (by < bounds.Top) by = row.Bottom + Theme.S(6);
                return new RectangleF(bx, by, w, bh);
            }
        }

        /// <summary>Explanation box for a figure: its name, then the wrapped text, above the row (below it when there is no
        /// room above), as wide as the figures list allows.</summary>
        void PaintInfoTip(Graphics g, RectangleF row, RectangleF bounds, string title, string text, float dx = 0, float dy = 0)
        {
            float padX = Theme.S(12), padY = Theme.S(9);
            var box = InfoTipBox(g, row, bounds, text);
            float bx = box.X - dx, by = box.Y - dy, w = box.Width, bh = box.Height; // dx, dy: drawn on a layer at that point
            var flags = TextFormatFlags.WordBreak | TextFormatFlags.NoPadding;
            int tw = (int)w - (int)(2 * padX);
            var sz = TextRenderer.MeasureText(g, text, Theme.Small, new Size(tw, 0), flags);
            using (var fv = Theme.Semi(10f))
            {
                float th = fv.GetHeight(g);
                using (var path = Theme.Round(new RectangleF(bx, by, w, bh), Theme.S(8)))
                {
                    using (var b = new SolidBrush(Color.FromArgb(245, Theme.Input))) g.FillPath(b, path);
                    using (var pen = new Pen(Theme.Mix(Theme.Border, Theme.Accent, 0.35f))) g.DrawPath(pen, path);
                }
                Txt(g, title, fv, Theme.Fg, bx + padX, by + padY);
                TextRenderer.DrawText(g, text, Theme.Small, new Rectangle((int)(bx + padX), (int)(by + padY + th + Theme.S(4)), tw, sz.Height + 2),
                    Theme.Mix(Theme.Dim, Theme.Fg, 0.35f), flags);
            }
        }
        Tuple<double, Color, string>[] statsParts;
        Point statsHover = new Point(-1, -1);

        /// <summary>Mouse over the Statistics charts. Ring: the slice under the mouse pops out, with its share, readings and
        /// glucose range. A figure's name or info icon: its explanation.</summary>
        void PaintStatsHover(Graphics g, Stats st)
        {
            if (statsHover.X < 0) return;
            var bounds = new RectangleF(Theme.S(6), Theme.S(6), statsCard.Width - Theme.S(12), statsCard.Height - Theme.S(12));
            g.SmoothingMode = SmoothingMode.AntiAlias;

            // a figure's name or info icon: its explanation
            foreach (var info in statsInfo)
                if (info.Item1.Contains(statsHover)) { PaintInfoTip(g, info.Item1, bounds, info.Item2, I18n.T(info.Item3) + (info.Item3 == StatsInfoText[1] ? "\n\n" + I18n.T(CoverageNote) : info.Item3 == StatsInfoText[4] ? "\n\n" + I18n.T(S.StatsHours > 0 && S.StatsHours < 48 ? HoursNote : DaysNote) : "")); return; }

            // ring: inside the band between the inner and outer edge, angle measured clockwise from the top
            if (statsParts != null && statsDonut.Width > 0 && st.Available)
            {
                float cx = statsDonut.X + statsDonut.Width / 2, cy = statsDonut.Y + statsDonut.Height / 2, R = statsDonut.Width / 2;
                float dx = statsHover.X - cx, dy = statsHover.Y - cy, dist = (float)Math.Sqrt(dx * dx + dy * dy);
                if (dist >= R - statsThick - Theme.S(3) && dist <= R + Theme.S(3))
                {
                    double ang = (Math.Atan2(dy, dx) * 180 / Math.PI + 90 + 360) % 360, acc = 0;
                    for (int i = 0; i < statsParts.Length; i++)
                    {
                        double sweep = statsParts[i].Item1 * 3.6;
                        if (sweep > 0 && ang >= acc && ang < acc + sweep)
                        {
                            var ring = RectangleF.Inflate(statsDonut, -statsThick / 2, -statsThick / 2);
                            using (var pen = new Pen(statsParts[i].Item2, statsThick + Theme.S(6))) g.DrawArc(pen, ring, (float)(acc - 90), (float)sweep);
                            int n = st.Counts[i];
                            // GW-CALC-03: the share is of the time readings cover; the count stays the exact number of
                            // readings, and time with no reading is reported apart rather than spread over the bands
                            long unknown = Math.Max(0, st.WindowMs - st.CoveredMs);
                            DrawTip(g, statsHover.X, statsHover.Y, bounds, statsParts[i].Item2,
                                statsParts[i].Item3 + "  " + statsParts[i].Item1.ToString("0") + " %",
                                I18n.T("Porcentaje del tiempo con datos"),
                                I18n.T("{0} lecturas", n), Stats.BandLabel(i - 2, S.TargetMin, S.TargetMax, S.UseMmol) + " " + Gl.Unit(S.UseMmol),
                                st.WindowMs > 0 ? ReportCalc.CoverageLabel(st.CoveredMs / (double)st.WindowMs, st.Basis) : null,
                                st.WindowMs > 0 && unknown > 0 ? I18n.T("Sin datos: {0} del periodo", (unknown * 100.0 / st.WindowMs).ToString("0") + " %") : null);
                            return;
                        }
                        acc += sweep;
                    }
                }
            }
        }

        // Average by hour of day: the average and number of readings of each hour over the range's days; cached like the GMI.
        double[] hourAvg = new double[24];
        int[] hourCnt = new int[24];
        string hourKey;

        void ComputeHours()
        {
            string key = dayStart.Ticks + "|" + dayEnd.Ticks + "|" + RKey + "|" + Gl.ZoneKey();
            if (key == hourKey) return;
            var sum = new double[24];
            var cnt = new int[24];
            foreach (var v in RRange(Gl.FromDate(dayStart), Gl.FromDate(dayEnd.AddDays(1)) - 1))
            {
                int hr = Gl.Local(v.Time).Hour;
                sum[hr] += v.Mgdl; cnt[hr]++;
            }
            hourAvg = Enumerable.Range(0, 24).Select(i => cnt[i] > 0 ? sum[i] / cnt[i] : double.NaN).ToArray();
            hourCnt = cnt;
            hourKey = key;
        }

        /// <summary>The Average by hour of day view: a bar for each hour of the day with the average glucose of that hour over
        /// the range's days, coloured like the values, over the target band. Hovering a bar shows its average, hours and number
        /// of readings.</summary>
        void PaintHourCard(Graphics g)
        {
            ComputeHours();
            int top = dayTop, total = hourCnt.Sum();
            var rc = new RectangleF(Theme.S(16), top, DayW - Theme.S(36), DayH - top - Theme.S(14));
            if (total == 0)
            {
                string none = I18n.T("Sin datos en este periodo");
                Txt(g, none, Theme.Base, Theme.Dim, rc.X + rc.Width / 2 - TextW(none, Theme.Base) / 2, rc.Y + rc.Height / 2 - Theme.S(10));
                return;
            }
            g.SmoothingMode = SmoothingMode.AntiAlias;
            string lo = Gl.Fmt(S.TargetMin, S.UseMmol), hi = Gl.Fmt(S.TargetMax, S.UseMmol);
            var f = Theme.Small;
            float fh = f.GetHeight(g), lab = Math.Max(TextW(lo, f), TextW(hi, f)) + Theme.S(8);
            var plot = new RectangleF(rc.X + lab, rc.Y + fh / 2 + Theme.S(4), rc.Width - lab, rc.Height - fh - fh / 2 - Theme.S(12));
            double min = 40, max = 250;
            foreach (var v in hourAvg) if (!double.IsNaN(v)) max = Math.Max(max, v + 20);
            Func<double, float> Y = v => plot.Bottom - (float)((Math.Max(min, Math.Min(max, v)) - min) / (max - min)) * plot.Height;
            using (var b = new SolidBrush(Color.FromArgb(30, Draw.C(S.ColorOk))))
                g.FillRectangle(b, plot.X, Y(S.TargetMax), plot.Width, Y(S.TargetMin) - Y(S.TargetMax));
            Txt(g, hi, f, Theme.Dim, rc.X, Y(S.TargetMax) - fh / 2);
            Txt(g, lo, f, Theme.Dim, rc.X, Y(S.TargetMin) - fh / 2);
            float bw = plot.Width / 24;
            int hover = dayReveal >= 1 && dayHoverX >= plot.X && dayHoverX < plot.Right ? Math.Min(23, (int)((dayHoverX - plot.X) / bw)) : -1;
            for (int h = 0; h < 24; h++)
            {
                if (double.IsNaN(hourAvg[h])) continue;
                float bh = (plot.Bottom - Y(hourAvg[h])) * dayReveal;
                Color c = Draw.ValueColor(S, (int)Math.Round(hourAvg[h]));
                using (var b = new SolidBrush(h == hover ? ControlPaint.Light(c, 0.3f) : c))
                    g.FillRectangle(b, plot.X + h * bw + bw * 0.15f, plot.Bottom - bh, bw * 0.7f, bh);
            }
            using (var pen = new Pen(Theme.Border)) g.DrawLine(pen, plot.X, plot.Bottom, plot.Right, plot.Bottom);
            // hour labels every 6 hours, or every 3 or 2 when the bars are wide enough
            int every = bw * 2 >= TextW("00", f) + Theme.S(18) ? 2 : bw * 3 >= TextW("00", f) + Theme.S(18) ? 3 : 6;
            for (int h = 0; h < 24; h += every)
                Txt(g, h.ToString("00"), f, Theme.Dim, plot.X + h * bw, plot.Bottom + Theme.S(3));

            if (hover >= 0 && !double.IsNaN(hourAvg[hover]))
            {
                int mg = (int)Math.Round(hourAvg[hover]);
                float y = Y(hourAvg[hover]);
                using (var pen = new Pen(Theme.Fg, Theme.S(1.5f)))
                    g.DrawRectangle(pen, plot.X + hover * bw + bw * 0.1f, y - Theme.S(2), bw * 0.8f, plot.Bottom - y + Theme.S(2));
                DrawTip(g, plot.X + hover * bw + bw / 2, y, RectangleF.FromLTRB(rc.X, rc.Y, rc.Right, rc.Bottom), Draw.ValueColor(S, mg),
                    I18n.T("Media") + " " + Gl.FmtAvg(hourAvg[hover], S.UseMmol) + " " + Gl.Unit(S.UseMmol),
                    hover.ToString("00") + ":00 – " + ((hover + 1) % 24).ToString("00") + ":00",
                    I18n.T("{0} lecturas", hourCnt[hover]));
            }
        }

        // Readings card: by day (one date) or by date range (start and end, both included). dayStart = dayEnd in day mode.
        // Also: whether the dates follow today (move on at midnight), chart layout, mouse position, and a picture of a long
        // chart so hovering doesn't redraw every reading.
        DateTime dayStart = DateTime.Today, dayEnd = DateTime.Today;
        bool dayFollowsToday = true;
        ChartMap dayMap;
        int dayHoverX = -1, dayTop;
        float dayReveal = 1;
        DarkCombo dayMode;
        FlatBtn dayBtn, dayFromBtn, dayToBtn;
        IconBtn dayPrev, dayNext, dayMax, dayCsv, dayPdf;
        Form dayPop;      // the enlarged window, while the readings card is shown in it
        DBPanel dayPlace; // what the Dashboard shows in the card's place meanwhile
        Control dayCardSlot { get { return dayPop != null && dayPlace != null ? (Control)dayPlace : dayCard; } }
        ToolTip dayTips;
        PointF dayDash;
        Bitmap dayPic;
        string dayPicKey;

        /// <summary>The card's view: 0 readings by day, 1 readings by date range, 2 GMI by day, 3 in range by day (the last
        /// three over a date range).</summary>
        int DayView
        {
            get
            {
                int v = S.DayReport >= 0 && S.DayReport < DayViewNames.Length ? S.DayReport : S.DayHourMode ? 4 : S.DayTirMode ? 3 : S.DayGmiMode ? 2 : S.DayRangeMode ? 1 : 0;
                return v == RemovedView ? 9 : v; // "In range by day" was replaced by "Daily range"
            }
        }
        const int RemovedView = 3;
        /// <summary>A start and an end date are picked (every view but readings by day).</summary>
        bool RangeMode { get { return DayView != 0; } }
        bool GmiMode { get { return DayView == 2; } }
        bool HourMode { get { return DayView == 4; } }
        /// <summary>Days a range view starts with: two weeks for GMI by day and the glucose profile, otherwise a week.</summary>
        static int DefaultDays(int view) { return view == 2 || view == 5 || view == 10 ? 14 : 7; }

        /// <summary>The target range as text, e.g. "3.9 – 10.0 mmol/L".</summary>
        string TargetText() { return Gl.Fmt(S.TargetMin, S.UseMmol) + " – " + Gl.Fmt(S.TargetMax, S.UseMmol) + " " + Gl.Unit(S.UseMmol); }

        /// <summary>The explanation of the chosen view.</summary>
        string DayInfoText() // texts without {0} ignore the target
        {
            string s = I18n.T(DayViewInfo[DayView], TargetText());
            // GW-CALC-10: the views whose figures rest on how much time the readings cover say how that is judged
            if (DayView == 2 || DayView == 7 || DayView == 8) s += "\n\n" + I18n.T(CoverageNote);
            else if (DayView == 6) s += "\n\n" + I18n.T(EpisodeLengthNote);
            else if (DayView == 5) s += "\n\n" + I18n.T(AgpDaysNote);
            return s;
        }

        /// <summary>GW-CALC-10: no source documents the interval of its stored history, so coverage is estimated from the
        /// spacing of the readings (ReportCalc.CoverageCadenceMs) and the help says so.</summary>
        internal const string CoverageNote = "La cobertura estimada se basa en el espaciado entre las lecturas guardadas. Los huecos regulares pueden hacer que parezca mayor de lo que fue.";
        /// <summary>The Readings figure's "80 of 90 days".</summary>
        internal const string DaysNote = "En periodos de 2 días o más también se muestra cuántos días del periodo tienen lecturas, por ejemplo 80 de 90 días: un día cuenta si tiene al menos una lectura.";
        internal const string HoursNote = "En periodos de menos de 2 días también se muestra cuántas horas del periodo tienen lecturas, por ejemplo 3 de 24 h: una hora cuenta si tiene al menos una lectura.";
        internal const string EpisodeLengthNote = "La duración de cada episodio se estima a partir del espaciado entre las lecturas guardadas.";
        /// <summary>GW-CALC-12: how the AGP counts days, nights round midnight included.</summary>
        internal const string AgpDaysNote = "Cada media hora usa también la media hora anterior y la siguiente. Los días son las fechas de sus lecturas. Se marca como limitada si sus lecturas vienen de menos de 2 días, o de una sola noche cerca de medianoche.";

        // Info icon beside the drop-down and the mouse position over the card; the explanation of each view, by DayView.
        RectangleF dayInfo;
        Point dayHoverPt = new Point(-1, -1);
        DBPanel dayTip;          // the explanation, as a layer on the window above everything
        RectangleF dayTipBounds; // where it may go and
        Point dayTipAt;          // where its layer starts, both in card coordinates
        static readonly string[] DayViewInfo = {
            "Todas las lecturas de un día, de medianoche a medianoche, sin promedios. Elige el día con las flechas o con el calendario, donde los días con lecturas llevan un punto.",
            "Todas las lecturas entre la fecha de inicio y la de fin, ambas incluidas, sin promedios. Elige la misma fecha dos veces para ver un solo día.",
            "Cada punto es el GMI (indicador de gestión de la glucosa) de ese día, calculado con la media de las lecturas de los 14 días hasta ese día, incluido. Un día necesita lecturas que cubran al menos el 70 % del tiempo de esos 14 días; si no, se omite y, si no hay ninguno, aparece \"Datos insuficientes\". Hoy solo cuenta hasta ahora y se marca como parcial.",
            "Para cada día del intervalo, una barra apilada: por debajo del rango abajo, dentro de tu rango objetivo ({0}) en el centro y por encima arriba. Pasa el ratón por una barra para ver los porcentajes y el número de lecturas.",
            "La media de la glucosa en cada hora del día (de 00:00 a 01:00, de 01:00 a 02:00…) con todas las lecturas del intervalo de fechas. Muestra a qué horas sueles estar alto o bajo. Pasa el ratón por una barra para ver su media y el número de lecturas.",
            "Tu día típico con todas las lecturas del intervalo puestas sobre 24 horas. La línea es la mediana; la banda oscura contiene la mitad central de las lecturas (25–75 %) y la clara el 90 % (5–95 %). Una banda ancha indica que a esa hora la glucosa varía mucho de un día a otro.",
            "Para cada día, cuántas veces bajaste de tu rango objetivo ({0}) y cuántas lo superaste durante al menos 15 minutos seguidos. Pasa el ratón por un día para ver los episodios y su duración total.",
            "Cada barra muestra el porcentaje del tiempo con datos por debajo, dentro y por encima de tu rango objetivo ({0}) en esa hora. El tiempo sin datos no se cuenta.",
            "Cada barra muestra el porcentaje del tiempo con datos por debajo, dentro y por encima de tu rango objetivo ({0}) en ese día de la semana. Pasa el ratón por una barra para ver la media y el número de lecturas.",
            "Para cada día del intervalo, una barra desde la lectura más baja hasta la más alta, con una raya en la media. Muestra cuánto osciló la glucosa cada día; las partes por debajo, dentro y por encima de tu rango objetivo ({0}) van en sus colores.",
            "Qué parte de las lecturas del intervalo cayó en cada franja de valores, en los colores de los valores; la zona de tu rango objetivo ({0}) va sombreada. Cuantas más lecturas se concentren en esa zona, mejor." };

        static readonly string[] DayViewNames = { "Lecturas por día", "Lecturas por intervalo de fechas", "GMI por día", "En rango por día", "Media por hora del día",
            "Perfil de glucosa (AGP)", "Bajas y altas por día", "En rango por hora del día", "Por día de la semana", "Rango diario", "Distribución" };
        static string DayViewName(int view) { return I18n.T(DayViewNames[view]); }
        /// <summary>Position of a view in the (alphabetical) drop-down.</summary>
        int DayItem(int view) { for (int i = 0; i < dayMode.Items.Count; i++) if (((UiItem)dayMode.Items[i]).Key == view.ToString()) return i; return 0; }

        /// <summary>The readings card under Statistics. A drop-down picks the view: Readings by day (one date, with a calendar)
        /// or Readings by date range (a start and an end date, each with a calendar). Arrows move the shown days back or forward
        /// by their own length. The graph shows every reading, never averages, and its time axis follows the length.</summary>
        void BuildDayCard()
        {
            dayCard = new DBPanel { Height = Theme.S(280), BackColor = Color.Transparent };
            dayMode = new DarkCombo();
            // the views in alphabetical order of their names in the chosen language; each item's key is its view number
            foreach (var it in DayViewNames.Select((n, k) => new UiItem(k.ToString(), I18n.T(n))).Where(i => i.Key != RemovedView.ToString()).OrderBy(i => i.Text, StringComparer.CurrentCulture))
                dayMode.Items.Add(it);
            dayMode.DropDownWidth = dayMode.Items.Cast<UiItem>().Max(i => TextRenderer.MeasureText(i.Text, dayMode.Font).Width) + Theme.S(30);
            dayMode.SelectedIndex = DayItem(DayView);
            dayMode.SelectedIndexChanged += delegate
            {
                int view = int.Parse(((UiItem)dayMode.SelectedItem).Key), was = DayView;
                if (view == was) return;
                S.DayRangeMode = view == 1;
                S.DayGmiMode = view == 2;
                S.DayTirMode = view == 3;
                S.DayHourMode = view == 4;
                S.DayReport = view;
                S.Save();
                if (dayPop != null) dayPop.Text = "GlucoWin · " + DayViewName(view);
                // by day shows the last day of the range; a new range starts as the week (GMI: two weeks) up to the day
                // shown; between the two range views the dates stay
                if (view == 0) SetDays(dayEnd, dayEnd);
                else if (was == 0) SetDays(dayEnd.AddDays(1 - DefaultDays(view)), dayEnd);
                else SetDays(dayStart, dayEnd);
            };
            dayPrev = new IconBtn("\uE76B", delegate { ShiftDays(-1); });
            dayNext = new IconBtn("\uE76C", delegate { ShiftDays(1); });
            dayBtn = new FlatBtn("", false, delegate { ShowDayCalendar(dayBtn, true); }); // just the date, like the range buttons
            dayFromBtn = new FlatBtn("", false, delegate { ShowDayCalendar(dayFromBtn, true); });
            dayToBtn = new FlatBtn("", false, delegate { ShowDayCalendar(dayToBtn, false); });
            dayTips = new ToolTip();
            dayTips.SetToolTip(dayBtn, I18n.T("Elegir fecha"));
            dayTips.SetToolTip(dayFromBtn, I18n.T("Fecha de inicio"));
            dayTips.SetToolTip(dayToBtn, I18n.T("Fecha de fin"));
            dayMax = new IconBtn("\uE740", delegate { ToggleDayPop(); });
            dayMax.Size = new Size(Theme.S(30), Theme.S(30));
            dayCsv = new IconBtn("\uE896", delegate { ExportReport(); });
            dayCsv.Size = dayMax.Size;
            dayPdf = new IconBtn("\uEA90", delegate { ExportReportPdf(); });
            dayPdf.Size = dayMax.Size;
            dayTips.SetToolTip(dayCsv, I18n.T("Exportar a CSV"));
            dayTips.SetToolTip(dayPdf, I18n.T("Exportar a PDF"));
            dayTips.SetToolTip(dayMax, I18n.T("Ampliar"));
            foreach (Control c in new Control[] { dayMode, dayPrev, dayBtn, dayFromBtn, dayToBtn, dayNext, dayMax, dayCsv, dayPdf }) dayCard.Controls.Add(c);
            dayCard.Resize += delegate { PlaceDayControls(); };
            dayCard.Paint += PaintDayCard;
            dayCard.MouseMove += (s, e) =>
            {
                // the graph's hover label only below the drop-down row; the info icon explains the view
                int hx = e.Y >= dayTop - Theme.S(6) ? e.X : -1;
                bool wasIn = dayInfo.Contains(dayHoverPt), isIn = dayInfo.Contains(e.Location);
                dayHoverPt = e.Location;
                dayCard.Cursor = isIn ? Cursors.Help : Cursors.Default;
                if (wasIn != isIn) ShowDayTip(isIn);
                if (hx != dayHoverX || wasIn != isIn) { dayHoverX = hx; dayCard.Invalidate(); }
            };
            dayCard.MouseLeave += delegate { dayHoverX = -1; dayHoverPt = new Point(-1, -1); ShowDayTip(false); dayCard.Invalidate(); };
            if (dayTip != null) dayTip.Dispose(); // from the Dashboard built before
            dayTip = new DBPanel { Visible = false, BackColor = Theme.Input };
            dayTip.Paint += (s, e) => PaintInfoTip(e.Graphics, dayInfo, dayTipBounds, DayViewName(DayView),
                DayInfoText(), dayTipAt.X, dayTipAt.Y);
            Controls.Add(dayTip);
            dayCard.Disposed += delegate { if (dayTip != null) dayTip.Visible = false; };
            dashRow.Controls.Add(dayCard);
            if (RangeMode) SetDays(DateTime.Today.AddDays(1 - DefaultDays(DayView)), DateTime.Today, false);
            else SetDays(DateTime.Today, DateTime.Today, false);
        }

        /// <summary>First day with a stored reading (today when there is none).</summary>
        DateTime FirstDay()
        {
            long first = ViewStore.FirstTime;
            var d = first > 0 ? Gl.Local(first).Date : DateTime.Today;
            return d > DateTime.Today ? DateTime.Today : d;
        }

        /// <summary>Shows the readings from start to end (whole days, both included; in day mode just end), kept between the
        /// first stored day and today with start never after end, and updates the date buttons and arrows.</summary>
        void SetDays(DateTime start, DateTime end, bool reveal = true)
        {
            DateTime first = FirstDay(), today = DateTime.Today;
            start = start.Date; end = end.Date;
            if (end > today) end = today;
            if (end < first) end = first;
            if (!RangeMode) start = end;
            if (start < first) start = first;
            if (start > end) start = end;
            dayStart = start; dayEnd = end;
            dayFollowsToday = end == today;
            dayBtn.Text = end.ToString(end.Year == today.Year ? "d MMM" : "d MMM yyyy");
            dayBtn.Width = TextRenderer.MeasureText(dayBtn.Text, dayBtn.Font).Width + Theme.S(32);
            dayFromBtn.Text = start.ToString(start.Year == today.Year ? "d MMM" : "d MMM yyyy");
            dayToBtn.Text = end.ToString(end.Year == today.Year ? "d MMM" : "d MMM yyyy");
            foreach (var b in new[] { dayFromBtn, dayToBtn }) b.Width = TextRenderer.MeasureText(b.Text, b.Font).Width + Theme.S(32);
            dayPrev.Enabled = start > first;
            dayNext.Enabled = end < today;
            dayTips.SetToolTip(dayPrev, RangeMode ? I18n.T("Periodo anterior") : I18n.T("Día anterior"));
            dayTips.SetToolTip(dayNext, RangeMode ? I18n.T("Periodo siguiente") : I18n.T("Día siguiente"));
            PlaceDayControls();
            if (reveal) { dayReveal = 0; Anim.Run("day", 600, p => { dayReveal = (float)p; if (dayCard != null && !dayCard.IsDisposed) dayCard.Invalidate(); }, null); }
            dayCard.Invalidate();
        }

        /// <summary>Moves the shown days back (-1) or forward (1) by their own length: a day, or e.g. a whole week.</summary>
        void ShiftDays(int dir)
        {
            int len = (int)(dayEnd - dayStart).TotalDays + 1;
            DateTime first = FirstDay(), today = DateTime.Today, s = dayStart.AddDays(dir * len), e = dayEnd.AddDays(dir * len);
            if (e > today) { s = s.AddDays(-(e - today).TotalDays); e = today; }  // keep the length at either end
            if (s < first) { e = e.AddDays((first - s).TotalDays); s = first; }
            SetDays(s, e);
        }

        /// <summary>Shows the readings card in a big window in the middle of this one, with the same drop-down, dates and
        /// graph; the Dashboard shows a placeholder in its place meanwhile. Called again (or closing the window, or Esc)
        /// puts the card back.</summary>
        void ToggleDayPop()
        {
            if (dayPop != null) { dayPop.Close(); return; }
            var area = Screen.FromControl(this).WorkingArea;
            int w = Math.Min(area.Width - Theme.S(40), Math.Max(Theme.S(900), Width * 85 / 100));
            int h = Math.Min(area.Height - Theme.S(40), Math.Max(Theme.S(600), Height * 85 / 100));
            int x = Math.Max(area.Left, Math.Min(area.Right - w, Left + (Width - w) / 2));
            int y = Math.Max(area.Top, Math.Min(area.Bottom - h, Top + (Height - h) / 2));
            var pop = new Form
            {
                Text = "GlucoWin · " + DayViewName(DayView), Icon = Icon, ShowInTaskbar = false, MinimizeBox = false,
                StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(x, y, w, h),
                MinimumSize = new Size(Theme.S(520), Theme.S(380)), BackColor = Theme.Bg, KeyPreview = true,
                Padding = new Padding(Theme.S(14)), Font = Font,
            };
            ScreenCapture.Track(pop);
            pop.HandleCreated += delegate { Theme.DarkTitle(pop); };
            pop.KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) pop.Close(); };

            // placeholder on the Dashboard: click it to bring the card back
            dayPlace = new DBPanel { BackColor = Color.Transparent, Bounds = dayCard.Bounds, Cursor = Cursors.Hand };
            dayPlace.Paint += (s, e) =>
            {
                var g = e.Graphics;
                CardBg(g, dayPlace);
                string a = I18n.T("Se muestra en una ventana ampliada"), b = I18n.T("Haz clic aquí para volver a mostrarlo en el panel");
                var r = new Rectangle(Theme.S(16), 0, dayPlace.Width - Theme.S(32), dayPlace.Height / 2);
                TextRenderer.DrawText(g, a, Theme.Base, r, Theme.Dim, TextFormatFlags.HorizontalCenter | TextFormatFlags.Bottom | TextFormatFlags.WordBreak);
                r = new Rectangle(Theme.S(16), dayPlace.Height / 2 + Theme.S(6), dayPlace.Width - Theme.S(32), dayPlace.Height / 2 - Theme.S(6));
                TextRenderer.DrawText(g, b, Theme.Small, r, Theme.Accent, TextFormatFlags.HorizontalCenter | TextFormatFlags.Top | TextFormatFlags.WordBreak);
            };
            dayPlace.Click += delegate { if (dayPop != null) dayPop.Close(); };
            var row = dashRow;
            row.Controls.Add(dayPlace);

            ShowDayTip(false);
            dayHoverX = -1; dayHoverPt = new Point(-1, -1);
            dayCard.Parent = pop;
            dayCard.Dock = DockStyle.Fill;
            pop.Controls.Add(dayTip); // the view's explanation goes along, on top of the card
            dayMax.Icon = "\uE73F"; dayMax.Invalidate();
            dayTips.SetToolTip(dayMax, I18n.T("Volver al panel"));
            EventHandler hidden = null;
            hidden = delegate { if (!Visible && dayPop != null) dayPop.Close(); }; // GlucoWin hidden in the tray
            VisibleChanged += hidden;
            pop.FormClosed += delegate
            {
                VisibleChanged -= hidden;
                dayPop = null;
                ShowDayTip(false);
                dayHoverX = -1; dayHoverPt = new Point(-1, -1);
                if (row.IsDisposed || IsDisposed) return; // the Dashboard was rebuilt: the card goes with this window
                dayCard.Dock = DockStyle.None;
                row.Controls.Add(dayCard);
                Controls.Add(dayTip);
                if (dayPlace != null) { dayCard.Bounds = dayPlace.Bounds; dayPlace.Dispose(); dayPlace = null; }
                dayMax.Icon = "\uE740"; dayMax.Invalidate();
                dayTips.SetToolTip(dayMax, I18n.T("Ampliar"));
                if (dashPage != null && !dashPage.IsDisposed) LayoutDashboard(dashPage);
                PlaceDayControls();
            };
            dayPop = pop;
            pop.Show(this);
            PlaceDayControls();
        }

        /// <summary>Mode drop-down where the title goes; the date picker beside it when it fits, otherwise on its own row
        /// under it (without the arrows when even that row is too narrow).</summary>
        void PlaceDayControls()
        {
            if (dayCard == null || dayMode == null) return;
            bool range = RangeMode;
            dayBtn.Visible = !range;
            dayFromBtn.Visible = dayToBtn.Visible = range;
            int gap = Theme.S(4), dash = Theme.S(14);
            int dates = range ? dayFromBtn.Width + dash + dayToBtn.Width : dayBtn.Width;
            int full = range ? dates : dayPrev.Width + gap + dates + gap + dayNext.Width; // no arrows for a date range
            // the drop-down is as wide as the chosen view's name; its list fits the longest
            dayMode.Width = TextRenderer.MeasureText(DayViewName(DayView), dayMode.Font).Width + Theme.S(30);
            // title row: "Reports" (painted) with the enlarge button at the right; the drop-down row under it
            dayMax.Location = new Point(dayCard.Width - Theme.S(12) - dayMax.Width, Theme.S(14));
            dayCsv.Location = new Point(dayMax.Left - Theme.S(4) - dayCsv.Width, dayMax.Top);
            dayPdf.Location = new Point(dayCsv.Left - Theme.S(4) - dayPdf.Width, dayMax.Top);
            dayMode.Location = new Point(Theme.S(16), Theme.S(54));
            int ic = Theme.S(18);
            dayInfo = new RectangleF(dayMode.Right + Theme.S(4), dayMode.Top + (dayMode.Height - ic) / 2f, ic, ic);
            int titleRight = (int)dayInfo.Right + Theme.S(6), edge = dayCard.Width - Theme.S(14), x, mid;
            bool arrows = !range;
            // a single day: the date stays beside the drop-down without its arrows rather than move to a row of its own
            if (!range && edge - full < titleRight && edge - dates >= titleRight) { arrows = false; full = dates; }
            if (edge - full >= titleRight) { x = edge - full; mid = dayMode.Top + dayMode.Height / 2; dayTop = dayMode.Top + Theme.S(48); }
            else
            {
                mid = dayMode.Bottom + Theme.S(28); dayTop = mid + Theme.S(26);
                arrows = !range && Theme.S(16) + full <= edge;
                x = Theme.S(16);
            }
            dayPrev.Visible = dayNext.Visible = arrows;
            if (arrows) { dayPrev.Location = new Point(x, mid - dayPrev.Height / 2); x = dayPrev.Right + gap; }
            if (range)
            {
                dayFromBtn.Location = new Point(x, mid - dayFromBtn.Height / 2);
                dayToBtn.Location = new Point(dayFromBtn.Right + dash, mid - dayToBtn.Height / 2);
                dayDash = new PointF(dayFromBtn.Right + dash / 2f, mid);
                x = dayToBtn.Right;
            }
            else { dayBtn.Location = new Point(x, mid - dayBtn.Height / 2); x = dayBtn.Right; }
            if (arrows) dayNext.Location = new Point(x + gap, mid - dayNext.Height / 2);
            dayCard.Invalidate();
        }

        /// <summary>Calendar that drops down under a date button; days with readings have a dot, and in range mode the range
        /// is shaded. Choosing a start after the end, or an end before the start, makes a one-day range.</summary>
        void ShowDayCalendar(Control btn, bool start)
        {
            bool range = RangeMode;
            var cal = new DayCalendar(FirstDay(), DateTime.Today, start && range ? dayStart : dayEnd,
                ViewStore.Range(0, long.MaxValue).Select(v => Gl.Local(v.Time).Date).Distinct());
            if (range) { cal.RangeStart = dayStart; cal.RangeEnd = dayEnd; }
            var host = new ToolStripControlHost(cal) { Margin = Padding.Empty, Padding = Padding.Empty, AutoSize = false, Size = cal.Size };
            var drop = new ToolStripDropDown { Padding = Padding.Empty, BackColor = cal.BackColor, Renderer = new PlainDropRenderer() };
            ScreenCapture.Track(drop);
            drop.Items.Add(host);
            cal.Picked += d =>
            {
                drop.Close();
                if (!range) SetDays(d, d);
                else if (start) SetDays(d, d > dayEnd ? d : dayEnd);
                else SetDays(d < dayStart ? d : dayStart, d);
            };
            drop.Closed += delegate { BeginInvoke((Action)drop.Dispose); };
            int x = Math.Min(0, btn.Width - cal.Width);
            var scr = btn.PointToScreen(new Point(x, btn.Height + Theme.S(4)));
            if (scr.X < 0) x -= scr.X;
            drop.Show(btn, new Point(x, btn.Height + Theme.S(4)));
        }

        void PaintDayCard(object sender, PaintEventArgs e)
        {
            PaintDayCardBody(e.Graphics);
            var g = e.Graphics;
            Txt(g, I18n.T("Informes"), Theme.Section, Theme.Fg, Theme.S(22), Theme.S(18)); // the card's title, like Statistics
            // info icon beside the drop-down; hovering it explains the chosen view
            bool hot = dayInfo.Contains(dayHoverPt);
            using (var fi = Theme.Icon(9f))
                TextRenderer.DrawText(g, "\uE946", fi, Rectangle.Round(dayInfo), hot ? Theme.Accent : Theme.Mix(Theme.Dim, Theme.Card, 0.25f),
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }

        /// <summary>Shows or hides the view's explanation. It is its own layer on the window, shaped like its rounded box, so
        /// the date buttons (under the drop-down in a narrow card) never cover it and it may reach past the small card.</summary>
        void ShowDayTip(bool show)
        {
            if (dayTip == null || dayTip.IsDisposed) return;
            if (!show) { dayTip.Visible = false; return; }
            // as wide as the card; above the icon if the window has room there, otherwise below it
            var host = dayCard.FindForm() ?? this; // this window, or the enlarged one
            var origin = host.PointToClient(dayCard.PointToScreen(Point.Empty));
            dayTipBounds = RectangleF.FromLTRB(Theme.S(6), -origin.Y + Theme.S(6), dayCard.Width - Theme.S(6), host.ClientSize.Height - origin.Y - Theme.S(6));
            RectangleF box;
            using (var g = dayCard.CreateGraphics())
                box = InfoTipBox(g, dayInfo, dayTipBounds, DayInfoText());
            var r = Rectangle.FromLTRB((int)Math.Floor(box.Left), (int)Math.Floor(box.Top), (int)Math.Ceiling(box.Right) + 1, (int)Math.Ceiling(box.Bottom) + 1);
            dayTipAt = r.Location;
            dayTip.Bounds = new Rectangle(r.X + origin.X, r.Y + origin.Y, r.Width, r.Height);
            using (var path = Theme.Round(new RectangleF(box.X - r.X, box.Y - r.Y, box.Width + 1, box.Height + 1), Theme.S(8)))
                dayTip.Region = new Region(path);
            dayTip.BackColor = Theme.Input;
            dayTip.Visible = true;
            dayTip.BringToFront();
            dayTip.Invalidate();
        }

        void PaintDayCardBody(Graphics g)
        {
            if (!Printing) CardBg(g, dayCard); // the PDF page is plain white
            if (RangeMode && !Printing)
                using (var pen = new Pen(Theme.Dim, Theme.S(1.5f))) g.DrawLine(pen, dayDash.X - Theme.S(4), dayDash.Y, dayDash.X + Theme.S(4), dayDash.Y);
            if (dayFollowsToday && dayEnd != RToday) // past midnight: the shown days move on with today
            {
                int moved = (int)(RToday - dayEnd).TotalDays;
                SetDays(dayStart.AddDays(moved), RToday, false);
                return;
            }
            if (GmiMode) { PaintGmiCard(g); return; }
            if (HourMode) { PaintHourCard(g); return; }
            switch (DayView) { case 5: PaintAgpCard(g); return; case 6: PaintEventsCard(g); return; case 7: PaintTirHourCard(g); return; case 8: PaintWeekdayCard(g); return; case 9: PaintDailyRangeCard(g); return; case 10: PaintDistributionCard(g); return; }
            long from = Gl.FromDate(dayStart), to = Gl.FromDate(dayEnd.AddDays(1));
            // GW-CALC-07: the key is read before the readings, so a change in between gives the next paint another key
            string storeKey = RKey + "|" + Gl.ZoneKey();
            var vals = RRange(from, to - 1);
            int top = dayTop;
            var rc = new RectangleF(Theme.S(16), top, DayW - Theme.S(36), DayH - top - Theme.S(14));
            if (dayReveal < 1) g.SetClip(new RectangleF(0, 0, rc.X + Theme.S(50) + (rc.Width - Theme.S(50)) * dayReveal, DayH));
            // every reading is drawn (no averaging); a long range is drawn once into a picture so hovering stays smooth
            if (vals.Count > 3000 && !Printing)
            {
                string key = from + "|" + to + "|" + vals.Count + "|" + storeKey + "|" + rc + "|" + Theme.Fg.ToArgb() + "|"
                    + S.UseMmol + "|" + S.TargetMin + "|" + S.TargetMax;
                if (key != dayPicKey || dayPic == null)
                {
                    if (dayPic != null) dayPic.Dispose();
                    dayPic = new Bitmap(Math.Max(1, (int)Math.Ceiling(rc.Right)), Math.Max(1, (int)Math.Ceiling(rc.Bottom)), System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                    using (var pg2 = Graphics.FromImage(dayPic))
                    using (var f = Theme.F(8.5f, FontStyle.Regular))
                    {
                        pg2.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                        dayMap = new ChartMap();
                        Draw.Chart(pg2, rc, vals, from, to, S, true, f, Theme.Border, Theme.Dim, dayMap, false);
                    }
                    dayPicKey = key;
                }
                g.DrawImageUnscaled(dayPic, 0, 0);
            }
            else
            {
                dayMap = new ChartMap();
                using (var f = Theme.F(8.5f, FontStyle.Regular))
                    Draw.Chart(g, rc, vals, from, to, S, true, f, Theme.Border, Theme.Dim, dayMap, false);
            }
            g.ResetClip();
            if (vals.Count == 0)
            {
                string none = I18n.T("Sin datos en este periodo");
                Txt(g, none, Theme.Base, Theme.Dim, rc.X + rc.Width / 2 - TextW(none, Theme.Base) / 2, rc.Y + rc.Height / 2 - Theme.S(10));
            }
            else if (dayReveal >= 1) PaintChartHover(g, dayMap, dayHoverX);
        }

        // GMI by day: for each day of the range, the GMI of the 14 days up to and including it (null: not enough data) and
        // that 14-day average in mg/dL; cached until the range, the stored readings or the date change.
        double?[] gmiVals;
        double[] gmiAvg;
        string gmiKey;

        /// <summary>GMI (%) = 3.31 + 0.02392 × mean glucose (mg/dL) of the 14 days up to and including each day of the range.
        /// A day only gets a value under Calc.Gmi's rule: 14 calendar days, and readings standing for at least 70 % of their
        /// real elapsed time (for today, of the time so far, labelled as partial).</summary>
        void ComputeGmi()
        {
            long now = RNow();
            string key = dayStart.Ticks + "|" + dayEnd.Ticks + "|" + RKey + "|" + Gl.ZoneKey() + "|" + RToday.Ticks
                + "|" + (Calc.DayWindowEnd(dayEnd) > now ? now / 60000 : 0) + "|" + ReportCalc.CoverageCadenceMs;
            if (key == gmiKey && gmiVals != null) return;
            // GW-CALC-04/05/10: each day uses Calc.Gmi, the same rule as the Statistics card, over its own 14 calendar days
            // in real elapsed time (a day with a clock change is 23 or 25 hours, never a fixed 96 periods), through
            // ReportCalc, the path the CSV export uses too.
            int days = (int)(dayEnd - dayStart).TotalDays + 1;
            long a = Calc.DayWindowStart(dayStart), z = Calc.DayWindowEnd(dayEnd);
            gmiDays = ReportCalc.GmiByDay(RRange(a - Calc.ContextMs, Math.Min(z + Calc.ContextMs, now)), dayStart, days, now, ReportCalc.CoverageCadenceMs);
            gmiVals = gmiDays.Gmi; gmiAvg = gmiDays.Mean; gmiCov = gmiDays.Coverage; gmiPartial = gmiDays.Partial;
            gmiKey = key;
        }

        /// <summary>Share of each GMI day's 14-day window that readings stand for, and whether the window runs past now.</summary>
        double[] gmiCov;
        bool[] gmiPartial;
        ReportCalc.GmiDays gmiDays;

        /// <summary>The GMI by day view: one point per day of the range joined by a line (broken where a day has too little
        /// data), the GMI scale on the left and the dates below; hovering shows the day's GMI, in mmol/mol too, and its
        /// 14-day average. "Insufficient Data" when no day of the range has enough readings.</summary>
        void PaintGmiCard(Graphics g)
        {
            ComputeGmi();
            int top = dayTop;
            var rc = new RectangleF(Theme.S(16), top, DayW - Theme.S(36), DayH - top - Theme.S(14));
            var known = gmiVals.Where(v => v.HasValue).Select(v => v.Value).ToList();
            if (known.Count == 0)
            {
                string none = I18n.T("Datos insuficientes");
                Txt(g, none, Theme.Base, Theme.Dim, rc.X + rc.Width / 2 - TextW(none, Theme.Base) / 2, rc.Y + rc.Height / 2 - Theme.S(10));
                return;
            }
            double lo = known.Min(), hi = known.Max();
            double step = hi - lo > 2 ? 1 : 0.5;
            lo = Math.Floor((lo - 0.2) / step) * step;
            hi = Math.Ceiling((hi + 0.2) / step) * step;
            if (hi - lo < 2 * step) hi = lo + 2 * step;
            int days = gmiVals.Length;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var f = Theme.F(8.5f, FontStyle.Regular))
            {
                float fh = f.GetHeight(g);
                float left = rc.X + TextW("10.0 %", f) + Theme.S(8), right = rc.Right - Theme.S(8);
                float ptop = rc.Y + fh / 2 + Theme.S(2), bottom = rc.Bottom - fh - Theme.S(8);
                Func<double, float> Y = v => bottom - (float)((v - lo) / (hi - lo)) * (bottom - ptop);
                Func<int, float> X = k => days == 1 ? (left + right) / 2 : left + (right - left) * k / (days - 1f);

                // GMI scale
                using (var pen = new Pen(Theme.Border))
                    for (double v = lo; v <= hi + 1e-9; v += step)
                    {
                        float y = Y(v);
                        g.DrawLine(pen, left, y, right, y);
                        string s = v.ToString("0.0") + " %";
                        Txt(g, s, f, Theme.Dim, left - Theme.S(6) - TextW(s, f), y - fh / 2);
                    }
                // dates, spaced so they don't overlap
                string sample = new DateTime(2000, 9, 30).ToString("d MMM");
                int every = Math.Max(1, (int)Math.Ceiling(days * (TextW(sample, f) + Theme.S(14)) / Math.Max(1f, right - left + Theme.S(40))));
                for (int k = days - 1; k >= 0; k -= every) // counted back from the last day, so the last date always shows
                {
                    string s = dayStart.AddDays(k).ToString("d MMM");
                    float w = TextW(s, f), x = Math.Max(rc.X, Math.Min(X(k) - w / 2, rc.Right - w));
                    Txt(g, s, f, Theme.Dim, x, bottom + Theme.S(6));
                }

                if (dayReveal < 1) g.SetClip(new RectangleF(0, 0, left + (right - left) * dayReveal + Theme.S(6), DayH));
                // the line, broken at days without enough data
                using (var pen = new Pen(Theme.Accent, Theme.S(2)) { LineJoin = LineJoin.Round })
                    for (int k = 1; k < days; k++)
                        if (gmiVals[k].HasValue && gmiVals[k - 1].HasValue)
                            g.DrawLine(pen, X(k - 1), Y(gmiVals[k - 1].Value), X(k), Y(gmiVals[k].Value));
                bool dots = days == 1 || (right - left) / (days - 1f) >= Theme.S(9);
                float r = Theme.S(3);
                using (var b = new SolidBrush(Theme.Accent))
                    for (int k = 0; k < days; k++)
                    {
                        if (!gmiVals[k].HasValue) continue;
                        bool alone = (k == 0 || !gmiVals[k - 1].HasValue) && (k == days - 1 || !gmiVals[k + 1].HasValue);
                        if (dots || alone) g.FillEllipse(b, X(k) - r, Y(gmiVals[k].Value) - r, 2 * r, 2 * r);
                    }
                g.ResetClip();

                // hover: the nearest day
                if (dayReveal >= 1 && dayHoverX >= left - Theme.S(12) && dayHoverX <= right + Theme.S(12))
                {
                    int k = days == 1 ? 0 : (int)Math.Round((dayHoverX - left) / (right - left) * (days - 1));
                    k = Math.Max(0, Math.Min(days - 1, k));
                    float px = X(k);
                    var bounds = RectangleF.FromLTRB(rc.X, rc.Y, rc.Right, rc.Bottom);
                    using (var pen = new Pen(Color.FromArgb(140, Theme.Dim), 1) { DashStyle = DashStyle.Dash })
                        g.DrawLine(pen, px, ptop, px, bottom);
                    string when = dayStart.AddDays(k).ToString("ddd d MMM");
                    if (gmiPartial[k]) when += " " + I18n.T("(hoy, parcial)");
                    string cov = ReportCalc.CoverageLabel(gmiCov[k], gmiDays.Basis[k]);
                    if (gmiVals[k].HasValue)
                    {
                        double v = gmiVals[k].Value;
                        float py = Y(v), rr = Theme.S(5);
                        using (var b = new SolidBrush(Theme.Accent)) g.FillEllipse(b, px - rr, py - rr, 2 * rr, 2 * rr);
                        using (var pen = new Pen(Theme.CardFill, Theme.S(2))) g.DrawEllipse(pen, px - rr, py - rr, 2 * rr, 2 * rr);
                        DrawTip(g, px, py, bounds, Theme.Accent, "GMI " + v.ToString("0.0") + " %",
                            Math.Round(Stats.GmiMmolMol(v)).ToString("0") + " mmol/mol", when,
                            I18n.T("Media de 14 días") + " " + Gl.FmtAvg(gmiAvg[k], S.UseMmol) + " " + Gl.Unit(S.UseMmol), cov);
                    }
                    else DrawTip(g, px, (ptop + bottom) / 2, bounds, Theme.Dim, I18n.T("Datos insuficientes"), when, cov);
                }
            }
        }

        /// <summary>Folds the sidebar to icons only (collapsed) or opens it again, with a short slide.</summary>
        void SetSide(bool collapsed)
        {
            S.SideCollapsed = collapsed;
            S.Save();
            int from = side.Width, to = collapsed ? SideNarrow : SideWide;
            Anim.Run("side", 200, p => { if (!IsDisposed) side.Width = from + (int)Math.Round((to - from) * p); }, PlaceSide);
            PlaceSide();
        }

        /// <summary>Positions the sidebar's menu button and adjust buttons for its current width, and sets the tooltips.</summary>
        void PlaceSide()
        {
            if (adjMini == null || IsDisposed) return; // still being built
            bool narrow = side.Width < Theme.S(150);
            sideToggle.Location = narrow
                ? new Point((side.Width - sideToggle.Width) / 2, Theme.S(21))
                : new Point(side.Width - sideToggle.Width - Theme.S(12), Theme.Mecha ? Theme.S(6) : Theme.S(21));
            adjBtn.Visible = !narrow;
            adjMini.Visible = narrow;
            adjMini.Left = (side.Width - adjMini.Width) / 2;
            sideTip.SetToolTip(sideToggle, S.SideCollapsed ? I18n.T("Mostrar menú") : I18n.T("Ocultar menú"));
            foreach (var b in navs) sideTip.SetToolTip(b, narrow ? b.Text : null);
            logo.Invalidate();
            sideStatus.Invalidate();
        }

        void PaintSideStatus(object sender, PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = Engine.Store.Current;
            long now = Gl.Now();
            if (sideStatus.Width < Theme.S(150))
            {
                // folded sidebar: value and trend arrow stacked in a small card
                var rc = new RectangleF(Theme.S(8), Theme.S(4), sideStatus.Width - Theme.S(16), Theme.S(80));
                using (var p = Theme.Round(rc, Theme.S(10)))
                {
                    using (var b = new SolidBrush(Theme.CardFill)) g.FillPath(b, p);
                    using (var pen = new Pen(Theme.Border)) g.DrawPath(pen, p);
                }
                bool stale = r == null || now - r.Time >= S.ObsoleteMin * 60000L;
                Color c = stale ? Draw.C(S.ColorObsolete) : Draw.ValueColor(S, r.Mgdl);
                using (var f = Theme.Semi(12f))
                {
                    var top = new Rectangle((int)rc.X, (int)rc.Y + Theme.S(10), (int)rc.Width, Theme.S(30));
                    var bottom = new Rectangle((int)rc.X, (int)rc.Y + Theme.S(42), (int)rc.Width, Theme.S(28));
                    var fl = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine;
                    TextRenderer.DrawText(g, r == null ? "---" : Gl.Fmt(r.Mgdl, S.UseMmol), f, top, c, fl);
                    if (r != null) TextRenderer.DrawText(g, Gl.ArrowChar(r.Rate), f, bottom, c, fl);
                }
                return;
            }
            float x = Theme.S(18);
            using (var p = Theme.Round(new RectangleF(x, Theme.S(4), sideStatus.Width - Theme.S(36), Theme.S(80)), Theme.S(10)))
            {
                using (var b = new SolidBrush(Theme.CardFill)) g.FillPath(b, p);
                using (var pen = new Pen(Theme.Border)) g.DrawPath(pen, p);
            }
            bool old = r == null || now - r.Time >= S.ObsoleteMin * 60000L;
            Color vc = r == null || old ? Draw.C(S.ColorObsolete) : Draw.ValueColor(S, r.Mgdl);
            using (var f = Theme.Semi(22f))
                Txt(g, r == null ? "---" : Gl.Fmt(r.Mgdl, S.UseMmol) + " " + Gl.ArrowChar(r.Rate), f, vc, x + Theme.S(14), Theme.S(12));
            string sub = r == null ? (Engine.LastError != "" ? I18n.T("Sin conexión") : I18n.T("Esperando datos")) : Gl.FmtDelta(r.Delta, S.UseMmol) + "  ·  " + I18n.T("hace {0}", Gl.Ago(r.Time, now));
            Txt(g, sub, Theme.Small, Engine.LastError != "" ? Theme.Danger : Theme.Dim, x + Theme.S(16), Theme.S(56));
            if (Theme.Mecha)
            {
                // live signal trace along the bottom of the status card
                double t = (DateTime.Now - mechaStart).TotalSeconds;
                float x0 = x + Theme.S(120), x1 = sideStatus.Width - Theme.S(30), cy = Theme.S(66), amp = Theme.S(7);
                var pts = new List<PointF>();
                for (float px = x0; px <= x1; px += 2)
                {
                    double u = ((px - x0) / Theme.S(60) - t * 1.4) % 1.0;
                    if (u < 0) u += 1;
                    double v = u > 0.42 && u < 0.47 ? -1 : u > 0.47 && u < 0.53 ? 1.4 : u > 0.53 && u < 0.57 ? -0.5 : Math.Sin(u * 12) * 0.08;
                    pts.Add(new PointF(px, cy - (float)(v * amp)));
                }
                if (pts.Count > 1)
                    using (var pen = new Pen(Engine.LastError != "" ? Theme.Danger : Theme.Accent, Math.Max(1.2f, Theme.S(1.4f)))) g.DrawLines(pen, pts.ToArray());
                bool blink = ((int)(t * 2)) % 2 == 0;
                using (var b = new SolidBrush(Color.FromArgb(blink ? 255 : 70, Theme.Orange))) g.FillRectangle(b, x1 + Theme.S(4), cy - Theme.S(3), Theme.S(6), Theme.S(6));
            }
        }

        // ------------------------------------------------------------------ alarms
        void OnAlarm(string type, Reading r) { OnAlarm(type, r, null, false); }
        void OnAlarm(string type, Reading r, PersonRunner who) { OnAlarm(type, r, who, false); }

        /// <summary>who = another followed person, or null for the main person. test = the "Test" button: the alarm is shown
        /// and heard here, but never sent to PhoneBox (GW-22: no surprise message about a reading that may not be real).</summary>
        void OnAlarm(string type, Reading r, PersonRunner who, bool test)
        {
            if (!test)
            {
                // GW-22: sent only if, when it goes out, the reading still belongs to the engine that raised the alarm
                var e = who != null ? who.Engine : Engine;
                if (who != null) PhoneBox.Notify(S, type, r, who.Name, () => e.IsLive(r));
                else PhoneBox.Notify(S, type, r, null, () => ReferenceEquals(e, Engine) && e.IsLive(r));
            }
            var cfg = S.Alarm(type);
            string mode = AlarmMode(S, cfg);
            string name = who != null ? who.Name : (S.MultiEnabled && people.Count > 0 && S.MainName != "" ? S.MainName : null);
            Log.I("Aviso " + type + (who != null ? " [" + who.P.Id + "]" : "") + ": " + mode);
            // end the previous alarm first (closing it resets the overlay state)
            if (alarmForm != null && !alarmForm.IsDisposed) { alarmForm.Close(); alarmForm.Dispose(); }
            AlarmDone();
            Fallback.End();
            visualMgr = who != null ? who.Alarms : Alarms;
            if (mode != "sound")
            {
                overlay.Flash = S.OvFlash || mode == "visual";
                overlay.AlarmFx = true;
            }
            if (mode == "visual")
            {
                // animation only: keeps going while the alarm condition lasts. D04-c: with the overlay off the
                // animation can't be seen, so the alarm window stands in for it (no sound)
                overlay.Render();
                Fallback.Start(type, r, name);
                return;
            }
            AlarmSound.Play(cfg);
            tray.ShowBalloonTip(5000, (name != null ? name + " · " : "") + I18n.T("Alarma: {0}", AlarmTypes.Name(type)), Gl.Fmt(r.Mgdl, S.UseMmol) + " " + Gl.Unit(S.UseMmol) + " " + Gl.ArrowChar(r.Rate), ToolTipIcon.Warning);
            alarmForm = new AlarmForm(this, type, r, cfg, name);
            alarmForm.FormClosed += delegate { AlarmDone(); };
            if (cfg.Popup) alarmForm.Show();
            else alarmForm.StartSilent(AlarmDone);
        }

        AlarmManager visualMgr;
        VisualAlarmFallback fallback;

        /// <summary>The visual-only alarm in progress and its stand-in window (D04-c).</summary>
        VisualAlarmFallback Fallback
        {
            get
            {
                return fallback ?? (fallback = new VisualAlarmFallback(
                    () => OverlayShowing,
                    (type, r, name) =>
                    {
                        Log.I("Aviso " + type + ": ventana, porque el overlay está oculto");
                        return new AlarmForm(S, Snooze, type, r, S.Alarm(type), name,
                            I18n.T("Esta ventana aparece porque el overlay está oculto y esta alarma solo se muestra con una animación."));
                    },
                    w => w.Show(),
                    AlarmDone));
            }
        }

        /// <summary>How an alarm is given: "visual", "sound" or "both". The general silent setting overrides every
        /// alarm; otherwise each alarm has its own mode.</summary>
        internal static string AlarmMode(AppSettings s, AlarmConfig cfg)
        {
            return s.AlarmSilent ? "visual" : (string.IsNullOrEmpty(cfg.Mode) ? "both" : cfg.Mode);
        }

        bool OverlayShowing { get { return S.OvEnabled && overlay != null && overlay.Visible; } }

        /// <summary>Stops an animation-only alarm once its condition is over, closing its stand-in window too.</summary>
        void CheckVisualEnd()
        {
            var mgr = visualMgr ?? Alarms;
            string a = Fallback.Alarm;
            if (a != null && !mgr.Active.Contains(a)) { Fallback.End(); AlarmDone(); }
        }

        void AlarmDone()
        {
            AlarmSound.Stop();
            overlay.Flash = false;
            overlay.AlarmFx = false;
            overlay.Render();
        }

        public void TestAlarm(string type)
        {
            var r = Engine.Store.Current ?? new Reading { Time = Gl.Now(), Mgdl = 120, Rate = 0 };
            OnAlarm(type, r, null, true);
        }
    }

    /// <summary>Popup shown when an alarm fires.</summary>
    class AlarmForm : Form
    {
        readonly System.Windows.Forms.Timer stopTimer;

        public AlarmForm(MainForm m, string type, Reading r, AlarmConfig cfg) : this(m, type, r, cfg, null) { }

        public AlarmForm(MainForm m, string type, Reading r, AlarmConfig cfg, string who) : this(m.S, m.Snooze, type, r, cfg, who, null) { }

        /// <summary>note: an optional line under the reading saying why the window appears (the visual alarm fallback).
        /// The window itself never plays a sound.</summary>
        public AlarmForm(AppSettings s, Action<int> snooze, string type, Reading r, AlarmConfig cfg, string who, string note)
        {
            ScreenCapture.Track(this);
            Text = "GlucoWin - " + I18n.T("Alarma");
            Icon = Draw.AppIcon;
            TopMost = true;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false; MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Theme.Card;
            ForeColor = Theme.Fg;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Padding = new Padding(Theme.S(22));
            Anim.FadeIn(this);
            var lay = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false };
            lay.Controls.Add(new Label { Text = "", Font = Theme.Icon(26f), ForeColor = Theme.Danger, AutoSize = true });
            if (!string.IsNullOrEmpty(who))
                lay.Controls.Add(new Label { Text = who, Font = Theme.Semi(13f), ForeColor = Theme.Accent, AutoSize = true, Margin = new Padding(3, Theme.S(6), 3, 0) });
            lay.Controls.Add(new Label { Text = I18n.T("Alarma: {0}", AlarmTypes.Name(type)), Font = Theme.Semi(18f), AutoSize = true, Margin = new Padding(3, Theme.S(6), 3, 0) });
            string v = Gl.Fmt(r.Mgdl, s.UseMmol) + " " + Gl.Unit(s.UseMmol) + "  " + Gl.ArrowChar(r.Rate) + "   " + Gl.FmtDelta(r.Delta, s.UseMmol);
            if (type == AlarmTypes.Obsolete) v = I18n.T("Sin datos nuevos desde las {0} ({1})", Gl.T(r.Time), Gl.Ago(r.Time, Gl.Now()));
            bool hasNote = !string.IsNullOrEmpty(note);
            lay.Controls.Add(new Label { Text = v, Font = Theme.Semi(15f), AutoSize = true, ForeColor = Draw.ValueColor(s, r.Mgdl), Margin = new Padding(3, Theme.S(6), 3, Theme.S(hasNote ? 8 : 16)) });
            if (hasNote)
                lay.Controls.Add(new Label { Name = "note", Text = note, Font = Theme.Small, ForeColor = Theme.Dim, AutoSize = true,
                    MaximumSize = new Size(Theme.S(420), 0), Margin = new Padding(3, 0, 3, Theme.S(16)) });
            var btns = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
            btns.Controls.Add(new FlatBtn(I18n.T("Detener"), true, delegate { Close(); }));
            btns.Controls.Add(new FlatBtn(I18n.T("Posponer 30 min"), false, delegate { snooze(30); Close(); }));
            btns.Controls.Add(new FlatBtn("1 h", false, delegate { snooze(60); Close(); }));
            btns.Controls.Add(new FlatBtn("2 h", false, delegate { snooze(120); Close(); }));
            lay.Controls.Add(btns);
            Controls.Add(lay);

            stopTimer = new System.Windows.Forms.Timer { Interval = Math.Max(3, cfg.SoundSec) * 1000 };
            stopTimer.Tick += delegate { stopTimer.Stop(); AlarmSound.Stop(); };
            stopTimer.Start();
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Theme.DarkTitle(this); }

        public void StartSilent(Action done)
        {
            stopTimer.Tick += delegate { if (IsDisposed) return; done(); Dispose(); };
        }

        protected override void Dispose(bool disposing)
        {
            if (stopTimer != null) stopTimer.Stop();
            base.Dispose(disposing);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            stopTimer.Stop();
            base.OnFormClosed(e);
        }
    }
}
