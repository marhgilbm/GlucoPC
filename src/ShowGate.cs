using System;

namespace GlucoPC
{
    /// <summary>Requests to show the main window that arrive from another copy of GlucoWin (a second click on the icon).
    /// A request can arrive while this copy is still starting, before its window exists; it is kept and carried out as soon
    /// as the window is ready, exactly once. Before 2.10.5 such a request was dropped and nothing opened.</summary>
    sealed class ShowGate
    {
        readonly object lk = new object();
        bool ready, pending;
        Action show;

        /// <summary>Show the window now if it is ready, otherwise as soon as it is.</summary>
        public void Request()
        {
            Action s;
            lock (lk)
            {
                if (!ready) { pending = true; return; }
                s = show;
            }
            s();
        }

        /// <summary>The window is ready: s shows it. A request made earlier is carried out now.</summary>
        public void Ready(Action s)
        {
            lock (lk)
            {
                show = s;
                ready = true;
                if (!pending) return;
                pending = false;
            }
            s();
        }

        /// <summary>True when the main window has been on screen for 3 seconds without being drawn (a white window, seen
        /// twice at start on a Windows preview build). GlucoWin then redraws it, as opening it again did.</summary>
        public static bool NeedsRedraw(bool visible, bool minimized, long visibleSinceMs, long nowMs, bool drawnSinceVisible)
        {
            return visible && !minimized && !drawnSinceVisible && nowMs - visibleSinceMs >= 3000;
        }
    }
}
