// Review follow-ups: LibreLinkUp terms and privacy policy are only accepted when the user opts in, and GlucoWin's
// windows are hidden from screen sharing by default.
using System;
using System.Reflection;

namespace GlucoPC.Tests
{
    static partial class Runner
    {
        static void Test_Consent_LibreTermsOffForEveryone()
        {
            Ok(!new AppSettings().LibreAcceptTerms, "new install: LibreLinkUp terms are not accepted for the user");
            Ok(!new PersonConfig().LibreAcceptTerms, "new person: terms not accepted for them");
            // an older settings file had the old switch on (it was on by default)
            var old = Json.De<AppSettings>("{\"LibreAutoAcceptTou\":true,\"People\":[{\"Id\":\"abc123\",\"LibreAutoAcceptTou\":true}]}");
            Ok(!old.LibreAcceptTerms, "existing install: old automatic acceptance does not carry over");
            Ok(!old.People[0].LibreAcceptTerms, "existing person: old automatic acceptance does not carry over");
        }

        static void Test_Consent_LibreStepNotAcceptedWithoutOptIn()
        {
            var step4 = typeof(LibreSource).GetMethod("Step4", BindingFlags.NonPublic | BindingFlags.Instance);
            foreach (var type in new[] { "tou", "pp" })
            {
                var lib = new LibreSource();
                var s = new AppSettings();
                // reply from LibreLinkUp (status 4) asking for a step; no network call may follow without the opt-in
                var root = Json.De<object>("{\"status\":4,\"data\":{\"step\":{\"type\":\"" + type + "\"},\"authTicket\":{\"token\":\"fake-token\",\"expires\":9999999999}}}");
                object r = step4.Invoke(lib, new object[] { s, root, "" });
                Ok(r == null, type + ": not accepted for the user");
                Ok(lib.LastError.Contains("LibreLinkUp"), type + ": the user is told to accept in the LibreLinkUp app");
            }
        }

        static void Test_Consent_HiddenFromScreenSharingByDefault()
        {
            Ok(new AppSettings().HideFromCapture, "new install: hidden from screen sharing");
            Ok(Json.De<AppSettings>("{\"MainName\":\"x\"}").HideFromCapture, "existing install (no setting yet): hidden from screen sharing");
            Ok(!Json.De<AppSettings>("{\"HideFromCapture\":false}").HideFromCapture, "turned off stays off");
        }
    }
}
