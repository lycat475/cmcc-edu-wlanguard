using System;
using System.IO;
using System.Text;

namespace CmccEdu.Tests
{
    internal static class Assert
    {
        public static void True(bool cond, string msg)
        {
            if (!cond) throw new Exception("Assert.True failed: " + msg);
        }

        public static void False(bool cond, string msg)
        {
            if (cond) throw new Exception("Assert.False failed: " + msg);
        }

        public static void Equal<T>(T expected, T actual, string msg)
        {
            if (!object.Equals(expected, actual))
                throw new Exception(string.Format("Assert.Equal failed ({0}): expected <{1}>, actual <{2}>", msg, expected, actual));
        }

        public static void Contains(string needle, string haystack, string msg)
        {
            if (string.IsNullOrEmpty(haystack) || haystack.IndexOf(needle, StringComparison.Ordinal) < 0)
                throw new Exception(string.Format("Assert.Contains failed ({0}): <{1}> not found in <{2}>", msg, needle, haystack));
        }
    }

    internal static class TestRunner
    {
        private static int _passed;
        private static int _failed;

        private static int Main()
        {
            Console.OutputEncoding = Encoding.UTF8;

            // 1. PortalParser 单元测试
            Run("PortalParser.FindFrameUrl", TestFindFrameUrl);
            Run("PortalParser.FindMainFrameUrl", TestFindMainFrameUrl);
            Run("PortalParser.FindParamStr", TestFindParamStr);
            Run("PortalParser.ExtractPortalBase", TestExtractPortalBase);
            Run("PortalParser.ExtractFailReason", TestExtractFailReason);
            Run("PortalParser.IsTransientFailReason", TestIsTransientFailReason);
            Run("PortalParser.ParseCookieHeader", TestParseCookieHeader);
            Run("PortalParser.ComputeEffectiveCookieExpiry", TestCookieExpiry);

            // 2. Config 单元测试
            Run("Config.DefaultAndDpapiRoundtrip", TestConfigDpapi);
            Run("Config.AutoMigrateLegacyPlaintext", TestConfigMigration);
            Run("Config.SaveInvalidatesCache", TestConfigCacheInvalidation);
            Run("Config.PreservesUnknownKeysAndEndpoint", TestConfigUnknownAndEndpoint);

            // 3. GuardEngine 退避策略测试
            Run("GuardEngine.ComputeBackoffSeconds", TestGuardBackoff);

            // 4. 本地 Mock Portal 端到端集成测试
            Run("Integration.AutoDiscoverAndStaticLogin", TestAutoDiscoverAndStaticLogin);
            Run("Integration.CookieAutoLogin", TestCookieAutoLogin);
            Run("Integration.ExpiredCookieDynamicNeverSendsSms", TestExpiredCookieDynamicSafety);
            Run("Integration.ExpiredCookieStaticFallback", TestExpiredCookieStaticFallback);
            Run("Integration.DynamicSmsLoginWithPrompter", TestDynamicSmsLogin);
            Run("Integration.CaptchaChallengeFlow", TestCaptchaFlow);
            Run("Integration.LogoutFastAndCookieFallbackWithBlankPortal", TestLogoutFlows);
            Run("Integration.RefreshCookiesWhileOnline", TestRefreshCookiesWhileOnline);
            Run("Integration.RefreshCookiesFallbackLogoutThenLogin", TestRefreshCookiesFallbackLogoutThenLogin);
            Run("Integration.TransientCookieLoginFailReturnsRetry", TestTransientCookieLoginFail);

            Console.WriteLine();
            Console.WriteLine(string.Format("Total: {0} passed, {1} failed", _passed, _failed));
            return _failed == 0 ? 0 : 1;
        }

        private static void Run(string name, Action test)
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "cmcc-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                AppEnv.Init(tempDir);
                Config.InvalidateCache();
                LoginRunner.LastLogonParamStr = null;

                test();
                _passed++;
                Console.WriteLine("PASS  " + name);
            }
            catch (Exception ex)
            {
                _failed++;
                Console.WriteLine("FAIL  " + name + " -> " + ex.Message);
            }
            finally
            {
                Config.InvalidateCache();
                try { Directory.Delete(tempDir, true); } catch { }
            }
        }

        // ---------------- PortalParser Tests ----------------

        private static void TestFindFrameUrl()
        {
            string html = "<frameset><frame name=\"mainFrame\" src=\"/style/university/index.jsp?paramStr=abc%20123&amp;x=1\"></frameset>";
            Assert.Equal("/style/university/index.jsp?paramStr=abc%20123&x=1", PortalParser.FindFrameUrl(html), "frame src");
        }

        private static void TestFindMainFrameUrl()
        {
            string html1 = "<frame name=\"mainFrame\" src=\"/authServlet?paramStr=xyz\">";
            Assert.Equal("/authServlet?paramStr=xyz", PortalParser.FindMainFrameUrl(html1), "name before src");

            string html2 = "<frame src='/authServlet?paramStr=xyz' name='mainFrame'>";
            Assert.Equal("/authServlet?paramStr=xyz", PortalParser.FindMainFrameUrl(html2), "src before name");
        }

        private static void TestFindParamStr()
        {
            string h1 = "<input type=\"hidden\" name=\"paramStr\" value=\"A&amp;B=1\" />";
            Assert.Equal("A&B=1", PortalParser.FindParamStr(h1), "name value decode");

            string h2 = "<input value=\"VAL_99\" name=\"paramStr\" />";
            Assert.Equal("VAL_99", PortalParser.FindParamStr(h2), "value before name");
        }

        private static void TestExtractPortalBase()
        {
            Assert.Equal(null, PortalParser.ExtractPortalBase("http://www.baidu.com/"), "ignore non-portal");
            Assert.Equal("http://211.138.1.2:8080",
                PortalParser.ExtractPortalBase("http://211.138.1.2:8080/?wlanuserip=10.0.0.1&wlanacname=AC1"),
                "extract portal host with port");
        }

        private static void TestExtractFailReason()
        {
            string html = "<html><body><div>登录失败：动态密码错误，请重试</div></body></html>";
            Assert.Contains("动态密码错误", PortalParser.ExtractFailReason(html, "http://p/login_fail.jsp"), "fail text");
        }

        private static void TestIsTransientFailReason()
        {
            Assert.True(PortalParser.IsTransientFailReason("用户已在线，请勿重复登录"), "already online is transient");
            Assert.True(PortalParser.IsTransientFailReason("操作过于频繁，请稍后重试"), "rate limit is transient");
            Assert.False(PortalParser.IsTransientFailReason("密码错误"), "wrong password is not transient");
        }

        private static void TestParseCookieHeader()
        {
            var map = PortalParser.ParseCookieHeader("AUTOAUTH_A=1=2; AUTOAUTH_B=xyz ; badentry");
            Assert.Equal(2, map.Count, "cookie count");
            Assert.Equal("1=2", map["AUTOAUTH_A"], "preserve = in base64 value");
            Assert.Equal("xyz", map["AUTOAUTH_B"], "second cookie");
        }

        private static void TestCookieExpiry()
        {
            bool monthly;
            DateTime now = new DateTime(2026, 10, 21, 12, 0, 0);
            DateTime server90 = now.AddDays(90);
            DateTime eff1 = PortalParser.ComputeEffectiveCookieExpiry(server90, now, out monthly);
            Assert.True(monthly, "next month 1st is earlier than +90d");
            Assert.Equal(new DateTime(2026, 11, 1), eff1, "next month 1st");

            DateTime serverSoon = now.AddDays(3);
            DateTime eff2 = PortalParser.ComputeEffectiveCookieExpiry(serverSoon, now, out monthly);
            Assert.False(monthly, "server expiry earlier than next month");
            Assert.Equal(serverSoon, eff2, "server expiry used");
        }

        // ---------------- Config Tests ----------------

        private static void TestConfigDpapi()
        {
            var cfg = Config.Load();
            Assert.True(File.Exists(AppEnv.ConfigPath), "default config created");
            cfg.SetSecret("username", "usernameEnc", "13800138000");
            cfg.SetSecret("password", "passwordEnc", "s3cr3t!");
            cfg.Save();

            string rawJson = File.ReadAllText(AppEnv.ConfigPath, Encoding.UTF8);
            Assert.False(rawJson.Contains("13800138000"), "username not plaintext on disk");
            Assert.False(rawJson.Contains("s3cr3t!"), "password not plaintext on disk");
            Assert.Contains("dpapi:", rawJson, "dpapi prefix stored");

            var reloaded = Config.Load();
            Assert.Equal("13800138000", reloaded.GetSecret("usernameEnc", "username"), "decrypt username");
            Assert.Equal("s3cr3t!", reloaded.GetSecret("passwordEnc", "password"), "decrypt password");
        }

        private static void TestConfigMigration()
        {
            File.WriteAllText(AppEnv.ConfigPath,
                "{\"ssid\":\"CMCC-EDU\",\"username\":\"13911112222\",\"password\":\"plainpass\",\"loginMode\":\"static\"}",
                new UTF8Encoding(false));

            var cfg = Config.Load();
            Assert.Equal("13911112222", cfg.GetSecret("usernameEnc", "username"), "migrated username readable");
            Assert.Equal("plainpass", cfg.GetSecret("passwordEnc", "password"), "migrated password readable");

            string disk = File.ReadAllText(AppEnv.ConfigPath, Encoding.UTF8);
            Assert.False(disk.Contains("13911112222"), "plaintext username removed from disk");
            Assert.False(disk.Contains("plainpass"), "plaintext password removed from disk");
        }

        private static void TestConfigCacheInvalidation()
        {
            var c1 = Config.Load();
            c1.SetString("loginMode", "static");
            c1.Save();

            // 紧接着修改等长字段并保存，验证不会被同时间戳旧缓存污染
            var c2 = Config.Load();
            Assert.Equal("static", c2.GetString("loginMode"), "first save visible");
            c2.SetString("loginMode", "custom");
            c2.Save();

            var c3 = Config.Load();
            Assert.Equal("custom", c3.GetString("loginMode"), "second same-length save visible immediately");
        }

        private static void TestConfigUnknownAndEndpoint()
        {
            File.WriteAllText(AppEnv.ConfigPath, "{\"ssid\":\"CMCC-EDU\",\"customField\":\"keep_me\"}", new UTF8Encoding(false));
            Config.SaveDiscoveredEndpoint("http://10.1.2.3/", "AC-X");

            var cfg = Config.Load();
            Assert.Equal("keep_me", cfg.GetString("customField"), "unknown key preserved");
            var s = cfg.GetLoginSettings(false);
            Assert.Equal("http://10.1.2.3", s.EffectivePortal, "effective portal falls back to lastPortal");
            Assert.Equal("AC-X", s.EffectiveAcName, "effective acName falls back to lastAcName");
        }

        // ---------------- Guard Backoff Tests ----------------

        private static void TestGuardBackoff()
        {
            Assert.Equal(60, GuardEngine.ComputeBackoffSeconds(60, 0, false, false), "normal interval");
            Assert.Equal(10, GuardEngine.ComputeBackoffSeconds(60, 3, false, true), "waitingIp must stay 10s");
            Assert.Equal(30, GuardEngine.ComputeBackoffSeconds(5, 5, true, false), "needManual at least 30s");
            Assert.Equal(60, GuardEngine.ComputeBackoffSeconds(60, 5, true, false), "needManual respects larger base");
            Assert.Equal(5, GuardEngine.ComputeBackoffSeconds(5, 0, false, false, 1), "1st retry uses base");
            Assert.Equal(10, GuardEngine.ComputeBackoffSeconds(5, 0, false, false, 2), "2nd retry doubles");
            Assert.Equal(60, GuardEngine.ComputeBackoffSeconds(5, 0, false, false, 10), "retry capped at 60s");
            Assert.Equal(120, GuardEngine.ComputeBackoffSeconds(60, 1, false, false), "1 fail -> 2x");
            Assert.Equal(1800, GuardEngine.ComputeBackoffSeconds(60, 10, false, false), "capped at 1800s");
        }

        // ---------------- Mock Portal Integration Tests ----------------

        private static void TestAutoDiscoverAndStaticLogin()
        {
            var probe = new MockNetworkProbe { Online = false };
            using (var server = new MockPortalServer(probe))
            {
                var cfg = Config.Load();
                cfg.SetString("portal", "");
                cfg.SetString("acName", "");
                cfg.SetString("triggerUrl", server.TriggerUrl);
                cfg.SetString("loginMode", "static");
                cfg.SetSecret("username", "usernameEnc", "13800138000");
                cfg.SetSecret("password", "passwordEnc", server.ExpectedPassword);
                cfg.Save();

                var s = Config.Load().GetLoginSettings();
                var r = LoginRunner.AutoLogin(s, probe);

                Assert.True(r.Ok, "static auto login ok: " + r.Message);
                Assert.True(probe.Online, "probe is now online");
                Assert.Equal("LOGON_PS_999", LoginRunner.LastLogonParamStr, "logon paramStr cached");

                var after = Config.Load();
                Assert.Equal(server.BaseUrl, after.GetString("lastPortal"), "portal auto-discovered & persisted");
                Assert.Equal("MOCK-AC-01", after.GetString("lastAcName"), "acName auto-discovered & persisted");
                Assert.Contains("AUTOAUTH_APPLYID_UNIVERSITY=" + server.IssuedCookieApplyId,
                    after.GetSecret("autoCookiesEnc", "autoCookies"), "new cookies saved");
                Assert.True(after.GetString("autoCookiesExpire").Length > 0, "cookie expire saved");
            }
        }

        private static void TestCookieAutoLogin()
        {
            var probe = new MockNetworkProbe { Online = false };
            using (var server = new MockPortalServer(probe))
            {
                var cfg = Config.Load();
                cfg.SetString("portal", server.BaseUrl);
                cfg.SetString("acName", "MOCK-AC-01");
                cfg.SetString("loginMode", "dynamic");
                cfg.SetSecret("username", "usernameEnc", "13800138000");
                cfg.SetSecret("autoCookies", "autoCookiesEnc", "AUTOAUTH_APPLYID_UNIVERSITY=" + server.ValidCookieApplyId);
                cfg.Save();

                var r = LoginRunner.AutoLogin(Config.Load().GetLoginSettings(), probe);
                Assert.True(r.Ok, "cookie auto login ok: " + r.Message);
                Assert.Equal(1, server.AuthGetCount, "single GET to authServlet");
                Assert.Equal(0, server.AuthPostCount, "no POST");
                Assert.Equal(0, server.SmsRequestCount, "no SMS");
            }
        }

        private static void TestExpiredCookieDynamicSafety()
        {
            var probe = new MockNetworkProbe { Online = false };
            using (var server = new MockPortalServer(probe))
            {
                var cfg = Config.Load();
                cfg.SetString("portal", server.BaseUrl);
                cfg.SetString("acName", "MOCK-AC-01");
                cfg.SetString("loginMode", "dynamic");
                cfg.SetSecret("username", "usernameEnc", "13800138000");
                cfg.SetSecret("autoCookies", "autoCookiesEnc", "AUTOAUTH_APPLYID_UNIVERSITY=EXPIRED_TOKEN");
                cfg.Save();

                var r = LoginRunner.AutoLogin(Config.Load().GetLoginSettings(), probe);
                Assert.False(r.Ok, "must fail when cookie expired in dynamic mode");
                Assert.Equal(LoginOutcome.NeedManual, r.Outcome, "outcome is NeedManual");
                Assert.Equal(0, server.SmsRequestCount, "auto flow must NEVER send SMS");
            }
        }

        private static void TestExpiredCookieStaticFallback()
        {
            var probe = new MockNetworkProbe { Online = false };
            using (var server = new MockPortalServer(probe))
            {
                var cfg = Config.Load();
                cfg.SetString("portal", server.BaseUrl);
                cfg.SetString("acName", "MOCK-AC-01");
                cfg.SetString("triggerUrl", server.TriggerUrl);
                cfg.SetString("loginMode", "static");
                cfg.SetSecret("username", "usernameEnc", "13800138000");
                cfg.SetSecret("password", "passwordEnc", server.ExpectedPassword);
                cfg.SetSecret("autoCookies", "autoCookiesEnc", "AUTOAUTH_APPLYID_UNIVERSITY=EXPIRED_TOKEN");
                cfg.Save();

                var r = LoginRunner.AutoLogin(Config.Load().GetLoginSettings(), probe);
                Assert.True(r.Ok, "falls back to static password: " + r.Message);
                Assert.Equal(1, server.AuthPostCount, "posted credentials");
                Assert.Contains(server.IssuedCookieApplyId, Config.Load().GetSecret("autoCookiesEnc", "autoCookies"), "cookies refreshed");
            }
        }

        private static void TestDynamicSmsLogin()
        {
            var probe = new MockNetworkProbe { Online = false };
            using (var server = new MockPortalServer(probe))
            {
                var cfg = Config.Load();
                cfg.SetString("triggerUrl", server.TriggerUrl);
                cfg.SetString("loginMode", "dynamic");
                cfg.SetSecret("username", "usernameEnc", "13800138000");
                cfg.Save();

                var prompter = new MockPrompter();
                prompter.SmsCodes.Enqueue(server.ExpectedSmsCode);

                var r = LoginRunner.ManualLogin(Config.Load().GetLoginSettings(), "sms", prompter, probe);
                Assert.True(r.Ok, "sms login ok: " + r.Message);
                Assert.Equal(1, server.SmsRequestCount, "sms requested once");
                Assert.Equal(1, prompter.SmsPrompts, "prompter asked once");
                Assert.Contains(server.IssuedCookieApplyId, Config.Load().GetSecret("autoCookiesEnc", "autoCookies"), "cookies persisted");
            }
        }

        private static void TestCaptchaFlow()
        {
            var probe = new MockNetworkProbe { Online = false };
            using (var server = new MockPortalServer(probe) { RequireCaptcha = true, ExpectedCaptcha = "Z9K2" })
            {
                var cfg = Config.Load();
                cfg.SetString("triggerUrl", server.TriggerUrl);
                cfg.SetString("loginMode", "static");
                cfg.SetSecret("username", "usernameEnc", "13800138000");
                cfg.SetSecret("password", "passwordEnc", server.ExpectedPassword);
                cfg.Save();

                var prompter = new MockPrompter();
                prompter.CaptchaCodes.Enqueue("WRONG");
                prompter.CaptchaCodes.Enqueue("Z9K2");

                var r = LoginRunner.ManualLogin(Config.Load().GetLoginSettings(), "password", prompter, probe);
                Assert.True(r.Ok, "captcha login ok after retry: " + r.Message);
                Assert.Equal(2, prompter.CaptchaPrompts, "asked twice (wrong then right)");
            }
        }

        private static void TestLogoutFlows()
        {
            var probe = new MockNetworkProbe { Online = false };
            using (var server = new MockPortalServer(probe))
            {
                // portal 留空，先登录让其自动发现 lastPortal 并缓存 LastLogonParamStr
                var cfg = Config.Load();
                cfg.SetString("portal", "");
                cfg.SetString("acName", "");
                cfg.SetString("triggerUrl", server.TriggerUrl);
                cfg.SetString("loginMode", "static");
                cfg.SetSecret("username", "usernameEnc", "13800138000");
                cfg.SetSecret("password", "passwordEnc", server.ExpectedPassword);
                cfg.Save();

                var login = LoginRunner.AutoLogin(Config.Load().GetLoginSettings(), probe);
                Assert.True(login.Ok, "initial login ok");
                Assert.True(probe.Online, "online before fast logout");

                // 1) 快速下线（命中缓存的 LastLogonParamStr，即使 portal 字段为空）
                var lo1 = LoginRunner.Logout(Config.Load().GetLoginSettings(false), 0, 1500, probe);
                Assert.True(lo1.Ok, "fast logout ok: " + lo1.Message);
                Assert.False(probe.Online, "offline after fast logout");

                // 2) 清空内存令牌，模拟重启后凭 cookie + lastPortal 下线
                server.ValidCookieApplyId = server.IssuedCookieApplyId;
                probe.Online = true;
                LoginRunner.LastLogonParamStr = null;

                var lo2 = LoginRunner.Logout(Config.Load().GetLoginSettings(false), 0, 1500, probe);
                Assert.True(lo2.Ok, "cookie fallback logout ok with blank portal: " + lo2.Message);
                Assert.False(probe.Online, "offline after cookie fallback logout");
            }
        }

        private static void TestRefreshCookiesWhileOnline()
        {
            var probe = new MockNetworkProbe { Online = true };
            using (var server = new MockPortalServer(probe))
            {
                server.IssuedCookieApplyId = "REFRESHED_COOKIE_999";
                var cfg = Config.Load();
                cfg.SetString("portal", server.BaseUrl);
                cfg.SetString("acName", "MOCK-AC-01");
                cfg.SetString("loginMode", "static");
                cfg.SetSecret("username", "usernameEnc", "13800138000");
                cfg.SetSecret("password", "passwordEnc", server.ExpectedPassword);
                cfg.SetSecret("autoCookies", "autoCookiesEnc", "AUTOAUTH_APPLYID_UNIVERSITY=OLD_COOKIE");
                cfg.Save();

                var r = LoginRunner.RefreshCookies(Config.Load().GetLoginSettings(), null, probe);
                Assert.True(r.Ok, "refresh cookies ok while online: " + r.Message);
                Assert.Equal(0, server.SmsRequestCount, "static mode refresh must not send SMS");
                Assert.Contains("REFRESHED_COOKIE_999", Config.Load().GetSecret("autoCookiesEnc", "autoCookies"), "cookie updated");
            }
        }

        private static void TestRefreshCookiesFallbackLogoutThenLogin()
        {
            var probe = new MockNetworkProbe { Online = true };
            using (var server = new MockPortalServer(probe) { RejectDirectWhenOnline = true })
            {
                server.IssuedCookieApplyId = "REFRESHED_AFTER_LOGOUT";
                LoginRunner.LastLogonParamStr = "LOGON_PS_999";

                var cfg = Config.Load();
                cfg.SetString("portal", server.BaseUrl);
                cfg.SetString("acName", "MOCK-AC-01");
                cfg.SetString("triggerUrl", server.TriggerUrl);
                cfg.SetString("loginMode", "static");
                cfg.SetSecret("username", "usernameEnc", "13800138000");
                cfg.SetSecret("password", "passwordEnc", server.ExpectedPassword);
                cfg.Save();

                var r = LoginRunner.RefreshCookies(Config.Load().GetLoginSettings(), null, probe);
                Assert.True(r.Ok, "refresh fallback logout+login ok: " + r.Message);
                Assert.Equal(1, server.LogoutRequestCount, "logged out once before re-login");
                Assert.Contains("REFRESHED_AFTER_LOGOUT", Config.Load().GetSecret("autoCookiesEnc", "autoCookies"), "cookie updated");
            }
        }

        private static void TestTransientCookieLoginFail()
        {
            var probe = new MockNetworkProbe { Online = false };
            using (var server = new MockPortalServer(probe)
            {
                FailCookieWithTransientReason = true,
                LoginFailHtmlMessage = "登录失败：用户已在线，请勿重复登录"
            })
            {
                var cfg = Config.Load();
                cfg.SetString("portal", server.BaseUrl);
                cfg.SetString("acName", "MOCK-AC-01");
                cfg.SetString("loginMode", "dynamic");
                cfg.SetSecret("username", "usernameEnc", "13800138000");
                cfg.SetSecret("autoCookies", "autoCookiesEnc", "AUTOAUTH_APPLYID_UNIVERSITY=" + server.ValidCookieApplyId);
                cfg.Save();

                var r = LoginRunner.AutoLogin(Config.Load().GetLoginSettings(), probe);
                Assert.False(r.Ok, "transient fail returns not ok");
                Assert.Equal(LoginOutcome.Retry, r.Outcome, "transient login_fail must return Retry instead of NeedManual");
                Assert.Contains("用户已在线", r.Message, "extracts real fail reason from login_fail.jsp");
            }
        }
    }
}
