// Keeps GlucoWin's windows out of screen sharing, recordings and screenshots (Teams, Zoom, Discord, OBS...),
// so glucose values are not shown to others by accident. Windows 10 version 2004 or later; on older Windows
// the windows stay visible to capture (nothing else changes).
using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace GlucoPC
{
    static class ScreenCapture
    {
        [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr hWnd, uint affinity);
        const uint WDA_NONE = 0, WDA_EXCLUDEFROMCAPTURE = 0x11;

        /// <summary>From the setting "Hide from screen sharing and recordings" (on by default).</summary>
        public static volatile bool Hide = true;

        /// <summary>Applies the setting to this window now and whenever its handle is (re)created.</summary>
        public static void Track(Control c)
        {
            c.HandleCreated += (s, e) => Apply((Control)s);
            if (c.IsHandleCreated) Apply(c);
        }

        static void Apply(Control c)
        {
            try { SetWindowDisplayAffinity(c.Handle, Hide ? WDA_EXCLUDEFROMCAPTURE : WDA_NONE); } catch { }
        }

        /// <summary>After the setting changes: all open windows.</summary>
        public static void ApplyAll()
        {
            foreach (Form f in Application.OpenForms) if (f.IsHandleCreated) Apply(f);
        }
    }
}
