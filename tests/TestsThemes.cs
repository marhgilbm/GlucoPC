using System;
using System.Drawing;
using System.IO;
using System.Linq;

namespace GlucoPC.Tests
{
    static partial class Runner
    {
        /// <summary>WCAG relative luminance of an sRGB colour.</summary>
        static double Lum(Color c)
        {
            Func<int, double> lin = v => { double s = v / 255.0; return s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); };
            return 0.2126 * lin(c.R) + 0.7152 * lin(c.G) + 0.0722 * lin(c.B);
        }
        static double Ratio(Color a, Color b) { double x = Lum(a), y = Lum(b); return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05); }

        /// <summary>The colour as seen with full protanopia (0), deuteranopia (1) or tritanopia (2): Machado, Oliveira and
        /// Fernandes (2009), severity 1, applied in linear RGB.</summary>
        static Color Cvd(Color c, int kind)
        {
            double[][][] m = {
                new[] { new[] { 0.152286, 1.052583, -0.204868 }, new[] { 0.114503, 0.786281, 0.099216 }, new[] { -0.003882, -0.048116, 1.051998 } },
                new[] { new[] { 0.367322, 0.860646, -0.227968 }, new[] { 0.280085, 0.672501, 0.047413 }, new[] { -0.011820, 0.042940, 0.968881 } },
                new[] { new[] { 1.255528, -0.076749, -0.178779 }, new[] { -0.078411, 0.930809, 0.147602 }, new[] { 0.004733, 0.691367, 0.303900 } } };
            Func<int, double> lin = v => { double s = v / 255.0; return s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); };
            Func<double, int> enc = v => { v = Math.Max(0, Math.Min(1, v)); double s = v <= 0.0031308 ? v * 12.92 : 1.055 * Math.Pow(v, 1 / 2.4) - 0.055; return (int)Math.Round(s * 255); };
            double r = lin(c.R), g = lin(c.G), b = lin(c.B);
            var k = m[kind];
            return Color.FromArgb(enc(k[0][0] * r + k[0][1] * g + k[0][2] * b), enc(k[1][0] * r + k[1][1] * g + k[1][2] * b), enc(k[2][0] * r + k[2][1] * g + k[2][2] * b));
        }

        /// <summary>Would fail if the four colour-blind friendly light themes (owner's request) were missing, too low in
        /// contrast for text or controls, unreadable for people with a colour vision deficiency, too close to an existing
        /// light theme or each other, or untranslated.</summary>
        static void Test_Themes_FourColourBlindFriendlyLightThemes()
        {
            string[] added = { "Cielo", "Niebla", "Lavanda", "Papel" };
            foreach (var n in added) Ok(Theme.PresetNames.Contains(n), "Themes: " + n + " is in the theme list");
            Ok(Theme.PresetNames.Distinct().Count() == Theme.PresetNames.Length, "Themes: every theme name is different");
            Ok(Theme.PresetNames[0] == "Oscuro" && Theme.PresetNames.Last() == Theme.MechaName, "Themes: the default stays first and Neon Mecha last");
            var accents = new System.Collections.Generic.List<Color>();
            foreach (var other in new[] { "Claro", "Arena" })
            {
                var o = new AppSettings(); Theme.LoadPreset(o, Array.IndexOf(Theme.PresetNames, other)); accents.Add(Color.FromArgb(o.UiAccent));
            }
            foreach (var n in added)
            {
                int i = Array.IndexOf(Theme.PresetNames, n);
                if (i < 0) continue;
                var s = new AppSettings(); Theme.LoadPreset(s, i);
                Color bg = Color.FromArgb(s.UiBg), side = Color.FromArgb(s.UiSide), card = Color.FromArgb(s.UiCard), border = Color.FromArgb(s.UiBorder),
                    input = Color.FromArgb(s.UiInput), fg = Color.FromArgb(s.UiText), dim = Color.FromArgb(s.UiDim), acc = Color.FromArgb(s.UiAccent);
                Ok(s.UiTheme == n && s.UiStyle == "", "Themes: " + n + " loads under its name, with the normal style");
                Ok(bg.GetBrightness() >= 0.5f && card.GetBrightness() >= 0.5f, "Themes: " + n + " is a light theme");
                foreach (var back in new[] { bg, side, card, input })
                {
                    Ok(Ratio(fg, back) >= 7, "Themes: " + n + " main text reaches 7:1 (WCAG AAA) on every surface");
                    Ok(Ratio(dim, back) >= 4.5, "Themes: " + n + " secondary text reaches 4.5:1 (WCAG AA) on every surface");
                }
                Color on = acc.GetBrightness() > 0.72f ? Color.Black : Color.White; // Theme.OnAccent
                Ok(Ratio(on, acc) >= 4.5, "Themes: " + n + " text on the accent reaches 4.5:1");
                Ok(Ratio(border, card) >= (n == "Papel" ? 3 : 1.3), "Themes: " + n + " card borders are visible");
                for (int kind = -1; kind < 3; kind++)
                {
                    Func<Color, Color> see = c => kind < 0 ? c : Cvd(c, kind);
                    string who = kind < 0 ? "normal vision" : new[] { "protanopia", "deuteranopia", "tritanopia" }[kind];
                    Ok(Ratio(see(acc), see(card)) >= 3 && Ratio(see(acc), see(bg)) >= 3, "Themes: " + n + " accent stands out from the cards (3:1) with " + who);
                    Ok(Ratio(see(on), see(acc)) >= 4.5, "Themes: " + n + " text on the accent stays readable with " + who);
                }
                foreach (var a in accents)
                    Ok(Math.Abs(a.R - acc.R) + Math.Abs(a.G - acc.G) + Math.Abs(a.B - acc.B) >= 60, "Themes: " + n + " accent differs from the other light themes");
                accents.Add(acc);
            }
            var keys = File.ReadAllLines(@"lang\keys.txt");
            foreach (var n in added)
            {
                var key = keys.FirstOrDefault(l => l.EndsWith("|" + n));
                Ok(key != null, "Themes: " + n + " has a translation key");
                if (key == null) continue;
                string id = key.Substring(0, key.IndexOf('|')) + "|";
                foreach (var f in Directory.GetFiles("lang", "*.txt").Where(f => !f.EndsWith("keys.txt")))
                    Ok(File.ReadAllLines(f).Any(l => l.StartsWith(id) && l.Length > id.Length), "Themes: " + n + " is translated in " + Path.GetFileName(f));
            }
        }
    }
}
