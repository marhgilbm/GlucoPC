using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace GlucoPC
{
    /// <summary>What is known to be missing from each history, kept across restarts (GW-08), and the recovery copies
    /// GlucoWin keeps of damaged or unreadable history files (GW-09).
    ///
    /// integrity.json in the data folder holds, per history file (e.g. "history" or "history_ab12"), events such as
    /// "3 damaged blocks were left out; a copy of the file as it was is history.dat.damaged-20261221-101500". It holds
    /// no readings, names, IDs of accounts, paths or tokens. It is written before anything is rewritten or moved, so a
    /// history that opens fine after a repair is still known to be incomplete.
    ///
    /// It is never trusted to make anything look better than the files: every recovery copy on disk that it does not
    /// mention counts as a problem of unknown size (also when integrity.json is missing or cannot be read), and only the
    /// user can mark a problem as understood ("acknowledged"). Nothing here is deleted automatically.</summary>
    static class HistoryIntegrity
    {
        public const string FileName = "integrity.json";
        const int MaxFileBytes = 64 * 1024, MaxHistories = 64, MaxEvents = 20;
        static readonly object lk = new object();

        /// <summary>A history file's name without extension, as Safe.HistoryPath allows it.</summary>
        static readonly Regex StemRx = new Regex("^history(_[A-Za-z0-9_-]{1,40})?$", RegexOptions.CultureInvariant);
        /// <summary>A recovery copy: "history_x.dat.damaged-20261221-101500" (optionally "-2"). Group 1 = stem, 2 = csv/dat, 3 = kind.</summary>
        static readonly Regex ArchiveRx = new Regex(@"^(history(?:_[A-Za-z0-9_-]{1,40})?)\.(csv|dat)\.(damaged|unreadable|malformed)-(\d{8}-\d{6})(?:-(\d{1,3}))?$",
            RegexOptions.CultureInvariant);
        static readonly string[] Reasons = { "damaged", "unreadable", "malformed", "key-reset", "context" };

        public class Event
        {
            public string Utc { get; set; }
            /// <summary>damaged (blocks left out), unreadable (another key), malformed (rows that are not readings),
            /// key-reset (set aside when the user started a new key), context (the file belongs to another history).</summary>
            public string Reason { get; set; }
            /// <summary>How many blocks or rows; -1 = unknown (e.g. a whole file that could not be read).</summary>
            public int Count { get; set; }
            /// <summary>The recovery copy's file name (no folder), or null.</summary>
            public string Archive { get; set; }
            /// <summary>The user said they understand this part of the history is missing. It is still listed.</summary>
            public bool Acknowledged { get; set; }
            /// <summary>Not in integrity.json: inferred from a recovery copy on disk.</summary>
            internal bool Inferred;
        }

        public class Entry
        {
            public string Stem { get; set; }
            public List<Event> Events { get; set; }
            /// <summary>The user deleted this history: readings measured up to this time (unix ms) are not taken in again
            /// from the provider (a restore by the user still can). 0 = never deleted.</summary>
            public long ClearedBefore { get; set; }
        }

        class Doc
        {
            public int Schema { get; set; }
            public List<Entry> Histories { get; set; }
        }

        static string FilePath { get { return Paths.Get(FileName); } }

        /// <summary>Tests: makes every write fail (as a full disk would).</summary>
        internal static volatile bool ForceWriteFailure;

        // ---------- reading (never writes) ----------

        /// <summary>The saved document; null when there is none. corrupt = it exists but is not valid (then nothing in
        /// it is used, and every recovery copy counts as an open problem).</summary>
        static Doc Read(out bool corrupt)
        {
            corrupt = false;
            string f;
            try { f = Paths.Checked(FilePath); } catch { corrupt = true; return null; }
            if (!File.Exists(f)) return null;
            try
            {
                var fi = new FileInfo(f);
                if (fi.Length > MaxFileBytes) { corrupt = true; return null; }
                var bytes = File.ReadAllBytes(f);
                string text = new UTF8Encoding(false, true).GetString(bytes);
                var d = Json.De<Doc>(text);
                if (!Valid(d)) { corrupt = true; return null; }
                return d;
            }
            catch (Exception) { corrupt = true; return null; }
        }

        static bool Valid(Doc d)
        {
            if (d == null || d.Schema != 1 || d.Histories == null || d.Histories.Count > MaxHistories) return false;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var e in d.Histories)
            {
                if (e == null || e.Stem == null || !StemRx.IsMatch(e.Stem) || !seen.Add(e.Stem) || e.ClearedBefore < 0) return false;
                if (e.Events == null) e.Events = new List<Event>();
                if (e.Events.Count > MaxEvents) return false;
                foreach (var ev in e.Events)
                {
                    DateTime t;
                    if (ev == null || Array.IndexOf(Reasons, ev.Reason) < 0 || ev.Count < -1) return false;
                    if (ev.Utc == null || !DateTime.TryParseExact(ev.Utc, "yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out t)) return false;
                    if (ev.Archive != null)
                    {
                        var m = ArchiveRx.Match(ev.Archive);
                        if (!m.Success || m.Groups[1].Value != e.Stem) return false;
                    }
                }
            }
            return true;
        }

        /// <summary>The recovery copies of one history in the data folder: exact names only, files only, never links.</summary>
        public static List<string> Archives(string stem)
        {
            var l = new List<string>();
            if (stem == null || !StemRx.IsMatch(stem)) return l;
            try
            {
                foreach (var f in Directory.GetFiles(Paths.Dir, stem + ".*"))
                {
                    string n = Path.GetFileName(f);
                    var m = ArchiveRx.Match(n);
                    if (!m.Success || m.Groups[1].Value != stem) continue;
                    l.Add(n);
                }
            }
            catch { }
            l.Sort(StringComparer.Ordinal);
            return l;
        }

        /// <summary>Every history with a recovery copy in the data folder (also people no longer in the settings).</summary>
        public static List<string> StemsWithArchives()
        {
            var l = new HashSet<string>(StringComparer.Ordinal);
            try
            {
                foreach (var f in Directory.GetFiles(Paths.Dir, "history*"))
                {
                    var m = ArchiveRx.Match(Path.GetFileName(f));
                    if (m.Success) l.Add(m.Groups[1].Value);
                }
            }
            catch { }
            return l.OrderBy(x => x, StringComparer.Ordinal).ToList();
        }

        /// <summary>What is known to be missing from this history and not yet acknowledged by the user: recorded events,
        /// plus every recovery copy on disk that no event mentions (count unknown). Read-only.</summary>
        public static List<Event> Open(string stem)
        {
            return All(stem).Where(e => !e.Acknowledged).ToList();
        }

        /// <summary>Everything known for this history, acknowledged or not. Read-only.</summary>
        public static List<Event> All(string stem)
        {
            bool corrupt;
            Doc d;
            lock (lk) d = Read(out corrupt);
            var l = new List<Event>();
            var e = d == null ? null : d.Histories.FirstOrDefault(x => x.Stem == stem);
            if (e != null) l.AddRange(e.Events);
            var named = new HashSet<string>(l.Where(x => x.Archive != null).Select(x => x.Archive), StringComparer.Ordinal);
            foreach (var a in Archives(stem))
                if (!named.Contains(a))
                {
                    var m = ArchiveRx.Match(a);
                    l.Add(new Event { Utc = null, Reason = m.Groups[3].Value, Count = -1, Archive = a, Inferred = true });
                }
            return l;
        }

        /// <summary>Every history with something missing that the user has not acknowledged yet (GW-08), with how many
        /// problems each has. Read-only.</summary>
        public static Dictionary<string, int> OpenProblems()
        {
            lock (lk) if (openCache != null && DateTime.UtcNow - openAt < TimeSpan.FromSeconds(30)) return new Dictionary<string, int>(openCache, StringComparer.Ordinal);
            var stems = new HashSet<string>(StemsWithArchives(), StringComparer.Ordinal);
            bool corrupt;
            Doc d;
            lock (lk) d = Read(out corrupt);
            if (d != null) foreach (var e in d.Histories) if (e.Events.Any(x => !x.Acknowledged)) stems.Add(e.Stem);
            var r = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var s in stems) { int n = Open(s).Count; if (n > 0) r[s] = n; }
            lock (lk) { openCache = r; openAt = DateTime.UtcNow; }
            return new Dictionary<string, int>(r, StringComparer.Ordinal);
        }
        static Dictionary<string, int> openCache; // under lk; cleared by every change
        static DateTime openAt;
        /// <summary>Forget the cached summary (a recovery copy was added or deleted outside the record).</summary>
        public static void Invalidate() { lock (lk) openCache = null; }

        /// <summary>integrity.json exists but cannot be used (every recovery copy then counts as an open problem).</summary>
        public static bool Unreadable { get { bool c; lock (lk) Read(out c); return c; } }

        /// <summary>Readings up to this time were deleted by the user and are not taken in again (0 = none).</summary>
        public static long ClearedBefore(string stem)
        {
            bool corrupt;
            Doc d;
            lock (lk) d = Read(out corrupt);
            var e = d == null ? null : d.Histories.FirstOrDefault(x => x.Stem == stem);
            return e == null ? 0 : e.ClearedBefore;
        }

        // ---------- changes (all through one atomic write) ----------

        /// <summary>Applies a change and saves. A missing file starts empty; a file that cannot be used is kept as
        /// integrity.json.bak and replaced (what it said is lost, but every recovery copy still counts as a problem).
        /// Returns false when nothing could be saved.</summary>
        static bool Change(Func<Doc, bool> change)
        {
            lock (lk)
            {
                openCache = null;
                try
                {
                    if (ForceWriteFailure) throw new IOException("integrity write failure (test)");
                    bool corrupt;
                    var d = Read(out corrupt) ?? new Doc { Schema = 1, Histories = new List<Entry>() };
                    if (!change(d)) return true;
                    // bounded, but a problem not yet reviewed is never dropped for space, nor a deletion boundary that only this
                    // file holds (GW-17). First fully reviewed entries without a boundary, then fully reviewed ones whose boundary is
                    // safely in the history's deletion record (the copy here is only for older versions), oldest first. If that is
                    // not enough, nothing is saved.
                    while (d.Histories.Count > MaxHistories)
                    {
                        int i = d.Histories.FindIndex(x => x.ClearedBefore == 0 && x.Events.All(ev => ev.Acknowledged));
                        if (i < 0) i = d.Histories.FindIndex(x => x.Events.All(ev => ev.Acknowledged) && TombHolds(x.Stem, x.ClearedBefore));
                        if (i < 0) throw new IOException("integrity record full");
                        d.Histories.RemoveAt(i);
                    }
                    string json = Json.Ser(d);
                    if (Encoding.UTF8.GetByteCount(json) > MaxFileBytes) throw new IOException("integrity record too large");
                    Directory.CreateDirectory(Paths.Dir);
                    Paths.WriteAtomic(FilePath, new UTF8Encoding(false).GetBytes(json), corrupt ? FilePath + ".bak" : null);
                    return true;
                }
                catch (Exception ex) { Log.E("Integridad del historial: no se pudo guardar (" + ex.GetType().Name + ")"); return false; }
            }
        }

        static Entry EntryFor(Doc d, string stem)
        {
            var e = d.Histories.FirstOrDefault(x => x.Stem == stem);
            if (e == null) { e = new Entry { Stem = stem, Events = new List<Event>() }; d.Histories.Add(e); }
            if (e.Events == null) e.Events = new List<Event>();
            return e;
        }

        /// <summary>Records that part of a history is missing. Returns false when it could not be saved.</summary>
        public static bool Record(string stem, string reason, int count, string archive)
        {
            if (stem == null || !StemRx.IsMatch(stem) || Array.IndexOf(Reasons, reason) < 0) return false;
            return Change(d =>
            {
                var e = EntryFor(d, stem);
                if (archive != null && e.Events.Any(x => x.Archive == archive)) return false;
                e.Events.Add(new Event { Utc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture), Reason = reason, Count = count < -1 ? -1 : count, Archive = archive });
                // bounded: the oldest acknowledged events go first, open ones are never dropped for space
                while (e.Events.Count > MaxEvents)
                {
                    int i = e.Events.FindIndex(x => x.Acknowledged);
                    if (i < 0) i = 0;
                    e.Events.RemoveAt(i);
                }
                return true;
            });
        }

        /// <summary>The user understands what is missing from this history: every open problem (also recovery copies
        /// the record did not mention) is kept, marked acknowledged. Nothing is deleted.</summary>
        public static bool Acknowledge(string stem)
        {
            var inferred = All(stem).Where(x => x.Inferred).ToList();
            return Change(d =>
            {
                var e = EntryFor(d, stem);
                foreach (var ev in e.Events) ev.Acknowledged = true;
                foreach (var ev in inferred)
                    e.Events.Add(new Event { Utc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture), Reason = ev.Reason, Count = -1, Archive = ev.Archive, Acknowledged = true });
                while (e.Events.Count > MaxEvents) e.Events.RemoveAt(0);
                return true;
            });
        }

        /// <summary>The user deleted this history now: readings measured up to this time are not taken in again.</summary>
        public static bool SetCleared(string stem, long beforeMs)
        {
            return Change(d => { EntryFor(d, stem).ClearedBefore = beforeMs; return true; });
        }

        /// <summary>After the user deleted recovery copies: their events stay on record (the readings are still missing), marked
        /// reviewed and without a copy. The whole entry goes only when forgetAll (the person was removed and all their files are gone).</summary>
        static bool Forget(string stem, bool forgetAll)
        {
            var present = new HashSet<string>(Archives(stem), StringComparer.Ordinal);
            return Change(d =>
            {
                var e = d.Histories.FirstOrDefault(x => x.Stem == stem);
                if (e == null) return false;
                if (forgetAll && present.Count == 0) { d.Histories.Remove(e); return true; }
                // an event whose copy is gone, or that had no copy (nothing left to recover), is resolved by the deletion: kept as
                // a reviewed fact, so the record still says readings went missing then (GW-08)
                foreach (var x in e.Events)
                    if (x.Archive == null || !present.Contains(x.Archive)) { x.Acknowledged = true; x.Archive = null; }
                return true;
            });
        }

        // ---------- recovery copies ----------

        /// <summary>A name for a new recovery copy of a data-folder file that does not exist yet.</summary>
        static string NewArchiveName(string file, string kind)
        {
            string baseName = Path.GetFileName(file) + "." + kind + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            for (int i = 0; i <= 999; i++)
            {
                string n = i == 0 ? baseName : baseName + "-" + i;
                if (!File.Exists(Paths.Get(n))) return n;
            }
            throw new IOException("no free name for a recovery copy");
        }

        static string Hash(byte[] b) { using (var h = SHA256.Create()) return Convert.ToBase64String(h.ComputeHash(b)); }

        /// <summary>Copies a history file as it is into a new recovery copy, and checks the copy byte for byte before
        /// returning its name. A copy with the same content that already exists is used instead of a second one.
        /// Throws when no verified copy could be made: the original must then not be rewritten.</summary>
        public static string CopyArchive(string file, string kind)
        {
            if (ForceWriteFailure) throw new IOException("archive write failure (test)");
            string src = Paths.Checked(file);
            string stem = Path.GetFileNameWithoutExtension(src);
            byte[] data;
            using (var fs = new FileStream(src, FileMode.Open, FileAccess.Read, FileShare.Read)) // no writer meanwhile
            {
                if (fs.Length > 1024L * 1024 * 1024) throw new IOException("history file too large to copy");
                data = new byte[fs.Length];
                int off = 0;
                while (off < data.Length) { int n = fs.Read(data, off, data.Length - off); if (n <= 0) throw new IOException("short read"); off += n; }
            }
            string h = Hash(data);
            string ext = Path.GetExtension(src).TrimStart('.');
            foreach (var a in Archives(stem))
            {
                var m = ArchiveRx.Match(a);
                if (m.Groups[2].Value != ext || m.Groups[3].Value != kind) continue;
                try { var p = Paths.Checked(Paths.Get(a)); if (new FileInfo(p).Length == data.Length && Hash(File.ReadAllBytes(p)) == h) return a; }
                catch { }
            }
            string name = NewArchiveName(src, kind);
            string dest = Paths.Checked(Paths.Get(name));
            bool created = false;
            try
            {
                using (var fs = new FileStream(dest, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    created = true;
                    fs.Write(data, 0, data.Length);
                    fs.Flush(true);
                }
                if (Hash(File.ReadAllBytes(dest)) != h) throw new IOException("the recovery copy does not match");
                return name;
            }
            catch
            {
                if (created) try { File.Delete(dest); } catch { }
                throw;
            }
        }

        /// <summary>Moves a history file aside as a recovery copy (kept, never overwritten). Returns the copy's name.</summary>
        public static string MoveArchive(string file, string kind)
        {
            if (ForceWriteFailure) throw new IOException("archive write failure (test)");
            string src = Paths.Checked(file);
            for (int tries = 0; tries < 4; tries++)
            {
                string name = NewArchiveName(src, kind);
                try { File.Move(src, Paths.Checked(Paths.Get(name))); return name; } // fails if the name appeared meanwhile
                catch (IOException) { if (tries == 3 || !File.Exists(src)) throw; } // a name collision: try the next name
            }
            throw new IOException("could not move the file aside");
        }

        // ---------- deletion records (GW-17) ----------
        //
        // Each history the user deleted (or whose person was removed) has its own small record "<history>.deleted.json":
        // which readings may never be taken in again (Cutoff) and whether the deletion is still unfinished (Pending).
        // One file per history: no cap on how many there are, and a damaged record affects only its own history. The
        // record is written and read back BEFORE anything is deleted; if that fails, nothing is deleted. A pending
        // deletion is finished at the next start (or the next save) before the history's files can be read or written.

        public class Tomb
        {
            public int Schema { get; set; }
            /// <summary>Readings measured at or before this time (unix ms) are never taken in from a provider again (0 = none).</summary>
            public long Cutoff { get; set; }
            /// <summary>The deletion is not finished yet: the history's files must not be read, shown or written.</summary>
            public bool Pending { get; set; }
            /// <summary>The deletion also covers the history's recovery copies.</summary>
            public bool Archives { get; set; }
            /// <summary>"clear" (the user deleted the readings) or "remove" (the person or connection was removed).</summary>
            public string Kind { get; set; }
            public string Utc { get; set; }
        }

        public enum TombState { None, Ok, Unreadable }

        const int MaxTombBytes = 4096;
        static readonly Regex TombRx = new Regex(@"^(history(?:_[A-Za-z0-9_-]{1,40})?)\.deleted\.json$", RegexOptions.CultureInvariant);
        static readonly object tombLock = new object();

        public static string TombName(string stem) { return stem + ".deleted.json"; }

        /// <summary>Tests: makes writing deletion records fail (a full disk or a locked file).</summary>
        internal static volatile bool ForceTombFailure;
        /// <summary>Tests (GW-19): only the record that marks a deletion finished cannot be written.</summary>
        internal static volatile bool ForceFinalTombFailure;
        /// <summary>Tests (GW-19): the record marking a deletion finished is written but cannot be read back (its write succeeded).</summary>
        internal static volatile bool ForceTombReadbackFailure;

        /// <summary>The deletion record of one history. Unreadable = it exists but cannot be trusted (damaged, too big, a
        /// link, or its folder cannot be read): the history must then be treated as possibly deleted (fail closed).</summary>
        public static Tomb ReadTomb(string stem, out TombState state)
        {
            state = TombState.Unreadable;
            if (stem == null || !StemRx.IsMatch(stem)) return null;
            string p;
            try { p = Paths.Checked(Paths.Get(TombName(stem))); } catch { return null; }
            var pres = Exists(p);
            if (pres == Presence.Absent) { state = TombState.None; return null; }
            if (pres == Presence.Unknown) return null;
            try
            {
                lock (tombLock)
                {
                    var fi = new FileInfo(p);
                    if (fi.Length > MaxTombBytes) return null;
                    var t = Json.De<Tomb>(new UTF8Encoding(false, true).GetString(File.ReadAllBytes(p)));
                    if (t == null || t.Schema != 1 || t.Cutoff < 0 || t.Cutoff > Gl.MaxTime || (t.Kind != "clear" && t.Kind != "remove")) return null;
                    state = TombState.Ok;
                    return t;
                }
            }
            catch { return null; }
        }

        /// <summary>The history's deletion record is readable and holds a boundary at least this late (so a copy elsewhere may go).</summary>
        static bool TombHolds(string stem, long cut)
        {
            TombState st;
            var t = ReadTomb(stem, out st);
            return st == TombState.Ok && t != null && t.Cutoff >= cut;
        }

        /// <summary>Writes a deletion record and reads it back. Returns false when it is not certainly on disk as written.</summary>
        public static bool WriteTomb(string stem, Tomb t)
        {
            if (stem == null || !StemRx.IsMatch(stem) || t == null) return false;
            try
            {
                if (ForceTombFailure) throw new IOException("deletion record write failure (test)");
                if (ForceFinalTombFailure && !t.Pending) throw new IOException("final deletion record write failure (test)");
                t.Schema = 1;
                if (t.Utc == null) t.Utc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
                string json = Json.Ser(t);
                lock (tombLock)
                {
                    Directory.CreateDirectory(Paths.Dir);
                    Paths.WriteAtomic(Paths.Get(TombName(stem)), new UTF8Encoding(false).GetBytes(json));
                }
                if (ForceTombReadbackFailure && !t.Pending) throw new IOException("deletion record read-back failure (test)");
                TombState st;
                var back = ReadTomb(stem, out st);
                if (st != TombState.Ok || back.Cutoff != t.Cutoff || back.Pending != t.Pending || back.Archives != t.Archives || back.Kind != t.Kind)
                    throw new IOException("the deletion record does not read back as written");
                return true;
            }
            catch (Exception ex) { Log.E("Registro de borrado: no se pudo guardar (" + ex.GetType().Name + ")"); return false; }
        }

        /// <summary>Keeps a copy of a deletion record that cannot be read ("...deleted.json.bad-yyyyMMdd-HHmmss"), byte for
        /// byte, and checks it. GW-21: the record itself stays where it is until the caller replaces it in one atomic write,
        /// so an interruption never leaves the history with no record at all (which would look as if it was never deleted).</summary>
        public static void PreserveDamagedRecord(string stem)
        {
            if (stem == null || !StemRx.IsMatch(stem)) throw new IOException("not a history");
            string src = Paths.Checked(Paths.Get(TombName(stem)));
            string name = TombName(stem) + ".bad-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            for (int i = 0; i <= 99; i++)
            {
                string n = i == 0 ? name : name + "-" + i;
                if (Exists(Paths.Get(n)) != Presence.Absent) continue;
                string dst = Paths.Checked(Paths.Get(n));
                lock (tombLock)
                {
                    byte[] orig = File.ReadAllBytes(src);
                    File.Copy(src, dst, false);
                    if (!orig.SequenceEqual(File.ReadAllBytes(dst))) throw new IOException("the copy of the deletion record differs");
                }
                return;
            }
            throw new IOException("no free name");
        }

        /// <summary>Tests (GW-21): the repair of a damaged record stops after the copy was kept and before the record is
        /// replaced, as a crash or power cut there would.</summary>
        internal static volatile bool CrashAfterRecordCopy;

        /// <summary>Readings measured up to this time are never taken in again (0 = none). unknown = a deletion record exists
        /// but cannot be read: the caller must fail closed (GW-17).</summary>
        public static long CutoffOf(string stem, out bool unknown)
        {
            TombState st;
            var t = ReadTomb(stem, out st);
            unknown = st == TombState.Unreadable;
            long c = ClearedBefore(stem); // older versions kept it only in integrity.json
            if (t != null) c = Math.Max(c, t.Cutoff);
            return c;
        }

        /// <summary>A deletion of this history was started and has not been confirmed finished (or its record cannot be read).</summary>
        public static bool DeletionPending(string stem)
        {
            TombState st;
            var t = ReadTomb(stem, out st);
            return st == TombState.Unreadable || (t != null && t.Pending);
        }

        // ---------- what is on disk (GW-17) ----------

        public enum Presence { Absent, Present, Unknown }

        /// <summary>Whether a file is there. Only "not found" proves absence: a refused access is Unknown, never "deleted".</summary>
        public static Presence Exists(string path)
        {
            try { File.GetAttributes(path); return Presence.Present; }
            catch (FileNotFoundException) { return Presence.Absent; }
            catch (DirectoryNotFoundException) { return Presence.Absent; }
            catch { return Presence.Unknown; }
        }

        /// <summary>A listing of the data folder that says whether it is complete.</summary>
        public class Listing
        {
            public readonly List<string> Names = new List<string>();
            public bool Complete = true;
        }

        /// <summary>Tests: the data folder cannot be listed (access denied).</summary>
        internal static volatile bool ForceListFailure;

        static Listing ListDataFolder()
        {
            var l = new Listing();
            try
            {
                if (ForceListFailure) throw new UnauthorizedAccessException("listing failure (test)");
                // GW-21: only "not found" proves there is no data folder; a folder that cannot be checked (access refused,
                // an offline drive) is an incomplete listing, never "empty"
                var dir = Exists(Paths.Dir);
                if (dir == Presence.Absent) return l;
                if (dir == Presence.Unknown) { l.Complete = false; return l; }
                foreach (var f in Directory.GetFiles(Paths.Dir)) l.Names.Add(Path.GetFileName(f));
            }
            catch { l.Complete = false; }
            return l;
        }

        static readonly Regex HistoryFileRx = new Regex(@"^(history(?:_[A-Za-z0-9_-]{1,40})?)\.(csv|dat)$", RegexOptions.CultureInvariant);

        /// <summary>Every history that has anything in the data folder: its own file (plain or encrypted), a recovery copy,
        /// or a deletion record. Complete = false when the folder could not be listed (then do not assume none exist).</summary>
        public static Listing HistoryStems()
        {
            var all = ListDataFolder();
            var r = new Listing { Complete = all.Complete };
            var set = new SortedSet<string>(StringComparer.Ordinal);
            foreach (var n in all.Names)
            {
                var m = HistoryFileRx.Match(n);
                if (m.Success) { set.Add(m.Groups[1].Value); continue; }
                m = ArchiveRx.Match(n);
                if (m.Success) { set.Add(m.Groups[1].Value); continue; }
                m = TombRx.Match(n);
                if (m.Success) set.Add(m.Groups[1].Value);
            }
            r.Names.AddRange(set);
            return r;
        }

        /// <summary>Histories whose own file (not only a recovery copy or a record) is in the data folder.</summary>
        public static Listing StemsWithFiles()
        {
            var all = ListDataFolder();
            var r = new Listing { Complete = all.Complete };
            var set = new SortedSet<string>(StringComparer.Ordinal);
            foreach (var n in all.Names) { var m = HistoryFileRx.Match(n); if (m.Success) set.Add(m.Groups[1].Value); }
            r.Names.AddRange(set);
            return r;
        }

        /// <summary>Recovery copies of one history, saying whether the listing is complete.</summary>
        public static Listing ArchivesChecked(string stem)
        {
            var all = ListDataFolder();
            var r = new Listing { Complete = all.Complete };
            if (stem == null || !StemRx.IsMatch(stem)) return r;
            foreach (var n in all.Names) { var m = ArchiveRx.Match(n); if (m.Success && m.Groups[1].Value == stem) r.Names.Add(n); }
            r.Names.Sort(StringComparer.Ordinal);
            return r;
        }

        // ---------- deleting (GW-09, GW-17) ----------

        public class DeleteResult
        {
            /// <summary>Files deleted and confirmed gone.</summary>
            public int Deleted;
            /// <summary>Files listed but already gone when deleted (proven absent).</summary>
            public int AlreadyAbsent;
            /// <summary>Files that could not be deleted, or are still there afterwards.</summary>
            public int Failed;
            /// <summary>Files refused: a link, or a name outside GlucoWin's data folder (left alone, never followed).</summary>
            public int Refused;
            /// <summary>Files whose deletion could not be confirmed (access to check them was refused).</summary>
            public int Unverified;
            /// <summary>Recovery copies kept because the user chose to keep them; -1 = could not be counted.</summary>
            public int ArchivesKept;
            /// <summary>The data folder could not be listed completely: there may be files that were not even seen.</summary>
            public bool ListingIncomplete;
            /// <summary>The deletion record could not be written first: NOTHING was deleted.</summary>
            public bool MarkerFailed;
            /// <summary>Everything was deleted but the record could not be marked finished (retried at the next start).</summary>
            public bool FinalizeFailed;
            /// <summary>The deletion is not finished and will be retried (the history is not shown or written meanwhile).</summary>
            public bool Pending;

            public bool Complete { get { return Failed == 0 && Refused == 0 && Unverified == 0 && !ListingIncomplete && !MarkerFailed && !FinalizeFailed && !Pending; } }
            /// <summary>Files the user should know are still there, or may be.</summary>
            public int Problems { get { return Failed + Refused + Unverified; } }

            public void Add(DeleteResult o)
            {
                if (o == null) return;
                Deleted += o.Deleted; AlreadyAbsent += o.AlreadyAbsent; Failed += o.Failed; Refused += o.Refused; Unverified += o.Unverified;
                ArchivesKept = ArchivesKept < 0 || o.ArchivesKept < 0 ? -1 : ArchivesKept + o.ArchivesKept;
                ListingIncomplete |= o.ListingIncomplete; MarkerFailed |= o.MarkerFailed; FinalizeFailed |= o.FinalizeFailed; Pending |= o.Pending;
            }
        }

        /// <summary>The files of one history that a deletion covers: the history itself (csv and dat), temporary files
        /// GlucoWin left from it, and (when archives) its recovery copies. Exact names of this history only: never a
        /// wildcard that could match another person's files or anything else. The deletion record is not included.</summary>
        public static List<string> FilesOf(string stem, bool archives) { return FilesOfChecked(stem, archives).Names; }

        public static Listing FilesOfChecked(string stem, bool archives)
        {
            var all = ListDataFolder();
            var l = new Listing { Complete = all.Complete };
            if (stem == null || !StemRx.IsMatch(stem)) return l;
            var tmpRx = new Regex("^~" + Regex.Escape(stem) + @"\.(csv|dat)\.[0-9a-f]{12}\.tmp$", RegexOptions.CultureInvariant);
            foreach (var n in all.Names)
            {
                if (n == stem + ".csv" || n == stem + ".dat" || tmpRx.IsMatch(n)) l.Names.Add(n);
                else if (archives) { var m = ArchiveRx.Match(n); if (m.Success && m.Groups[1].Value == stem) l.Names.Add(n); }
            }
            l.Names.Sort(StringComparer.Ordinal);
            return l;
        }

        /// <summary>Deletes listed files of one history and checks they are gone. Links are refused, not followed; a file is
        /// counted as deleted only when it is proven absent afterwards.</summary>
        static void DeleteNames(IEnumerable<string> names, DeleteResult r)
        {
            foreach (var n in names)
            {
                string p;
                try { p = Paths.Checked(Paths.Get(n)); }
                catch { r.Refused++; continue; } // a link or a name outside the folder: left alone
                var before = Exists(p);
                if (before == Presence.Absent) { r.AlreadyAbsent++; continue; }
                try { File.Delete(p); }
                catch (Exception ex) { r.Failed++; Log.E("Borrar historial: un archivo no se pudo borrar (" + ex.GetType().Name + ")"); continue; }
                var after = Exists(p);
                if (after == Presence.Absent) r.Deleted++;
                else if (after == Presence.Present) r.Failed++;
                else r.Unverified++;
            }
        }

        /// <summary>Tests: stops a deletion right after its record was written (as a crash would), so a restart can be checked.</summary>
        internal static volatile bool CrashAfterMarker;

        /// <summary>Deletes one history durably (GW-17). First the deletion record (cutoff, pending) is written and read back;
        /// if that fails nothing is deleted. Then the files are deleted and checked; only when everything is confirmed gone
        /// is the record marked finished. Otherwise it stays pending and the deletion is finished later (Resume).
        /// cutoff: readings measured up to this time are never taken in again (0 = no cutoff). The caller has already
        /// stopped anything that could write this history. The shared history key is never deleted here.</summary>
        public static DeleteResult DeleteDurably(string stem, bool archives, long cutoff, string kind)
        {
            var r = new DeleteResult();
            if (stem == null || !StemRx.IsMatch(stem)) { r.MarkerFailed = true; return r; }
            TombState st;
            var old = ReadTomb(stem, out st);
            // never lower a valid boundary already recorded (a clock set back after an earlier deletion must not reopen it)
            long keep = st == TombState.Ok ? old.Cutoff : 0;
            var tomb = new Tomb { Cutoff = Math.Max(keep, Math.Max(0, cutoff)), Pending = true, Archives = archives || (old != null && old.Pending && old.Archives), Kind = kind };
            if (!WriteTomb(stem, tomb)) { r.MarkerFailed = true; Log.E("Borrar historial (" + stem + "): no se pudo guardar el registro; no se ha borrado nada"); return r; }
            // readings of this history still waiting in memory are deleted too, and every other copy of it in memory (a
            // background conversion, a stopped engine) may no longer write its files (GW-19, GW-21)
            DataStore.DeletionStarted(stem);
            // also in integrity.json, as before, for older versions (best effort: the record above is the one that counts)
            if (tomb.Cutoff > 0) SetCleared(stem, tomb.Cutoff);
            if (CrashAfterMarker) { r.Pending = true; return r; }
            return Finish(stem, tomb, r);
        }

        static DeleteResult Finish(string stem, Tomb tomb, DeleteResult r)
        {
            var files = FilesOfChecked(stem, tomb.Archives);
            r.ListingIncomplete = !files.Complete;
            DeleteNames(files.Names, r);
            // GW-21: the history's own files by their exact names too. Windows names ignore letter case, so a file listed as
            // "HISTORY_x.CSV" (copied in by hand) is the file GlucoWin reads as "history_x.csv": it is deleted and checked by
            // that name, never left behind unnoticed (nothing else is matched: an unrelated name is never touched)
            foreach (var own in new[] { stem + ".csv", stem + ".dat" })
            {
                if (files.Names.Contains(own)) continue;
                string p;
                try { p = Paths.Checked(Paths.Get(own)); } catch { continue; }
                if (Exists(p) == Presence.Absent) continue;
                DeleteNames(new[] { own }, r);
            }
            // what is left: listed again, so a file that appeared meanwhile or could not be listed is not missed
            var again = FilesOfChecked(stem, tomb.Archives);
            if (!again.Complete) r.ListingIncomplete = true;
            else if (again.Names.Count > 0 && r.Problems == 0) r.Failed += again.Names.Count;
            if (r.Problems == 0)
                foreach (var own in new[] { stem + ".csv", stem + ".dat" })
                {
                    Presence pr;
                    try { pr = Exists(Paths.Checked(Paths.Get(own))); } catch { pr = Presence.Unknown; }
                    if (pr == Presence.Present) r.Failed++; else if (pr == Presence.Unknown) r.Unverified++;
                }
            if (!tomb.Archives)
            {
                var a = ArchivesChecked(stem);
                r.ArchivesKept = a.Complete ? a.Names.Count : -1;
            }
            if (r.Problems == 0 && !r.ListingIncomplete)
            {
                tomb.Pending = false;
                tomb.Utc = null;
                if (WriteTomb(stem, tomb)) Forget(stem, tomb.Kind == "remove" && tomb.Archives);
                else
                {
                    // GW-19: the files are gone but the record may still say "pending" (or may not read back): the deletion is
                    // NOT finished. The history stays blocked (nothing new is written into it, so a later retry can never
                    // delete readings taken in after the deletion) until a retry reads the record as finished or finishes it.
                    r.FinalizeFailed = true;
                    r.Pending = true;
                }
            }
            else r.Pending = true;
            Invalidate();
            Log.I("Historial borrado (" + stem + "): " + r.Deleted + " archivos" + (r.Problems > 0 ? ", " + r.Problems + " no se pudieron borrar o comprobar" : "")
                + (r.ListingIncomplete ? ", la carpeta no se pudo leer entera" : "") + (r.Pending ? ", pendiente" : "")
                + (r.ArchivesKept > 0 ? ", " + r.ArchivesKept + " copias de recuperación conservadas" : ""));
            return r;
        }

        /// <summary>Finishes a deletion that was started but not confirmed (a crash, a locked file). Returns null when none is pending.</summary>
        public static DeleteResult Resume(string stem)
        {
            TombState st;
            var t = ReadTomb(stem, out st);
            if (st != TombState.Ok || !t.Pending) return null;
            return Finish(stem, t, new DeleteResult());
        }

        /// <summary>At start-up, before any history is read: finishes every pending deletion (also of histories no person
        /// uses any more). Returns how many are still unfinished.</summary>
        public static int ResumeAll()
        {
            int left = 0;
            foreach (var n in ListDataFolder().Names)
            {
                var m = TombRx.Match(n);
                if (!m.Success) continue;
                var r = Resume(m.Groups[1].Value);
                if (r != null && !r.Complete) left++;
            }
            return left;
        }

        /// <summary>Deletes one history's files without a cutoff (kept for callers that remove a history whose readings are
        /// never downloaded again anyway). Same guarantees as DeleteDurably.</summary>
        public static DeleteResult DeleteHistory(string stem, bool archives, bool forgetAll)
        {
            return DeleteDurably(stem, archives, 0, forgetAll ? "remove" : "clear");
        }

        /// <summary>Deletes only the recovery copies of one history (the user looked at them and does not need them). The
        /// history itself and its deletion boundary are never touched. Links are refused, not followed; what could not be
        /// deleted or confirmed is counted.</summary>
        public static DeleteResult DeleteArchives(string stem)
        {
            var r = new DeleteResult();
            var a = ArchivesChecked(stem);
            r.ListingIncomplete = !a.Complete;
            DeleteNames(a.Names, r);
            var again = ArchivesChecked(stem);
            if (!again.Complete) r.ListingIncomplete = true;
            else if (again.Names.Count > 0 && r.Problems == 0) r.Failed += again.Names.Count;
            Forget(stem, false);
            Log.I("Copias de recuperación borradas (" + stem + "): " + r.Deleted + (r.Problems > 0 ? ", " + r.Problems + " no se pudieron borrar o comprobar" : ""));
            return r;
        }
    }
}
