// FC01 lab: DNS rebinding against GlucoWin's real Nightscout code, in Windows Sandbox only.
// It rewrites the hosts file and trusts a lab certificate authority, so never run it on a real PC: run tests\lab\fc01-sandbox.ps1
// inside Windows Sandbox (networking off). Fake servers on loopback addresses only; no real provider is contacted.
// Build: csc /main:GlucoPC.Fc01Lab ... src\*.cs tests\lab\Fc01Lab.cs (see fc01-sandbox.ps1).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;

namespace GlucoPC
{
    static class Fc01Lab
    {
        const string Name = "ns.fc01.test";
        const string Secret = "fc01-lab-secret", Token = "fc01-lab-token";
        static readonly string HostsFile = Environment.ExpandEnvironmentVariables(@"%SystemRoot%\System32\drivers\etc\hosts");
        static int pass, fail;
        static StreamWriter log;

        static void Out(string s) { Console.WriteLine(s); if (log != null) { log.WriteLine(s); log.Flush(); } }
        static void Ok(bool c, string what) { if (c) pass++; else fail++; Out((c ? "PASS  " : "FAIL  ") + what); }

        /// <summary>The fake DNS: points the lab name at an address, then clears Windows' DNS cache.</summary>
        static void Point(string ip)
        {
            File.WriteAllText(HostsFile, "127.0.0.1 localhost\r\n" + ip + " " + Name + "\r\n");
            var p = Process.Start(new ProcessStartInfo("ipconfig", "/flushdns") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true });
            p.StandardOutput.ReadToEnd(); p.WaitForExit();
            IPAddress[] now = Dns.GetHostAddresses(Name);
            if (now.Length != 1 || now[0].ToString() != ip) throw new Exception("fake DNS did not switch to " + ip);
        }

        /// <summary>A fake server on one loopback address: counts connections and records each request head it receives.</summary>
        sealed class Srv : IDisposable
        {
            public readonly List<string> Got = new List<string>();
            public int Conns;
            readonly TcpListener l;
            readonly X509Certificate2 cert;
            readonly Func<string, string> reply;
            volatile bool stop;

            public Srv(string ip, int port, X509Certificate2 cert, Func<string, string> reply)
            {
                this.cert = cert; this.reply = reply;
                l = new TcpListener(IPAddress.Parse(ip), port);
                l.Start();
                new Thread(Loop) { IsBackground = true }.Start();
            }

            void Loop()
            {
                while (!stop)
                {
                    TcpClient c;
                    try { c = l.AcceptTcpClient(); } catch { return; }
                    lock (Got) Conns++;
                    ThreadPool.QueueUserWorkItem(_ => Handle(c));
                }
            }

            void Handle(TcpClient c)
            {
                try
                {
                    using (c)
                    {
                        c.ReceiveTimeout = 5000;
                        Stream s = c.GetStream();
                        if (cert != null)
                        {
                            var ssl = new SslStream(s);
                            ssl.AuthenticateAsServer(cert, false, System.Security.Authentication.SslProtocols.Tls12, false);
                            s = ssl;
                        }
                        var sb = new StringBuilder();
                        int b;
                        while ((b = s.ReadByte()) >= 0) { sb.Append((char)b); if (sb.Length >= 4 && sb.ToString(sb.Length - 4, 4) == "\r\n\r\n") break; if (sb.Length > 65536) break; }
                        if (sb.Length == 0) return;
                        string head = sb.ToString();
                        lock (Got) Got.Add(head);
                        byte[] o = Encoding.ASCII.GetBytes(reply(head));
                        s.Write(o, 0, o.Length); s.Flush();
                    }
                }
                catch { }
            }

            public bool SawSecret() { lock (Got) foreach (var g in Got) if (Leaks(g)) return true; return false; }
            public void Dispose() { stop = true; try { l.Stop(); } catch { } }
        }

        static bool Leaks(string text) { return text.Contains(Token) || text.Contains(Crypto.Sha1Hex(Secret)) || text.Contains(Secret); }

        static string Reply(int code, string body, string extra)
        {
            return "HTTP/1.1 " + code + " Lab\r\nContent-Type: application/json\r\nContent-Length: " + Encoding.ASCII.GetByteCount(body)
                + "\r\nConnection: close\r\n" + (extra ?? "") + "\r\n" + body;
        }

        /// <summary>A small valid Nightscout answer for any of the paths GlucoWin asks.</summary>
        static string Ns(string head)
        {
            string path = head.Split(' ')[1];
            long t = Gl.Now() - 60000;
            if (path.StartsWith("/pebble")) return Reply(200, "{\"bgs\":[{\"sgv\":\"120\",\"datetime\":" + t + "}]}", null);
            if (path.StartsWith("/api/v1/entries/current.json")) return Reply(200, "[{\"sgv\":120,\"date\":" + t + "}]", null);
            return Reply(200, "[]", null);
        }

        static AppSettings Cfg(string url, bool trustAll)
        {
            var s = new AppSettings();
            s.NsUrl = url; s.NsTrustAll = trustAll; s.NsIobCob = false;
            s.NsSecretEnc = Crypto.Protect(Secret); s.NsToken = Token;
            return s;
        }

        static Reading Fetch(AppSettings s, out string err)
        {
            var src = new NightscoutSource();
            var r = src.Fetch(s, new DataStore());
            err = src.LastError ?? "";
            return r;
        }

        static int Main(string[] a)
        {
            // a[0]: folder with trusted.pfx (lab name, signed by the lab authority) and selfsigned.pfx (lab name, self-signed)
            string dir = a.Length > 0 ? a[0] : ".";
            log = new StreamWriter(Path.Combine(dir, "fc01-results.txt"), false, new UTF8Encoding(false));
            string savedHosts = File.ReadAllText(HostsFile);
            var trusted = new X509Certificate2(Path.Combine(dir, "trusted.pfx"), "fc01", X509KeyStorageFlags.Exportable);
            var self = new X509Certificate2(Path.Combine(dir, "selfsigned.pfx"), "fc01", X509KeyStorageFlags.Exportable);
            // worst case for rebinding: .NET looks the name up again on every connection (its default caches it for 2 minutes)
            ServicePointManager.DnsRefreshTimeout = 0;
            WebRequest.DefaultWebProxy = null;
            Out("FC01 DNS rebinding lab, " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + ", Windows " + Environment.OSVersion.Version);
            string err;
            try
            {
                // 1. baseline: the name points at a server with a valid certificate for it
                Point("127.0.0.2");
                using (var real = new Srv("127.0.0.2", 443, trusted, Ns))
                {
                    var r = Fetch(Cfg("https://" + Name, true), out err);
                    Ok(r != null && real.Got.Count > 0 && real.SawSecret(), "1 baseline: a server with a valid certificate for the name gets the requests and the secret (lab works)");
                }

                // 2. the name is rebound to another local server with a certificate GlucoWin does not trust
                Point("127.0.0.3");
                using (var local = new Srv("127.0.0.3", 443, self, Ns))
                {
                    var r = Fetch(Cfg("https://" + Name, true), out err);
                    Ok(local.Conns > 0, "2 rebinding took effect: GlucoWin's connection reached the rebound local address");
                    Ok(local.Got.Count == 0 && !local.SawSecret(), "2 nothing was sent to it, although 'Accept invalid certificates' is on (a name is never trusted as local)");
                    Ok(r == null && err != "", "2 the connection fails with a message: " + err);
                }

                // 3. the name is rebound between the first answer and a redirect to the same name
                Point("127.0.0.2");
                Srv local3 = new Srv("127.0.0.3", 443, self, Ns);
                using (local3)
                using (var real = new Srv("127.0.0.2", 443, trusted, head =>
                {
                    Point("127.0.0.3"); // rebind before answering
                    return Reply(302, "", "Location: https://" + Name + head.Split(' ')[1] + "&hop=1\r\n");
                }))
                {
                    var r = Fetch(Cfg("https://" + Name, true), out err);
                    Ok(real.Got.Count >= 1, "3 the first request went to the real server");
                    Ok(local3.Conns > 0, "3 the redirect's connection reached the rebound local address");
                    Ok(local3.Got.Count == 0 && !local3.SawSecret(), "3 the redirect sent nothing to it (certificate refused, even with 'Accept invalid certificates' on)");
                }

                // 4. plain http to the name, which points at a local plain server: refused before any connection
                Point("127.0.0.3");
                using (var plain = new Srv("127.0.0.3", 80, null, Ns))
                {
                    var r = Fetch(Cfg("http://" + Name, true), out err);
                    Ok(plain.Conns == 0 && r == null && err != "", "4 http:// to a name is refused before connecting, wherever it points: " + err);
                }

                // 5. a local server (written as an IP address) redirects to the name, which points back at a local server
                Point("127.0.0.3");
                using (var name80 = new Srv("127.0.0.3", 8081, null, Ns))
                using (var lit = new Srv("127.0.0.4", 8081, null, head => Reply(302, "", "Location: http://" + Name + ":8081" + head.Split(' ')[1] + "\r\n")))
                {
                    var r = Fetch(Cfg("http://127.0.0.4:8081", false), out err);
                    Ok(lit.Got.Count >= 1 && name80.Conns == 0, "5 a redirect from a local address to the name is not followed (another server): " + err);
                }

                // 6. the relaxed certificate rule follows the address as written, never DNS
                using (var local = new Srv("127.0.0.3", 443, self, Ns))
                {
                    var r = Fetch(Cfg("https://127.0.0.3", true), out err);
                    Ok(local.Got.Count > 0, "6 by design: 'Accept invalid certificates' works for a local server written as an IP address");
                }
                using (var local = new Srv("127.0.0.3", 443, self, Ns))
                {
                    var r = Fetch(Cfg("https://127.0.0.3", false), out err);
                    Ok(local.Got.Count == 0 && !local.SawSecret(), "6 and only when it is on: off, the same server gets nothing");
                }

                // 7. a system proxy: local addresses bypass it; for the name the proxy only sees the name in CONNECT, never the secret
                using (var proxy = new Srv("127.0.0.5", 3128, null, head => Reply(403, "", null)))
                {
                    WebRequest.DefaultWebProxy = new WebProxy("http://127.0.0.5:3128");
                    using (var direct = new Srv("127.0.0.3", 8082, null, Ns))
                    {
                        Fetch(Cfg("http://127.0.0.3:8082", false), out err);
                        Ok(direct.Got.Count > 0 && proxy.Conns == 0, "7 a local server written as an IP address is reached directly, not through the proxy");
                    }
                    Point("127.0.0.3");
                    Fetch(Cfg("https://" + Name, true), out err);
                    bool onlyConnect = proxy.Got.Count > 0;
                    lock (proxy.Got) foreach (var g in proxy.Got) if (!g.StartsWith("CONNECT " + Name + ":443 ", StringComparison.Ordinal)) onlyConnect = false;
                    Ok(onlyConnect && !proxy.SawSecret(), "7 for the name, the proxy sees only 'CONNECT " + Name + ":443', never the token or secret");
                    WebRequest.DefaultWebProxy = null;
                }
            }
            catch (Exception ex) { fail++; Out("FAIL  lab error: " + ex); }
            finally
            {
                try { File.WriteAllText(HostsFile, savedHosts); } catch { }
            }
            Out(fail == 0 ? "ALL PASSED: " + pass + " passed" : "FAILED: " + pass + " passed, " + fail + " failed");
            log.Dispose();
            return fail == 0 ? 0 : 1;
        }
    }
}
