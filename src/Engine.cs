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

        /// <summary>Poll immediately; reset = drop session (new credentials/source).</summary>
        public void PollNow(bool reset)
        {
            if (reset) resetReq = true;
            wake.Set();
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
                wake.WaitOne((int)Math.Max(5000, Math.Min(next - now, 3600000)));
            }
        }

        void FireUpdated() { var h = Updated; if (h != null) h(); }

        void Poll()
        {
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
            var r = so.Fetch(S, Store);
            LastPoll = Gl.Now();
            if (r != null && Gl.Valid(r.Mgdl))
            {
                LastError = "";
                if (r.Time > Gl.Now() + 120000 || r.Time <= 0) r.Time = Gl.Now();
                var cur = Store.Current;
                bool isNew = cur == null || r.Time > cur.Time + 15000 || cur.Source != r.Source;
                Store.Add(new[] { new GlucoseValue(r.Time, r.Mgdl) });
                Complete(r);
                if (isNew)
                {
                    Store.Current = r;
                    Store.Save();
                    Log.I((Tag == "" ? "" : "[" + Tag + "] ") + "Nuevo valor de " + r.Source);
                    var h = NewValue;
                    if (h != null) h(r);
                }
                else
                {
                    if (!float.IsNaN(r.Iob)) cur.Iob = r.Iob;
                    if (!float.IsNaN(r.Cob)) cur.Cob = r.Cob;
                }
            }
            else
            {
                LastError = string.IsNullOrEmpty(so.LastError) ? I18n.T("Sin datos nuevos.") : so.LastError;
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
            Sync(main);
            Ps.SaveHook = () => { p.ReadBack(Ps); main.Save(); };
            Engine = new Engine(Ps, p.HistoryFile, p.Id); // log tag: the opaque ID, never the name
            Alarms = new AlarmManager(Ps);
        }

        public string Name { get { return string.IsNullOrEmpty(P.Name) ? I18n.T("Persona") : P.Name; } }

        /// <summary>Copies display, alarm and timing settings from the main settings, then the person's source.</summary>
        public void Sync(AppSettings main)
        {
            if (srcFields == null) srcFields = PersonConfig.SourceFields;
            foreach (var pr in typeof(AppSettings).GetProperties())
            {
                if (!pr.CanWrite || !pr.CanRead || pr.GetIndexParameters().Length > 0) continue;
                if (srcFields.Contains(pr.Name) || pr.Name == "SaveHook" || pr.Name == "People") continue;
                pr.SetValue(Ps, pr.GetValue(main, null), null);
            }
            P.ApplyTo(Ps);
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
                if (!string.IsNullOrEmpty(cfg.SoundFile) && File.Exists(cfg.SoundFile))
                {
                    mciSendString("open \"" + cfg.SoundFile + "\" type mpegvideo alias gpcalarm", null, 0, IntPtr.Zero);
                    mciOpen = true;
                    if (mciSendString("play gpcalarm repeat", null, 0, IntPtr.Zero) != 0)
                        mciSendString("play gpcalarm", null, 0, IntPtr.Zero);
                    return;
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
