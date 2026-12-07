using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace CmccEdu
{
    internal sealed partial class MainForm
    {
        private void OnShown(object sender, EventArgs e)
        {
            EnsureInitialized();
            TitleBarTheme.Apply(Handle);
            FlushLogBufferToUi();
            RefreshUi();
        }

        private void EnsureInitialized()
        {
            if (_initialized) return;
            _initialized = true;

            PaintCardBackcolors();
            TitleBarTheme.Apply(Handle);

            try { InitTray(); }
            catch (Exception ex) { AppLog.WriteErrorLog("创建托盘失败: " + ex.Message); }

            StartShowEventWaiter();
            ShutdownLogout.Attach(_guard);

            bool startHidden = _cmbGuiMode.SelectedIndex == 0;
            Autostart.MigrateLegacyTasksIfNeeded(startHidden);

            // 每分钟刷新一次界面以更新 Cookie 剩余天数显示
            _clockTimer = new System.Windows.Forms.Timer { Interval = 60000 };
            _clockTimer.Tick += delegate { RefreshUi(); };
            _clockTimer.Start();

            _guard.Start();
            FlushLogBufferToUi();
            RefreshUi();
        }

        private void StartShowEventWaiter()
        {
            if (_showEvent == null || _showWaitThread != null) return;
            _showWaitThread = new Thread(delegate()
            {
                var handles = new WaitHandle[] { _showEvent, _stopWaiter };
                while (true)
                {
                    int idx = WaitHandle.WaitAny(handles);
                    if (idx != 0) break;
                    if (IsDisposed) break;
                    try
                    {
                        if (IsHandleCreated) BeginInvoke(new Action(ShowPanel));
                    }
                    catch { }
                }
            })
            {
                IsBackground = true,
                Name = "ShowEventWaiter"
            };
            _showWaitThread.Start();
        }

        private void OnGuardStateChanged(StatusSnapshot snap)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try { BeginInvoke(new Action(RefreshUi)); } catch { }
        }

        private void OnGuardRunningChanged(bool running)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try { BeginInvoke(new Action(RefreshUi)); } catch { }
        }

        private void OnLogLineWritten(string line)
        {
            string clean = StripTag(line ?? "");
            if (clean.Length == 0) return;

            lock (_logGate)
            {
                _logBuffer.Add(clean);
                if (_logBuffer.Count > 60) _logBuffer.RemoveAt(0);
            }

            if (IsDisposed || !IsHandleCreated) return;
            try { BeginInvoke(new Action(FlushLogBufferToUi)); } catch { }
        }

        private void ShowPanel()
        {
            _allowFirstShow = true;
            Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            bool oldTop = TopMost;
            TopMost = true;
            TopMost = oldTop;
            Activate();
            FlushLogBufferToUi();
            RefreshUi();
        }

        private void OnTrayExit()
        {
            _reallyExit = true;
            SafeDelete.Try(delegate { _guard.Stop(2000); }, "退出时停止守护", "SYS");
            Close();
        }

        private void OnFormClosing(object sender, FormClosingEventArgs e)
        {
            if (_reallyExit || e.CloseReason == CloseReason.WindowsShutDown || e.CloseReason == CloseReason.TaskManagerClosing)
                return;

            e.Cancel = true;
            Hide();
            if (!_quietStart && _tray != null)
            {
                _tray.ShowBalloonTip(2000, "CMCC-EDU 网络守护", "已最小化到系统托盘，守护仍在后台运行。", ToolTipIcon.Info);
                _quietStart = true;
            }
        }

        private void LoadConfigIntoUi()
        {
            Config cfg;
            try
            {
                cfg = Config.Load();
            }
            catch (Exception ex)
            {
                AppLog.WriteErrorLog("读取配置失败: " + ex.Message);
                _loginMode = "dynamic";
                SelectMode("dynamic");
                ApplyLoginMode();
                return;
            }

            _txtUser.Text = cfg.GetSecret("usernameEnc", "username");
            _txtPass.Text = cfg.GetSecret("passwordEnc", "password");

            string mode = cfg.GetString("loginMode");
            if (string.IsNullOrWhiteSpace(mode)) mode = "dynamic";
            _loginMode = mode;
            SelectMode(mode);
            ApplyLoginMode();

            int interval = cfg.GetInt("interval", 60);
            int[] secs = { 5, 10, 15, 30, 60, 120, 300 };
            int idx = 4;
            for (int i = 0; i < secs.Length; i++)
            {
                if (secs[i] == interval) { idx = i; break; }
            }

            _suppressAutoEvent = true;
            try
            {
                _cmbInterval.SelectedIndex = idx;
                _chkAutoLogin.Checked = !string.Equals(cfg.GetString("autoload"), "test", StringComparison.OrdinalIgnoreCase);
                _chkAutoStart.Checked = Autostart.IsEnabled();
                _cmbGuiMode.SelectedIndex = string.Equals(cfg.GetString("guiStartMode"), "taskbar", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
            }
            finally
            {
                _suppressAutoEvent = false;
            }
        }

        private void SelectMode(string mode)
        {
            _suppressModeEvent = true;
            try { _cmbMode.SelectedIndex = mode == "dynamic" ? 1 : 0; }
            finally { _suppressModeEvent = false; }
        }

        private void OnModeChanged(object sender, EventArgs e)
        {
            if (_suppressModeEvent) return;
            _loginMode = _cmbMode.SelectedIndex == 1 ? "dynamic" : "static";
            ApplyLoginMode();
            SaveLoginMode();
        }

        private void SaveLoginMode()
        {
            try
            {
                var cfg = Config.Load();
                cfg.SetString("loginMode", _loginMode);
                cfg.Save();
            }
            catch (Exception ex)
            {
                AppLog.WriteErrorLog("保存登录方式失败: " + ex.Message);
            }
        }

        private void OnSaveClick(object sender, EventArgs e)
        {
            string user = _txtUser.Text.Trim();
            string pass = _txtPass.Text;
            if (user.Length == 0)
            {
                MessageBox.Show("请先填写手机号。", "CMCC-EDU 网络守护", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            try
            {
                var cfg = Config.Load();
                cfg.SetSecret("username", "usernameEnc", user);
                if (_loginMode == "static") cfg.SetSecret("password", "passwordEnc", pass);
                cfg.SetString("loginMode", _loginMode);
                cfg.SetString("autoload", _chkAutoLogin.Checked ? "checked" : "test");
                cfg.Save();
                AppLog.Write("已保存账号配置", "CFG");
                _guard.WakeNow();
                MessageBox.Show("已保存。", "CMCC-EDU 网络守护", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                AppLog.WriteErrorLog("保存账号失败: " + ex.Message);
                MessageBox.Show("保存失败: " + ex.Message, "CMCC-EDU 网络守护", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void OnIntervalChanged(object sender, EventArgs e)
        {
            if (_suppressAutoEvent) return;
            int[] secs = { 5, 10, 15, 30, 60, 120, 300 };
            int idx = Math.Max(0, Math.Min(_cmbInterval.SelectedIndex, secs.Length - 1));
            try
            {
                var cfg = Config.Load();
                cfg.SetInt("interval", secs[idx]);
                cfg.Save();
                _guard.WakeNow();
            }
            catch (Exception ex)
            {
                AppLog.WriteErrorLog("保存检测间隔失败: " + ex.Message);
            }
        }

        private void OnAutoLoginChanged(object sender, EventArgs e)
        {
            if (_suppressAutoEvent) return;
            try
            {
                var cfg = Config.Load();
                cfg.SetString("autoload", _chkAutoLogin.Checked ? "checked" : "test");
                cfg.Save();
            }
            catch (Exception ex)
            {
                AppLog.WriteErrorLog("保存自动登录选项失败: " + ex.Message);
            }
        }

        private void OnAutoStartChanged(object sender, EventArgs e)
        {
            if (_suppressAutoEvent) return;
            bool startHidden = _cmbGuiMode.SelectedIndex == 0;
            if (!Autostart.SetEnabled(_chkAutoStart.Checked, startHidden))
            {
                MessageBox.Show("设置开机自启失败，请查看 gui_error.log。", "CMCC-EDU 网络守护", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void OnGuiModeChanged(object sender, EventArgs e)
        {
            if (_suppressAutoEvent) return;
            string mode = _cmbGuiMode.SelectedIndex == 1 ? "taskbar" : "tray";
            try
            {
                var cfg = Config.Load();
                cfg.SetString("guiStartMode", mode);
                cfg.Save();
            }
            catch (Exception ex)
            {
                AppLog.WriteErrorLog("保存启动方式失败: " + ex.Message);
            }

            if (_chkAutoStart.Checked) OnAutoStartChanged(sender, e);
        }

        private void OnSettingsClick(object sender, EventArgs e)
        {
            OpenSettingsDialog();
        }

        private void OpenSettingsDialog()
        {
            using (var dlg = new SettingsDialog())
            {
                if (dlg.ShowDialog(this) == DialogResult.OK && dlg.Saved)
                {
                    AppLog.Write("已更新高级设置", "CFG");
                    _guard.WakeNow();
                    RefreshUi();
                }
            }
        }

        private void OnToggleGuardClick(object sender, EventArgs e)
        {
            if (_guard.IsRunning) _guard.Stop();
            else _guard.Start();
            RefreshUi();
        }

        private void OnCookieLoginClick(object sender, EventArgs e)
        {
            if (_txtUser.Text.Trim().Length == 0)
            {
                MessageBox.Show("请先填写手机号并保存账号。", "CMCC-EDU 网络守护", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            _btnCheck.Text = "登录中…";
            RunLoginAsync("cookie", false);
        }

        private void OnSendCodeClick(object sender, EventArgs e)
        {
            if (_txtUser.Text.Trim().Length == 0)
            {
                MessageBox.Show("请先填写手机号并保存账号。", "CMCC-EDU 网络守护", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            var r = MessageBox.Show(
                "将向 " + _txtUser.Text.Trim() + " 发送短信验证码（Portal 有 10 分钟发码冷却）。确认发送？",
                "发送短信验证码", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (r != DialogResult.Yes) return;

            SetLoginMode("dynamic");
            _btnSendCode.Text = "等待输入…";
            RunLoginAsync("sms", false);
        }

        private void OnStaticLoginClick(object sender, EventArgs e)
        {
            if (_txtUser.Text.Trim().Length == 0 || _txtPass.Text.Length == 0)
            {
                MessageBox.Show("请先填写手机号和密码。", "CMCC-EDU 网络守护", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            SetLoginMode("static");
            _btnStaticLogin.Text = "登录中…";
            RunLoginAsync("password", false);
        }

        private void OnRefreshClick(object sender, EventArgs e)
        {
            if (_txtUser.Text.Trim().Length == 0)
            {
                MessageBox.Show("请先填写手机号并保存账号。", "CMCC-EDU 网络守护", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (_loginMode == "dynamic")
            {
                var r = MessageBox.Show(
                    "刷新 Cookie 需要重新走一次短信认证（向 " + _txtUser.Text.Trim() + " 发码）。确认继续？",
                    "刷新 Cookie", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (r != DialogResult.Yes) return;
            }
            else if (_txtPass.Text.Length == 0)
            {
                MessageBox.Show("静态密码模式请先填写密码。", "CMCC-EDU 网络守护", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            _btnRefresh.Text = "刷新中…";
            RunLoginAsync(_loginMode == "static" ? "password" : "sms", true);
        }

        private void SetLoginMode(string mode)
        {
            if (_loginMode == mode) return;
            _loginMode = mode;
            SelectMode(mode);
            ApplyLoginMode();
            SaveLoginMode();
        }

        private void RunLoginAsync(string mode, bool forceRefresh)
        {
            if (_loginBusy) return;

            LoginSettings settings;
            try
            {
                var cfg = Config.Load();
                cfg.SetSecret("username", "usernameEnc", _txtUser.Text.Trim());
                if (_loginMode == "static") cfg.SetSecret("password", "passwordEnc", _txtPass.Text);
                cfg.SetString("loginMode", _loginMode);
                cfg.SetString("autoload", _chkAutoLogin.Checked ? "checked" : "test");
                settings = cfg.GetLoginSettings();
            }
            catch (Exception ex)
            {
                RestoreLoginButtons();
                MessageBox.Show(ex.Message, "CMCC-EDU 网络守护", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            _loginBusy = true;
            SetLoginButtons(false, false);

            var prompter = new FormPrompter(this);
            var thread = new Thread(delegate()
            {
                LoginResult result;
                try
                {
                    result = forceRefresh
                        ? LoginRunner.RefreshCookies(settings, prompter)
                        : LoginRunner.ManualLogin(settings, mode, prompter);
                }
                catch (Exception ex)
                {
                    result = LoginResult.Fail(LoginOutcome.Error, "登录异常: " + ex.Message);
                }

                try
                {
                    if (!IsDisposed && IsHandleCreated)
                        BeginInvoke(new Action<LoginResult>(OnLoginFinished), result);
                }
                catch { }
            })
            {
                IsBackground = true
            };
            thread.Start();
        }

        private void OnLoginFinished(LoginResult result)
        {
            RestoreLoginButtons();

            int interval = 60;
            try { interval = Config.Load().GetLoginSettings(false).Interval; } catch { }

            if (result.Ok)
            {
                AppLog.Write(result.Message, "AUTH");
                Status.Write(GuardState.Online, result.Message, "login_ok", interval, 0, result.Mode);
            }
            else
            {
                AppLog.Write(result.Message, "AUTH");
                if (result.Outcome != LoginOutcome.Cancelled)
                    Status.Write(GuardState.Offline, result.Message, "login_fail", interval);
            }

            RefreshUi();

            if (!result.Ok && result.Outcome != LoginOutcome.NoCookie && result.Outcome != LoginOutcome.Cancelled)
            {
                MessageBox.Show(result.Message, "登录结果", MessageBoxButtons.OK,
                    result.Outcome == LoginOutcome.NeedManual ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
            }
        }

        private void OnLogoutClick(object sender, EventArgs e)
        {
            _btnLogout.Enabled = false;
            _btnLogout.Text = "下线中…";

            if (_chkStopGuard == null || _chkStopGuard.Checked)
            {
                _guard.Stop(1500);
            }

            LoginSettings settings;
            try
            {
                settings = Config.Load().GetLoginSettings(false);
            }
            catch (Exception ex)
            {
                _btnLogout.Enabled = true;
                _btnLogout.Text = "下线";
                MessageBox.Show(ex.Message, "下线", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            var thread = new Thread(delegate()
            {
                LoginResult result;
                try { result = LoginRunner.Logout(settings); }
                catch (Exception ex) { result = LoginResult.Fail(LoginOutcome.Error, "下线异常: " + ex.Message); }

                try
                {
                    if (!IsDisposed && IsHandleCreated)
                    {
                        BeginInvoke(new Action(delegate
                        {
                            _btnLogout.Enabled = true;
                            _btnLogout.Text = "下线";
                            AppLog.Write(result.Message, "LOGOUT");
                            if (result.Ok) Status.Write(GuardState.Offline, result.Message, "logout", settings.Interval);
                            RefreshUi();
                        }));
                    }
                }
                catch { }
            })
            {
                IsBackground = true
            };
            thread.Start();
        }

        private void OnOpenLogClick(object sender, EventArgs e)
        {
            try
            {
                if (File.Exists(AppEnv.LogPath))
                    Process.Start("notepad.exe", "\"" + AppEnv.LogPath + "\"");
                else
                    MessageBox.Show("暂无日志文件。", "CMCC-EDU 网络守护");
            }
            catch (Exception ex)
            {
                AppLog.WriteErrorLog("打开日志失败: " + ex.Message);
            }
        }

        private void OnClearLogClick(object sender, EventArgs e)
        {
            try
            {
                AppLog.ClearMainLog();
                lock (_logGate) { _logBuffer.Clear(); }
                _txtLog.Text = "";
                _logScroll.Sync();
            }
            catch (Exception ex)
            {
                AppLog.WriteErrorLog("清空日志失败: " + ex.Message);
            }
        }

        private void CreateShortcut()
        {
            try
            {
                string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                string lnk = Path.Combine(desktop, "CMCC-EDU 网络守护.lnk");
                Type t = Type.GetTypeFromProgID("WScript.Shell");
                dynamic sh = Activator.CreateInstance(t);
                dynamic link = sh.CreateShortcut(lnk);
                link.TargetPath = Application.ExecutablePath;
                link.WorkingDirectory = AppEnv.Root;
                link.IconLocation = Application.ExecutablePath + ",0";
                link.Description = "CMCC-EDU 网络守护";
                link.Save();
                MessageBox.Show("已创建桌面快捷方式:\r\n" + lnk, "CMCC-EDU 网络守护", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("创建快捷方式失败: " + ex.Message, "CMCC-EDU 网络守护", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }
}
