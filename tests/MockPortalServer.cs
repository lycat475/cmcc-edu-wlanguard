using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace CmccEdu.Tests
{
    internal sealed class MockNetworkProbe : INetworkProbe
    {
        public bool Online;
        public string Ip = "10.10.20.30";
        public WifiMatchKind WifiKind = WifiMatchKind.OnTargetSsid;
        public string ActualSsid = "CMCC-EDU";
        public int RenewCalls;

        public bool IsOnline(int timeoutSec = 5) { return Online; }

        public WifiMatchResult CheckWifi(string targetSsid)
        {
            return new WifiMatchResult
            {
                Kind = WifiKind,
                ActualSsid = ActualSsid,
                AdapterName = "WLAN",
                Ipv4 = Ip
            };
        }

        public string GetClientIp(string targetSsid) { return Ip; }

        public bool RenewDhcpForSsid(string ssid, out string message)
        {
            RenewCalls++;
            message = null;
            return true;
        }
    }

    internal sealed class MockPrompter : ILoginPrompter
    {
        public Queue<string> SmsCodes = new Queue<string>();
        public Queue<string> CaptchaCodes = new Queue<string>();
        public int SmsPrompts;
        public int CaptchaPrompts;

        public string AskCode(string hint, bool isSms)
        {
            SmsPrompts++;
            return SmsCodes.Count > 0 ? SmsCodes.Dequeue() : null;
        }

        public string AskCaptcha(byte[] imageBytes)
        {
            CaptchaPrompts++;
            return CaptchaCodes.Count > 0 ? CaptchaCodes.Dequeue() : null;
        }
    }

    internal sealed class MockPortalServer : IDisposable
    {
        private readonly HttpListener _listener = new HttpListener();
        private readonly Thread _thread;
        private readonly MockNetworkProbe _probe;
        private volatile bool _running;

        public int Port { get; private set; }
        public string BaseUrl { get { return "http://127.0.0.1:" + Port; } }
        public string TriggerUrl { get { return BaseUrl + "/trigger"; } }

        public string ExpectedPassword = "static_pass_123";
        public string ExpectedSmsCode = "654321";
        public string ValidCookieApplyId = "VALID_SIG_TOKEN";
        public string IssuedCookieApplyId = "NEW_SIG_TOKEN_V2";
        public bool RequireCaptcha;
        public string ExpectedCaptcha = "ABCD";
        public bool RejectDirectWhenOnline;
        public bool FailCookieWithTransientReason;
        public string LoginFailHtmlMessage = "登录失败：账号或密码错误";

        public int SmsRequestCount;
        public int LogoutRequestCount;
        public int AuthPostCount;
        public int AuthGetCount;

        public MockPortalServer(MockNetworkProbe probe)
        {
            _probe = probe;
            Port = PickFreePort();
            _listener.Prefixes.Add(BaseUrl + "/");
            _listener.Start();
            _running = true;
            _thread = new Thread(ServeLoop) { IsBackground = true };
            _thread.Start();
        }

        private static int PickFreePort()
        {
            var l = new TcpListener(IPAddress.Loopback, 0);
            l.Start();
            int port = ((IPEndPoint)l.LocalEndpoint).Port;
            l.Stop();
            return port;
        }

        private void ServeLoop()
        {
            while (_running)
            {
                HttpListenerContext ctx;
                try { ctx = _listener.GetContext(); }
                catch { break; }

                try { Handle(ctx); }
                catch
                {
                    try { ctx.Response.StatusCode = 500; ctx.Response.Close(); } catch { }
                }
            }
        }

        private void Handle(HttpListenerContext ctx)
        {
            string path = ctx.Request.Url.AbsolutePath;
            string query = ctx.Request.Url.Query ?? "";

            if (path == "/trigger")
            {
                if (_probe.Online)
                {
                    WriteHtml(ctx, 200, "<html><body>Normal Internet Page</body></html>");
                }
                else
                {
                    Redirect(ctx, BaseUrl + "/?wlanuserip=10.10.20.30&wlanacname=MOCK-AC-01&ssid=CMCC-EDU");
                }
                return;
            }

            if (path == "/")
            {
                var applyCookie = ctx.Request.Cookies["AUTOAUTH_APPLYID_UNIVERSITY"];
                bool hasValidAutoCookie = applyCookie != null && applyCookie.Value == ValidCookieApplyId;

                if (hasValidAutoCookie)
                {
                    WriteHtml(ctx, 200,
                        "<html><frameset><frame name=\"hiddenFrame\" src=\"blank.html\">" +
                        "<frame name=\"mainFrame\" src=\"/authServlet?paramStr=AUTO_PS_111\"></frameset></html>");
                }
                else if (_probe.Online && RejectDirectWhenOnline)
                {
                    WriteHtml(ctx, 200, "<html><body>Already online</body></html>");
                }
                else
                {
                    WriteHtml(ctx, 200,
                        "<html><frameset><frame name=\"hiddenFrame\" src=\"blank.html\">" +
                        "<frame name=\"mainFrame\" src=\"/style/university/index.jsp?paramStr=INIT_PS_222\"></frameset></html>");
                }
                return;
            }

            if (path == "/style/university/index.jsp")
            {
                WriteHtml(ctx, 200,
                    "<html><body><form action=\"/authServlet\" method=\"post\">" +
                    "<input type=\"hidden\" name=\"paramStr\" value=\"FORM_PS_333\" />" +
                    "</form></body></html>");
                return;
            }

            if (path == "/queryServlet")
            {
                if (query.IndexOf("operate=authfailcount", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    WriteText(ctx, 200, RequireCaptcha ? "false" : "true");
                    return;
                }
                if (query.IndexOf("operate=checkverifycode", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    string code = PortalParser.ExtractQueryParam(ctx.Request.Url.AbsoluteUri, "verifycode");
                    WriteText(ctx, 200, string.Equals(code, ExpectedCaptcha, StringComparison.OrdinalIgnoreCase) ? "true" : "false");
                    return;
                }
            }

            if (path == "/createVerifycode")
            {
                byte[] fakeImg = new byte[512];
                for (int i = 0; i < fakeImg.Length; i++) fakeImg[i] = (byte)(i & 0xFF);
                ctx.Response.StatusCode = 200;
                ctx.Response.ContentType = "image/png";
                ctx.Response.ContentLength64 = fakeImg.Length;
                ctx.Response.OutputStream.Write(fakeImg, 0, fakeImg.Length);
                ctx.Response.Close();
                return;
            }

            if (path == "/getPassword.jsp")
            {
                Interlocked.Increment(ref SmsRequestCount);
                WriteHtml(ctx, 200, "<html><body>短信验证码已发送，请注意查收</body></html>");
                return;
            }

            if (path == "/authServlet")
            {
                if (ctx.Request.HttpMethod == "GET")
                {
                    Interlocked.Increment(ref AuthGetCount);
                    var applyCookie = ctx.Request.Cookies["AUTOAUTH_APPLYID_UNIVERSITY"];
                    if (applyCookie != null && applyCookie.Value == ValidCookieApplyId && !FailCookieWithTransientReason)
                    {
                        _probe.Online = true;
                        Redirect(ctx, BaseUrl + "/style/university/logon.jsp?paramStr=LOGON_PS_999");
                    }
                    else
                    {
                        Redirect(ctx, BaseUrl + "/style/university/login_fail.jsp");
                    }
                    return;
                }

                if (ctx.Request.HttpMethod == "POST")
                {
                    Interlocked.Increment(ref AuthPostCount);
                    string bodyText;
                    using (var sr = new StreamReader(ctx.Request.InputStream, Encoding.UTF8))
                        bodyText = sr.ReadToEnd();
                    var form = ParseForm(bodyText);

                    string ps = Get(form, "paramStr");
                    string pwdType = Get(form, "pwdType");
                    string pass = Get(form, "PassWord");
                    string cap = Get(form, "verifycode");

                    bool paramOk = ps == "FORM_PS_333";
                    bool capOk = !RequireCaptcha || string.Equals(cap, ExpectedCaptcha, StringComparison.OrdinalIgnoreCase);
                    bool passOk = (pwdType == "1" && pass == ExpectedPassword) ||
                                  (pwdType == "2" && pass == ExpectedSmsCode);

                    if (paramOk && capOk && passOk)
                    {
                        DateTime exp = DateTime.UtcNow.AddDays(90);
                        AddCookie(ctx, "AUTOAUTH_USERNAME_UNIVERSITY", "dXNlcg==", exp);
                        AddCookie(ctx, "AUTOAUTH_VALPERIOD_UNIVERSITY", "OTA=", exp);
                        AddCookie(ctx, "AUTOAUTH_BOOKTIME_UNIVERSITY", "MjAyNg==", exp);
                        AddCookie(ctx, "AUTOAUTH_APPLYID_UNIVERSITY", IssuedCookieApplyId, exp);
                        _probe.Online = true;
                        Redirect(ctx, BaseUrl + "/style/university/logon.jsp?paramStr=LOGON_PS_999");
                    }
                    else
                    {
                        Redirect(ctx, BaseUrl + "/style/university/login_fail.jsp");
                    }
                    return;
                }
            }

            if (path == "/style/university/logon.jsp")
            {
                WriteHtml(ctx, 200, "<html><body>登录成功</body></html>");
                return;
            }

            if (path == "/style/university/login_fail.jsp")
            {
                WriteHtml(ctx, 200, "<html><body>" + LoginFailHtmlMessage + "</body></html>");
                return;
            }

            if (path == "/logoutServlet")
            {
                Interlocked.Increment(ref LogoutRequestCount);
                string ps = PortalParser.ExtractQueryParam(ctx.Request.Url.AbsoluteUri, "paramStr");
                if (ps == "LOGON_PS_999")
                {
                    _probe.Online = false;
                    WriteHtml(ctx, 200, "<html><body>下线成功</body></html>");
                }
                else
                {
                    Redirect(ctx, BaseUrl + "/style/default/logout.jsp");
                }
                return;
            }

            if (path == "/style/default/logout.jsp")
            {
                WriteHtml(ctx, 200, "<html><body>系统异常,下线失败</body></html>");
                return;
            }

            WriteText(ctx, 404, "Not Found");
        }

        private static void AddCookie(HttpListenerContext ctx, string name, string val, DateTime expiresUtc)
        {
            string header = string.Format("{0}={1}; Path=/; Expires={2}",
                name, val, expiresUtc.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
            ctx.Response.Headers.Add("Set-Cookie", header);
        }

        private static void Redirect(HttpListenerContext ctx, string location)
        {
            ctx.Response.StatusCode = 302;
            ctx.Response.RedirectLocation = location;
            ctx.Response.Close();
        }

        private static void WriteHtml(HttpListenerContext ctx, int status, string html)
        {
            byte[] buf = Encoding.UTF8.GetBytes(html);
            ctx.Response.StatusCode = status;
            ctx.Response.ContentType = "text/html; charset=utf-8";
            ctx.Response.ContentLength64 = buf.Length;
            ctx.Response.OutputStream.Write(buf, 0, buf.Length);
            ctx.Response.Close();
        }

        private static void WriteText(HttpListenerContext ctx, int status, string text)
        {
            byte[] buf = Encoding.UTF8.GetBytes(text);
            ctx.Response.StatusCode = status;
            ctx.Response.ContentType = "text/plain; charset=utf-8";
            ctx.Response.ContentLength64 = buf.Length;
            ctx.Response.OutputStream.Write(buf, 0, buf.Length);
            ctx.Response.Close();
        }

        private static Dictionary<string, string> ParseForm(string body)
        {
            var dict = new Dictionary<string, string>(StringComparer.Ordinal);
            if (string.IsNullOrEmpty(body)) return dict;
            foreach (var part in body.Split('&'))
            {
                int eq = part.IndexOf('=');
                if (eq <= 0) continue;
                string k = Uri.UnescapeDataString(part.Substring(0, eq).Replace('+', ' '));
                string v = Uri.UnescapeDataString(part.Substring(eq + 1).Replace('+', ' '));
                dict[k] = v;
            }
            return dict;
        }

        private static string Get(Dictionary<string, string> d, string k)
        {
            string v;
            return d.TryGetValue(k, out v) ? v : "";
        }

        public void Dispose()
        {
            _running = false;
            try { _listener.Stop(); } catch { }
            try { _listener.Close(); } catch { }
        }
    }
}
