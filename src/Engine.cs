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
    /// <summary>Polls the selected source in the background.</summary>
    class Engine
    {
        public readonly AppSettings S;
        public readonly DataStore Store = new DataStore();
        public volatile string LastError = "";
        public long LastPoll;
        public event Action Updated;
        public event Action<Reading> NewValue;

        readonly object srcLock = new object();
        Source src;
        string srcKey;
        Thread th;
        readonly AutoResetEvent wake = new AutoResetEvent(false);
        volatile bool run = true;
        volatile bool resetReq;

        /// <summary>Person name for the log ("" = main person).</summary>
        public string Tag = "";

        public Engine(AppSettings s) : this(s, "history.csv", "") { }
        public Engine(AppSettings s, string historyFile, string tag)
        {
            S = s;
            Tag = tag ?? "";
            Store.FileName = historyFile;
            Store.Load();
        }

        public void Start()
        {
            th = new Thread(Loop) { IsBackground = true, Name = "GlucoWin-poll" + (Tag == "" ? "" : "-" + Tag) };
            th.Start();
        }

        public void Stop() { run = false; wake.Set(); Store.Save(); Store.Closed = true; } // a poll still running writes nothing more

        /// <summary>Poll immediately; reset = drop session (new credentials/source). A reset also makes a poll that is
        /// still running throw away what it fetched (C09, D01): it belongs to the old settings.</summary>
        public void PollNow(bool reset)
        {
            if (reset) { resetReq = true; Store.NewGeneration(); authFails = 0; rateLimited = false; }
            wake.Set();
        }

        /// <summary>The source page has changes that are not applied yet ("Guardar y conectar"): no polling meanwhile, so
        /// readings of a new account never go into the old history before it is cleared (D01).</summary>
        public volatile bool Paused;

        // back-off after the provider refused the sign-in details or asked to slow down (C08)
        volatile int authFails;
        volatile bool rateLimited;
        bool clockWarned;

        /// <summary>Minutes until the next attempt is allowed after refusals (0 = the normal interval).</summary>
        internal static long BackoffMs(int authFails, bool rateLimited)
        {
            long ms = 0;
            if (authFails > 0) ms = Math.Min(60, 5L << Math.Min(4, authFails - 1)) * 60000L; // 5, 10, 20, 40, 60 min
            if (rateLimited) ms = Math.Max(ms, 15 * 60000L);
            return ms;
        }

        public Source GetSource()
        {
            lock (srcLock)
            {
                string k = S.Source ?? "";
                if (src == null || srcKey != k) { src = Source.Create(k); srcKey = k; }
                return src;
            }
        }

        void Loop()
        {
            while (run)
            {
                try { Poll(); }
                catch (Exception ex) { LastError = "Error: " + ex.Message; Log.E(ex.ToString()); FireUpdated(); }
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
                wake.WaitOne((int)Math.Max(5000, Math.Min(next - now, 3600000)));
            }
        }

        void FireUpdated() { var h = Updated; if (h != null) h(); }

        void Poll()
        {
            if (Paused) return;
            if (resetReq)
            {
                resetReq = false;
                lock (srcLock) { if (src != null) src.Reset(); src = null; }
            }
            var so = GetSource();
            if (so == null)
            {
                LastError = I18n.T("Elige una fuente de datos en Configuración.");
                FireUpdated();
                return;
            }
            so.CredentialsRejected = so.RateLimited = false;
            int gen = Store.Generation;
            Reading r;
            DataStore.BeginPoll(Store, gen); // readings the source adds to the history while fetching are checked too
            try { r = so.Fetch(S, Store); }
            finally { DataStore.EndPoll(); }
            // stopped (person removed, GlucoWin closing), or the source or history changed meanwhile: what was fetched
            // belongs to the old settings and is never stored, shown or alarmed (C09, D01)
            if (!run || Store.Closed || Store.Generation != gen)
            {
                Log.I((Tag == "" ? "" : "[" + Tag + "] ") + "Resultado descartado: la fuente o el historial cambiaron durante la consulta");
                return;
            }
            LastPoll = Gl.Now();
            if (so.CredentialsRejected) authFails++; else if (r != null) authFails = 0;
            rateLimited = so.RateLimited;
            if (r != null && Gl.Valid(r.Mgdl) && r.Time <= 0)
            {
                // a reading without a time is never shown as measured now (D02): it could be an old value
                LastError = I18n.T("La fuente devolvió un valor sin hora de medición: no se muestra.");
                Log.I((Tag == "" ? "" : "[" + Tag + "] ") + "Fuente " + so.Name + ": valor sin hora, descartado");
                FireUpdated();
                return;
            }
            if (r != null && Gl.Valid(r.Mgdl))
            {
                LastError = "";
                // a reading keeps the time it was measured (D02): never re-stamped as "now". One that seems to come from
                // the future means this PC's clock is behind; it is still the same reading, shown once.
                if (r.Time > Gl.Now() + 120000 && !clockWarned) { clockWarned = true; Log.E("La hora de este PC parece atrasada respecto a la fuente de datos"); }
                var cur = Store.Current;
                bool isNew = cur == null || r.Time > cur.Time + 15000 || cur.Source != r.Source;
                DataStore.BeginPoll(Store, gen);
                try { Store.Add(new[] { new GlucoseValue(r.Time, r.Mgdl) }); }
                finally { DataStore.EndPoll(); }
                Complete(r);
                if (isNew && Store.Generation == gen && run)
                {
                    Store.Current = r;
                    Store.Save();
                    Log.I((Tag == "" ? "" : "[" + Tag + "] ") + "Nuevo valor de " + r.Source);
                    var h = NewValue;
                    if (h != null) h(r);
                }
                else if (!isNew && cur != null)
                {
                    if (!float.IsNaN(r.Iob)) cur.Iob = r.Iob;
                    if (!float.IsNaN(r.Cob)) cur.Cob = r.Cob;
                }
            }
            else
            {
                LastError = string.IsNullOrEmpty(so.LastError) ? I18n.T("Sin datos nuevos.") : so.LastError;
                long back = BackoffMs(authFails, rateLimited);
                if (back > 0) LastError += " " + I18n.T("Próximo intento en {0} min.", back / 60000);
                Log.I((Tag == "" ? "" : "[" + Tag + "] ") + "Fuente " + so.Name + ": " + LastError);
            }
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
            if (r == null) return;
            long now = Gl.Now();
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
