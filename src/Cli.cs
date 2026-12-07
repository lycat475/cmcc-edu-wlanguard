using System;
using System.Runtime.InteropServices;

namespace CmccEdu
{
    internal static class Cli
    {
        private const int AttachParentProcess = -1;

        [DllImport("kernel32.dll")]
        private static extern bool AttachConsole(int dwProcessId);

        [DllImport("kernel32.dll")]
        private static extern bool FreeConsole();

        private static bool _consoleAttached;

        public static void EnsureConsole()
        {
            if (_consoleAttached) return;
            try
            {
                _consoleAttached = AttachConsole(AttachParentProcess);
            }
            catch { }
        }

        public static void ReleaseConsole()
        {
            if (!_consoleAttached) return;
            try { FreeConsole(); } catch { }
            _consoleAttached = false;
        }

        public static int PrintHelp()
        {
            EnsureConsole();
            Console.WriteLine("CMCC-EDU Guard v" + AppInfo.Version);
            Console.WriteLine("用法: cmcc-edu-guard.exe [选项]");
            Console.WriteLine("  (无参数)      启动托盘面板与内置守护");
            Console.WriteLine("  -tray         启动后隐藏到系统托盘");
            Console.WriteLine("  -loop         无界面守护模式（按 Ctrl+C 停止）");
            Console.WriteLine("  -force        按当前模式执行一次认证");
            Console.WriteLine("  -cookies      仅使用免密 Cookie 认证");
            Console.WriteLine("  -password     使用静态密码认证");
            Console.WriteLine("  -logout       执行一次下线");
            Console.WriteLine("  -diagnose     输出环境、Wi-Fi、配置与连通性诊断");
            Console.WriteLine("  -help         显示帮助");
            return 0;
        }

        public static int RunLogin()
        {
            EnsureConsole();
            LoginSettings s;
            try
            {
                s = Config.Load().GetLoginSettings();
            }
            catch (Exception ex)
            {
                AppLog.Write("配置有误: " + ex.Message, "CFG");
                Console.WriteLine("配置有误: " + ex.Message);
                return 2;
            }

            string mode = AppEnv.SmsLogin ? "sms"
                        : AppEnv.PasswordLogin ? "password"
                        : AppEnv.CookieOnly ? "cookie"
                        : "auto";

            var r = LoginRunner.ManualLogin(s, mode, null);
            AppLog.Write(r.Message, "AUTH");
            Console.WriteLine(r.Message);

            if (r.Ok)
            {
                Status.Write(GuardState.Online, r.Message, "login_ok", s.Interval, 0, r.Mode);
                return 0;
            }

            Status.Write(GuardState.Offline, r.Message, "login_fail", s.Interval);
            return 1;
        }

        public static int RunLogout()
        {
            EnsureConsole();
            LoginSettings s;
            try
            {
                s = Config.Load().GetLoginSettings(false);
            }
            catch (Exception ex)
            {
                AppLog.Write("配置有误: " + ex.Message, "CFG");
                Console.WriteLine("配置有误: " + ex.Message);
                return 2;
            }

            var r = LoginRunner.Logout(s);
            AppLog.Write(r.Message, "LOGOUT");
            Console.WriteLine(r.Message);
            return r.Ok ? 0 : 1;
        }

        public static int RunDiagnose()
        {
            EnsureConsole();
            Console.WriteLine("CMCC-EDU Guard v" + AppInfo.Version + " 诊断");
            Console.WriteLine("程序目录: " + AppEnv.Root);

            string targetSsid = "CMCC-EDU";
            try
            {
                var cfg = Config.Load();
                var s = cfg.GetLoginSettings(false);
                targetSsid = s.Ssid;

                Console.WriteLine("手机号:   " + (string.IsNullOrEmpty(s.Username) ? "未配置" : Mask(s.Username)));
                Console.WriteLine("登录方式: " + s.LoginMode);
                Console.WriteLine("目标SSID: " + s.Ssid);
                Console.WriteLine("Portal:   " + (string.IsNullOrEmpty(s.Portal) ? "(自动识别) " + s.LastPortal : s.Portal));
                Console.WriteLine("AC 名称:  " + (string.IsNullOrEmpty(s.AcName) ? "(自动识别) " + s.LastAcName : s.AcName));
                Console.WriteLine("检测间隔: " + s.Interval + " 秒");

                string expRaw = cfg.GetString("autoCookiesExpire");
                if (string.IsNullOrWhiteSpace(s.AutoCookies))
                {
                    Console.WriteLine("免密Cookie: 未配置");
                }
                else
                {
                    string hint = "";
                    DateTime dt;
                    if (DateTime.TryParse(expRaw, out dt))
                    {
                        bool monthly;
                        DateTime eff = PortalParser.ComputeEffectiveCookieExpiry(dt, DateTime.Now, out monthly);
                        hint = "（至 " + eff.ToString("yyyy-MM-dd") + (monthly ? "，月初重置" : "") + "）";
                    }
                    Console.WriteLine("免密Cookie: 已配置" + hint);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("配置读取异常: " + ex.Message);
            }

            var wifi = Network.CheckWifi(targetSsid);
            Console.WriteLine("Wi-Fi状态: " + FormatWifi(wifi));
            Console.WriteLine("本机 IP:  " + (wifi.Ipv4 ?? SystemNetworkProbe.GetPhysicalDefaultIp() ?? "未获取"));
            Console.WriteLine("外网连通: " + (Network.IsOnline() ? "已联网（直连探测）" : "未联网"));
            return 0;
        }

        private static string FormatWifi(WifiMatchResult w)
        {
            switch (w.Kind)
            {
                case WifiMatchKind.OnTargetSsid:
                    return "已连接目标 SSID (" + w.ActualSsid + ", 网卡: " + (w.AdapterName ?? "-") + ")";
                case WifiMatchKind.OnOtherSsid:
                    return "当前连接了其他 Wi-Fi (" + w.ActualSsid + ")";
                case WifiMatchKind.WifiDisconnected:
                    return "Wi-Fi 未连接";
                default:
                    return "无活跃无线网卡（可能有线接入）";
            }
        }

        private static string Mask(string s)
        {
            if (string.IsNullOrEmpty(s) || s.Length < 7) return s;
            return s.Substring(0, 3) + "****" + s.Substring(s.Length - 4);
        }
    }
}
