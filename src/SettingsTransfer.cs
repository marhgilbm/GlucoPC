// Settings export and import (B02, B03, B04, B11, B15, B16, E06).
// An exported settings file is meant to be shared or kept as a copy: it never holds passwords, sign-in sessions or
// patient IDs. An imported file is untrusted: it can never turn on consent or weaker connections by itself, never
// point GlucoWin at files on another computer, never carry another PC's protected values, and never attach someone's
// history to a different person. Changes that make GlucoWin less private are listed for the user to confirm first.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace GlucoPC
{
    static class SettingsTransfer
    {
        /// <summary>The settings as a file to export: the same settings, without sign-in details, sessions or patient IDs.</summary>
        public static string ForExport(AppSettings cur)
        {
            var c = Json.De<AppSettings>(Json.Ser(cur));
            StripAccess(c);
            if (c.People != null) foreach (var p in c.People) if (p != null) StripAccess(p);
            return Json.Ser(c);
        }

        static void StripAccess(AppSettings s)
        {
            s.LibreUserEnc = ""; s.LibrePassEnc = ""; s.LibreStateEnc = ""; s.LibrePatientId = ""; s.LibreBoundEnc = "";
            s.DexUserEnc = ""; s.DexPassEnc = ""; s.MedUserEnc = ""; s.MedPassEnc = ""; s.MedPatientId = ""; s.MedBoundEnc = "";
            s.NsSecretEnc = ""; s.NsTokenEnc = ""; s.NsUrl = CleanUrl(s.NsUrl);
        }

        static void StripAccess(PersonConfig s)
        {
            s.LibreUserEnc = ""; s.LibrePassEnc = ""; s.LibreStateEnc = ""; s.LibrePatientId = ""; s.LibreBoundEnc = "";
            s.DexUserEnc = ""; s.DexPassEnc = ""; s.MedUserEnc = ""; s.MedPassEnc = ""; s.MedPatientId = ""; s.MedBoundEnc = "";
            s.NsSecretEnc = ""; s.NsTokenEnc = ""; s.NsUrl = CleanUrl(s.NsUrl);
        }

        /// <summary>A Nightscout address without anything that can sign in (GW-16): no user name or password before the
        /// host, no query (?token=...) and no fragment. Only scheme, host, port and path are kept.</summary>
        internal static string CleanUrl(string url)
        {
            string u = (url ?? "").Trim();
            if (u == "") return "";
            int cut = u.IndexOfAny(new[] { '?', '#' });
            if (cut >= 0) u = u.Substring(0, cut);
            int scheme = u.IndexOf("://", StringComparison.Ordinal);
            int start = scheme >= 0 ? scheme + 3 : 0;
            int slash = u.IndexOf('/', start);
            int at = u.LastIndexOf('@', slash >= 0 ? slash : u.Length - 1);
            if (at >= start) u = u.Substring(0, start) + u.Substring(at + 1);
            return u;
        }

        public class Plan
        {
            /// <summary>The settings to save, already made safe.</summary>
            public AppSettings Settings;
            /// <summary>Things the file asked for that were not taken over (shown to the user, no values).</summary>
            public readonly List<string> Dropped = new List<string>();
            /// <summary>Changes that make GlucoWin less private: the user confirms them before anything is saved.</summary>
            public readonly List<string> Sensitive = new List<string>();
            /// <summary>Other people given a new, empty history (not verifiably the same account as here) (GW-16).</summary>
            public int NewIds;
            /// <summary>The main person gets a new, empty history; the current one stays on this PC, unused.</summary>
            public bool NewMainHistory;
            /// <summary>Connections that keep their history here: verifiably the same account and server.</summary>
            public int KeptBindings;
            /// <summary>Connections without sign-in details: they stay unconnected until the user enters them.</summary>
            public int Unresolved;
        }

        /// <summary>Checks and makes safe a settings file the user wants to import. Throws with a message when the file
        /// cannot be used at all. Nothing is written here.</summary>
        public static Plan Prepare(string text, AppSettings current, Func<string, bool> historyExists)
        {
            var s = Json.De<AppSettings>(text);
            if (s == null) throw new InvalidDataException(I18n.T("archivo vacío"));
            var bad = Safe.SettingsProblems(s);
            if (bad.Count > 0) throw new InvalidDataException(I18n.T("valores no válidos: ") + string.Join(", ", bad));
            var plan = new Plan { Settings = s };

            // consent and weaker connections are never taken from a file (B02): the user turns them on here, knowingly
            if (s.LibreAcceptTerms || (s.People != null && s.People.Any(p => p != null && p.LibreAcceptTerms)))
                plan.Dropped.Add(I18n.T("Aceptar términos y privacidad de LibreLinkUp por mí"));
            if (s.NsTrustAll || (s.People != null && s.People.Any(p => p != null && p.NsTrustAll)))
                plan.Dropped.Add(I18n.T("Aceptar certificados no válidos de Nightscout"));
            s.LibreAcceptTerms = false; s.NsTrustAll = false;
            if (!LibreSource.VersionOk(s.LibreVersion)) s.LibreVersion = "4.17.0";

            // protected values made by another Windows account or PC cannot be used here (B03): cleared, not kept
            if (Foreign(s.LibreUserEnc, s.LibrePassEnc, s.LibreStateEnc, s.DexUserEnc, s.DexPassEnc, s.MedUserEnc, s.MedPassEnc, s.NsSecretEnc, s.NsTokenEnc, s.LibreBoundEnc, s.MedBoundEnc))
            {
                plan.Dropped.Add(I18n.T("Usuarios y contraseñas guardados en otro PC o cuenta de Windows"));
                s.LibreUserEnc = ""; s.LibrePassEnc = ""; s.LibreStateEnc = ""; s.DexUserEnc = ""; s.DexPassEnc = "";
                s.MedUserEnc = ""; s.MedPassEnc = ""; s.NsSecretEnc = ""; s.NsTokenEnc = ""; s.LibreBoundEnc = ""; s.MedBoundEnc = "";
            }

            // pictures and sounds: only files GlucoWin saved in its own folder on this PC (B11, B16)
            if (!OwnMedia(s.UiBgImage, Media.ImageFolder)) { if (!string.IsNullOrEmpty(s.UiBgImage)) plan.Dropped.Add(I18n.T("Imagen de fondo")); s.UiBgImage = ""; }
            if (!OwnMedia(s.OvBgImage, Media.ImageFolder)) { if (!string.IsNullOrEmpty(s.OvBgImage)) plan.Dropped.Add(I18n.T("Imagen dentro del overlay")); s.OvBgImage = ""; }
            if (s.Alarms != null)
                foreach (var a in s.Alarms)
                    if (a != null && !OwnMedia(a.SoundFile, Media.SoundFolder))
                    {
                        if (!string.IsNullOrEmpty(a.SoundFile)) plan.Dropped.Add(I18n.T("Sonido de alarma"));
                        a.SoundFile = "";
                    }

            // who each imported connection's readings go to (GW-16). IDs in a file are only hints: a connection keeps the
            // history it has here only if it is verifiably the same account and server as now. Anything else (another
            // account, or a file without sign-in details, which exports never contain) gets a new ID no history on this
            // PC uses, so an import can never attach one person's history to another. Old histories stay on this PC.
            var reserved = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Func<string> fresh = () =>
            {
                for (int i = 0; i < 20; i++)
                {
                    string id = HistoryIds.NewUnused(current, reserved);
                    reserved.Add(id);
                    if (!historyExists(HistoryIds.Stem(id) + ".csv")) return id;
                }
                throw new IOException("no free history ID");
            };
            var curMain = SourceIdentity.MainOf(current);
            var impMain = new PersonConfig();
            impMain.CopyFrom(s);
            if ((impMain.Source ?? "") == "" || SourceIdentity.Verified(curMain, impMain))
            {
                // the same account (or no connection at all, which writes nothing): the current history continues
                s.MainHistoryId = current.MainHistoryId ?? "";
                if ((impMain.Source ?? "") != "") plan.KeptBindings++;
            }
            else
            {
                s.MainHistoryId = fresh();
                s.LibreBoundEnc = ""; s.MedBoundEnc = ""; // GW-20: a new history binds its patient again
                plan.NewMainHistory = true;
            }
            reserved.Add(s.MainHistoryId);
            if ((impMain.Source ?? "") != "" && !SourceIdentity.Resolved(impMain)) plan.Unresolved++;

            var currentById = new Dictionary<string, PersonConfig>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in current.People ?? new List<PersonConfig>())
                if (p != null && !string.IsNullOrEmpty(p.Id) && !currentById.ContainsKey(p.Id)) currentById[p.Id] = p;
            var given = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { s.MainHistoryId };
            if (s.People != null)
                foreach (var p in s.People)
                {
                    if (p == null) continue;
                    p.LibreAcceptTerms = false; p.NsTrustAll = false;
                    if (!LibreSource.VersionOk(p.LibreVersion)) p.LibreVersion = "4.17.0";
                    if (Foreign(p.LibreUserEnc, p.LibrePassEnc, p.LibreStateEnc, p.DexUserEnc, p.DexPassEnc, p.MedUserEnc, p.MedPassEnc, p.NsSecretEnc, p.NsTokenEnc, p.LibreBoundEnc, p.MedBoundEnc))
                    {
                        string item = I18n.T("Usuarios y contraseñas guardados en otro PC o cuenta de Windows");
                        if (!plan.Dropped.Contains(item)) plan.Dropped.Add(item);
                        p.LibreUserEnc = ""; p.LibrePassEnc = ""; p.LibreStateEnc = ""; p.DexUserEnc = ""; p.DexPassEnc = "";
                        p.MedUserEnc = ""; p.MedPassEnc = ""; p.NsSecretEnc = ""; p.NsTokenEnc = ""; p.LibreBoundEnc = ""; p.MedBoundEnc = "";
                    }
                    PersonConfig same;
                    bool keep = !string.IsNullOrEmpty(p.Id) && !given.Contains(p.Id) && currentById.TryGetValue(p.Id, out same)
                        && ((p.Source ?? "") == "" ? (same.Source ?? "") == "" : SourceIdentity.Verified(same, p));
                    if (keep) { if ((p.Source ?? "") != "") plan.KeptBindings++; }
                    else
                    {
                        p.Id = fresh();
                        p.LibreBoundEnc = ""; p.MedBoundEnc = "";
                        plan.NewIds++;
                    }
                    given.Add(p.Id);
                    reserved.Add(p.Id);
                    if ((p.Source ?? "") != "" && !SourceIdentity.Resolved(p)) plan.Unresolved++;
                }

            // less private than now: confirmed by the user first (B15)
            if (current.EncryptHistory && !s.EncryptHistory) plan.Sensitive.Add(I18n.T("El historial de glucosa se guardará sin cifrar."));
            if (current.HideFromCapture && !s.HideFromCapture) plan.Sensitive.Add(I18n.T("GlucoWin se verá al compartir la pantalla o en grabaciones."));
            if (!current.PhoneBoxEnabled && s.PhoneBoxEnabled) plan.Sensitive.Add(I18n.T("Las lecturas se enviarán a PhoneBox."));
            if (!current.StartWithWindows && s.StartWithWindows) plan.Sensitive.Add(I18n.T("GlucoWin arrancará con Windows."));
            return plan;
        }

        /// <summary>A protected value that this Windows account cannot open (made on another PC or account).</summary>
        static bool Foreign(params string[] enc)
        {
            return enc.Any(e => !string.IsNullOrEmpty(e) && Crypto.Unprotect(e) == "");
        }

        static bool OwnMedia(string path, string folder)
        {
            return string.IsNullOrEmpty(path) || (Media.IsLocalPath(path) && Media.IsOwned(path, folder));
        }
    }
}
