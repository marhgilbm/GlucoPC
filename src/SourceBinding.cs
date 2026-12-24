// GW-15, GW-16: which history belongs to which connection.
//
// Each person's readings go to one history file, named by an ID kept in settings.json together with the connection
// (the main person: MainHistoryId; other people: PersonConfig.Id). Changing who is followed (another account, server,
// patient or service) never silently continues the old history: by default a new, empty history with a new ID starts and
// the old one stays on this PC, unused. The ID and the connection change in one atomic write of settings.json, so a crash
// leaves either the old pair or the new pair, never a new connection writing into the old history.
//
// Nothing here proves two accounts are the same person: a name, an email alone or a profile ID is not proof. A change of
// password on the same account and server is not a change of person; anything else is "unknown", and the user decides,
// with the separate history as the default. Nightscout is the exception: its address can be reused by another phone or
// person (a local xDrip or Juggluco address), so a new API secret or token there is "unknown" too (GW15-T04).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace GlucoPC
{
    enum SourceChange
    {
        /// <summary>Nothing of the connection changed.</summary>
        None,
        /// <summary>Only options that do not say who is followed (IOB/COB, certificate option, terms option...).</summary>
        Options,
        /// <summary>Only the password of the same account on the same server (never a Nightscout secret or token: see Compare).</summary>
        Credentials,
        /// <summary>The service, account, server, address or selected patient changed: possibly another person.</summary>
        Identity,
    }

    /// <summary>What the user chose for the old history when the person followed may have changed.</summary>
    enum HistoryChoice
    {
        /// <summary>A new, empty history for the new connection; the old one is kept on this PC, unused (the default).</summary>
        Separate,
        /// <summary>The user confirmed it is the same person: the new connection continues this history.</summary>
        Continue,
        /// <summary>A new history, and the old one is deleted (asked and confirmed separately).</summary>
        SeparateAndDelete,
    }

    static class SourceIdentity
    {
        static string U(string enc) { return (Crypto.Unprotect(enc) ?? "").Trim().ToLowerInvariant(); }
        static string P(string enc) { return Crypto.Unprotect(enc) ?? ""; }
        static string N(string s) { return (s ?? "").Trim(); }

        /// <summary>A Nightscout address compared without letter case of scheme and host, and without a final "/".</summary>
        internal static string NormUrl(string url)
        {
            string u = N(url);
            Uri x;
            if (Uri.TryCreate(u, UriKind.Absolute, out x))
                return (x.Scheme.ToLowerInvariant() + "://" + x.Host.ToLowerInvariant() + (x.IsDefaultPort ? "" : ":" + x.Port) + x.AbsolutePath.TrimEnd('/'));
            return u.TrimEnd('/');
        }

        /// <summary>Who this connection follows, as far as GlucoWin can tell from the settings alone.</summary>
        public static string Key(PersonConfig c)
        {
            if (c == null) return "";
            switch (c.Source ?? "")
            {
                case "libre": return "libre|" + N(c.LibreTld).ToLowerInvariant() + "|" + U(c.LibreUserEnc) + "|" + N(c.LibrePatientId);
                case "dexcom": return "dexcom|" + N(c.DexServer).ToLowerInvariant() + "|" + U(c.DexUserEnc);
                case "medtrum": return "medtrum|" + N(c.MedTld).ToLowerInvariant() + "|" + U(c.MedUserEnc) + "|" + N(c.MedPatientId);
                case "nightscout": return "nightscout|" + NormUrl(c.NsUrl);
                case "demo": return "demo";
                default: return "";
            }
        }

        /// <summary>The connection names an account or server (not blank after an import that left out sign-in details).</summary>
        public static bool Resolved(PersonConfig c)
        {
            if (c == null) return false;
            switch (c.Source ?? "")
            {
                case "libre": return U(c.LibreUserEnc) != "";
                case "dexcom": return U(c.DexUserEnc) != "";
                case "medtrum": return U(c.MedUserEnc) != "";
                case "nightscout": return N(c.NsUrl) != "";
                default: return true; // demo (test values) or none: no one's readings
            }
        }

        static string Secrets(PersonConfig c)
        {
            switch (c.Source ?? "")
            {
                case "libre": return P(c.LibrePassEnc);
                case "dexcom": return P(c.DexPassEnc);
                case "medtrum": return P(c.MedPassEnc);
                case "nightscout": return P(c.NsSecretEnc) + "\n" + P(c.NsTokenEnc);
                default: return "";
            }
        }

        /// <summary>How b differs from a (a = committed, b = draft).</summary>
        public static SourceChange Compare(PersonConfig a, PersonConfig b)
        {
            if (Key(a) != Key(b)) return SourceChange.Identity;
            // a Nightscout secret or token decides whose data the same address gives: a change may be another person
            if (Secrets(a) != Secrets(b)) return (b.Source ?? "") == "nightscout" ? SourceChange.Identity : SourceChange.Credentials;
            return a.LibreAcceptTerms != b.LibreAcceptTerms || a.NsIobCob != b.NsIobCob || a.NsTrustAll != b.NsTrustAll
                || N(a.LibreVersion) != N(b.LibreVersion) || N(a.MedUnit) != N(b.MedUnit) ? SourceChange.Options : SourceChange.None;
        }

        /// <summary>The same account as far as these settings can tell: the same resolved account and server. This is not proof
        /// of the same person (GW-20), only that nothing in the settings says otherwise.
        /// Nightscout (GW-20): an address says nothing about whose data it gives (a local xDrip or Juggluco address can be
        /// reused by another phone, a site can be handed over), so it counts only when b carries the same secret or token
        /// as a, and it is not blank: a cleaned export, which has none, or a site without one, is never "the same".</summary>
        public static bool Verified(PersonConfig a, PersonConfig b)
        {
            if (a == null || b == null) return false;
            if ((b.Source ?? "") == "nightscout" && (Secrets(b) == "\n" || Secrets(a) != Secrets(b))) return false;
            return Resolved(a) && Resolved(b) && Key(a) == Key(b) && Key(a) != "";
        }

        /// <summary>The main person's committed connection, as a PersonConfig (the session included).</summary>
        public static PersonConfig MainOf(AppSettings s)
        {
            var c = new PersonConfig();
            c.CopyFrom(s);
            c.LibreStateEnc = s.LibreStateEnc;
            c.Id = s.MainHistoryId ?? "";
            return c;
        }

        /// <summary>A deep copy (drafts are edited on copies, never on the committed settings).</summary>
        public static PersonConfig Clone(PersonConfig p) { return p == null ? null : Json.De<PersonConfig>(Json.Ser(p)); }
    }

    static class HistoryIds
    {
        /// <summary>A history ID no person, main history, history file, recovery copy or deletion record on this PC uses
        /// (GW-15, GW-16), nor any of reserved. An ID whose deletion record still exists is never reused.</summary>
        public static string NewUnused(AppSettings s, IEnumerable<string> reserved)
        {
            var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (reserved != null) foreach (var r in reserved) if (r != null) taken.Add(r);
            if (s != null)
            {
                if (!string.IsNullOrEmpty(s.MainHistoryId)) taken.Add(s.MainHistoryId);
                if (s.People != null) foreach (var p in s.People) if (p != null && p.Id != null) taken.Add(p.Id);
            }
            var disk = HistoryIntegrity.HistoryStems();
            foreach (var st in disk.Names) if (st.StartsWith("history_", StringComparison.Ordinal)) taken.Add(st.Substring(8));
            for (int i = 0; i < 200; i++)
            {
                string id = PersonConfig.NewId();
                if (taken.Contains(id)) continue;
                // the folder could not be listed: use only an ID whose own files are proven absent
                if (!disk.Complete && !ProvenFree(id)) continue;
                return id;
            }
            throw new IOException("no free history ID");
        }

        static bool ProvenFree(string id)
        {
            string stem = "history_" + id;
            foreach (var n in new[] { stem + ".csv", stem + ".dat", HistoryIntegrity.TombName(stem) })
                if (HistoryIntegrity.Exists(Paths.Get(n)) != HistoryIntegrity.Presence.Absent) return false;
            return true;
        }

        /// <summary>The file stem of a history ID ("" = the main person's original history.csv).</summary>
        public static string Stem(string id) { return string.IsNullOrEmpty(id) ? "history" : "history_" + id; }

        /// <summary>Histories kept on this PC that no connection uses (GW-15, GW-16, GW-17): an old connection's history,
        /// or one left after an import. Complete = false when the data folder could not be listed.</summary>
        public static HistoryIntegrity.Listing Inactive(AppSettings s)
        {
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Stem(s.MainHistoryId) };
            if (s.People != null) foreach (var p in s.People) if (p != null) used.Add(Stem(p.Id));
            var all = HistoryIntegrity.StemsWithFiles();
            var r = new HistoryIntegrity.Listing { Complete = all.Complete };
            foreach (var st in all.Names) if (!used.Contains(st)) r.Names.Add(st);
            return r;
        }
    }
}
