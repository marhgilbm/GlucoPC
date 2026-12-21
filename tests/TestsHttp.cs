// SEC-02 / HTTP tests: Nightscout address rules, local addresses, redirects and response size, against a tiny fake
// server on 127.0.0.1 (no internet).
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace GlucoPC.Tests
{
    /// <summary>Minimal HTTP/1.1 server on 127.0.0.1 that answers every request with a fixed response and records the requests.</summary>
    class FakeServer : IDisposable
    {
        readonly TcpListener l;
        public readonly List<string> Requests = new List<string>();
        public Func<string, string> Respond;
        public int Port { get { return ((IPEndPoint)l.LocalEndpoint).Port; } }
        public FakeServer(Func<string, string> respond)
        {
            Respond = respond;
            l = new TcpListener(IPAddress.Loopback, 0);
            l.Start();
            new Thread(Loop) { IsBackground = true }.Start();
        }
        void Loop()
        {
            while (true)
            {
                TcpClient c;
                try { c = l.AcceptTcpClient(); } catch { return; }
                try
                {
                    using (c)
                    {
                        var s = c.GetStream();
                        var head = new StringBuilder();
                        int b;
                        while ((b = s.ReadByte()) >= 0) { head.Append((char)b); if (head.ToString().EndsWith("\r\n\r\n")) break; }
                        string req = head.ToString();
                        lock (Requests) Requests.Add(req);
                        var bytes = Encoding.ASCII.GetBytes(Respond(req));
                        s.Write(bytes, 0, bytes.Length);
                    }
                }
                catch { }
            }
        }
        public static string Reply(int code, string body, string extra = "")
        {
            return "HTTP/1.1 " + code + " X\r\nContent-Type: application/json\r\nContent-Length: " + Encoding.ASCII.GetByteCount(body) + "\r\nConnection: close\r\n" + extra + "\r\n" + body;
        }
        public void Dispose() { try { l.Stop(); } catch { } }
    }

    static partial class Runner
    {
        static void Test_SEC02_NightscoutAddresses()
        {
            string e;
            Eq("https://my.site.example", Safe.NightscoutBase("my.site.example", out e), "no scheme becomes https");
            Eq("https://my.site.example/ns", Safe.NightscoutBase(" https://my.site.example/ns/ ", out e), "sub-path kept, slash trimmed");
            Eq("", Safe.NightscoutBase("  ", out e), "empty stays empty");
            Eq("http://192.168.1.50:17580", Safe.NightscoutBase("http://192.168.1.50:17580", out e), "Juggluco on the home network allowed");
            Eq("http://127.0.0.1:17580", Safe.NightscoutBase("http://127.0.0.1:17580/", out e), "this PC allowed");
            Eq("http://10.0.0.7", Safe.NightscoutBase("http://10.0.0.7", out e), "10.x allowed");
            Eq(null, Safe.NightscoutBase("http://my.site.example", out e), "plain http to the internet refused");
            Ok(e != null && e.Contains("https"), "refusal explains https");
            Eq(null, Safe.NightscoutBase("http://8.8.8.8", out e), "http to a public IP refused");
            Eq(null, Safe.NightscoutBase("http://192.168.1.50.evil.example", out e), "lookalike host name refused for http");
            Eq(null, Safe.NightscoutBase("https://user:pass@my.site.example", out e), "user info refused");
            Eq(null, Safe.NightscoutBase("https://my.site.example/?token=abc", out e), "query refused");
            Eq(null, Safe.NightscoutBase("https://my.site.example/#x", out e), "fragment refused");
            Eq(null, Safe.NightscoutBase("ftp://my.site.example", out e), "other scheme refused");
            Eq(null, Safe.NightscoutBase("javascript://x", out e), "javascript refused");
        }

        static void Test_SEC02_LocalHosts()
        {
            Ok(Safe.IsLocalHost("127.0.0.1"), "loopback");
            Ok(Safe.IsLocalHost("localhost"), "localhost");
            Ok(Safe.IsLocalHost("192.168.0.9"), "192.168");
            Ok(Safe.IsLocalHost("172.20.1.1"), "172.16/12");
            Ok(!Safe.IsLocalHost("172.32.1.1"), "172.32 is public");
            Ok(!Safe.IsLocalHost("8.8.8.8"), "public IPv4");
            Ok(Safe.IsLocalHost("[::1]"), "IPv6 loopback");
            Ok(Safe.IsLocalHost("fd00::1"), "IPv6 unique local");
            Ok(!Safe.IsLocalHost("2001:4860::1"), "public IPv6");
            Ok(!Safe.IsLocalHost("my-phone.local"), "host names are not trusted as local");
        }

        static void Test_SEC02_RedirectRule()
        {
            var a = new Uri("https://my.site.example/api");
            Ok(Safe.RedirectAllowed(a, new Uri("https://my.site.example/api/")), "same server");
            Ok(!Safe.RedirectAllowed(a, new Uri("http://my.site.example/api")), "https to http refused");
            Ok(!Safe.RedirectAllowed(a, new Uri("https://evil.example/api")), "other server refused");
            Ok(!Safe.RedirectAllowed(a, new Uri("https://my.site.example.evil.example/")), "lookalike server refused");
            Ok(!Safe.RedirectAllowed(a, new Uri("https://my.site.example:8443/")), "other port refused");
            Ok(Safe.RedirectAllowed(new Uri("http://my.site.example/"), new Uri("https://my.site.example/")), "http to https upgrade");
            Ok(!Safe.RedirectAllowed(a, new Uri("https://u:p@my.site.example/")), "user info refused");
        }

        static void Test_SEC02_HttpRedirectsAgainstFakeServers()
        {
            using (var other = new FakeServer(req => FakeServer.Reply(200, "{\"stolen\":true}")))
            using (var srv = new FakeServer(req => req.StartsWith("GET /moved")
                ? FakeServer.Reply(200, "{\"ok\":1}")
                : req.StartsWith("GET /away") ? FakeServer.Reply(302, "", "Location: http://localhost:" + 0 + "/x\r\n")
                : FakeServer.Reply(302, "", "Location: /moved\r\n")))
            {
                // same-server redirect is followed, and the secret header goes along to the same server only
                var h = new Dictionary<string, string> { { "api-secret", "SENTINEL-SECRET" } };
                var r = Http.Request("GET", "http://127.0.0.1:" + srv.Port + "/start", h, null, null, false);
                Eq(200, r.Code, "same-server redirect followed");
                Ok(r.Body.Contains("ok"), "body from the redirected page");

                // redirect to another server (other port) is blocked before anything is sent there
                srv.Respond = req => FakeServer.Reply(302, "", "Location: http://127.0.0.1:" + other.Port + "/steal\r\n");
                r = Http.Request("GET", "http://127.0.0.1:" + srv.Port + "/x?token=SENTINEL-TOKEN", h, null, null, false);
                Eq(-1, r.Code, "cross-server redirect refused");
                Thread.Sleep(200);
                lock (other.Requests) Eq(0, other.Requests.Count, "nothing reached the other server");

                // redirect loop stops
                srv.Respond = req => FakeServer.Reply(302, "", "Location: /again\r\n");
                r = Http.Request("GET", "http://127.0.0.1:" + srv.Port + "/loop", null, null, null, false);
                Eq(-1, r.Code, "redirect loop stopped");
            }
        }

        static void Test_SEC09_ResponseSizeLimit()
        {
            string big = new string('x', Http.MaxBody + 10);
            using (var srv = new FakeServer(req => FakeServer.Reply(200, big)))
            {
                var r = Http.Request("GET", "http://127.0.0.1:" + srv.Port + "/big", null, null, null, false);
                Eq(-1, r.Code, "oversized response refused");
                Ok(r.Body == null, "oversized body not kept");
            }
            using (var srv = new FakeServer(req => FakeServer.Reply(200, "{\"a\":1}")))
                Eq(200, Http.Request("GET", "http://127.0.0.1:" + srv.Port + "/", null, null, null, false).Code, "normal response still fine");
        }

        static void Test_SEC02_NightscoutSourceRefusesUnsafeUrl()
        {
            var s = new AppSettings();
            s.NsUrl = "http://my.site.example";
            var src = new NightscoutSource();
            var res = src.Fetch(s, new DataStore());
            Ok(res == null && src.LastError.Contains("https"), "Nightscout over internet http refused with a clear message");
        }
    }
}
