using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Media;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace GlucoPC
{
    /// <summary>Polls the selected source in the background.
    ///
    /// GW-14: a reading becomes the current value (shown, alarmed, sent to PhoneBox) only when ReadingRules says it is
    /// eligible, it is not older than the current value, and the engine, the history and the connection are still the
    /// ones it was fetched for (generation). Every listener checks IsLive again when it runs, because the UI runs it later.
    /// GW-15: the provider works on a copy of the committed settings made for each poll; what it changes there (a session)
    /// is taken back only if the connection was not changed meanwhile.</summary>
    class Engine
    {
        public readonly AppSettings S;
        public readonly DataStore Store = new DataStore();
        public volatile string LastError = "";
        /// <summary>The newest reading is too far ahead of this PC's clock to be real (GW-14): the clock or the provider is wrong.</summary>
        public volatile bool ClockProblem;
        public long LastPoll;
        public event Action Updated;
        /// <summary>The last poll got a value that doesn't fit the unit set for the source (Medtrum): the window asks the user to
        /// check the unit.</summary>
        public volatile bool UnitMismatch;
        /// <summary>The last poll was refused: this Medtrum connection's unit is not confirmed yet (GW-CALC-06).</summary>
        public volatile bool UnitUnconfirmed;
        public event Action<Reading> NewValue;

        readonly object srcLock = new object();
        Source src;
        string srcKey;
        Thread th;
        readonly AutoResetEvent wake = new AutoResetEvent(false);
        volatile bool run = true;
        volatile bool resetReq;
        volatile bool pollReq;

        /// <summary>Person name for the log ("" = main person).</summary>
        public string Tag = "";

        /// <summary>Tests only: the provider to use instead of the one in the settings (never set by GlucoWin itself).</summary>
        internal Func<Source> SourceFactory;

        // repeated diagnostics at most every 30 minutes per kind, never with values (GW-14)
        readonly LimitedLog diag = new LimitedLog(30 * 60000L);
        // a reading a little ahead of the clock waits here until the clock reaches it (GW-14); only for its generation
        readonly object pendLock = new object();
        Reading pending;
        int pendingGen;

        public Engine(AppSettings s) : this(s, s.MainHistoryFile, "") { }
        // GW-18: the version of the main connection this engine was made for (another person's settings never change it).
        // A poll for any other version fetches, stores and shows nothing: the provider, its settings and the history always
        // belong to one committed connection.
        readonly int boundMain;

        /// <summary>The committed connection is still the one this engine was made for (GW-18).</summary>
        public bool Bound { get { return S.MainVersion == boundMain; } }

        public Engine(AppSettings s, string historyFile, string tag)
        {
            S = s;
            boundMain = s.MainVersion;
            Tag = tag ?? "";
            Store.FileName = historyFile;
            Store.Load();
            CheckClock(Gl.Now());
        }

        public void Start()
        {
            th = new Thread(Loop) { IsBackground = true, Name = "GlucoWin-poll" + (Tag == "" ? "" : "-" + Tag) };
            th.Start();
        }

        /// <summary>Stops polling for good: a poll still running is fenced off first (its readings are dropped), then what is
        /// in memory is saved, then nothing more is written (person removed, connection changed, GlucoWin closing).</summary>
        public void Stop()
        {
            run = false;
            Store.NewGeneration();
            lock (pendLock) pending = null;
            wake.Set();
            Store.Close(); // saves; readings that cannot be written go to the next copy of this history, not lost
        }

        /// <summary>The engine is running (not stopped).</summary>
        public bool Running { get { return run; } }

        /// <summary>Poll immediately; reset = drop session (new credentials/source). A reset also makes a poll that is
        /// still running throw away what it fetched (C09, D01): it belongs to the old settings.</summary>
        public void PollNow(bool reset)
        {
            if (reset) { resetReq = true; Store.NewGeneration(); authFails = 0; rateLimited = false; lock (pendLock) pending = null; }
            pollReq = true;
            wake.Set();
        }

        /// <summary>No polling while set (kept for callers that pause a person, e.g. tests).</summary>
        public volatile bool Paused;

        /// <summary>r may be shown, alarmed or sent now (GW-14): it is this engine's current value, for its current history
        /// and connection, the engine is running, and r is not ahead of this PC's clock. Checked by every listener when it
        /// runs, not only when the reading arrived.</summary>
        public bool IsLive(Reading r)
        {
            return r != null && run && Bound && !Store.Closed && !Store.DeletionBlocked && ReferenceEquals(r.Owner, Store)
                && r.Generation == Store.Generation && ReferenceEquals(Store.RawCurrent, r) && ReadingRules.Live(r, Gl.Now());
        }

        // back-off after the provider refused the sign-in details or asked to slow down (C08)
        volatile int authFails;
        volatile bool rateLimited;

        /// <summary>Minutes until the next attempt is allowed after refusals (0 = the normal interval).</summary>
        internal static long BackoffMs(int authFails, bool rateLimited)
        {
            long ms = 0;
            if (authFails > 0) ms = Math.Min(60, 5L << Math.Min(4, authFails - 1)) * 60000L; // 5, 10, 20, 40, 60 min
            if (rateLimited) ms = Math.Max(ms, 15 * 60000L);
            return ms;
        }

        public Source GetSource() { return GetSource(S.Source); }

        /// <summary>The provider for this source key (GW-18: the key of the settings copy the poll fetches with).</summary>
        Source GetSource(string key)
        {
            lock (srcLock)
            {
                string k = key ?? "";
                if (src == null || srcKey != k) { src = SourceFactory != null ? SourceFactory() : Source.Create(k); srcKey = k; }
                return src;
            }
        }

        static long Mono() { return System.Diagnostics.Stopwatch.GetTimestamp() / (System.Diagnostics.Stopwatch.Frequency / 1000); }

        void Loop()
        {
            long nextPoll = 0; // monotonic: a clock change never stops or floods polling
            while (run)
            {
                if (pollReq || Mono() >= nextPoll)
                {
                    pollReq = false;
                    try { Poll(); }
                    catch (Exception ex) { LastError = "Error: " + ex.Message; Log.E(ex.ToString()); FireUpdated(); }
                    nextPoll = Mono() + NextDelayMs();
                }
                else
                {
                    try { PromotePending(Store.Generation); }
                    catch (Exception ex) { Log.E(ex.ToString()); }
                }
                long wait = nextPoll - Mono();
                Reading p;
                lock (pendLock) p = pending;
                if (p != null) wait = Math.Min(wait, Math.Max(100, p.Time - Gl.Now() + 100));
                if (!run) break;
                wake.WaitOne((int)Math.Max(50, Math.Min(wait, 3600000)));
            }
        }

        long NextDelayMs()
        {
            long ms = Math.Max(1, S.IntervalMin) * 60000L;
            long now = Gl.Now();
            long next = now + ms;
            var cur = Store.Current;
            if (cur != null && LastError == "" && now - cur.Time < 30 * 60000)
            {
                // like GDH: request shortly after the next value is expected
                long t = cur.Time + ms + S.DelaySec * 1000L;
                while (t < now + 15000) t += ms;
                if (t < next) next = t;
            }
            long back = BackoffMs(authFails, rateLimited);
            if (back > 0) next = Math.Max(next, now + back);
            return Math.Max(5000, Math.Min(next - now, 3600000));
        }

        void FireUpdated() { var h = Updated; if (h != null) h(); }

        string Pre { get { return Tag == "" ? "" : "[" + Tag + "] "; } }

        void Diag(string kind, string text) { if (diag.Allow(kind)) Log.I(Pre + text); }

        static string ClockText()
        {
            return I18n.T("La hora de este PC no coincide con la de la fuente de datos: la última lectura parece del futuro y no se muestra. Comprueba la fecha y la hora de Windows.");
        }

        /// <summary>After loading or a clock change: a stored current value ahead of the clock is a clock problem (GW-14).</summary>
        internal void CheckClock(long now)
        {
            var c = Store.RawCurrent;
            bool bad = c != null && Gl.ValidTime(c.Time) && c.Time - now > ReadingRules.FutureSkewMs;
            if (bad && !ClockProblem) { LastError = ClockText(); Diag("clock", "La hora de este PC parece atrasada respecto al historial"); }
            else if (!bad && ClockProblem && LastError == ClockText()) LastError = "";
            ClockProblem = bad;
        }

        internal void Poll()
        {
            if (Paused) return;
            if (resetReq)
            {
                resetReq = false;
                lock (srcLock) { if (src != null) src.Reset(); src = null; }
            }
            Store.RetryPendingDeletion(); // GW-19: an unfinished deletion is retried even when no reading is stored
            int gen = Store.Generation;
            PromotePending(gen);
            // the provider gets a copy of the committed settings for this poll only (GW-15), made first: the provider is
            // chosen from this copy, and the copy must be of the connection this engine is bound to (GW-18). A copy of a
            // newer connection (committed while this engine was being stopped) is never fetched with this history.
            var snap = S.PollCopy();
            if (snap.CopyOfMain != boundMain || !run)
            {
                Log.I(Pre + "Consulta no hecha: la conexión cambió");
                return;
            }
            var so = GetSource(snap.Source);
            if (so == null)
            {
                LastError = I18n.T("Elige una fuente de datos en Configuración.");
                FireUpdated();
                return;
            }
            so.CredentialsRejected = so.RateLimited = false;
            so.UnitMismatch = false;
            so.UnitUnconfirmed = false;
            so.BoundNow = false;
            Reading r;
            DataStore.BeginPoll(Store, gen, () => run && Bound); // readings the source adds while fetching are checked too
            try { r = so.Fetch(snap, Store); }
            finally { DataStore.EndPoll(); }
            // stopped (person removed, GlucoWin closing), or the source, connection or history changed meanwhile: what was
            // fetched belongs to the old settings and is never stored, shown or alarmed (C09, D01, GW-18)
            if (!run || !Bound || Store.Closed || Store.Generation != gen)
            {
                Log.I(Pre + "Resultado descartado: la fuente o el historial cambiaron durante la consulta");
                return;
            }
            bool adopted = S.AdoptSession(snap); // only if the connection was not changed meanwhile
            if (so.BoundNow)
            {
                // GW-20: the account's only patient was bound and nothing was taken in; once the binding is saved, poll again
                so.BoundNow = false;
                if (adopted) { Log.I(Pre + "Fuente " + so.Name + ": paciente vinculado"); pollReq = true; return; }
            }
            LastPoll = Gl.Now();
            UnitMismatch = so.UnitMismatch;
            UnitUnconfirmed = so.UnitUnconfirmed;
            if (so.CredentialsRejected) authFails++; else if (r != null) authFails = 0;
            rateLimited = so.RateLimited;
            if (r == null || !Gl.Valid(r.Mgdl))
            {
                LastError = string.IsNullOrEmpty(so.LastError) ? I18n.T("Sin datos nuevos.") : so.LastError;
                long back = BackoffMs(authFails, rateLimited);
                if (back > 0) LastError += " " + I18n.T("Próximo intento en {0} min.", back / 60000);
                Log.I(Pre + "Fuente " + so.Name + ": " + LastError);
                FireUpdated();
                return;
            }
            long now = Gl.Now();
            var v = ReadingRules.Classify(r.Time, r.Mgdl, now, Store.DeletedBefore);
            if (v == Verdict.InvalidTime)
            {
                // a reading without a (real) time is never shown as measured now (D02): it could be an old value
                LastError = I18n.T("La fuente devolvió un valor sin hora de medición: no se muestra.");
                Diag("notime", "Fuente " + so.Name + ": valor sin hora válida, descartado");
                FireUpdated();
                return;
            }
            // a reading keeps the time it was measured (D02): never re-stamped as "now". Stored by the same rule as the
            // readings the provider sent with it; whether it may be shown is decided separately below.
            var added = Store.AddOne(new GlucoseValue(r.Time, r.Mgdl), gen);
            if (added == DataStore.AddOutcome.WrongGeneration || added == DataStore.AddOutcome.Closed)
            {
                Log.I(Pre + "Resultado descartado: la fuente o el historial cambiaron durante la consulta");
                return;
            }
            ClockProblem = v == Verdict.FarFuture;
            switch (v)
            {
                case Verdict.Eligible:
                    LastError = "";
                    Offer(r, gen, now);
                    break;
                case Verdict.Future:
                    // drift of up to 2 minutes: shown once this PC's clock reaches the reading's time, never earlier
                    LastError = "";
                    lock (pendLock) { pending = r; pendingGen = gen; }
                    break;
                case Verdict.FarFuture:
                    LastError = ClockText();
                    Diag("future", "La hora de este PC parece atrasada respecto a la fuente de datos: lectura no mostrada");
                    break;
                case Verdict.Deleted:
                    // measured before the user deleted this history: never stored or shown again (GW-09, GW-17)
                    // a boundary far ahead of this PC's clock was set while the clock was wrong: said, never silent (GW-17)
                    LastError = Store.DeletedBefore - now > ReadingRules.StoreAheadMs
                        ? I18n.T("El historial se borró cuando la hora de este PC estaba adelantada: hasta esa hora no se guardan lecturas nuevas. Comprueba la fecha y la hora de Windows.")
                        : I18n.T("Sin datos nuevos.");
                    Diag("deleted", "Fuente " + so.Name + ": lectura anterior al borrado del historial, descartada");
                    break;
            }
            CheckClockAfterPoll(now);
            FireUpdated();
        }

        void CheckClockAfterPoll(long now)
        {
            // a stored current value still ahead of the clock keeps the warning even if this poll's reading was fine
            var c = Store.RawCurrent;
            if (c != null && Gl.ValidTime(c.Time) && c.Time - now > ReadingRules.FutureSkewMs && !ClockProblem) { ClockProblem = true; LastError = ClockText(); }
        }

        /// <summary>An eligible reading: it becomes the current value only if it is newer than the current one (an older
        /// or replayed reading is history only, never "new"). The same reading again refreshes IOB/COB.</summary>
        void Offer(Reading r, int gen, long now)
        {
            var cur = Store.RawCurrent;
            bool curLive = cur != null && ReadingRules.Live(cur, now);
            bool newer = !curLive || r.Time > cur.Time + 15000;
            bool same = curLive && Math.Abs(r.Time - cur.Time) <= 15000;
            if (newer || (same && cur.Source != r.Source)) Publish(r, gen); // also the first poll after loading the history
            else if (same)
            {
                if (!float.IsNaN(r.Iob)) cur.Iob = r.Iob;
                if (!float.IsNaN(r.Cob)) cur.Cob = r.Cob;
            }
        }

        void Publish(Reading r, int gen)
        {
            Complete(r);
            if (!run || !Store.TrySetCurrent(r, gen)) { Log.I(Pre + "Resultado descartado: la fuente o el historial cambiaron durante la consulta"); return; }
            Store.Save();
            Log.I(Pre + "Nuevo valor de " + r.Source);
            var h = NewValue;
            if (h != null && IsLive(r)) h(r);
        }

        /// <summary>A reading that was a little ahead of the clock becomes current once the clock reaches it (same
        /// generation, and still eligible then: e.g. not deleted meanwhile).</summary>
        internal void PromotePending(int gen)
        {
            Reading p; int pg;
            lock (pendLock) { p = pending; pg = pendingGen; }
            if (p == null) return;
            long now = Gl.Now();
            if (pg != gen || Store.Closed || !run) { lock (pendLock) if (pending == p) pending = null; return; }
            if (p.Time > now) return;
            lock (pendLock) if (pending == p) pending = null;
            if (ReadingRules.Classify(p.Time, p.Mgdl, now, Store.DeletedBefore) != Verdict.Eligible) return;
            Offer(p, gen, now);
            FireUpdated();
        }

        void Complete(Reading r)
        {
            r.Delta = Store.Delta(r.Time, r.Mgdl, S.FiveMinDelta);
            if (float.IsNaN(r.Rate))
            {
                float d5 = Store.Delta(r.Time, r.Mgdl, true);
                if (!float.IsNaN(d5)) r.Rate = d5 / 5f;
            }
        }

        /// <summary>Recalculate delta after the delta setting changed.</summary>
        public void Recalc()
        {
            var c = Store.Current;
            if (c != null) c.Delta = Store.Delta(c.Time, c.Mgdl, S.FiveMinDelta);
        }
    }

    /// <summary>Another followed person: own settings copy (display/alarm settings from the main ones,
    /// source from the person), own engine, history and alarm state.</summary>
    class PersonRunner
    {
        public readonly PersonConfig P;
        public readonly AppSettings Ps = new AppSettings();
        public readonly Engine Engine;
        public readonly AlarmManager Alarms;
        static HashSet<string> srcFields;

        public PersonRunner(AppSettings main, PersonConfig p)
        {
            P = p;
            Sync(main, true);
            Ps.SaveHook = () => { p.ReadBack(Ps); main.Save(); };
            Engine = new Engine(Ps, p.HistoryFile, p.Id); // log tag: the opaque ID, never the name
            Alarms = new AlarmManager(Ps);
        }

        public string Name { get { return string.IsNullOrEmpty(P.Name) ? I18n.T("Persona") : P.Name; } }

        /// <summary>Copies display, alarm and timing settings from the main settings, then the person's source.</summary>
        public void Sync(AppSettings main) { Sync(main, false); }

        /// <summary>source = also the person's sign-in and server settings: only when the runner is made (after "Guardar y
        /// conectar"), never while they are being edited, so a running poll never mixes old and new details (D01).</summary>
        void Sync(AppSettings main, bool source)
        {
            if (srcFields == null) srcFields = PersonConfig.SourceFields;
            foreach (var pr in typeof(AppSettings).GetProperties())
            {
                if (!pr.CanWrite || !pr.CanRead || pr.GetIndexParameters().Length > 0) continue;
                if (srcFields.Contains(pr.Name) || pr.Name == "SaveHook" || pr.Name == "People") continue;
                pr.SetValue(Ps, pr.GetValue(main, null), null);
            }
            if (source) P.ApplyTo(Ps);
        }
    }

    /// <summary>Alarm logic similar to GDH: very low, low, high, very high, no data, rising/falling fast.</summary>
    class AlarmManager
    {
        readonly AppSettings S;
        readonly Dictionary<string, long> last = new Dictionary<string, long>();
        public long SnoozeUntil;
        /// <summary>Alarm conditions that were true at the last check.</summary>
        public List<string> Active = new List<string>();
        public event Action<string, Reading> Fired;

        public AlarmManager(AppSettings s) { S = s; }

        public bool Inactive(DateTime now)
        {
            if (!S.InactiveEnabled) return false;
            TimeSpan a, b;
            if (!TimeSpan.TryParse(S.InactiveStart, out a) || !TimeSpan.TryParse(S.InactiveEnd, out b)) return false;
            var t = now.TimeOfDay;
            if (a <= b) return t >= a && t < b;
            return t >= a || t < b;
        }

        public void Check(Reading r)
        {
            long now = Gl.Now();
            // no current value, or one ahead of this PC's clock (GW-14): nothing is evaluated and conditions from an earlier
            // reading end (no alarm stays on for a value that is no longer shown). Repeat timers are kept, so a value that
            // returns soon does not sound again at once.
            if (r == null || !ReadingRules.Live(r, now)) { Active = new List<string>(); return; }
            var conds = new List<string>();
            long ageMin = (now - r.Time) / 60000;
            if (ageMin >= S.Alarm(AlarmTypes.Obsolete).Threshold) conds.Add(AlarmTypes.Obsolete);
            else if (ageMin < S.ObsoleteMin)
            {
                int mg = r.Mgdl;
                if (mg <= S.Alarm(AlarmTypes.VeryLow).Threshold) conds.Add(AlarmTypes.VeryLow);
                if (mg <= S.Alarm(AlarmTypes.Low).Threshold) conds.Add(AlarmTypes.Low);
                if (mg >= S.Alarm(AlarmTypes.VeryHigh).Threshold) conds.Add(AlarmTypes.VeryHigh);
                if (mg >= S.Alarm(AlarmTypes.High).Threshold) conds.Add(AlarmTypes.High);
                if (!float.IsNaN(r.Rate))
                {
                    float d5 = r.Rate * 5f;
                    var fa = S.Alarm(AlarmTypes.Falling);
                    if (d5 <= -fa.Threshold && mg <= fa.Border) conds.Add(AlarmTypes.Falling);
                    var ri = S.Alarm(AlarmTypes.Rising);
                    if (d5 >= ri.Threshold && mg >= ri.Border) conds.Add(AlarmTypes.Rising);
                }
            }
            Active = conds;
            foreach (var k in last.Keys.ToList())
                if (!conds.Contains(k)) last.Remove(k);

            string fire = conds.FirstOrDefault(c => S.Alarm(c).Enabled);
            if (fire == null || !S.AlarmsEnabled) return;
            bool force = fire == AlarmTypes.VeryLow && S.ForceVeryLow;
            if (now < SnoozeUntil && !force) return;
            if (Inactive(DateTime.Now) && !force) return;
            var cfg = S.Alarm(fire);
            long lt;
            if (last.TryGetValue(fire, out lt) && now - lt < Math.Max(1, cfg.RepeatMin) * 60000L) return;
            last[fire] = now;
            Log.I("Alarma: " + AlarmTypes.Name(fire));
            var h = Fired;
            if (h != null) h(fire, r);
        }
    }

    /// <summary>Alarm sounds: generated tones per alarm type or a custom file (wav/mp3).</summary>
    static class AlarmSound
    {
        [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
        static extern int mciSendString(string cmd, StringBuilder ret, int len, IntPtr cb);

        static SoundPlayer player;
        static bool mciOpen;

        public static void Play(AlarmConfig cfg)
        {
            Stop();
            try
            {
                if (!string.IsNullOrEmpty(cfg.SoundFile))
                {
                    // only a local sound file is handed to Windows' player, never a network path or text that could
                    // change the player command (GW-11). If it cannot be played, the built-in tone sounds instead: an
                    // alarm is never silent because of its sound file (D04).
                    if (!Media.PlayableSound(cfg.SoundFile)) Log.E("Sonido de alarma no disponible: se usa el tono predeterminado");
                    else if (mciSendString("open \"" + cfg.SoundFile + "\" type mpegvideo alias gpcalarm", null, 0, IntPtr.Zero) != 0)
                        Log.E("Sonido de alarma no se pudo abrir: se usa el tono predeterminado");
                    else
                    {
                        mciOpen = true;
                        if (mciSendString("play gpcalarm repeat", null, 0, IntPtr.Zero) == 0 || mciSendString("play gpcalarm", null, 0, IntPtr.Zero) == 0)
                            return;
                        Log.E("Sonido de alarma no se pudo reproducir: se usa el tono predeterminado");
                        mciSendString("close gpcalarm", null, 0, IntPtr.Zero); mciOpen = false;
                    }
                }
                player = new SoundPlayer(ToneFile(cfg.Type));
                player.PlayLooping();
            }
            catch (Exception ex)
            {
                Log.E("Sound: " + ex.Message);
                SystemSounds.Exclamation.Play();
            }
        }

        public static void Stop()
        {
            try
            {
                if (player != null) { player.Stop(); player.Dispose(); player = null; }
                if (mciOpen) { mciSendString("close gpcalarm", null, 0, IntPtr.Zero); mciOpen = false; }
            }
            catch { }
        }

        static string ToneFile(string type)
        {
            string f = Paths.Checked(Paths.Get("tone_" + type + ".wav")); // never a link (R-07)
            if (!File.Exists(f)) Paths.WriteAtomic(f, MakeWav(Pattern(type)));
            return f;
        }

        static int[,] Pattern(string t)
        {
            switch (t)
            {
                case AlarmTypes.VeryLow: return new[,] { { 1300, 110 }, { 0, 60 }, { 1300, 110 }, { 0, 60 }, { 1300, 110 }, { 0, 60 }, { 1300, 110 }, { 0, 500 } };
                case AlarmTypes.Low: return new[,] { { 880, 220 }, { 0, 120 }, { 880, 220 }, { 0, 800 } };
                case AlarmTypes.High: return new[,] { { 660, 300 }, { 0, 200 }, { 660, 300 }, { 0, 1000 } };
                case AlarmTypes.VeryHigh: return new[,] { { 760, 150 }, { 0, 80 }, { 760, 150 }, { 0, 80 }, { 760, 150 }, { 0, 700 } };
                case AlarmTypes.Obsolete: return new[,] { { 440, 450 }, { 0, 1300 } };
                case AlarmTypes.Rising: return new[,] { { 600, 160 }, { 900, 160 }, { 0, 900 } };
                default: return new[,] { { 900, 160 }, { 600, 160 }, { 0, 900 } };
            }
        }

        static byte[] MakeWav(int[,] pat)
        {
            const int rate = 22050;
            var samples = new List<short>();
            for (int i = 0; i < pat.GetLength(0); i++)
            {
                int freq = pat[i, 0];
                int n = rate * pat[i, 1] / 1000;
                int fade = Math.Min(n / 4, rate / 200);
                for (int k = 0; k < n; k++)
                {
                    double env = 1.0;
                    if (k < fade) env = k / (double)fade;
                    else if (k > n - fade) env = (n - k) / (double)fade;
                    double v = freq == 0 ? 0 : Math.Sin(2 * Math.PI * freq * k / rate) * 0.6 * env;
                    samples.Add((short)(v * short.MaxValue));
                }
            }
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                int dataLen = samples.Count * 2;
                w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + dataLen); w.Write(Encoding.ASCII.GetBytes("WAVE"));
                w.Write(Encoding.ASCII.GetBytes("fmt ")); w.Write(16); w.Write((short)1); w.Write((short)1);
                w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
                w.Write(Encoding.ASCII.GetBytes("data")); w.Write(dataLen);
                foreach (var s in samples) w.Write(s);
                w.Flush();
                return ms.ToArray();
            }
        }
    }
}
