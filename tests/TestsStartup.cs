using System;
using System.Threading;

namespace GlucoPC.Tests
{
    static partial class Runner
    {
        // A second start of GlucoWin asks the running copy to show its window. Before 2.10.5 that request was dropped when
        // it arrived while the first copy was still starting (its window not created yet): nothing opened.
        static void Test_Startup_ShowRequestBeforeReadyIsKept()
        {
            var g = new ShowGate();
            int shown = 0;
            g.Request();
            Eq(0, shown, "Startup: a request before the window is ready shows nothing yet");
            g.Ready(() => shown++);
            Eq(1, shown, "Startup: a request made before the window was ready is carried out once it is ready");
            g.Ready(() => shown++);
            Eq(1, shown, "Startup: being ready again does not repeat an old request");
            g.Request();
            Eq(2, shown, "Startup: a request after the window is ready shows it at once");
        }

        static void Test_Startup_NoRequestShowsNothing()
        {
            var g = new ShowGate();
            int shown = 0;
            g.Ready(() => shown++);
            Eq(0, shown, "Startup: without a request, being ready shows nothing (Open only the overlay at start is kept)");
        }

        static void Test_Startup_RequestRacingReadyIsNeverLost()
        {
            int lost = 0;
            for (int i = 0; i < 300; i++)
            {
                var g = new ShowGate();
                int shown = 0;
                var t = new Thread(() => g.Request());
                t.Start();
                g.Ready(() => Interlocked.Increment(ref shown));
                t.Join();
                if (shown != 1) lost++;
            }
            Eq(0, lost, "Startup: a request racing the window becoming ready is carried out exactly once (300 runs)");
        }

        // The white window (seen twice on a Windows preview build, not reproduced): the main window was on screen but never
        // drawn until it was opened again. If it stays undrawn for 3 seconds, GlucoWin redraws it and logs it.
        static void Test_Startup_UndrawnWindowIsRedrawn()
        {
            Ok(ShowGate.NeedsRedraw(true, false, 1000, 4000, false), "Startup: on screen 3 s and never drawn: redraw");
            Ok(!ShowGate.NeedsRedraw(true, false, 1000, 3999, false), "Startup: less than 3 s: wait");
            Ok(!ShowGate.NeedsRedraw(true, false, 1000, 9000, true), "Startup: already drawn: nothing to do");
            Ok(!ShowGate.NeedsRedraw(false, false, 1000, 9000, false), "Startup: hidden: nothing to do");
            Ok(!ShowGate.NeedsRedraw(true, true, 1000, 9000, false), "Startup: minimized: nothing to do");
        }
    }
}
