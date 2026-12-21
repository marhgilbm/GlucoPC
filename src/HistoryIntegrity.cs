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
                    if (d.Histories.Count > MaxHistories) d.Histories = d.Histories.Skip(d.Histories.Count - MaxHistories).ToList();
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

        // ---------- deleting (GW-09) ----------

        public class DeleteResult
        {
            public int Deleted, Failed, Refused, ArchivesKept;
            public bool Complete { get { return Failed == 0 && Refused == 0; } }
        }

        /// <summary>The files of one history that a deletion covers: the history itself (csv and dat), temporary files
        /// GlucoWin left from it, and (when archives) its recovery copies. Exact names of this history only: never a
        /// wildcard that could match another person's files or anything else.</summary>
        public static List<string> FilesOf(string stem, bool archives)
        {
            var l = new List<string>();
            if (stem == null || !StemRx.IsMatch(stem)) return l;
            var tmpRx = new Regex("^~" + Regex.Escape(stem) + @"\.(csv|dat)\.[0-9a-f]{12}\.tmp$", RegexOptions.CultureInvariant);
            try
            {
                foreach (var f in Directory.GetFiles(Paths.Dir))
                {
                    string n = Path.GetFileName(f);
                    if (n == stem + ".csv" || n == stem + ".dat" || tmpRx.IsMatch(n)) l.Add(n);
                }
            }
            catch { }
            if (archives) l.AddRange(Archives(stem));
            return l;
        }

        /// <summary>Deletes one history's files (see FilesOf). Links are refused, not followed; a file that cannot be
        /// deleted is counted, never reported as deleted. The record is updated only for what is really gone.
        /// The shared history key is never deleted here.</summary>
        public static DeleteResult DeleteHistory(string stem, bool archives, bool forgetAll)
        {
            var r = new DeleteResult();
            if (!archives) r.ArchivesKept = Archives(stem).Count;
            foreach (var n in FilesOf(stem, archives))
            {
                string p;
                try { p = Paths.Checked(Paths.Get(n)); }
                catch { r.Refused++; continue; } // a link or a name outside the folder: left alone
                try { if (File.Exists(p)) { File.Delete(p); if (File.Exists(p)) r.Failed++; else r.Deleted++; } }
                catch (Exception ex) { r.Failed++; Log.E("Borrar historial: un archivo no se pudo borrar (" + ex.GetType().Name + ")"); }
            }
            Forget(stem, forgetAll && archives && r.Complete);
            Log.I("Historial borrado (" + stem + "): " + r.Deleted + " archivos" + (r.Failed + r.Refused > 0 ? ", " + (r.Failed + r.Refused) + " no se pudieron borrar" : "")
                + (r.ArchivesKept > 0 ? ", " + r.ArchivesKept + " copias de recuperación conservadas" : ""));
            return r;
        }

        /// <summary>Deletes only the recovery copies of one history (the user looked at them and does not need them). The
        /// history itself is never touched. Links are refused, not followed; what could not be deleted is counted.</summary>
        public static DeleteResult DeleteArchives(string stem)
        {
            var r = new DeleteResult();
            foreach (var n in Archives(stem))
            {
                string p;
                try { p = Paths.Checked(Paths.Get(n)); }
                catch { r.Refused++; continue; }
                try { if (File.Exists(p)) { File.Delete(p); if (File.Exists(p)) r.Failed++; else r.Deleted++; } }
                catch (Exception ex) { r.Failed++; Log.E("Borrar copia de recuperación: no se pudo (" + ex.GetType().Name + ")"); }
            }
            Forget(stem, false);
            Log.I("Copias de recuperación borradas (" + stem + "): " + r.Deleted + (r.Failed + r.Refused > 0 ? ", " + (r.Failed + r.Refused) + " no se pudieron borrar" : ""));
            return r;
        }
    }
}
