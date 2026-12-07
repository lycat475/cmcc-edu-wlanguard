using System;

namespace CmccEdu
{
    internal static class LoginRunner
    {
        private static readonly object SessionLock = new object();
        private static string _lastLogonParamStr;

        public static string LastLogonParamStr
        {
            get { lock (SessionLock) { return _lastLogonParamStr; } }
            set { lock (SessionLock) { _lastLogonParamStr = value; } }
        }

        public static LoginResult AutoLogin(LoginSettings s, INetworkProbe network = null)
        {
            var probe = network ?? Network.Default;
            if (probe.IsOnline())
                return LoginResult.Success("已联网", LoginOutcome.AlreadyOnline);

            using (var portal = new Portal(s.EffectivePortal, s.Ssid, s.EffectiveAcName, probe))
            {
                bool hasCookie = !string.IsNullOrWhiteSpace(s.AutoCookies);
                if (hasCookie)
                {
                    var rc = portal.CookieLogin(s);
                    PersistDiscovery(rc);
                    if (rc.Ok)
                    {
                        rc.Mode = s.LoginMode;
                        RecordLogonToken(rc);
                        return rc;
                    }

                    if (rc.Outcome == LoginOutcome.NoIp) return rc;

                    bool credentialGone = rc.Outcome == LoginOutcome.NotRecognized || rc.Outcome == LoginOutcome.Rejected;
                    if (!credentialGone)
                    {
                        return LoginResult.Fail(LoginOutcome.Retry, "暂时无法认证: " + rc.Message);
                    }

                    if (s.LoginMode == "dynamic")
                        return LoginResult.Fail(LoginOutcome.NeedManual, "免密凭据未通过（" + rc.Message + "），请点击「发送验证码并登录」");
                }

                if (s.LoginMode == "dynamic")
                    return LoginResult.Fail(LoginOutcome.NeedManual, "动态密码模式需要手动发送验证码登录");

                var pr = portal.Login(s, "password", null);
                pr.Mode = "static";
                FinalizeLoginResult(pr);
                return pr;
            }
        }

        public static LoginResult ManualLogin(LoginSettings s, string mode, ILoginPrompter prompter, INetworkProbe network = null)
        {
            var probe = network ?? Network.Default;
            if (mode == "auto") return AutoLogin(s, probe);

            using (var portal = new Portal(s.EffectivePortal, s.Ssid, s.EffectiveAcName, probe))
            {
                if (mode == "cookie")
                {
                    if (string.IsNullOrWhiteSpace(s.AutoCookies))
                        return LoginResult.Fail(LoginOutcome.NoCookie, "未保存免密 Cookie，请先完成一次完整登录");

                    var rc = portal.CookieLogin(s);
                    PersistDiscovery(rc);
                    if (rc.Ok)
                    {
                        rc.Mode = s.LoginMode;
                        RecordLogonToken(rc);
                        return rc;
                    }

                    bool credentialGone = rc.Outcome == LoginOutcome.NotRecognized || rc.Outcome == LoginOutcome.Rejected;
                    if (credentialGone)
                        return LoginResult.Fail(LoginOutcome.NeedManual, "Cookie 登录失败: " + rc.Message);
                    return LoginResult.Fail(rc.Outcome == LoginOutcome.NoIp ? LoginOutcome.NoIp : LoginOutcome.Retry, rc.Message);
                }

                if (mode == "sms")
                {
                    var settings = s.Clone();
                    settings.LoginMode = "dynamic";
                    var sms = portal.Login(settings, "sms", prompter);
                    if (sms.Ok) sms.Mode = "dynamic";
                    FinalizeLoginResult(sms);
                    return sms;
                }

                if (mode == "password")
                {
                    if (string.IsNullOrWhiteSpace(s.Password))
                        return LoginResult.Fail(LoginOutcome.NoPassword, "尚未配置静态密码");
                    var settings = s.Clone();
                    settings.LoginMode = "static";
                    var pw = portal.Login(settings, "password", prompter);
                    if (pw.Ok) pw.Mode = "static";
                    FinalizeLoginResult(pw);
                    return pw;
                }

                var fallback = portal.Login(s, "cookie", prompter);
                FinalizeLoginResult(fallback);
                return fallback;
            }
        }

        /// <summary>
        /// 强制重新走完整认证（按当前配置的 static/dynamic 模式），用于刷新 AUTOAUTH_* Cookie。
        /// 若当前已在线，直接请求 Portal 登录页；若 Portal 拒绝重复登录则先下线再登录。
        /// </summary>
        public static LoginResult RefreshCookies(LoginSettings s, ILoginPrompter prompter, INetworkProbe network = null)
        {
            var probe = network ?? Network.Default;
            string mode = s.LoginMode == "static" ? "password" : "sms";

            if (mode == "password" && string.IsNullOrWhiteSpace(s.Password))
                return LoginResult.Fail(LoginOutcome.NoPassword, "静态密码模式尚未填写密码");

            using (var portal = new Portal(s.EffectivePortal, s.Ssid, s.EffectiveAcName, probe))
            {
                var r = portal.Login(s, mode, prompter, true);
                if (r.Ok)
                {
                    r.Mode = s.LoginMode;
                    FinalizeLoginResult(r);
                    return r;
                }

                // 部分 AC 在已在线时直接访问 index.jsp 不返回登录表单，退回先下线再认证
                if (probe.IsOnline(3) && (r.Outcome == LoginOutcome.Retry || r.Outcome == LoginOutcome.NoPortal))
                {
                    var lo = Logout(s, 1000, 8000, probe);
                    if (lo.Ok)
                    {
                        using (var p2 = new Portal(s.EffectivePortal, s.Ssid, s.EffectiveAcName, probe))
                        {
                            var r2 = p2.Login(s, mode, prompter, false);
                            if (r2.Ok) r2.Mode = s.LoginMode;
                            FinalizeLoginResult(r2);
                            return r2;
                        }
                    }
                }

                PersistDiscovery(r);
                return r;
            }
        }

        public static LoginResult Logout(LoginSettings s, int verifyDelayMs = 2000, int timeoutMs = 15000, INetworkProbe network = null)
        {
            var probe = network ?? Network.Default;
            using (var portal = new Portal(s.EffectivePortal, s.Ssid, s.EffectiveAcName, probe))
            {
                var r = portal.Logout(s, LastLogonParamStr, verifyDelayMs, timeoutMs);
                if (r.Ok) LastLogonParamStr = null;
                return r;
            }
        }

        private static void FinalizeLoginResult(LoginResult r)
        {
            if (r == null) return;
            PersistDiscovery(r);
            if (!r.Ok) return;
            RecordLogonToken(r);
            SaveRefreshedCookies(r);
        }

        private static void RecordLogonToken(LoginResult r)
        {
            if (!string.IsNullOrEmpty(r.LogonParamStr))
                LastLogonParamStr = r.LogonParamStr;
        }

        private static void PersistDiscovery(LoginResult r)
        {
            if (r == null) return;
            if (!string.IsNullOrEmpty(r.DiscoveredPortal) || !string.IsNullOrEmpty(r.DiscoveredAcName))
                Config.SaveDiscoveredEndpoint(r.DiscoveredPortal, r.DiscoveredAcName);
        }

        private static void SaveRefreshedCookies(LoginResult r)
        {
            if (r == null || !r.Ok || string.IsNullOrWhiteSpace(r.AutoCookies)) return;

            try
            {
                var cfg = Config.Load();
                string oldPlain = cfg.GetSecret("autoCookiesEnc", "autoCookies");
                if (!string.IsNullOrEmpty(oldPlain) && oldPlain == r.AutoCookies)
                {
                    if (r.AutoCookiesExpire.HasValue && string.IsNullOrEmpty(cfg.GetString("autoCookiesExpire")))
                    {
                        cfg.SetString("autoCookiesExpire", r.AutoCookiesExpire.Value.ToString("yyyy-MM-dd HH:mm:ss"));
                        cfg.Save();
                    }
                    return;
                }

                cfg.SetSecret("autoCookies", "autoCookiesEnc", r.AutoCookies);
                if (r.AutoCookiesExpire.HasValue)
                    cfg.SetString("autoCookiesExpire", r.AutoCookiesExpire.Value.ToString("yyyy-MM-dd HH:mm:ss"));
                cfg.Save();

                string when = r.AutoCookiesExpire.HasValue
                    ? "（服务端到期日 " + r.AutoCookiesExpire.Value.ToString("yyyy-MM-dd") + "）"
                    : "";
                AppLog.Write("已更新免密 Cookie" + when, "COOKIE");
            }
            catch (Exception ex)
            {
                AppLog.Write("保存免密 Cookie 失败: " + ex.Message, "ERR");
            }
        }
    }
}
