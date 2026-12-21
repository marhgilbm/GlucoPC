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
            s.LibreUserEnc = ""; s.LibrePassEnc = ""; s.LibreStateEnc = ""; s.LibrePatientId = "";
            s.DexUserEnc = ""; s.DexPassEnc = ""; s.MedUserEnc = ""; s.MedPassEnc = ""; s.MedPatientId = "";
            s.NsSecretEnc = ""; s.NsTokenEnc = "";
        }

        static void StripAccess(PersonConfig s)
        {
            s.LibreUserEnc = ""; s.LibrePassEnc = ""; s.LibreStateEnc = ""; s.LibrePatientId = "";
            s.DexUserEnc = ""; s.DexPassEnc = ""; s.MedUserEnc = ""; s.MedPassEnc = ""; s.MedPatientId = "";
            s.NsSecretEnc = ""; s.NsTokenEnc = "";
        }

        public class Plan
        {
            /// <summary>The settings to save, already made safe.</summary>
            public AppSettings Settings;
            /// <summary>Things the file asked for that were not taken over (shown to the user, no values).</summary>
            public readonly List<string> Dropped = new List<string>();
            /// <summary>Changes that make GlucoWin less private: the user confirms them before anything is saved.</summary>
            public readonly List<string> Sensitive = new List<string>();
            /// <summary>People given a new ID because another history on this PC already used theirs.</summary>
            public int NewIds;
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
            if (Foreign(s.LibreUserEnc, s.LibrePassEnc, s.LibreStateEnc, s.DexUserEnc, s.DexPassEnc, s.MedUserEnc, s.MedPassEnc, s.NsSecretEnc, s.NsTokenEnc))
            {
                plan.Dropped.Add(I18n.T("Usuarios y contraseñas guardados en otro PC o cuenta de Windows"));
                s.LibreUserEnc = ""; s.LibrePassEnc = ""; s.LibreStateEnc = ""; s.DexUserEnc = ""; s.DexPassEnc = "";
                s.MedUserEnc = ""; s.MedPassEnc = ""; s.NsSecretEnc = ""; s.NsTokenEnc = "";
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

            // a person already in these settings keeps their ID (and history), also when renamed: that history is theirs
            var currentIds = new HashSet<string>((current.People ?? new List<PersonConfig>()).Where(p => p != null && !string.IsNullOrEmpty(p.Id)).Select(p => p.Id), StringComparer.Ordinal);
            if (s.People != null)
                foreach (var p in s.People)
                {
                    if (p == null) continue;
                    p.LibreAcceptTerms = false; p.NsTrustAll = false;
                    if (!LibreSource.VersionOk(p.LibreVersion)) p.LibreVersion = "4.17.0";
                    if (Foreign(p.LibreUserEnc, p.LibrePassEnc, p.LibreStateEnc, p.DexUserEnc, p.DexPassEnc, p.MedUserEnc, p.MedPassEnc, p.NsSecretEnc, p.NsTokenEnc))
                    {
                        string item = I18n.T("Usuarios y contraseñas guardados en otro PC o cuenta de Windows");
                        if (!plan.Dropped.Contains(item)) plan.Dropped.Add(item);
                        p.LibreUserEnc = ""; p.LibrePassEnc = ""; p.LibreStateEnc = ""; p.DexUserEnc = ""; p.DexPassEnc = "";
                        p.MedUserEnc = ""; p.MedPassEnc = ""; p.NsSecretEnc = ""; p.NsTokenEnc = "";
                    }
                    // a history on this PC that belongs to someone else (not this same person in the current settings) is
                    // never attached to an imported person who is not in these settings (B04): that person starts a history of their own
                    if (string.IsNullOrEmpty(p.Id) || (!currentIds.Contains(p.Id) && historyExists(p.HistoryFile)))
                    {
                        p.Id = PersonConfig.NewId();
                        plan.NewIds++;
                    }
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
