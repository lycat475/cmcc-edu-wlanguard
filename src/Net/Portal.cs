using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace CmccEdu
{
    internal interface ILoginPrompter
    {
        string AskCode(string hint, bool isSms);
        string AskCaptcha(byte[] imageBytes);
    }

    internal enum LoginOutcome
    {
        Ok,
        AlreadyOnline,
        Retry,
        NoIp,
        NoCookie,
        NoPassword,
        NoPortal,
        NotRecognized,
        Rejected,
        Offline,
        NeedManual,
        Cancelled,
        Error
    }

    internal sealed class LoginResult
    {
        public bool Ok;
        public LoginOutcome Outcome;
        public string Message;
        public string Mode;
        public string AutoCookies;
        public DateTime? AutoCookiesExpire;
        public string DiscoveredPortal;
        public string DiscoveredAcName;
        public string LogonParamStr;

        public static LoginResult Fail(LoginOutcome outcome, string message)
        {
            return new LoginResult { Ok = false, Outcome = outcome, Message = message };
        }

        public static LoginResult Success(string message, LoginOutcome outcome = LoginOutcome.Ok)
        {
            return new LoginResult { Ok = true, Outcome = outcome, Message = message };
        }
    }

    internal sealed class Portal : IDisposable
    {
        private const string UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) CmccEduGuard/3.0";

        private readonly CookieContainer _cookies = new CookieContainer();
        private readonly INetworkProbe _network;
        private readonly string _ssid;
        private string _portalBase;
        private string _acName;
        private bool _discoveredNewEndpoint;

        public Portal(string portalBase, string ssid, string acName, INetworkProbe network = null)
        {
            _portalBase = (portalBase ?? "").TrimEnd('/');
            _ssid = ssid;
            _acName = acName;
            _network = network ?? Network.Default;
        }

        public string PortalBase { get { return _portalBase; } }
        public string AcName { get { return _acName; } }
        public CookieContainer Cookies { get { return _cookies; } }

        private void TryRecordEndpoint(string url)
        {
            if (string.IsNullOrEmpty(url)) return;

            if (string.IsNullOrEmpty(_portalBase))
            {
                string detected = PortalParser.ExtractPortalBase(url);
                if (!string.IsNullOrEmpty(detected))
                {
                    _portalBase = detected;
                    _discoveredNewEndpoint = true;
                    AppLog.Write("识别 Portal 地址: " + _portalBase, "NET");
                }
            }

            if (string.IsNullOrEmpty(_acName))
            {
                string ac = PortalParser.ExtractQueryParam(url, "wlanacname");
                if (!string.IsNullOrEmpty(ac))
                {
                    _acName = ac;
                    _discoveredNewEndpoint = true;
                    AppLog.Write("识别 AC 名称: " + _acName, "NET");
                }
            }
        }

        private void AttachDiscovery(LoginResult r)
        {
            if (r == null) return;
            if (_discoveredNewEndpoint || !string.IsNullOrEmpty(_portalBase))
            {
                r.DiscoveredPortal = _portalBase;
                r.DiscoveredAcName = _acName;
            }
        }

        // ---------------- HTTP ----------------

        private HttpWebRequest NewRequest(string url, string method, int timeoutMs)
        {
            var req = SystemNetworkProbe.CreateDirectRequest(url, timeoutMs);
            req.Method = method;
            req.CookieContainer = _cookies;
            req.UserAgent = UserAgent;
            req.AllowAutoRedirect = true;
            req.MaximumAutomaticRedirections = 10;
            req.KeepAlive = true;
            return req;
        }

        private string GetText(string url, out string finalUrl, int timeoutMs = 15000)
        {
            finalUrl = url;
            try
            {
                var req = NewRequest(url, "GET", timeoutMs);
                using (var resp = (HttpWebResponse)req.GetResponse())
                {
                    finalUrl = resp.ResponseUri != null ? resp.ResponseUri.AbsoluteUri : url;
                    var stream = resp.GetResponseStream();
                    if (stream == null) return "";
                    using (var reader = new StreamReader(stream, DetectEncoding(resp)))
                        return reader.ReadToEnd();
                }
            }
            catch (WebException ex)
            {
                AppLog.Write("GET 失败 " + SafeUrlForLog(url) + ": " + ex.Message, "ERR");
                return null;
            }
        }

        private string PostForm(string url, Dictionary<string, string> form, out string finalUrl, int timeoutMs = 15000)
        {
            finalUrl = url;
            var sb = new StringBuilder();
            foreach (var kv in form)
            {
                if (sb.Length > 0) sb.Append('&');
                sb.Append(Uri.EscapeDataString(kv.Key)).Append('=').Append(Uri.EscapeDataString(kv.Value ?? ""));
            }
            byte[] data = Encoding.UTF8.GetBytes(sb.ToString());

            try
            {
                var req = NewRequest(url, "POST", timeoutMs);
                req.ContentType = "application/x-www-form-urlencoded";
                req.ContentLength = data.Length;
                using (var s = req.GetRequestStream()) s.Write(data, 0, data.Length);

                using (var resp = (HttpWebResponse)req.GetResponse())
                {
                    finalUrl = resp.ResponseUri != null ? resp.ResponseUri.AbsoluteUri : url;
                    var stream = resp.GetResponseStream();
                    if (stream == null) return "";
                    using (var reader = new StreamReader(stream, DetectEncoding(resp)))
                        return reader.ReadToEnd();
                }
            }
            catch (WebException ex)
            {
                var http = ex.Response as HttpWebResponse;
                if (http != null)
                {
                    AppLog.Write("POST 被拒 HTTP " + (int)http.StatusCode, "ERR");
                    return null;
                }
                AppLog.Write("POST 失败: " + ex.Message, "ERR");
                return null;
            }
        }

        private byte[] GetBytes(string url, int timeoutMs = 15000)
        {
            try
            {
                var req = NewRequest(url, "GET", timeoutMs);
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var ms = new MemoryStream())
                {
                    var stream = resp.GetResponseStream();
                    if (stream == null) return null;
                    stream.CopyTo(ms);
                    byte[] bytes = ms.ToArray();
                    return bytes.Length > 100 ? bytes : null;
                }
            }
            catch (WebException ex)
            {
                AppLog.Write("获取图片失败: " + ex.Message, "ERR");
                return null;
            }
        }

        private static Encoding DetectEncoding(HttpWebResponse resp)
        {
            try
            {
                if (!string.IsNullOrEmpty(resp.CharacterSet))
                    return Encoding.GetEncoding(resp.CharacterSet);
            }
            catch { }

            try { return Encoding.GetEncoding("gb2312"); }
            catch { return Encoding.UTF8; }
        }

        private static string SafeUrlForLog(string url)
        {
            if (string.IsNullOrEmpty(url)) return "";
            return Regex.Replace(url, "(paramStr=)[^&]+", "$1<masked>", RegexOptions.IgnoreCase);
        }

        private static string Nonce()
        {
            return (DateTime.UtcNow.Ticks & 0x7FFFFFFF).ToString();
        }

        // ---------------- Cookie 免密 ----------------

        private sealed class CookieSession
        {
            public bool Ok;
            public LoginOutcome Outcome;
            public string Message;
            public string Base;
            public string Landing;
            public string FrameRel;
        }

        private CookieSession OpenCookieSession(LoginSettings s, int timeoutMs)
        {
            var result = new CookieSession();
            var pairs = PortalParser.ParseCookieHeader(s.AutoCookies);
            if (pairs.Count == 0)
            {
                result.Outcome = LoginOutcome.NoCookie;
                result.Message = "未保存免密 Cookie";
                return result;
            }

            if (string.IsNullOrEmpty(_portalBase) || string.IsNullOrEmpty(_acName))
            {
                string trig = string.IsNullOrWhiteSpace(s.TriggerUrl) ? "http://www.baidu.com/" : s.TriggerUrl;
                string trigFinal;
                GetText(trig, out trigFinal, timeoutMs);
                TryRecordEndpoint(trigFinal);

                if (string.IsNullOrEmpty(_portalBase))
                {
                    result.Outcome = LoginOutcome.NoPortal;
                    result.Message = "未识别到 Portal 地址，请在高级设置中填写 Portal";
                    return result;
                }
            }

            string baseUrl = _portalBase;
            var uri = new Uri(baseUrl);
            foreach (var kv in pairs)
            {
                try
                {
                    _cookies.Add(uri, new Cookie(kv.Key, kv.Value, "/", uri.Host) { HttpOnly = false });
                }
                catch (Exception ex)
                {
                    AppLog.Write("忽略无效 Cookie " + kv.Key + ": " + ex.Message, "COOKIE");
                }
            }

            string ip = _network.GetClientIp(_ssid);
            if (string.IsNullOrEmpty(ip))
            {
                result.Outcome = LoginOutcome.NoIp;
                result.Message = "未获取到本机 IPv4 地址";
                return result;
            }

            string landing = BuildLandingUrl(baseUrl, ip, _acName, _ssid);
            string finalUrl;
            string html = GetText(landing, out finalUrl, timeoutMs);
            if (html == null)
            {
                result.Outcome = LoginOutcome.Retry;
                result.Message = "访问认证页失败";
                return result;
            }

            try
            {
                var fu = new Uri(finalUrl);
                string auth = fu.GetLeftPart(UriPartial.Authority);
                if (auth.Length > 0) baseUrl = auth;
            }
            catch { }

            string frameRel = PortalParser.FindMainFrameUrl(html);
            if (string.IsNullOrEmpty(frameRel))
            {
                result.Outcome = LoginOutcome.Retry;
                result.Message = "认证页未包含主框架";
                return result;
            }

            result.Ok = true;
            result.Outcome = LoginOutcome.Ok;
            result.Base = baseUrl;
            result.Landing = landing;
            result.FrameRel = frameRel;
            return result;
        }

        public LoginResult CookieLogin(LoginSettings s, int timeoutMs = 15000, int verifyAttempts = 8, int verifyIntervalMs = 800)
        {
            var sess = OpenCookieSession(s, timeoutMs);
            if (!sess.Ok)
            {
                var fail = LoginResult.Fail(sess.Outcome, sess.Message);
                AttachDiscovery(fail);
                return fail;
            }

            // 服务端识别免密 Cookie 时主框架为 /authServlet，返回 index.jsp 说明凭据已失效
            if (sess.FrameRel.IndexOf("index.jsp", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                var fail = LoginResult.Fail(LoginOutcome.NotRecognized, "免密 Cookie 未被服务端认可");
                AttachDiscovery(fail);
                return fail;
            }

            string frameUrl = PortalParser.JoinUrl(sess.Landing, sess.FrameRel);
            string finalUrl;
            string html = GetText(frameUrl, out finalUrl, timeoutMs);
            if (html == null)
            {
                var fail = LoginResult.Fail(LoginOutcome.Retry, "自动登录请求失败");
                AttachDiscovery(fail);
                return fail;
            }

            if (finalUrl.IndexOf("login_fail", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                string reason = PortalParser.ExtractFailReason(html, finalUrl);
                var outcome = PortalParser.IsTransientFailReason(reason) ? LoginOutcome.Retry : LoginOutcome.Rejected;
                var fail = LoginResult.Fail(outcome, "自动登录被拒: " + reason);
                AttachDiscovery(fail);
                return fail;
            }

            string logonPs = ExtractLogonParamStr(finalUrl, html);
            if (WaitUntilOnline(verifyAttempts, verifyIntervalMs))
            {
                var ok = LoginResult.Success("Cookie 免密登录成功");
                ok.LogonParamStr = logonPs;
                AttachDiscovery(ok);
                return ok;
            }

            var off = LoginResult.Fail(LoginOutcome.Offline, "自动登录后仍无法访问外网");
            AttachDiscovery(off);
            return off;
        }

        // ---------------- 完整登录 ----------------

        public LoginResult Login(
            LoginSettings s,
            string mode,
            ILoginPrompter prompter,
            bool forceRefresh = false,
            int timeoutMs = 15000,
            int verifyAttempts = 8,
            int verifyIntervalMs = 800)
        {
            if (mode == "cookie" && !forceRefresh && !string.IsNullOrWhiteSpace(s.AutoCookies))
            {
                var rc = CookieLogin(s, timeoutMs, verifyAttempts, verifyIntervalMs);
                if (rc.Ok) return rc;
                if (rc.Outcome != LoginOutcome.NotRecognized && rc.Outcome != LoginOutcome.Rejected)
                    return LoginResult.Fail(rc.Outcome == LoginOutcome.NoIp ? LoginOutcome.NoIp : LoginOutcome.Retry, rc.Message);
                AppLog.Write("免密 Cookie 已失效，转入账号认证", "COOKIE");
            }

            string frameFinalUrl;
            string paramStr;
            LoginResult prepFail = PrepareLoginPage(s, forceRefresh, timeoutMs, out frameFinalUrl, out paramStr);
            if (prepFail != null)
            {
                AttachDiscovery(prepFail);
                return prepFail;
            }

            var body = new Dictionary<string, string>
            {
                { "paramStr", paramStr },
                { "UserType", "1" },
                { "province", "" },
                { "pwdType", "1" },
                { "UserName", s.Username ?? "" },
                { "PassWord", s.Password ?? "" },
                { "autoload", string.Equals(s.Autoload, "test", StringComparison.OrdinalIgnoreCase) ? "test" : "checked" }
            };

            if (s.LoginMode == "dynamic")
            {
                if (prompter == null)
                {
                    AppLog.Write("动态密码模式需手动触发，自动流程不发送短信", "SMS");
                    var need = LoginResult.Fail(LoginOutcome.NeedManual, "动态密码模式需要手动输入短信验证码");
                    AttachDiscovery(need);
                    return need;
                }
            }

            if (CaptchaNeeded(s.Username, timeoutMs))
            {
                LoginResult capErr = ResolveCaptcha(prompter, body, timeoutMs);
                if (capErr != null)
                {
                    AttachDiscovery(capErr);
                    return capErr;
                }
            }

            if (s.LoginMode == "dynamic")
            {
                string smsReply = RequestSmsCode(s.Username, timeoutMs);
                Status.Write(GuardState.Captcha, "等待输入短信验证码", "captcha", s.Interval);
                string hint = string.IsNullOrEmpty(smsReply) ? "请输入手机收到的短信验证码" : smsReply;
                string code = prompter.AskCode(hint, true);
                if (string.IsNullOrWhiteSpace(code))
                {
                    var cancelled = LoginResult.Fail(LoginOutcome.Cancelled, "已取消输入短信验证码");
                    AttachDiscovery(cancelled);
                    return cancelled;
                }

                body["pwdType"] = "2";
                body["PassWord"] = code.Trim();
            }

            string respFinal;
            string respHtml = PostForm(_portalBase + "/authServlet", body, out respFinal, timeoutMs);
            if (respHtml == null)
            {
                var err = LoginResult.Fail(LoginOutcome.Retry, "提交认证请求失败");
                AttachDiscovery(err);
                return err;
            }

            DumpAuthExchange(respFinal, s.DumpCookies);

            if ((respFinal ?? "").IndexOf("login_fail", StringComparison.OrdinalIgnoreCase) < 0)
            {
                if (forceRefresh || WaitUntilOnline(verifyAttempts, verifyIntervalMs))
                {
                    var done = LoginResult.Success(forceRefresh ? "认证成功，已刷新 Cookie" : "认证成功，外网已放行");
                    DateTime? exp;
                    done.AutoCookies = CollectAutoAuthCookies(out exp);
                    done.AutoCookiesExpire = exp;
                    done.LogonParamStr = ExtractLogonParamStr(respFinal, respHtml);
                    AttachDiscovery(done);
                    return done;
                }
            }

            string reason = PortalParser.ExtractFailReason(respHtml, respFinal);
            var rejected = LoginResult.Fail(LoginOutcome.Rejected, "认证失败: " + reason);
            AttachDiscovery(rejected);
            return rejected;
        }

        private LoginResult PrepareLoginPage(LoginSettings s, bool forceRefresh, int timeoutMs, out string frameFinalUrl, out string paramStr)
        {
            frameFinalUrl = null;
            paramStr = null;

            string finalUrl = null;
            string frameRel = null;

            if (!forceRefresh)
            {
                string trigger = string.IsNullOrWhiteSpace(s.TriggerUrl) ? "http://www.baidu.com/" : s.TriggerUrl;
                string html = GetText(trigger, out finalUrl, timeoutMs) ?? "";
                TryRecordEndpoint(finalUrl);
                frameRel = PortalParser.FindFrameUrl(html);

                if (string.IsNullOrEmpty(frameRel) && html.Length > 0)
                {
                    string jump = PortalParser.FindJsRedirectUrl(html);
                    if (!string.IsNullOrEmpty(jump))
                    {
                        html = GetText(jump, out finalUrl, timeoutMs) ?? "";
                        TryRecordEndpoint(finalUrl);
                        frameRel = PortalParser.FindFrameUrl(html);
                    }
                }
            }

            if (string.IsNullOrEmpty(frameRel))
            {
                if (!forceRefresh && _network.IsOnline(4))
                    return LoginResult.Success("已联网，无需认证", LoginOutcome.AlreadyOnline);

                TryRecordEndpoint(finalUrl);
                if (string.IsNullOrEmpty(_portalBase))
                    return LoginResult.Fail(LoginOutcome.NoPortal, "未识别到 Portal 地址，请在高级设置中填写 Portal");

                string ip = _network.GetClientIp(_ssid);
                if (string.IsNullOrEmpty(ip))
                    return LoginResult.Fail(LoginOutcome.NoIp, "未获取到本机 IPv4 地址");

                string urlIp = PortalParser.ExtractQueryParam(finalUrl, "wlanuserip");
                if (!string.IsNullOrEmpty(urlIp)) ip = urlIp;
                string acName = PortalParser.ExtractQueryParam(finalUrl, "wlanacname") ?? _acName;

                string direct = BuildLandingUrl(_portalBase, ip, acName, _ssid);
                string html = GetText(direct, out finalUrl, timeoutMs) ?? "";
                frameRel = PortalParser.FindFrameUrl(html);
                if (string.IsNullOrEmpty(frameRel))
                    return LoginResult.Fail(LoginOutcome.Retry, "未找到认证登录页（落点: " + SafeUrlForLog(finalUrl) + "）");
            }

            // 如果直接命中跳转页导致 _portalBase 仍为空，从落点补齐
            if (string.IsNullOrEmpty(_portalBase) && !string.IsNullOrEmpty(finalUrl))
            {
                try
                {
                    var u = new Uri(finalUrl);
                    _portalBase = (u.Scheme + "://" + u.Authority).TrimEnd('/');
                }
                catch { }
            }

            string indexUrl = PortalParser.JoinUrl(finalUrl, frameRel);
            string frameHtml = GetText(indexUrl, out frameFinalUrl, timeoutMs) ?? "";
            paramStr = PortalParser.FindParamStr(frameHtml);
            if (string.IsNullOrEmpty(paramStr))
                paramStr = PortalParser.ExtractQueryParam(frameRel, "paramStr");

            if (string.IsNullOrEmpty(paramStr))
                return LoginResult.Fail(LoginOutcome.Retry, "无法提取动态 paramStr");

            return null;
        }

        private LoginResult ResolveCaptcha(ILoginPrompter prompter, Dictionary<string, string> body, int timeoutMs)
        {
            if (prompter == null)
                return LoginResult.Fail(LoginOutcome.NeedManual, "Portal 要求图形验证码，需手动认证");

            for (int round = 1; round <= 5; round++)
            {
                byte[] img = GetBytes(_portalBase + "/createVerifycode?" + Nonce(), timeoutMs);
                if (img == null)
                    return LoginResult.Fail(LoginOutcome.Retry, "获取图形验证码失败");

                string code = prompter.AskCaptcha(img);
                if (string.IsNullOrWhiteSpace(code))
                    return LoginResult.Fail(LoginOutcome.Cancelled, "已取消输入图形验证码");

                code = code.Trim();
                if (CheckCaptchaCode(code, timeoutMs))
                {
                    body["verifycode"] = code;
                    AppLog.Write("图形验证码校验通过", "CAPTCHA");
                    return null;
                }
                AppLog.Write("图形验证码错误，重试 (" + round + "/5)", "CAPTCHA");
            }
            return LoginResult.Fail(LoginOutcome.Rejected, "图形验证码连续错误");
        }

        // ---------------- 验证码 / 短信 ----------------

        private bool CaptchaNeeded(string username, int timeoutMs)
        {
            string finalUrl;
            string url = string.Format("{0}/queryServlet?operate=authfailcount&username={1}&t={2}",
                _portalBase, Uri.EscapeDataString(username ?? ""), Nonce());
            string text = GetText(url, out finalUrl, timeoutMs);
            return text != null && text.Trim().Equals("false", StringComparison.OrdinalIgnoreCase);
        }

        private bool CheckCaptchaCode(string code, int timeoutMs)
        {
            string finalUrl;
            string url = string.Format("{0}/queryServlet?operate=checkverifycode&verifycode={1}&defaultIndex=1&t={2}",
                _portalBase, Uri.EscapeDataString(code ?? ""), Nonce());
            string text = GetText(url, out finalUrl, timeoutMs);
            return text != null && text.Trim().Equals("true", StringComparison.OrdinalIgnoreCase);
        }

        private string RequestSmsCode(string username, int timeoutMs)
        {
            string finalUrl;
            string url = string.Format("{0}/getPassword.jsp?command=getpassword&phonenumber={1}&t={2}",
                _portalBase, Uri.EscapeDataString(username ?? ""), Nonce());
            string reply = GetText(url, out finalUrl, timeoutMs);
            string text = PortalParser.HtmlToText(reply);
            AppLog.Write("短信验证码请求返回: " + text, "SMS");
            return text;
        }

        // ---------------- 下线 ----------------

        public LoginResult Logout(LoginSettings s, string knownParamStr = null, int verifyDelayMs = 2000, int timeoutMs = 15000)
        {
            // 优先使用已缓存的 logon paramStr 直接下线，省去 2 次往返（关机场景尤为关键）
            if (!string.IsNullOrEmpty(knownParamStr) && !string.IsNullOrEmpty(_portalBase))
            {
                string fastFinal;
                string fastUrl = _portalBase + "/logoutServlet?paramStr=" + Uri.EscapeDataString(knownParamStr);
                string fastResp = GetText(fastUrl, out fastFinal, timeoutMs);
                if (fastResp != null && (fastFinal ?? "").IndexOf("default/logout.jsp", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    if (verifyDelayMs > 0) Thread.Sleep(verifyDelayMs);
                    if (!_network.IsOnline(Math.Max(1, Math.Min(4, timeoutMs / 1000))))
                        return LoginResult.Success("已下线，外网已断开");
                }
            }

            var sess = OpenCookieSession(s, timeoutMs);
            if (!sess.Ok)
            {
                if (sess.Outcome == LoginOutcome.NoCookie)
                    return LoginResult.Fail(LoginOutcome.NoCookie, "未保存免密 Cookie 且无会话令牌，无法下线");
                return LoginResult.Fail(sess.Outcome, sess.Message);
            }

            string frameUrl = PortalParser.JoinUrl(sess.Landing, sess.FrameRel);
            string finalUrl;
            string html = GetText(frameUrl, out finalUrl, timeoutMs);
            if (html == null) return LoginResult.Fail(LoginOutcome.Retry, "获取下线令牌失败");

            string ps = ExtractLogonParamStr(finalUrl, html);
            if (string.IsNullOrEmpty(ps))
                return LoginResult.Fail(LoginOutcome.Retry, "未获取到下线 paramStr（可能已处于离线状态）");

            string logoutFinal;
            string logoutUrl = sess.Base + "/logoutServlet?paramStr=" + Uri.EscapeDataString(ps);
            string text = GetText(logoutUrl, out logoutFinal, timeoutMs);
            if (text == null) return LoginResult.Fail(LoginOutcome.Retry, "下线请求失败");

            if (verifyDelayMs > 0) Thread.Sleep(verifyDelayMs);
            if (!_network.IsOnline(Math.Max(1, Math.Min(4, timeoutMs / 1000))))
                return LoginResult.Success("已下线，外网已断开");

            string snippet = PortalParser.HtmlToText(text);
            if (snippet.Length > 80) snippet = snippet.Substring(0, 80);
            return LoginResult.Fail(LoginOutcome.Error, "下线请求已发送，但外网仍连通（" + snippet + "）");
        }

        // ---------------- 辅助 ----------------

        private bool WaitUntilOnline(int attempts, int delayMs)
        {
            int tries = Math.Max(1, attempts);
            for (int i = 0; i < tries; i++)
            {
                if (_network.IsOnline(4)) return true;
                if (i + 1 < tries && delayMs > 0) Thread.Sleep(delayMs);
            }
            return false;
        }

        private static string BuildLandingUrl(string portalBase, string ip, string acName, string ssid)
        {
            return string.Format("{0}/?wlanuserip={1}&wlanacname={2}&ssid={3}",
                portalBase.TrimEnd('/'),
                Uri.EscapeDataString(ip ?? ""),
                Uri.EscapeDataString(acName ?? ""),
                Uri.EscapeDataString(ssid ?? ""));
        }

        private static string ExtractLogonParamStr(string finalUrl, string html)
        {
            string ps = PortalParser.ExtractQueryParam(finalUrl, "paramStr");
            if (!string.IsNullOrEmpty(ps)) return ps;
            return PortalParser.FindParamStr(html);
        }

        private void DumpAuthExchange(string finalUrl, bool dumpFull)
        {
            if (string.IsNullOrEmpty(AppEnv.AuthHeadersLogPath) || string.IsNullOrEmpty(_portalBase)) return;
            try
            {
                string safeUrl = dumpFull ? (finalUrl ?? "") : SafeUrlForLog(finalUrl);
                var sb = new StringBuilder();
                sb.AppendLine("===== " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + safeUrl);

                var uri = new Uri(_portalBase);
                foreach (Cookie ck in _cookies.GetCookies(uri))
                {
                    string exp = ck.Expires == DateTime.MinValue ? "session" : ck.Expires.ToString("yyyy-MM-dd HH:mm:ss");
                    string show = dumpFull
                        ? ck.Value
                        : (ck.Value.Length > 4 ? ck.Value.Substring(0, 4) + "...(" + ck.Value.Length + ")" : "(" + ck.Value.Length + ")");
                    sb.AppendLine("Cookie " + ck.Name + "=" + show + " [path=" + ck.Path + " expires=" + exp + "]");
                }

                File.AppendAllText(AppEnv.AuthHeadersLogPath, sb.ToString(), new UTF8Encoding(false));
                var fi = new FileInfo(AppEnv.AuthHeadersLogPath);
                if (fi.Length > 64 * 1024)
                {
                    var lines = File.ReadAllLines(AppEnv.AuthHeadersLogPath, Encoding.UTF8);
                    int keep = Math.Min(lines.Length, 300);
                    var tail = new string[keep];
                    Array.Copy(lines, lines.Length - keep, tail, 0, keep);
                    File.WriteAllText(AppEnv.AuthHeadersLogPath, string.Join("\r\n", tail) + "\r\n", new UTF8Encoding(false));
                }
            }
            catch (Exception ex)
            {
                AppLog.WriteErrorLog("写认证交换日志失败: " + ex.Message);
            }
        }

        private string CollectAutoAuthCookies(out DateTime? expire)
        {
            expire = null;
            if (string.IsNullOrEmpty(_portalBase)) return null;
            try
            {
                var parts = new List<string>();
                DateTime? maxExp = null;
                var uri = new Uri(_portalBase);
                foreach (Cookie ck in _cookies.GetCookies(uri))
                {
                    if (!ck.Name.StartsWith("AUTOAUTH_", StringComparison.Ordinal)) continue;
                    if (string.IsNullOrEmpty(ck.Value)) continue;
                    parts.Add(ck.Name + "=" + ck.Value);
                    if (ck.Expires != DateTime.MinValue && (!maxExp.HasValue || ck.Expires > maxExp.Value))
                        maxExp = ck.Expires;
                }
                expire = maxExp;
                return parts.Count > 0 ? string.Join("; ", parts) : null;
            }
            catch (Exception ex)
            {
                AppLog.Write("提取 AUTOAUTH Cookie 失败: " + ex.Message, "ERR");
                return null;
            }
        }

        public void Dispose()
        {
        }
    }
}
