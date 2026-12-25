using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace GlucoPC
{
    public class AlarmConfig
    {
        public string Type { get; set; }
        public bool Enabled { get; set; }
        public int Threshold { get; set; }
        public int Border { get; set; }
        public int RepeatMin { get; set; }
        public string SoundFile { get; set; }
        public int SoundSec { get; set; }
        public bool Popup { get; set; }
        /// <summary>"both" = sound + animation, "sound" = sound only, "visual" = animation only.</summary>
        public string Mode { get; set; }
        public AlarmConfig() { Type = ""; SoundFile = ""; SoundSec = 30; Popup = true; RepeatMin = 15; Mode = "both"; }
    }

    /// <summary>Another person to follow: name plus their own data source and credentials.
    /// Source fields have the same names as in AppSettings, so they are copied by name.</summary>
    public class PersonConfig
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public bool Enabled { get; set; }
        /// <summary>Use the alarms for this person too.</summary>
        public bool UseAlarms { get; set; }

        public string Source { get; set; }
        public string LibreUserEnc { get; set; }
        [System.Web.Script.Serialization.ScriptIgnore]
        public string LibreUser { get { return Crypto.Unprotect(LibreUserEnc); } set { LibreUserEnc = Crypto.Protect(value); } }
        public string LibrePassEnc { get; set; }
        public string LibreTld { get; set; }
        public string LibrePatientId { get; set; }
        /// <summary>GW-20: the patient the provider bound when none was chosen (the account's only one then), protected. Readings
        /// are taken in only for this patient; if the account's only patient becomes another one, nothing is taken in until
        /// the user picks the patient again. "" = not bound yet.</summary>
        public string LibreBoundEnc { get; set; }
        // Opt-in: accepting LibreLinkUp's terms or privacy policy for the user needs their explicit choice. Renamed from
        // LibreAutoAcceptTou (on by default) so it starts off for everyone, existing installs included.
        public bool LibreAcceptTerms { get; set; }
        public string LibreVersion { get; set; }
        public string LibreStateEnc { get; set; }
        public string DexUserEnc { get; set; }
        [System.Web.Script.Serialization.ScriptIgnore]
        public string DexUser { get { return Crypto.Unprotect(DexUserEnc); } set { DexUserEnc = Crypto.Protect(value); } }
        public string DexPassEnc { get; set; }
        public string DexServer { get; set; }
        public string MedUserEnc { get; set; }
        [System.Web.Script.Serialization.ScriptIgnore]
        public string MedUser { get { return Crypto.Unprotect(MedUserEnc); } set { MedUserEnc = Crypto.Protect(value); } }
        public string MedPassEnc { get; set; }
        public string MedTld { get; set; }
        public string MedPatientId { get; set; }
        /// <summary>GW-20: as LibreBoundEnc, for Medtrum.</summary>
        public string MedBoundEnc { get; set; }
        /// <summary>The unit Medtrum sends this connection's values in, as the user confirmed against their Medtrum app:
        /// "mmol", "mgdl", "" (an existing connection never checked: read as mmol/L, as before) or "pending" (a new or switched
        /// connection not confirmed: no readings accepted). Medtrum documents none (GW-CALC-06).</summary>
        public string MedUnit { get; set; }
        public string NsUrl { get; set; }
        public string NsSecretEnc { get; set; }
        public string NsTokenEnc { get; set; }
        [System.Web.Script.Serialization.ScriptIgnore]
        public string NsToken { get { return Crypto.Unprotect(NsTokenEnc); } set { NsTokenEnc = Crypto.Protect(value); } }
        public bool NsIobCob { get; set; }
        public bool NsTrustAll { get; set; }

        public PersonConfig()
        {
            Id = NewId(); Name = ""; Enabled = true; UseAlarms = true; Source = "";
            LibreUserEnc = ""; LibrePassEnc = ""; LibreTld = "io"; LibrePatientId = ""; LibreBoundEnc = ""; LibreAcceptTerms = false; LibreVersion = "4.17.0"; LibreStateEnc = "";
            DexUserEnc = ""; DexPassEnc = ""; DexServer = "eu";
            MedUserEnc = ""; MedPassEnc = ""; MedTld = "eu"; MedPatientId = ""; MedBoundEnc = ""; MedUnit = "";
            NsUrl = ""; NsSecretEnc = ""; NsTokenEnc = ""; NsIobCob = true; NsTrustAll = false;
        }

        public static string NewId() { return Guid.NewGuid().ToString("N").Substring(0, 10); }

        public string HistoryFile { get { return "history_" + Id + ".csv"; } }

        static System.Reflection.PropertyInfo[][] map;
        /// <summary>Pairs (PersonConfig property, AppSettings property) of the source fields.</summary>
        static System.Reflection.PropertyInfo[][] Map
        {
            get
            {
                if (map == null)
                {
                    var own = new[] { "Id", "Name", "Enabled", "UseAlarms" };
                    map = typeof(PersonConfig).GetProperties()
                        .Where(p => !own.Contains(p.Name))
                        .Select(p => new[] { p, typeof(AppSettings).GetProperty(p.Name) })
                        .Where(x => x[1] != null && x[1].PropertyType == x[0].PropertyType)
                        .ToArray();
                }
                return map;
            }
        }

        /// <summary>Names of the AppSettings properties that belong to the data source.</summary>
        public static HashSet<string> SourceFields { get { return new HashSet<string>(Map.Select(x => x[1].Name)); } }

        /// <summary>Writes this person's source into a settings object.</summary>
        public void ApplyTo(AppSettings s) { foreach (var x in Map) x[1].SetValue(s, x[0].GetValue(this, null), null); }

        /// <summary>Reads back what a source may change by itself (session, app version).</summary>
        public void ReadBack(AppSettings s)
        {
            LibreStateEnc = s.LibreStateEnc; LibreVersion = s.LibreVersion;
            if (string.IsNullOrEmpty(LibreBoundEnc)) LibreBoundEnc = s.LibreBoundEnc ?? ""; // GW-20, never replaced here
            if (string.IsNullOrEmpty(MedBoundEnc)) MedBoundEnc = s.MedBoundEnc ?? "";
        }

        /// <summary>Copies the source settings of the main person (same account, another patient).</summary>
        public void CopyFrom(AppSettings s) { foreach (var x in Map) x[0].SetValue(this, x[1].GetValue(s, null), null); LibreStateEnc = ""; LibreBoundEnc = ""; MedBoundEnc = ""; }
    }

    static class AlarmTypes
    {
        public const string VeryLow = "very_low", Low = "low", High = "high", VeryHigh = "very_high",
            Obsolete = "obsolete", Rising = "rising_fast", Falling = "falling_fast";
        public static readonly string[] All = { VeryLow, Low, High, VeryHigh, Obsolete, Falling, Rising };

        public static string Name(string t)
        {
            switch (t)
            {
                case VeryLow: return I18n.T("Muy baja");
                case Low: return I18n.T("Baja");
                case High: return I18n.T("Alta");
                case VeryHigh: return I18n.T("Muy alta");
                case Obsolete: return I18n.T("Sin datos");
                case Rising: return I18n.T("Subida rápida");
                case Falling: return I18n.T("Bajada rápida");
            }
            return t;
        }

        public static AlarmConfig Default(string t)
        {
            var a = new AlarmConfig { Type = t };
            switch (t)
            {
                case VeryLow: a.Enabled = true; a.Threshold = 54; a.RepeatMin = 5; break;
                case Low: a.Enabled = true; a.Threshold = 70; a.RepeatMin = 15; break;
                case High: a.Enabled = true; a.Threshold = 250; a.RepeatMin = 30; break;
                case VeryHigh: a.Enabled = true; a.Threshold = 300; a.RepeatMin = 15; break;
                case Obsolete: a.Enabled = true; a.Threshold = 20; a.RepeatMin = 15; break;
                case Rising: a.Enabled = false; a.Threshold = 15; a.Border = 180; a.RepeatMin = 15; break;
                case Falling: a.Enabled = false; a.Threshold = 15; a.Border = 100; a.RepeatMin = 15; break;
            }
            return a;
        }
    }

    public class AppSettings
    {
        /// <summary>GW-CALC-18: a copy for building one report, so a setting changed meanwhile (targets, units, colours) can't
        /// reach half of it. Values are copied; lists are shared but a report only reads them.</summary>
        internal AppSettings CopyForReport() { return (AppSettings)MemberwiseClone(); }

        // ---- source ----
        public string Source { get; set; }
        public int IntervalMin { get; set; }
        public int DelaySec { get; set; }
        public string LibreUserEnc { get; set; }
        [System.Web.Script.Serialization.ScriptIgnore]
        public string LibreUser { get { return Crypto.Unprotect(LibreUserEnc); } set { LibreUserEnc = Crypto.Protect(value); } }
        public string LibrePassEnc { get; set; }
        public string LibreTld { get; set; }
        public string LibrePatientId { get; set; }
        /// <summary>GW-20: the patient the provider bound when none was chosen (the account's only one then), protected. Readings
        /// are taken in only for this patient; if the account's only patient becomes another one, nothing is taken in until
        /// the user picks the patient again. "" = not bound yet.</summary>
        public string LibreBoundEnc { get; set; }
        // Opt-in: accepting LibreLinkUp's terms or privacy policy for the user needs their explicit choice. Renamed from
        // LibreAutoAcceptTou (on by default) so it starts off for everyone, existing installs included.
        public bool LibreAcceptTerms { get; set; }
        public string LibreVersion { get; set; }
        public string LibreStateEnc { get; set; }
        public string DexUserEnc { get; set; }
        [System.Web.Script.Serialization.ScriptIgnore]
        public string DexUser { get { return Crypto.Unprotect(DexUserEnc); } set { DexUserEnc = Crypto.Protect(value); } }
        public string DexPassEnc { get; set; }
        public string DexServer { get; set; }
        public string MedUserEnc { get; set; }
        [System.Web.Script.Serialization.ScriptIgnore]
        public string MedUser { get { return Crypto.Unprotect(MedUserEnc); } set { MedUserEnc = Crypto.Protect(value); } }
        public string MedPassEnc { get; set; }
        public string MedTld { get; set; }
        public string MedPatientId { get; set; }
        /// <summary>GW-20: as LibreBoundEnc, for Medtrum.</summary>
        public string MedBoundEnc { get; set; }
        /// <summary>The unit Medtrum sends this connection's values in, as the user confirmed against their Medtrum app:
        /// "mmol", "mgdl", "" (set up before the check: read as mmol/L) or "pending" (not confirmed: no readings). Medtrum documents none (GW-CALC-06).</summary>
        public string MedUnit { get; set; }
        /// <summary>The one-time question for Medtrum connections set up before the unit check (GW-CALC-06) has been asked.</summary>
        public bool MedLegacyAsked { get; set; }
        public string NsUrl { get; set; }
        public string NsSecretEnc { get; set; }
        public string NsTokenEnc { get; set; }
        [System.Web.Script.Serialization.ScriptIgnore]
        public string NsToken { get { return Crypto.Unprotect(NsTokenEnc); } set { NsTokenEnc = Crypto.Protect(value); } }
        public bool NsIobCob { get; set; }
        public bool NsTrustAll { get; set; }

        // ---- display ----
        public bool UseMmol { get; set; }
        public bool ShowOtherUnit { get; set; }
        public bool FiveMinDelta { get; set; }
        public bool RelativeTime { get; set; }
        public int TargetMin { get; set; }
        public int TargetMax { get; set; }
        public int ObsoleteMin { get; set; }
        public int ColorOk { get; set; }
        public int ColorOut { get; set; }
        public int ColorAlarm { get; set; }
        public int ColorObsolete { get; set; }
        /// <summary>History chart range in hours; -1 = everything stored.</summary>
        public int ChartHours { get; set; }
        /// <summary>Statistics range in hours; -1 = everything stored.</summary>
        public int StatsHours { get; set; }
        /// <summary>How long the glucose history is kept: HistoryKeep days, months or years (HistoryUnit "d", "m", "y"), or "all" = unlimited.</summary>
        public int HistoryKeep { get; set; }
        public string HistoryUnit { get; set; }
        /// <summary>Glucose history kept encrypted on this PC (history*.dat, key protected with the Windows account). On by default,
        /// also for settings saved before it existed (they get converted automatically at start-up).</summary>
        public bool EncryptHistory { get; set; }
        // Keeps GlucoWin's windows out of screen sharing and recordings (on by default, also for existing installs).
        public bool HideFromCapture { get; set; }
        /// <summary>The one-time notice after converting existing history to encrypted was shown.</summary>
        public bool HistoryEncryptNoticeShown { get; set; }

        // ---- PhoneBox (phone desk panel) ----
        public bool PhoneBoxEnabled { get; set; }

        // ---- overlay ----
        public bool OvEnabled { get; set; }
        public int OvX { get; set; }
        public int OvY { get; set; }
        public bool OvVertical { get; set; }
        public int OvScale { get; set; }          // percent
        public int OvOpacity { get; set; }        // percent, whole overlay
        public int OvBgOpacity { get; set; }      // percent, background only
        public int OvBgColor { get; set; }
        public int OvTextColor { get; set; }
        public bool OvColored { get; set; }
        public string OvFont { get; set; }
        public bool OvBold { get; set; }
        public string OvFontText { get; set; }
        public bool OvBoldText { get; set; }
        public string OvFontClock { get; set; }
        public bool OvBoldClock { get; set; }
        public bool OvOutline { get; set; }
        public int OvCorner { get; set; }
        public bool OvShowArrow { get; set; }
        public bool OvShowDelta { get; set; }
        public bool OvShowTime { get; set; }
        public bool OvShowOtherUnit { get; set; }
        public bool OvShowIobCob { get; set; }
        public bool OvShowUnit { get; set; }
        public bool OvShowClock { get; set; }
        public bool OvClock24 { get; set; }
        public bool OvClockSeconds { get; set; }
        public bool OvClockFirst { get; set; }
        public bool OvShowChart { get; set; }
        public int OvChartHours { get; set; }
        public bool OvFlash { get; set; }
        public bool OvLocked { get; set; }
        public bool OvClickThrough { get; set; }
        public bool OvFxLowEnabled { get; set; }
        public int OvFxLowLevel { get; set; }
        public string OvFxLow1 { get; set; }
        public string OvFxLow2 { get; set; }
        public int OvFxLowColor { get; set; }
        public bool OvFxHighEnabled { get; set; }
        public int OvFxHighLevel { get; set; }
        public string OvFxHigh1 { get; set; }
        public string OvFxHigh2 { get; set; }
        public int OvFxHighColor { get; set; }
        public int OvFxIntensity { get; set; }
        public int OvFxSpeed { get; set; }
        /// <summary>"number" = only the glucose number moves; "all" = the whole overlay.</summary>
        public string OvFxTarget { get; set; }
        /// <summary>Overlay animation while an alarm is active (see OverlayForm.AlarmStyles).</summary>
        public string OvAlarmStyle { get; set; }
        /// <summary>Overlay frame style: "" = rounded, "mecha" = cut corners with neon frame.</summary>
        public string OvStyle { get; set; }
        /// <summary>Extra look of the app: "" = normal, "mecha" = mecha style (shapes, background, animations).</summary>
        public string UiStyle { get; set; }
        /// <summary>Notification mode: alarms are only visual (no sound, no popup, no balloon).</summary>
        public bool AlarmSilent { get; set; }

        // ---- alarms ----
        public bool AlarmsEnabled { get; set; }
        public bool InactiveEnabled { get; set; }
        public string InactiveStart { get; set; }
        public string InactiveEnd { get; set; }
        public bool ForceVeryLow { get; set; }
        public List<AlarmConfig> Alarms { get; set; }

        public string UiLanguage { get; set; }

        // ---- appearance ----
        public string UiTheme { get; set; }
        public int UiBg { get; set; }
        public int UiSide { get; set; }
        public int UiCard { get; set; }
        public int UiBorder { get; set; }
        public int UiInput { get; set; }
        public int UiText { get; set; }
        public int UiDim { get; set; }
        public int UiAccent { get; set; }
        public int UiCardAlpha { get; set; }
        public string UiFont { get; set; }
        public int UiFontScale { get; set; }
        public string UiBgImage { get; set; }
        public int UiBgDim { get; set; }
        public string UiBgMode { get; set; }
        public bool UiAnimations { get; set; }
        public int UiAnimSpeed { get; set; }
        public bool UiValueAnim { get; set; }
        public string OvBgImage { get; set; }

        // ---- several people (off by default) ----
        /// <summary>Follow several people at the same time.</summary>
        public bool MultiEnabled { get; set; }
        /// <summary>The person the History graph, Statistics and Reports show: "" = the main person, or a followed person's Id.
        /// Anyone no longer followed falls back to the main person.</summary>
        public string DashPerson { get; set; }
        /// <summary>Whose mini chart the overlay shows: "" the main person, else a person's id (chosen by clicking a name).</summary>
        public string OvChartPerson { get; set; }
        /// <summary>Name shown for the main person (the one in "Data source") when several people are followed.</summary>
        public string MainName { get; set; }
        /// <summary>Show the other people in the overlay.</summary>
        public bool MultiOverlay { get; set; }
        public List<PersonConfig> People { get; set; }

        // ---- general ----
        public bool StartWithWindows { get; set; }
        /// <summary>The "install on this PC?" question was already asked (asked only once).</summary>
        public bool InstallOffered { get; set; }
        /// <summary>Revision of the Public Beta notice the user has seen and dismissed (0 = none). Not consent to anything.</summary>
        public int PublicBetaNoticeSeen { get; set; }
        public bool StartMinimized { get; set; }
        /// <summary>Sidebar folded to icons only.</summary>
        public bool SideCollapsed { get; set; }
        /// <summary>Dashboard: the readings card shows a date range (true) instead of a single day.</summary>
        public bool DayRangeMode { get; set; }
        /// <summary>Dashboard: the readings card shows the 14-day GMI for each day of a date range (overrides DayRangeMode).</summary>
        public bool DayGmiMode { get; set; }
        /// <summary>Dashboard: the readings card shows the time in range of each day of a date range (overrides the two above).</summary>
        public bool DayTirMode { get; set; }
        /// <summary>Dashboard: the readings card shows the average of each hour of the day over a date range (overrides the others).</summary>
        public bool DayHourMode { get; set; }
        /// <summary>Dashboard: which report the readings card shows (index into its list of views); -1 = from the older switches above.</summary>
        public int DayReport { get; set; }
        /// <summary>Look for a new release on GitHub the first time GlucoWin starts each day.</summary>
        public bool AutoUpdateCheck { get; set; }
        /// <summary>Date (yyyy-MM-dd) of the last daily update check.</summary>
        public string LastUpdateCheck { get; set; }
        public bool TrayValueIcon { get; set; }
        public bool Hotkeys { get; set; }

        public AppSettings()
        {
            Source = ""; IntervalMin = 1; DelaySec = 10;
            LibreUserEnc = ""; LibrePassEnc = ""; LibreTld = "io"; LibrePatientId = ""; LibreBoundEnc = ""; LibreAcceptTerms = false; LibreVersion = "4.17.0"; LibreStateEnc = "";
            DexUserEnc = ""; DexPassEnc = ""; DexServer = "eu";
            MedUserEnc = ""; MedPassEnc = ""; MedTld = "eu"; MedPatientId = ""; MedBoundEnc = ""; MedUnit = "";
            NsUrl = ""; NsSecretEnc = ""; NsTokenEnc = ""; NsIobCob = true; NsTrustAll = false;

            UseMmol = false; ShowOtherUnit = false; FiveMinDelta = true; RelativeTime = true;
            TargetMin = 70; TargetMax = 180; ObsoleteMin = 10;
            ColorOk = unchecked((int)0xFF2ECC71); ColorOut = unchecked((int)0xFFF1C40F);
            ColorAlarm = unchecked((int)0xFFFF4D4D); ColorObsolete = unchecked((int)0xFF9E9E9E);
            ChartHours = 6; StatsHours = 24; DayReport = -1; HistoryKeep = 8; HistoryUnit = "all"; EncryptHistory = true; HideFromCapture = true; // new installs keep everything; 8 is the number shown if the user picks Days
            PhoneBoxEnabled = false;

            OvEnabled = true; OvX = 20; OvY = 20; OvVertical = false; OvScale = 100; OvOpacity = 100; OvBgOpacity = 35;
            OvBgColor = unchecked((int)0xFF000000); OvTextColor = unchecked((int)0xFFFFFFFF); OvColored = true;
            OvFont = "Segoe UI"; OvBold = true; OvFontText = "Segoe UI"; OvBoldText = true; OvFontClock = "Segoe UI"; OvBoldClock = true; OvOutline = true; OvCorner = 8;
            OvShowArrow = true; OvShowDelta = true; OvShowTime = true; OvShowOtherUnit = false; OvShowIobCob = false; OvShowUnit = false;
            OvShowClock = false; OvClock24 = true; OvClockSeconds = false; OvClockFirst = false;
            OvShowChart = false; OvChartHours = 2; OvFlash = true; OvLocked = false; OvClickThrough = false;

            AlarmsEnabled = true; InactiveEnabled = false; InactiveStart = "22:00"; InactiveEnd = "07:00"; ForceVeryLow = true;
            Alarms = new List<AlarmConfig>();

            UiLanguage = "";
            OvFxLowEnabled = true; OvFxLowLevel = 70; OvFxLow1 = "pulse"; OvFxLow2 = "glow"; OvFxLowColor = unchecked((int)0xFFFF3B30);
            OvFxHighEnabled = true; OvFxHighLevel = 250; OvFxHigh1 = "heart"; OvFxHigh2 = "tint"; OvFxHighColor = unchecked((int)0xFFFF9500);
            OvFxIntensity = 60; OvFxSpeed = 100; OvFxTarget = "number"; OvAlarmStyle = "flash"; OvStyle = ""; UiStyle = "";
            Theme.LoadPreset(this, 0); UiCardAlpha = 100; UiFont = "Segoe UI"; UiFontScale = 100; UiBgImage = ""; UiBgDim = 55; UiBgMode = "cover";
            UiAnimations = true; UiAnimSpeed = 100; UiValueAnim = true; OvBgImage = "";
            StartWithWindows = true; StartMinimized = false; AutoUpdateCheck = true; LastUpdateCheck = ""; TrayValueIcon = true; Hotkeys = true;
            MultiEnabled = false; DashPerson = ""; OvChartPerson = ""; MainName = ""; MultiOverlay = true; People = new List<PersonConfig>();
            EnsureDefaults();
        }

        public void EnsureDefaults()
        {
            if (Alarms == null) Alarms = new List<AlarmConfig>();
            if (People == null) People = new List<PersonConfig>();
            People.RemoveAll(p => p == null);
            // an ID becomes part of the person's history file name: anything unusual, or a duplicate, gets a fresh ID
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in People)
                if (!Safe.IsPersonId(p.Id) || !ids.Add(p.Id))
                {
                    if (!string.IsNullOrEmpty(p.Id)) Log.I("Settings: person ID replaced (invalid or duplicate)");
                    // a fresh ID no history on this PC uses (GW-15): never someone else's old history
                    p.Id = HistoryIds.NewUnused(this, ids);
                    ids.Add(p.Id);
                }
            // the main person's history (GW-15): "" = history.csv (as always). Anything unusual, or an ID a person already
            // uses, gets a new, empty history of its own: never another history attached by mistake
            if (MainHistoryId == null) MainHistoryId = "";
            if (MainHistoryId != "" && (!Safe.IsPersonId(MainHistoryId) || ids.Contains(MainHistoryId)))
            {
                Log.I("Settings: main history ID replaced (invalid or duplicate)");
                MainHistoryId = HistoryIds.NewUnused(this, ids);
            }
            if (MainName == null) MainName = "";
            if (DashPerson == null || DashPerson != "" && !Safe.IsPersonId(DashPerson)) DashPerson = "";
            if (OvChartPerson == null || OvChartPerson != "" && !Safe.IsPersonId(OvChartPerson)) OvChartPerson = "";
            Alarms.RemoveAll(a => a == null || !AlarmTypes.All.Contains(a.Type));
            foreach (var t in AlarmTypes.All)
                if (!Alarms.Any(a => a.Type == t)) Alarms.Add(AlarmTypes.Default(t));
            if (IntervalMin < 1) IntervalMin = 1;
            if (OvScale < 30) OvScale = 100;
            if (OvOpacity < 5) OvOpacity = 100;
            if (string.IsNullOrEmpty(OvFont)) OvFont = "Segoe UI";
            if (string.IsNullOrEmpty(OvFontText)) OvFontText = OvFont;
            if (string.IsNullOrEmpty(OvFontClock)) OvFontClock = OvFont;
            if (string.IsNullOrEmpty(LibreVersion)) LibreVersion = "4.17.0";
            if (OvChartHours < 1) OvChartHours = 2;
            if (ChartHours < 1 && ChartHours != -1) ChartHours = 6;
            if (StatsHours < 1 && StatsHours != -1) StatsHours = 24;
            if (HistoryUnit != "d" && HistoryUnit != "m" && HistoryUnit != "y" && HistoryUnit != "all") { HistoryUnit = "d"; HistoryKeep = 8; }
            HistoryKeep = Math.Max(HistoryUnit == "d" ? 8 : 1, Math.Min(999, HistoryKeep));
            if (UiBg == 0 && UiText == 0) Theme.LoadPreset(this, 0);
            if (UiFontScale < 80) UiFontScale = 100;
            if (UiAnimSpeed < 25) UiAnimSpeed = 100;
        }

        public AlarmConfig Alarm(string type)
        {
            var a = Alarms.FirstOrDefault(x => x.Type == type);
            if (a == null) { a = AlarmTypes.Default(type); Alarms.Add(a); }
            return a;
        }

        public static string FilePath { get { return Paths.Get("settings.json"); } }

        /// <summary>Every secret value in these settings (decrypted usernames, passwords, tokens, the Libre session, the hashed
        /// Nightscout secret, patient IDs) and the people's names, for removing from log lines.</summary>
        public IEnumerable<string> SecretValues()
        {
            var list = new List<string>();
            AddSecrets(this, list);
            list.Add(MainName);
            if (People != null)
                foreach (var p in People)
                    if (p != null) { AddSecrets(p, list); list.Add(p.Name); }
            return list;
        }

        static void AddSecrets(object o, List<string> list)
        {
            foreach (var pr in o.GetType().GetProperties())
            {
                if (pr.PropertyType != typeof(string) || !pr.CanRead || pr.GetIndexParameters().Length > 0) continue;
                if (pr.Name.EndsWith("PatientId")) { list.Add((string)pr.GetValue(o, null)); continue; }
                if (!pr.Name.EndsWith("Enc")) continue;
                string v = Crypto.Unprotect((string)pr.GetValue(o, null));
                if (v == "") continue;
                if (pr.Name == "LibreStateEnc")
                {
                    try { var j = Json.Parse(v); list.Add(Json.Str(j, "t", "")); list.Add(Json.Str(j, "u", "")); } catch { }
                    continue;
                }
                list.Add(v);
                if (pr.Name == "NsSecretEnc") list.Add(Crypto.Sha1Hex(v));
            }
        }

        public static AppSettings Load()
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    string text = File.ReadAllText(Paths.Checked(FilePath)); // never through a link (R-07)
                    var s = Json.De<AppSettings>(text);
                    if (s != null)
                    {
                        bool migrated = MigratePlainFields(text, s);
                        s.EnsureDefaults();
                        if (migrated) { s.Save(); Log.I("Usuarios y token cifrados en settings.json"); }
                        return s;
                    }
                }
            }
            catch (Exception ex) { Log.E("Load settings: " + ex.Message); }
            return new AppSettings();
        }

        /// <summary>Fields that older versions saved as plain text; now stored encrypted in "...Enc".</summary>
        static readonly string[] PlainFields = { "LibreUser", "DexUser", "MedUser", "NsToken" };

        /// <summary>Encrypts plain-text usernames/tokens from older settings files (main person and other people).
        /// Returns true if any were found, so the file is rewritten without them.</summary>
        static bool MigratePlainFields(string text, AppSettings s)
        {
            bool any = false;
            try
            {
                var raw = Json.Parse(text);
                any |= MigratePlain(raw, s);
                var arr = Json.Arr(raw, "People");
                if (arr != null && s.People != null)
                    for (int i = 0; i < arr.Length && i < s.People.Count; i++)
                        if (s.People[i] != null) any |= MigratePlain(arr[i], s.People[i]);
            }
            catch (Exception ex) { Log.E("Migrate settings: " + ex.Message); }
            return any;
        }

        static bool MigratePlain(object raw, object target)
        {
            bool any = false;
            var t = target.GetType();
            foreach (var name in PlainFields)
            {
                string v = Json.Str(raw, name, "");
                if (v == "") continue;
                any = true;
                var enc = t.GetProperty(name + "Enc");
                if (enc != null && string.IsNullOrEmpty((string)enc.GetValue(target, null)))
                    t.GetProperty(name).SetValue(target, v, null);
            }
            return any;
        }

        /// <summary>Settings copy of another person: Save() stores into the main settings instead of the file.</summary>
        [System.Web.Script.Serialization.ScriptIgnore]
        public Action SaveHook { get; set; }

        /// <summary>Oldest reading time to keep (unix ms) at "now", by calendar days, months or years; 0 = keep everything.</summary>
        public long HistoryCutoff(long now)
        {
            if (HistoryUnit == "all") return 0;
            var t = Gl.Local(now);
            return Gl.FromDate(HistoryUnit == "y" ? t.AddYears(-HistoryKeep) : HistoryUnit == "m" ? t.AddMonths(-HistoryKeep) : t.AddDays(-HistoryKeep));
        }

        /// <summary>About how many hours of history are kept (to choose the chart ranges); MaxValue = unlimited.</summary>
        public double HistoryHoursMax()
        {
            if (HistoryUnit == "all") return double.MaxValue;
            return HistoryKeep * (HistoryUnit == "y" ? 8766.0 : HistoryUnit == "m" ? 730.5 : 24.0);
        }

        // ---------- the main person's history and committed connection (GW-15) ----------

        /// <summary>Which history the main person's readings go to: "" = history.csv (every version before 2.10.3), otherwise
        /// history_&lt;id&gt;.csv. Changes only together with the connection, in the same atomic write of settings.json.</summary>
        public string MainHistoryId { get; set; }

        /// <summary>The main person's history file.</summary>
        [System.Web.Script.Serialization.ScriptIgnore]
        public string MainHistoryFile { get { return string.IsNullOrEmpty(MainHistoryId) ? "history.csv" : "history_" + MainHistoryId + ".csv"; } }

        /// <summary>Set before settings are replaced by an import and GlucoWin restarts: nothing in this process writes
        /// settings.json any more, so an old poll or the exit cannot overwrite the imported settings (GW-16).</summary>
        internal volatile bool Frozen;

        /// <summary>Tests: makes writing settings.json fail (a full disk or a locked file).</summary>
        internal static volatile bool ForceSaveFailure;

        // changes every time the connection is committed: a poll's copy made before cannot bring its session back (GW-15)
        int sourceVersion;
        int copyOfVersion = -1;
        bool sessionChanged;
        // GW-18: changes only when the main person's connection or history is committed (not another person's). An engine
        // is bound to the version it was made for: a poll of an older version never fetches, stores or shows anything.
        int mainVersion;
        int copyOfMain = -1;

        /// <summary>The version of the main person's committed connection and history (GW-18).</summary>
        internal int MainVersion { get { lock (saveLock) return mainVersion; } }
        /// <summary>For a poll's copy: the main connection version it was made from (-1 = not a copy).</summary>
        internal int CopyOfMain { get { return copyOfMain; } }

        /// <summary>The main person's connection and history as text (GW-18): what an engine is bound to.</summary>
        string MainBinding()
        {
            // the stored values themselves (protected ones as stored, never re-protected), in a fixed order
            var sb = new System.Text.StringBuilder(MainHistoryId ?? "");
            foreach (var n in PersonConfig.SourceFields.OrderBy(x => x, StringComparer.Ordinal))
            {
                var pr = typeof(AppSettings).GetProperty(n);
                if (pr == null || pr.GetCustomAttributes(typeof(System.Web.Script.Serialization.ScriptIgnoreAttribute), true).Length > 0) continue;
                sb.Append('\n').Append(n).Append('=').Append(Convert.ToString(pr.GetValue(this, null), System.Globalization.CultureInfo.InvariantCulture));
            }
            return sb.ToString();
        }

        /// <summary>A copy of these settings for one poll (GW-15): the provider reads the committed connection from it and
        /// writes its session into it, never into these settings directly.</summary>
        internal AppSettings PollCopy()
        {
            AppSettings c;
            lock (saveLock) { c = Json.De<AppSettings>(Json.Ser(this)); c.copyOfVersion = sourceVersion; c.copyOfMain = mainVersion; }
            c.People = new List<PersonConfig>(); // not needed to poll
            c.SaveHook = () => { c.sessionChanged = true; };
            return c;
        }

        /// <summary>Takes back the session a poll's copy changed, only if the connection is still the one it was copied
        /// from. Returns true when something was taken.</summary>
        internal bool AdoptSession(AppSettings c)
        {
            if (c == null || !c.sessionChanged) return false;
            lock (saveLock)
            {
                if (c.copyOfVersion != sourceVersion) return false;
                LibreStateEnc = c.LibreStateEnc;
                LibreVersion = c.LibreVersion;
                // GW-20: the patient a provider bound (only ever set when none was bound: see Source.ResolvePatient)
                if (string.IsNullOrEmpty(LibreBoundEnc)) LibreBoundEnc = c.LibreBoundEnc ?? "";
                if (string.IsNullOrEmpty(MedBoundEnc)) MedBoundEnc = c.MedBoundEnc ?? "";
            }
            Save();
            return true;
        }

        /// <summary>Changes the connection (and the history bound to it) and writes settings.json in one atomic step
        /// (GW-15): after a crash GlucoWin starts with all of the old settings or all of the new ones, never a mix. If the
        /// write fails, these settings are put back exactly as they were and false is returned.</summary>
        internal bool CommitSource(Action change)
        {
            if (SaveHook != null) throw new InvalidOperationException("not the main settings");
            lock (saveLock)
            {
                string before = Json.Ser(this);
                string mainBefore = MainBinding();
                var people = People; // the running people point at these objects
                string peopleBefore = Json.Ser(people); // compared with SameValues: key order can differ between two writes
                try
                {
                    change();
                    if (Frozen) throw new IOException("settings are being replaced");
                    if (ForceSaveFailure) throw new IOException("settings write failure (test)");
                    Paths.WriteAtomic(FilePath, new System.Text.UTF8Encoding(false).GetBytes(Json.Ser(this)));
                    sourceVersion++;
                    if (MainBinding() != mainBefore) mainVersion++;
                    return true;
                }
                catch (Exception ex)
                {
                    Log.E("Guardar la conexión: no se pudo (" + ex.GetType().Name + "); no ha cambiado nada");
                    CopyFrom(Json.De<AppSettings>(before));
                    // the same person objects again, if their saved values are unchanged: the running people stay attached to
                    // the settings, and a session they read back is saved (not written into copies that nothing saves)
                    try { if (people != null && Json.SameValues(Json.Ser(people), peopleBefore)) People = people; } catch { }
                    return false;
                }
            }
        }

        /// <summary>Every saved value of o into these settings (to undo a failed commit).</summary>
        void CopyFrom(AppSettings o)
        {
            if (o == null) return;
            foreach (var pr in typeof(AppSettings).GetProperties())
            {
                if (!pr.CanWrite || !pr.CanRead || pr.GetIndexParameters().Length > 0 || pr.Name == "SaveHook") continue;
                if (pr.GetCustomAttributes(typeof(System.Web.Script.Serialization.ScriptIgnoreAttribute), true).Length > 0) continue;
                pr.SetValue(this, pr.GetValue(o, null), null);
            }
        }

        readonly object saveLock = new object();
        public void Save()
        {
            var hook = SaveHook;
            if (hook != null) { hook(); return; }
            if (Frozen) return; // settings are being replaced by an import (GW-16)
            try
            {
                lock (saveLock)
                {
                    // all at once, never through a link: a crash leaves the old settings or the new ones (R-07)
                    Paths.WriteAtomic(FilePath, new System.Text.UTF8Encoding(false).GetBytes(Json.Ser(this)));
                }
            }
            catch (Exception ex) { Log.E("Save settings: " + ex.Message); }
        }
    }
}
