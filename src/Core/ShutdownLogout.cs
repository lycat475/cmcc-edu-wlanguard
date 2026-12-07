using System;
using System.Diagnostics;
using System.Threading;
using Microsoft.Win32;

namespace CmccEdu
{
    internal static class ShutdownLogout
    {
        private const string Key = "logoutOnShutdown";
        private const int MaxWaitMs = 3500;

        private static GuardEngine _engine;
        private static bool _attached;

        public static void Attach(GuardEngine engine)
        {
            _engine = engine;
            if (_attached) return;
            try
            {
                SystemEvents.SessionEnding += OnSessionEnding;
                _attached = true;
            }
            catch (Exception ex)
            {
                AppLog.WriteErrorLog("挂载关机事件失败: " + ex.Message);
            }
        }

        public static void Detach()
        {
            if (!_attached) return;
            try
            {
                SystemEvents.SessionEnding -= OnSessionEnding;
                _attached = false;
            }
            catch { }
        }

        public static bool IsEnabled()
        {
            try
            {
                return Config.Load().GetBool(Key, true);
            }
            catch
            {
                return true;
            }
        }

        public static void SetEnabled(bool on)
        {
            try
            {
                var cfg = Config.Load();
                cfg.SetBool(Key, on);
                cfg.Save();
                AppLog.Write("关机前自动下线已" + (on ? "开启" : "关闭"), "LOGOUT");
            }
            catch (Exception ex)
            {
                AppLog.WriteErrorLog("保存关机下线设置失败: " + ex.Message);
            }
        }

        private static void OnSessionEnding(object sender, SessionEndingEventArgs e)
        {
            if (e.Reason == SessionEndReasons.Logoff) return;
            if (!IsEnabled()) return;

            AppLog.Write("收到关机/重启事件，开始下线（限时 " + MaxWaitMs + "ms）", "LOGOUT");

            var worker = new Thread(TryLogout) { IsBackground = true };
            worker.Start();

            if (!worker.Join(MaxWaitMs))
            {
                AppLog.Write("关机前下线超时，直接放行", "LOGOUT");
            }
        }

        private static void TryLogout()
        {
            var sw = Stopwatch.StartNew();
            try
            {
                if (_engine != null) _engine.Stop(500);
            }
            catch (Exception ex)
            {
                AppLog.WriteErrorLog("关机前停止守护失败: " + ex.Message);
            }

            try
            {
                var settings = Config.Load().GetLoginSettings(false);
                var r = LoginRunner.Logout(settings, 0, 1500);
                AppLog.Write("关机前下线: " + r.Message + " (" + sw.ElapsedMilliseconds + "ms)", "LOGOUT");
            }
            catch (Exception ex)
            {
                AppLog.WriteErrorLog("关机前下线异常: " + ex.Message);
            }
        }
    }
}
