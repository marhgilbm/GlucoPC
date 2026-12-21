// R-02: PhoneBox only talks to the local agent. Redirects are never followed, so glucose data can't be sent on to
// another address (another loopback port included). Synthetic local servers only.
using System;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Sockets;

namespace GlucoPC.Tests
{
    static partial class Runner
    {
        static void Test_R02_PhoneBoxNormalPostWorks()
        {
            using (var agent = new FakeServer(req => FakeServer.Reply(200, "{}")))
            {
                Ok(PhoneBox.Send("http://127.0.0.1:" + agent.Port, "/api/notify", "{\"text\":\"synthetic\"}"), "2xx answer: accepted");
                Ok(agent.Requests.Count == 1 && agent.Requests[0].StartsWith("POST /api/notify "), "the POST reached the agent");
            }
        }

        static void Test_R02_PhoneBoxRedirectsNotFollowed()
        {
            foreach (int code in new[] { 301, 302, 303, 307, 308 })
            {
                using (var other = new FakeServer(req => FakeServer.Reply(200, "{}")))
                using (var agent = new FakeServer(req => FakeServer.Reply(code, "", "Location: http://127.0.0.1:" + other.Port + "/steal\r\n")))
                {
                    bool ok = PhoneBox.Send("http://127.0.0.1:" + agent.Port, "/api/push/abc", "{\"mgdl\":123,\"name\":\"Synthetic\"}");
                    Ok(!ok, code + ": redirect treated as a failure");
                    Eq(1, agent.Requests.Count, code + ": agent asked once, no retry");
                    Eq(0, other.Requests.Count, code + ": nothing reached the redirect target (another loopback port)");
                }
            }
        }

        static void Test_R02_PhoneBoxOfflineIsQuick()
        {
            // a free port with nothing listening
            var l = new TcpListener(IPAddress.Loopback, 0); l.Start(); int port = ((IPEndPoint)l.LocalEndpoint).Port; l.Stop();
            var sw = Stopwatch.StartNew();
            Ok(!PhoneBox.Send("http://127.0.0.1:" + port, "/api/notify", "{}"), "agent not running: just fails");
            Ok(sw.ElapsedMilliseconds < 5000, "and quickly (" + sw.ElapsedMilliseconds + " ms)");
        }

        static void Test_R02_PhoneBoxOnlyKnownPaths()
        {
            Ok(PhoneBox.PathAllowed("/api/notify"), "notify allowed");
            Ok(PhoneBox.PathAllowed("/api/push/" + Uri.EscapeDataString("person 1/ü")), "push with escaped key allowed");
            foreach (var p in new[] { "/api/push/", "/api/push/a/b", "/api/push/..", "/api/push/a?x=1", "/api/delete", "//evil.example/api/notify", "/api/notify/../x", null })
                Ok(!PhoneBox.PathAllowed(p), "refused: " + (p ?? "null"));
            using (var agent = new FakeServer(req => FakeServer.Reply(200, "{}")))
            {
                Ok(!PhoneBox.Send("http://127.0.0.1:" + agent.Port, "/api/other", "{}"), "unexpected path not sent");
                Eq(0, agent.Requests.Count, "nothing sent for an unexpected path");
            }
        }
    }
}
