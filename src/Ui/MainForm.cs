using System;
using System.Collections.Generic;
using System.Drawing;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace CmccEdu
{
    internal sealed partial class MainForm : Form
    {
        private readonly EventWaitHandle _showEvent;
        private readonly ManualResetEvent _stopWaiter = new ManualResetEvent(false);
        private readonly GuardEngine _guard = new GuardEngine();
        private readonly object _logGate = new object();
        private readonly List<string> _logBuffer = new List<string>(64);

        private Rectangle[] _cards;

        private DotLabel _lblState;
        private Label _lblNet, _lblTime, _lblResult, _lblUser, _lblMode, _lblPass, _lblInterval, _lblLog, _lblVersion;
        private UiButton _btnToggle, _btnCheck, _btnLogout, _btnRefresh, _btnSendCode, _btnSave, _btnStaticLogin, _btnLog, _btnClearLog, _btnSettings;
        private UiCheckBox _chkStopGuard, _chkAutoLogin, _chkShowPwd, _chkAutoStart;
        private TextBox _txtUser, _txtPass, _txtLog;
        private RoundedField _fieldPass;
        private ThinScrollBar _logScroll;
        private DropDownField _cmbMode, _cmbInterval, _cmbGuiMode;
        private NotifyIcon _tray;
        private System.Windows.Forms.Timer _clockTimer;

        private Thread _showWaitThread;
        private string _loginMode = "dynamic";
        private bool _suppressModeEvent;
        private bool _suppressAutoEvent;
        private bool _loginBusy;
        private bool _reallyExit;
        private bool _quietStart;
        private bool _initialized;
        private bool _allowFirstShow;
        private Color _lastIconDot = Color.Empty;
        private Color _lastTrayDot = Color.Empty;

        public MainForm(EventWaitHandle showEvent)
        {
            _showEvent = showEvent;
            _allowFirstShow = !AppEnv.StartHidden;
            _quietStart = AppEnv.StartHidden;

            BuildUi();

            try { Icon = IconFactory.CreateIcon(32, IconFactory.DotIdle); }
            catch (Exception ex) { AppLog.WriteErrorLog("设置窗口图标失败: " + ex.Message); }

            LoadConfigIntoUi();
            _guard.StateChanged += OnGuardStateChanged;
            _guard.RunningChanged += OnGuardRunningChanged;
            AppLog.LineWritten += OnLogLineWritten;
        }

        protected override void SetVisibleCore(bool value)
        {
            if (value && !_allowFirstShow)
            {
                if (!IsHandleCreated) CreateHandle();
                EnsureInitialized();
                value = false;
            }
            base.SetVisibleCore(value);
        }

        private static string StripTag(string line)
        {
            return Regex.Replace(line, @"\[[A-Z]{2,10}\]\s*", "");
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                AppLog.LineWritten -= OnLogLineWritten;
                _guard.StateChanged -= OnGuardStateChanged;
                _guard.RunningChanged -= OnGuardRunningChanged;
                ShutdownLogout.Detach();

                try { _stopWaiter.Set(); } catch { }
                if (_showWaitThread != null && _showWaitThread.IsAlive)
                {
                    try { _showWaitThread.Join(500); } catch { }
                }
                _stopWaiter.Dispose();

                _guard.Dispose();

                if (_clockTimer != null)
                {
                    try { _clockTimer.Stop(); _clockTimer.Dispose(); } catch { }
                    _clockTimer = null;
                }
                if (_tray != null)
                {
                    try { _tray.Visible = false; _tray.Dispose(); } catch { }
                    _tray = null;
                }

                IconFactory.ReleaseAll();
                UiTheme.DisposeFonts();
            }
            base.Dispose(disposing);
        }
    }
}
