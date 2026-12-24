// Medtrum unit check (owner decision, 2026-12-24, follow-up to GW-CALC-06): Medtrum publishes no documentation of the
// unit its EasyFollow values use, so the user confirms it against their Medtrum app, and can correct it. A wrong unit
// never shows a wrong value: it shows none. Synthetic values only; no real account is contacted.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;

namespace GlucoPC.Tests
{
    static partial class Runner
    {
        static readonly string[] MedUnitTexts = {
            "Unidad de los valores de Medtrum", "Sin comprobar (se leen en mmol/L)", "Comprobar con mi app...", "Comprobando con Medtrum...",
            "Medtrum: el valor {0} no encaja con la unidad elegida para Medtrum y no se muestra. Comprueba la unidad en la configuración de la conexión.",
            "Medtrum envía ahora el valor {0}, que GlucoWin leería como {1} ({2}).\n\n¿Coincide con lo que muestra ahora tu app de Medtrum?",
            "Medtrum envía ahora el valor {0}, que no es un valor de glucosa válido ni en mmol/L ni en mg/dL. Vuelve a comprobarlo cuando haya una lectura nueva.",
            "No se pudo leer el valor actual de Medtrum: {0}", "Unidad comprobada: GlucoWin leerá los valores de Medtrum en {0}.",
            "Si no coincide, espera a que tu app de Medtrum muestre una lectura nueva y vuelve a comprobarlo. Mientras tanto GlucoWin mantiene la unidad actual.",
            "Medtrum ha enviado un valor que no encaja con la unidad configurada, así que no se muestra.\n\n¿Comprobar ahora la unidad con tu app de Medtrum?",
            "Medtrum ha enviado para {0} un valor que no encaja con la unidad configurada, así que no se muestra. Comprueba la unidad en Personas.",
            "Compara el valor con tu app de Medtrum para confirmar la unidad. Una unidad equivocada no muestra valores falsos: no muestra ninguno.",
            "Elige primero el paciente." };

        static Reading MedParse(MedtrumSource m, string g, string unit)
        {
            var parse = typeof(MedtrumSource).GetMethod("ParseMonitor", BindingFlags.Instance | BindingFlags.NonPublic);
            return (Reading)parse.Invoke(m, new object[] {
                JsonOf("{\"monitorlist\":[{\"username\":\"p1\",\"sensor_status\":{\"glucose\":" + g + ",\"updateTime\":1767225600}}]}"), "p1", unit });
        }

        /// <summary>Would fail if a confirmed mg/dL account were still read as mmol/L, if an unchecked connection stopped
        /// being read as mmol/L (today's behaviour), or if a value that doesn't fit the unit were shown at all.</summary>
        static void Test_MedUnit_ReadsTheConfirmedUnit()
        {
            var m = new MedtrumSource();
            var r = MedParse(m, "5.9", "");
            Ok(r != null && r.Mgdl == 106 && !m.UnitMismatch, "MEDUNIT: unchecked: 5.9 is read as mmol/L (106 mg/dL), as before");
            r = MedParse(m, "5.9", "mmol");
            Ok(r != null && r.Mgdl == 106, "MEDUNIT: confirmed mmol/L: 5.9 is 106 mg/dL");
            r = MedParse(m, "106", "mgdl");
            Ok(r != null && r.Mgdl == 106 && !m.UnitMismatch, "MEDUNIT: confirmed mg/dL: 106 is 106 mg/dL");

            r = MedParse(m, "106", "");
            Ok(r == null && m.UnitMismatch && m.LastError.Contains("106"), "MEDUNIT: 106 read as mmol/L doesn't fit: nothing shown, the mismatch is reported");
            r = MedParse(m, "5.9", "mgdl");
            Ok(r == null && m.UnitMismatch, "MEDUNIT: 5.9 read as mg/dL doesn't fit: nothing shown (a high can never become a low)");
            r = MedParse(m, "20", "mgdl");
            Ok(r == null, "MEDUNIT: an explicit 20 mg/dL is out of range: never 360");
            r = MedParse(m, "5.9", "mmol");
            Ok(r != null && !m.UnitMismatch, "MEDUNIT: a value that fits clears the mismatch");

            var rows = Json.Arr(JsonOf("{\"data\":[[0,1767225600,0,106],[0,1767225900,0,5.9]]}"), "data");
            var hm = MedtrumSource.ParseGraph(rows, 0, "mgdl");
            Ok(hm.Count == 1 && hm[0].Mgdl == 106, "MEDUNIT: history in mg/dL keeps only the row that fits (106)");
            var hx = MedtrumSource.ParseGraph(rows, 0, "");
            Ok(hx.Count == 1 && hx[0].Mgdl == 106 && hx[0].Time == 1767225900000L, "MEDUNIT: history unchecked keeps only 5.9 mmol/L (106)");
        }

        /// <summary>Would fail if the check offered a reading of the value that isn't a valid glucose value, or guessed a
        /// unit for a value that fits neither.</summary>
        static void Test_MedUnit_CheckOffersOnlyAReadingThatFits()
        {
            Eq("mmol", MedtrumSource.UnitThatFits(5.9), "MEDUNIT: 5.9 only fits mmol/L");
            Eq("mgdl", MedtrumSource.UnitThatFits(106), "MEDUNIT: 106 only fits mg/dL");
            Eq("mmol", MedtrumSource.UnitThatFits(33.3), "MEDUNIT: 33.3 (600 mg/dL) still fits mmol/L");
            Eq("mgdl", MedtrumSource.UnitThatFits(36), "MEDUNIT: 36 fits mg/dL");
            Eq((string)null, MedtrumSource.UnitThatFits(34), "MEDUNIT: 34 fits neither (over 600 mg/dL as mmol/L, under 36 as mg/dL)");
            Eq((string)null, MedtrumSource.UnitThatFits(0), "MEDUNIT: 0 (no value) fits neither");
            Eq((string)null, MedtrumSource.UnitThatFits(double.NaN), "MEDUNIT: no number fits neither");
            Eq((string)null, MedtrumSource.UnitThatFits(700), "MEDUNIT: 700 fits neither");
            Eq(106, MedtrumSource.ToMgdl(5.9, "mmol"), "MEDUNIT: ToMgdl mmol/L");
            Eq(106, MedtrumSource.ToMgdl(106, "mgdl"), "MEDUNIT: ToMgdl mg/dL");
            Eq(106, MedtrumSource.ToMgdl(5.9, ""), "MEDUNIT: ToMgdl unchecked is mmol/L");
            Eq(0, MedtrumSource.ToMgdl(5.9, "something else"), "MEDUNIT: an unknown stored value is not confirmed: no value (GW-CALC-06, 2026-12-24)");
        }

        /// <summary>Would fail if the unit were not saved with the connection, if changing it started a new history, if it
        /// went unnoticed (no reconnection), or if the engine never learned of a mismatch.</summary>
        static void Test_MedUnit_IsPartOfTheConnection()
        {
            Eq("", new AppSettings().MedUnit, "MEDUNIT: a new install starts unchecked");
            Eq("", new PersonConfig().MedUnit, "MEDUNIT: a new person starts unchecked");
            Ok(PersonConfig.SourceFields.Contains("MedUnit"), "MEDUNIT: the unit is part of each person's connection");
            var a = new PersonConfig { Source = "medtrum", MedTld = "eu", MedPatientId = "p1" };
            a.MedUser = "u@example.invalid";
            var b = SourceIdentity.Clone(a);
            b.MedUnit = "mgdl";
            Eq(SourceChange.Options, SourceIdentity.Compare(a, b), "MEDUNIT: changing the unit reconnects but keeps the same history");
            var back = Json.De<PersonConfig>(Json.Ser(b));
            Eq("mgdl", back.MedUnit, "MEDUNIT: the unit survives saving and loading");
            var old = Json.De<PersonConfig>("{\"Source\":\"medtrum\",\"MedTld\":\"eu\"}");
            Ok(string.IsNullOrEmpty(old.MedUnit), "MEDUNIT: settings saved by an older version load as unchecked (read as mmol/L)");
            var s = new AppSettings();
            b.ApplyTo(s);
            Eq("mgdl", s.MedUnit, "MEDUNIT: the unit reaches the settings the source reads");
            string eng = System.IO.File.ReadAllText(@"src\Engine.cs");
            Ok(eng.Contains("so.UnitMismatch = false") && eng.Contains("UnitMismatch = so.UnitMismatch"), "MEDUNIT: each poll resets the mismatch and the engine keeps it for the window");
        }

        static void Test_MedUnit_TextsTranslated()
        {
            string lang = I18n.Lang;
            try
            {
                foreach (var code in new[] { "en", "de", "fil", "fr", "it", "ja", "nl", "pl", "pt", "ru", "tr", "zh" })
                {
                    I18n.Init(code);
                    foreach (var es in MedUnitTexts) Ok(I18n.T(es) != es, "MEDUNIT: \"" + es.Substring(0, Math.Min(40, es.Length)) + "\" translated to " + code);
                }
            }
            finally { I18n.Init(lang); }
            string pages = System.IO.File.ReadAllText(@"src\Pages.cs");
            Ok(pages.Contains("MedUnitRow(") && pages.Contains("CheckMedtrumUnit("), "MEDUNIT: the Data source and People pages offer the check");
        }
    }
}
