using System;
using System.Net.NetworkInformation;
using System.Threading;

namespace CmccEdu
{
    internal sealed class GuardEngine : IDisposable
    {
        private const string LoopMutexName = @"Local\CmccEduGuardLoop";
        private const string StopEventName = @"Local\CmccEduGuardStop";

        private readonly INetworkProbe _network;
        private readonly object _gate = new object();
        private readonly ManualResetEventSlim _wake = new ManualResetEventSlim(false);

        private CancellationTokenSource _cts;
        private Thread _thread;
        private bool _eventsHooked;

        public event Action<StatusSnapshot> StateChanged;
        public event Action<bool> RunningChanged;

        public GuardEngine(INetworkProbe network = null)
        {
            _network = network ?? Network.Default;
        }

        public bool IsRunning
        {
            get
            {
                lock (_gate)
                {
                    return _thread != null && _thread.IsAlive;
                }
            }
        }

        public void Start()
        {
            lock (_gate)
            {
                if (_thread != null && _thread.IsAlive) return;
                SignalExternalLoopStop();
                _cts = new CancellationTokenSource();
                _wake.Reset();
                HookNetworkEvents();

                var token = _cts.Token;
                _thread = new Thread(delegate() { LoopBody(token); })
                {
                    IsBackground = true,
                    Name = "CmccEduGuardLoop"
                };
                _thread.Start();
            }

            RaiseRunningChanged(true);
        }

        public void Stop(int waitMs = 3000)
        {
            Thread toJoin;
            lock (_gate)
            {
                if (_cts != null)
                {
                    try { _cts.Cancel(); } catch { }
                }
                _wake.Set();
                toJoin = _thread;
            }

            if (toJoin != null && toJoin.IsAlive && Thread.CurrentThread != toJoin)
            {
                toJoin.Join(waitMs);
            }

            lock (_gate)
            {
                _thread = null;
                if (_cts != null)
                {
                    _cts.Dispose();
                    _cts = null;
                }
            }

            Status.Clear();
            RaiseRunningChanged(false);
        }

        public void WakeNow()
        {
            _wake.Set();
        }

        public static void SignalExternalLoopStop()
        {
            try
            {
                using (var ev = EventWaitHandle.OpenExisting(StopEventName))
                {
                    ev.Set();
                }
                Thread.Sleep(200);
            }
            catch { }
        }

        public static int RunStandaloneLoop()
        {
            bool created;
            using (var mutex = new Mutex(true, LoopMutexName, out created))
            {
                if (!created)
                {
                    AppLog.Write("守护实例已在运行，退出重复启动", "SYS");
                    return 0;
                }

                using (var stopEv = new EventWaitHandle(false, EventResetMode.ManualReset, StopEventName))
                using (var engine = new GuardEngine())
                {
                    Console.CancelKeyPress += delegate(object s, ConsoleCancelEventArgs e)
                    {
                        e.Cancel = true;
                        stopEv.Set();
                    };

                    engine.Start();
                    stopEv.WaitOne();
                    engine.Stop(3000);
                }
            }
            return 0;
        }

        public static int ComputeBackoffSeconds(int interval, int fails, bool needManual, bool waitingIp, int retryFails = 0)
        {
            int baseInterval = Math.Max(5, interval);
            if (waitingIp) return 10;
            if (needManual) return Math.Max(30, baseInterval);
            if (retryFails > 0)
            {
                int rExp = Math.Min(retryFails - 1, 4);
                long rDelay = (long)baseInterval * (1L << rExp);
                if (rDelay > 60) rDelay = 60;
                return (int)rDelay;
            }
            if (fails <= 0) return baseInterval;

            int exp = Math.Min(fails, 6);
            long delay = (long)baseInterval * (1L << exp);
            if (delay > 1800) delay = 1800;
            return (int)delay;
        }

        private void LoopBody(CancellationToken token)
        {
            AppLog.Write("守护已启动", "SYS");
            int interval = 60;
            int fails = 0;
            int retryFails = 0;
            string prevState = null;
            string prevLogKey = null;
            DateTime noIpSince = DateTime.MinValue;
            int renewTries = 0;

            try
            {
                while (!token.IsCancellationRequested)
                {
                    LoginSettings settings = null;
                    string cfgError = null;
                    try
                    {
                        settings = Config.Load().GetLoginSettings();
                        interval = settings.Interval;
                    }
                    catch (Exception ex)
                    {
                        cfgError = ex.Message;
                    }

                    bool online = _network.IsOnline();
                    int nextDelay = interval;

                    if (online)
                    {
                        if (prevState != "online") AppLog.Write("网络正常（已联网）", "NET");
                        if (cfgError != null && prevState != "config_error")
                            AppLog.Write("配置未完成: " + cfgError + "（当前已联网）", "CFG");

                        prevState = "online";
                        prevLogKey = "online";
                        fails = 0;
                        retryFails = 0;
                        noIpSince = DateTime.MinValue;
                        renewTries = 0;

                        EmitStatus(GuardState.Online,
                            cfgError == null ? "已联网" : "已联网（" + cfgError + "）",
                            "online", interval, 0);
                    }
                    else if (cfgError != null)
                    {
                        if (prevLogKey != "cfg:" + cfgError) AppLog.Write("配置未完成: " + cfgError, "CFG");
                        prevState = "config_error";
                        prevLogKey = "cfg:" + cfgError;
                        EmitStatus(GuardState.Offline, cfgError, "config", interval, 0);
                    }
                    else
                    {
                        var wifi = _network.CheckWifi(settings.Ssid);
                        if (wifi.Kind == WifiMatchKind.OnOtherSsid)
                        {
                            string msg = "当前 Wi-Fi 为 " + wifi.ActualSsid + "，非目标 " + settings.Ssid;
                            if (prevLogKey != "other:" + wifi.ActualSsid) AppLog.Write(msg + "，跳过认证", "NET");
                            prevState = "skip_other";
                            prevLogKey = "other:" + wifi.ActualSsid;
                            retryFails = 0;
                            EmitStatus(GuardState.Offline, msg, "skip", interval, 0);
                        }
                        else if (wifi.Kind == WifiMatchKind.WifiDisconnected)
                        {
                            if (prevState != "wifi_off") AppLog.Write("Wi-Fi 未连接，等待连接 " + settings.Ssid, "NET");
                            prevState = "wifi_off";
                            prevLogKey = "wifi_off";
                            retryFails = 0;
                            EmitStatus(GuardState.Offline, "Wi-Fi 未连接", "wifi-off", interval, 0);
                        }
                        else if (settings.LoginMode == "dynamic" && string.IsNullOrWhiteSpace(settings.AutoCookies))
                        {
                            if (prevState != "manual") AppLog.Write("检测到断网，动态密码模式需手动点击登录", "NET");
                            prevState = "manual";
                            prevLogKey = "manual_nocookie";
                            EmitStatus(GuardState.Offline, "已断网，请点击「发送验证码并登录」", "manual", interval, 0);
                            nextDelay = Math.Max(15, interval);
                        }
                        else
                        {
                            nextDelay = RunAuthAttempt(settings, interval, ref fails, ref retryFails, ref prevState, ref prevLogKey, ref noIpSince, ref renewTries);
                        }
                    }

                    SleepWakeable(nextDelay, token);
                }
            }
            finally
            {
                AppLog.Write("守护已停止", "SYS");
            }
        }

        private int RunAuthAttempt(
            LoginSettings settings,
            int interval,
            ref int fails,
            ref int retryFails,
            ref string prevState,
            ref string prevLogKey,
            ref DateTime noIpSince,
            ref int renewTries)
        {
            bool needManual = false;
            bool waitingIp = false;

            EmitStatus(GuardState.Busy, "正在尝试认证…", "busy", interval, fails);

            try
            {
                var r = LoginRunner.AutoLogin(settings, _network);
                if (r.Ok)
                {
                    if (r.Outcome != LoginOutcome.AlreadyOnline && prevState != "login_ok")
                        AppLog.Write(r.Message, "AUTH");

                    prevState = r.Outcome == LoginOutcome.AlreadyOnline ? "online" : "login_ok";
                    prevLogKey = prevState;
                    fails = 0;
                    retryFails = 0;
                    noIpSince = DateTime.MinValue;
                    renewTries = 0;

                    EmitStatus(GuardState.Online, r.Message,
                        r.Outcome == LoginOutcome.AlreadyOnline ? "online" : "login_ok",
                        interval, 0, r.Mode);
                }
                else if (r.Outcome == LoginOutcome.NoIp)
                {
                    waitingIp = true;
                    retryFails = 0;
                    if (prevState != "no_ip")
                    {
                        noIpSince = DateTime.UtcNow;
                        renewTries = 0;
                        AppLog.Write("已连接 " + settings.Ssid + " 但未获取到 IPv4 地址", "NET");
                        prevState = "no_ip";
                        prevLogKey = "no_ip";
                    }

                    if (renewTries < 3 && (DateTime.UtcNow - noIpSince).TotalSeconds >= 30)
                    {
                        renewTries++;
                        string why;
                        bool renewed = _network.RenewDhcpForSsid(settings.Ssid, out why);
                        AppLog.Write(renewed
                            ? "DHCP 续租成功（第 " + renewTries + " 次）"
                            : "DHCP 续租失败（第 " + renewTries + " 次）: " + why, "NET");
                        noIpSince = DateTime.UtcNow;
                    }

                    string waitMsg = "已连接 " + settings.Ssid + "，等待 DHCP 分配地址" +
                        (renewTries > 0 ? "（已续租 " + renewTries + " 次）" : "");
                    EmitStatus(GuardState.WaitingIp, waitMsg, "waiting-ip", interval, fails);
                }
                else if (r.Outcome == LoginOutcome.Retry)
                {
                    retryFails++;
                    string key = "retry:" + r.Message;
                    if (prevLogKey != key) AppLog.Write(r.Message, "NET");
                    prevState = "retry";
                    prevLogKey = key;
                    EmitStatus(GuardState.Offline, r.Message, "retry", interval, fails);
                }
                else if (r.Outcome == LoginOutcome.NeedManual)
                {
                    retryFails = 0;
                    string key = "manual:" + r.Message;
                    if (prevLogKey != key) AppLog.Write(r.Message, "COOKIE");
                    prevState = "manual";
                    prevLogKey = key;
                    needManual = true;
                    EmitStatus(GuardState.Offline, r.Message, "manual", interval, fails);
                }
                else
                {
                    fails++;
                    retryFails = 0;
                    string key = "fail:" + r.Message;
                    if (prevLogKey != key) AppLog.Write(r.Message, "AUTH");
                    prevState = "login_fail";
                    prevLogKey = key;
                    EmitStatus(GuardState.Offline, r.Message, "login_fail", interval, fails);
                }
            }
            catch (Exception ex)
            {
                fails++;
                retryFails = 0;
                AppLog.Write("认证异常: " + ex.Message, "ERR");
                prevState = "error";
                prevLogKey = "err:" + ex.Message;
                EmitStatus(GuardState.Error, ex.Message, "error", interval, fails);
            }

            return ComputeBackoffSeconds(interval, fails, needManual, waitingIp, retryFails);
        }

        private void EmitStatus(GuardState state, string message, string action, int interval, int fails, string mode = "")
        {
            var snap = Status.Write(state, message, action, interval, fails, mode);
            var h = StateChanged;
            if (h != null)
            {
                try { h(snap); } catch { }
            }
        }

        private void RaiseRunningChanged(bool running)
        {
            var h = RunningChanged;
            if (h != null)
            {
                try { h(running); } catch { }
            }
        }

        private void HookNetworkEvents()
        {
            if (_eventsHooked) return;
            _eventsHooked = true;
            try
            {
                NetworkChange.NetworkAvailabilityChanged += OnNetworkChanged;
                NetworkChange.NetworkAddressChanged += OnNetworkChanged;
            }
            catch (Exception ex)
            {
                AppLog.WriteErrorLog("订阅网络事件失败: " + ex.Message);
            }
        }

        private void UnhookNetworkEvents()
        {
            if (!_eventsHooked) return;
            _eventsHooked = false;
            try
            {
                NetworkChange.NetworkAvailabilityChanged -= OnNetworkChanged;
                NetworkChange.NetworkAddressChanged -= OnNetworkChanged;
            }
            catch { }
        }

        private void OnNetworkChanged(object sender, EventArgs e)
        {
            _wake.Set();
        }

        private void SleepWakeable(int seconds, CancellationToken token)
        {
            int totalMs = Math.Max(5, seconds) * 1000;
            const int chunk = 500;
            int waited = 0;

            while (waited < totalMs && !token.IsCancellationRequested)
            {
                try
                {
                    if (_wake.Wait(chunk, token))
                    {
                        _wake.Reset();
                        return;
                    }
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                waited += chunk;
            }
        }

        public void Dispose()
        {
            Stop(1500);
            UnhookNetworkEvents();
            _wake.Dispose();
        }
    }
}
