using System;
using System.Windows.Forms;

namespace GlucoPC
{
    /// <summary>D04-c: the visual-only alarm in progress, and the window that stands in for the overlay's animation
    /// when the overlay is off. The window opens when such an alarm starts with the overlay off, or when the overlay is
    /// turned off while it lasts; it closes when the alarm ends (like the animation stops) or is replaced, and closing it
    /// yourself ends the alarm.</summary>
    class VisualAlarmFallback
    {
        readonly Func<bool> overlayShowing;
        readonly Func<string, Reading, string, Form> makeWindow;
        readonly Action<Form> show;
        readonly Action userClosed;
        Form window;
        bool closingByCode;

        /// <param name="overlayShowing">Whether the overlay is on screen now.</param>
        /// <param name="makeWindow">Makes the window for (alarm type, reading, person's name or null).</param>
        /// <param name="show">Shows it (the app: Form.Show).</param>
        /// <param name="userClosed">Runs when the user closes the window (stop, snooze or the close box).</param>
        public VisualAlarmFallback(Func<bool> overlayShowing, Func<string, Reading, string, Form> makeWindow, Action<Form> show, Action userClosed)
        {
            this.overlayShowing = overlayShowing;
            this.makeWindow = makeWindow;
            this.show = show;
            this.userClosed = userClosed;
        }

        /// <summary>The visual-only alarm in progress, or null.</summary>
        public string Alarm { get; private set; }
        public Reading Reading { get; private set; }
        public string Name { get; private set; }
        public bool WindowOpen { get { return window != null && !window.IsDisposed; } }

        /// <summary>A visual-only alarm starts (replacing any earlier one): the window opens if the overlay is off.</summary>
        public void Start(string type, Reading r, string name)
        {
            End();
            Alarm = type; Reading = r; Name = name;
            Update();
        }

        /// <summary>Opens the window if a visual-only alarm is in progress, the overlay is off and no window is open.</summary>
        public void Update()
        {
            if (Alarm == null || Reading == null || WindowOpen || overlayShowing()) return;
            var w = makeWindow(Alarm, Reading, Name);
            window = w;
            w.FormClosed += delegate
            {
                if (window == w) window = null;
                if (closingByCode) return;
                Alarm = null; Reading = null; Name = null;
                userClosed();
            };
            show(w);
        }

        /// <summary>The alarm is over or replaced: forget it and close its window (without counting as the user's close).</summary>
        public void End()
        {
            Alarm = null; Reading = null; Name = null;
            var w = window;
            window = null;
            if (w != null && !w.IsDisposed)
            {
                closingByCode = true;
                // a shown window disposes itself when closed; dispose only one that never got as far as being shown
                // (End can run inside the window's own button click, e.g. snooze, where disposing it would be unsafe)
                try { w.Close(); if (!w.IsDisposed && !w.Visible) w.Dispose(); }
                finally { closingByCode = false; }
            }
        }
    }
}
