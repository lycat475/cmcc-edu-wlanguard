using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace CmccEdu
{
    internal sealed partial class MainForm
    {
        private void BuildUi()
        {
            Text = "CMCC-EDU 网络守护";
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            ClientSize = new Size(UiTheme.S(520), UiTheme.S(644));
            BackColor = Color.White;
            Font = UiTheme.Regular9;
            ForeColor = UiTheme.Text;

            _cards = new Rectangle[]
            {
                new Rectangle(UiTheme.S(8), UiTheme.S(6),   UiTheme.S(504), UiTheme.S(208)),
                new Rectangle(UiTheme.S(8), UiTheme.S(222), UiTheme.S(504), UiTheme.S(116)),
                new Rectangle(UiTheme.S(8), UiTheme.S(346), UiTheme.S(504), UiTheme.S(230)),
                new Rectangle(UiTheme.S(8), UiTheme.S(584), UiTheme.S(504), UiTheme.S(38))
            };

            _lblState = new DotLabel
            {
                Location = new Point(UiTheme.S(24), UiTheme.S(14)),
                Size = new Size(UiTheme.S(472), UiTheme.S(34)),
                Font = UiTheme.Bold14,
                Text = "守护已停止",
                ForeColor = UiTheme.Muted,
                DotSize = UiTheme.S(11),
                DotGap = UiTheme.S(10)
            };
            Controls.Add(_lblState);

            _btnToggle = MakeButton("开启守护", 24, 62, 148, 38, UiButtonKind.Primary);
            _btnCheck = MakeButton("Cookie 登录", 182, 62, 148, 38, UiButtonKind.Secondary);
            _btnLogout = MakeButton("下线", 340, 62, 156, 32, UiButtonKind.Danger);

            _chkStopGuard = new UiCheckBox
            {
                Location = new Point(UiTheme.S(340), UiTheme.S(97)),
                Size = new Size(UiTheme.S(156), UiTheme.S(18)),
                Text = "同时关闭守护",
                Checked = true,
                ForeColor = UiTheme.Muted
            };
            Controls.Add(_chkStopGuard);

            _lblNet = new Label
            {
                Location = new Point(UiTheme.S(24), UiTheme.S(124)),
                Size = new Size(UiTheme.S(354), UiTheme.S(24)),
                Text = "网络状态：—",
                ForeColor = UiTheme.Muted
            };
            Controls.Add(_lblNet);

            _btnRefresh = MakeButton("刷新 Cookie", 386, 121, 110, 26, UiButtonKind.Secondary);
            _btnRefresh.Click += OnRefreshClick;

            _lblTime = new Label
            {
                Location = new Point(UiTheme.S(24), UiTheme.S(150)),
                Size = new Size(UiTheme.S(472), UiTheme.S(22)),
                Text = "上次检查：—",
                ForeColor = UiTheme.Muted
            };
            Controls.Add(_lblTime);

            _lblResult = new Label
            {
                Location = new Point(UiTheme.S(24), UiTheme.S(174)),
                Size = new Size(UiTheme.S(472), UiTheme.S(38)),
                Text = "最近结果：—",
                ForeColor = UiTheme.Muted
            };
            Controls.Add(_lblResult);

            // 账号与模式区
            _lblUser = MakeFieldLabel("账号", 24, 237);
            _txtUser = new TextBox();
            WrapField(_txtUser, 84, 234, 200, 30);

            _lblMode = MakeFieldLabel("方式", 300, 237, 44);
            _cmbMode = new DropDownField
            {
                Location = new Point(UiTheme.S(348), UiTheme.S(234)),
                Size = new Size(UiTheme.S(148), UiTheme.S(30)),
                SurfaceColor = UiTheme.Card
            };
            _cmbMode.AddRange(new object[] { "静态密码", "动态密码（短信）" });
            _cmbMode.SelectedIndexChanged += OnModeChanged;
            Controls.Add(_cmbMode);

            _lblPass = MakeFieldLabel("密码", 24, 275);
            _txtPass = new TextBox { UseSystemPasswordChar = true };
            _fieldPass = WrapField(_txtPass, 84, 272, 150, 30);

            _chkShowPwd = new UiCheckBox
            {
                Location = new Point(UiTheme.S(240), UiTheme.S(275)),
                Size = new Size(UiTheme.S(56), UiTheme.S(24)),
                Text = "显示"
            };
            _chkShowPwd.CheckedChanged += delegate { _txtPass.UseSystemPasswordChar = !_chkShowPwd.Checked; };
            Controls.Add(_chkShowPwd);

            _btnStaticLogin = MakeButton("静态登录", 300, 272, 92, 28, UiButtonKind.Secondary);
            _btnStaticLogin.Visible = false;
            _btnStaticLogin.Click += OnStaticLoginClick;

            _btnSendCode = MakeButton("发送验证码并登录", 84, 272, 156, 28, UiButtonKind.Primary);
            _btnSendCode.Click += OnSendCodeClick;

            _btnSave = MakeButton("保存账号", 400, 272, 96, 28, UiButtonKind.Secondary);
            _btnSave.Click += OnSaveClick;

            _lblInterval = MakeFieldLabel("检测间隔", 24, 311, 76);
            _cmbInterval = new DropDownField
            {
                Location = new Point(UiTheme.S(104), UiTheme.S(308)),
                Size = new Size(UiTheme.S(120), UiTheme.S(26)),
                SurfaceColor = UiTheme.Card
            };
            _cmbInterval.AddRange(new object[] { "5 秒", "10 秒", "15 秒", "30 秒", "60 秒", "2 分钟", "5 分钟" });
            _cmbInterval.SelectedIndexChanged += OnIntervalChanged;
            Controls.Add(_cmbInterval);

            _chkAutoLogin = new UiCheckBox
            {
                Location = new Point(UiTheme.S(300), UiTheme.S(310)),
                Size = new Size(UiTheme.S(172), UiTheme.S(24)),
                Text = "记住自动登录 Cookie",
                Checked = true
            };
            _chkAutoLogin.CheckedChanged += OnAutoLoginChanged;
            Controls.Add(_chkAutoLogin);

            // 日志区
            _lblLog = new Label
            {
                Location = new Point(UiTheme.S(24), UiTheme.S(358)),
                Size = new Size(UiTheme.S(180), UiTheme.S(22)),
                Text = "运行日志",
                ForeColor = UiTheme.Muted
            };
            Controls.Add(_lblLog);

            _btnLog = MakeButton("打开日志", 316, 354, 84, 26, UiButtonKind.Secondary);
            _btnLog.Font = UiTheme.Small8;
            _btnLog.Click += OnOpenLogClick;

            _btnClearLog = MakeButton("清空日志", 408, 354, 88, 26, UiButtonKind.Secondary);
            _btnClearLog.Font = UiTheme.Small8;
            _btnClearLog.Click += OnClearLogClick;

            var logField = new RoundedField
            {
                Location = new Point(UiTheme.S(24), UiTheme.S(384)),
                Size = new Size(UiTheme.S(472), UiTheme.S(182)),
                FillColor = Color.White,
                SurfaceColor = UiTheme.Card
            };

            _txtLog = new TextBox
            {
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.None,
                WordWrap = true,
                BorderStyle = BorderStyle.None,
                BackColor = Color.White,
                ForeColor = UiTheme.Text,
                Font = UiTheme.Regular9,
                Location = new Point(UiTheme.S(8), UiTheme.S(6)),
                Size = new Size(UiTheme.S(444), UiTheme.S(170)),
                Text = "（本次启动后暂无日志）"
            };
            logField.Controls.Add(_txtLog);

            _logScroll = new ThinScrollBar(_txtLog)
            {
                Location = new Point(UiTheme.S(458), UiTheme.S(6)),
                Size = new Size(UiTheme.S(8), UiTheme.S(170)),
                BackColor = Color.White
            };
            logField.Controls.Add(_logScroll);
            Controls.Add(logField);

            // 底部设置区
            _chkAutoStart = new UiCheckBox
            {
                Location = new Point(UiTheme.S(24), UiTheme.S(590)),
                Size = new Size(UiTheme.S(104), UiTheme.S(26)),
                Text = "开机自启"
            };
            Controls.Add(_chkAutoStart);

            _cmbGuiMode = new DropDownField
            {
                Location = new Point(UiTheme.S(132), UiTheme.S(590)),
                Size = new Size(UiTheme.S(108), UiTheme.S(26)),
                SurfaceColor = UiTheme.Card
            };
            _cmbGuiMode.AddRange(new object[] { "启动到托盘", "显示窗口" });
            _cmbGuiMode.SelectedIndex = 0;
            Controls.Add(_cmbGuiMode);

            _btnSettings = MakeButton("高级设置", 408, 590, 88, 26, UiButtonKind.Secondary);
            _btnSettings.Font = UiTheme.Small8;
            _btnSettings.Click += OnSettingsClick;

            _lblVersion = new Label
            {
                AutoSize = false,
                Location = new Point(UiTheme.S(280), UiTheme.S(625)),
                Size = new Size(UiTheme.S(224), UiTheme.S(16)),
                Text = "v" + AppInfo.Version,
                TextAlign = ContentAlignment.MiddleRight,
                ForeColor = UiTheme.Muted,
                BackColor = Color.White,
                Font = UiTheme.Small75
            };
            Controls.Add(_lblVersion);

            _btnToggle.Click += OnToggleGuardClick;
            _btnCheck.Click += OnCookieLoginClick;
            _btnLogout.Click += OnLogoutClick;
            _chkAutoStart.CheckedChanged += OnAutoStartChanged;
            _cmbGuiMode.SelectedIndexChanged += OnGuiModeChanged;

            FormClosing += OnFormClosing;
            Shown += OnShown;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            float radius = UiTheme.Sf(10f);
            foreach (var r in _cards)
            {
                using (var path = UiTheme.RoundedPath(new Rectangle(r.X, r.Y, r.Width - 1, r.Height - 1), radius))
                using (var brush = new SolidBrush(UiTheme.Card))
                using (var pen = new Pen(UiTheme.CardEdge, 1f))
                {
                    g.FillPath(brush, path);
                    g.DrawPath(pen, path);
                }
            }
        }

        private UiButton MakeButton(string text, int x, int y, int w, int h, UiButtonKind kind)
        {
            var b = new UiButton
            {
                Text = text,
                Location = new Point(UiTheme.S(x), UiTheme.S(y)),
                Size = new Size(UiTheme.S(w), UiTheme.S(h)),
                Kind = kind,
                Font = h >= 34 ? UiTheme.Regular10 : UiTheme.Regular9
            };
            Controls.Add(b);
            return b;
        }

        private RoundedField WrapField(TextBox inner, int x, int y, int w, int h)
        {
            int sw = UiTheme.S(w);
            int sh = UiTheme.S(h);
            int padX = UiTheme.S(9);

            var field = new RoundedField
            {
                Location = new Point(UiTheme.S(x), UiTheme.S(y)),
                Size = new Size(sw, sh),
                FillColor = Color.White,
                SurfaceColor = UiTheme.Card
            };

            inner.BorderStyle = BorderStyle.None;
            inner.BackColor = Color.White;
            inner.Font = UiTheme.Regular9;

            int innerH = inner.PreferredHeight;
            int top = Math.Max(0, (sh - innerH) / 2);
            inner.Location = new Point(padX, top);
            inner.Width = Math.Max(10, sw - padX * 2);

            field.Controls.Add(inner);
            inner.VisibleChanged += delegate { field.Visible = inner.Visible; };
            inner.GotFocus += delegate { field.SetFocused(true); };
            inner.LostFocus += delegate { field.SetFocused(false); };
            Controls.Add(field);
            return field;
        }

        private Label MakeFieldLabel(string text, int x, int y, int w = 52)
        {
            var label = new Label
            {
                Location = new Point(UiTheme.S(x), UiTheme.S(y)),
                Size = new Size(UiTheme.S(w), UiTheme.S(24)),
                Text = text,
                ForeColor = UiTheme.Text
            };
            Controls.Add(label);
            return label;
        }

        private void PaintCardBackcolors()
        {
            foreach (Control ctl in Controls)
            {
                if (ctl == _lblVersion) continue;
                if (ctl is Label || ctl is CheckBox) ctl.BackColor = UiTheme.Card;
            }
        }

        private void InitTray()
        {
            _tray = new NotifyIcon
            {
                Icon = IconFactory.CreateIcon(16, IconFactory.DotIdle),
                Text = "CMCC-EDU 网络守护",
                Visible = true
            };

            _tray.MouseDoubleClick += delegate { ShowPanel(); };
            _tray.MouseClick += delegate(object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) ShowPanel();
                else if (e.Button == MouseButtons.Right) ShowTrayMenu();
            };
        }

        private void ShowTrayMenu()
        {
            try
            {
                bool running = _guard.IsRunning;
                var entries = new List<MenuEntry>();
                entries.Add(new MenuEntry { Text = "打开面板", Click = ShowPanel });
                entries.Add(new MenuEntry
                {
                    Text = running ? "关闭守护" : "开启守护",
                    Click = delegate
                    {
                        if (_guard.IsRunning) _guard.Stop();
                        else _guard.Start();
                        RefreshUi();
                    }
                });
                if (running)
                {
                    entries.Add(new MenuEntry { Text = "立即检测", Click = delegate { _guard.WakeNow(); } });
                }
                entries.Add(new MenuEntry { Text = "高级设置", Click = OpenSettingsDialog });
                entries.Add(new MenuEntry
                {
                    Text = "关机前自动下线",
                    Checked = ShutdownLogout.IsEnabled(),
                    Click = delegate { ShutdownLogout.SetEnabled(!ShutdownLogout.IsEnabled()); }
                });
                entries.Add(new MenuEntry { Text = "创建桌面快捷方式", Click = CreateShortcut });
                entries.Add(MenuEntry.Sep());
                entries.Add(new MenuEntry { Text = "退出", Click = OnTrayExit });

                var menu = new LayeredMenu(entries);
                menu.ShowAt(Cursor.Position);
            }
            catch (Exception ex)
            {
                AppLog.WriteErrorLog("弹出托盘菜单失败: " + ex.Message);
            }
        }

        private void ApplyLoginMode()
        {
            bool dynamic = _loginMode == "dynamic";
            _txtPass.Visible = !dynamic;
            if (_fieldPass != null) _fieldPass.Visible = !dynamic;
            _chkShowPwd.Visible = !dynamic;
            _lblPass.Text = dynamic ? "验证码" : "密码";
            _btnSendCode.Visible = dynamic;
            _btnStaticLogin.Visible = !dynamic;
            if (dynamic) _txtPass.Text = "";
        }

        private void RestoreLoginButtons()
        {
            _loginBusy = false;
            _btnCheck.Text = "Cookie 登录";
            _btnSendCode.Text = "发送验证码并登录";
            _btnStaticLogin.Text = "静态登录";
            _btnRefresh.Text = "刷新 Cookie";
            RefreshUi();
        }

        private void SetLoginButtons(bool allowLogin, bool allowRefresh)
        {
            _btnCheck.Enabled = allowLogin;
            _btnSendCode.Enabled = allowLogin;
            _btnStaticLogin.Enabled = allowLogin;
            _btnRefresh.Enabled = allowRefresh;
        }

        private void RefreshUi()
        {
            if (IsDisposed) return;

            bool running = _guard.IsRunning;
            var st = Status.Read();

            _lblState.Text = running ? "守护运行中" : "守护已停止";
            _lblState.DotColor = running ? UiTheme.Ok : Color.FromArgb(156, 163, 175);
            _lblState.ForeColor = running ? UiTheme.Ok : UiTheme.Muted;
            _btnToggle.Text = running ? "关闭守护" : "开启守护";

            bool busy = st != null && (st.State == GuardState.Busy || st.State == GuardState.Captcha);
            bool online = st != null && st.State == GuardState.Online;

            if (st != null && st.State != GuardState.Stopped)
            {
                _lblTime.Text = "上次检查：" + st.Time + CookieHint();
                _lblResult.Text = "最近结果：" + st.Message;
                ApplyStateText(st.State);
            }
            else
            {
                _lblNet.Text = "网络状态：—";
                _lblNet.ForeColor = UiTheme.Muted;
                _lblTime.Text = "上次检查：—" + CookieHint();
                _lblResult.Text = "最近结果：—";
            }

            SetLoginButtons(!(_loginBusy || busy || online), !(_loginBusy || busy));

            if (st != null && st.State == GuardState.Online && !string.IsNullOrEmpty(st.Mode) && st.Mode != _loginMode)
            {
                SetLoginMode(st.Mode);
            }

            Color dot = !running ? IconFactory.DotIdle
                      : online ? IconFactory.DotOk
                      : busy ? IconFactory.DotWarn
                      : IconFactory.DotBad;

            if (_lastIconDot != dot)
            {
                _lastIconDot = dot;
                try { Icon = IconFactory.CreateIcon(32, dot); } catch { }
            }

            if (_tray != null)
            {
                if (_lastTrayDot != dot)
                {
                    _lastTrayDot = dot;
                    try { _tray.Icon = IconFactory.CreateIcon(16, dot); } catch { }
                }
                string tip = "CMCC-EDU 网络守护：" + (running ? (online ? "运行中·已联网" : "运行中·未联网") : "已停止");
                if (tip.Length > 63) tip = tip.Substring(0, 63);
                _tray.Text = tip;
            }
        }

        private string CookieHint()
        {
            try
            {
                string raw = Config.Load().GetString("autoCookiesExpire");
                if (string.IsNullOrWhiteSpace(raw)) return "";
                DateTime dt;
                if (!DateTime.TryParse(raw, out dt)) return "";

                DateTime now = DateTime.Now;
                bool monthly;
                DateTime end = PortalParser.ComputeEffectiveCookieExpiry(dt, now, out monthly);

                if (end < now) return "   ·  Cookie 已过期";
                if (monthly) return "   ·  Cookie 至 " + end.ToString("yyyy-MM-dd") + "（月初重置）";

                int days = (int)Math.Floor((end - now).TotalDays);
                if (days == 0) return "   ·  Cookie 今日到期";
                return "   ·  Cookie 至 " + end.ToString("yyyy-MM-dd") + "（剩 " + days + " 天）";
            }
            catch
            {
                return "";
            }
        }

        private void ApplyStateText(GuardState state)
        {
            switch (state)
            {
                case GuardState.Online:    _lblNet.Text = "网络状态：已联网"; _lblNet.ForeColor = UiTheme.Ok; break;
                case GuardState.Offline:   _lblNet.Text = "网络状态：未联网"; _lblNet.ForeColor = UiTheme.Warn; break;
                case GuardState.Busy:      _lblNet.Text = "网络状态：认证中"; _lblNet.ForeColor = UiTheme.Warn; break;
                case GuardState.WaitingIp: _lblNet.Text = "网络状态：等待分配 IP"; _lblNet.ForeColor = UiTheme.Warn; break;
                case GuardState.Captcha:   _lblNet.Text = "网络状态：等待输入验证码"; _lblNet.ForeColor = UiTheme.Warn; break;
                case GuardState.Error:     _lblNet.Text = "网络状态：异常"; _lblNet.ForeColor = UiTheme.Bad; break;
                default:                   _lblNet.Text = "网络状态：—"; _lblNet.ForeColor = UiTheme.Muted; break;
            }
        }

        private void FlushLogBufferToUi()
        {
            if (IsDisposed) return;
            string text;
            lock (_logGate)
            {
                if (_logBuffer.Count == 0) return;
                text = string.Join("\r\n", _logBuffer.ToArray());
            }

            _txtLog.Text = text;
            _txtLog.SelectionStart = _txtLog.TextLength;
            _txtLog.ScrollToCaret();
            _logScroll.Sync();
        }
    }
}
