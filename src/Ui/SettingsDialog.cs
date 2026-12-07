using System;
using System.Drawing;
using System.Windows.Forms;

namespace CmccEdu
{
    internal sealed class SettingsDialog : Form
    {
        private readonly TextBox _txtSsid;
        private readonly TextBox _txtPortal;
        private readonly TextBox _txtAcName;
        private readonly TextBox _txtTrigger;
        private readonly UiCheckBox _chkShutdownLogout;
        private readonly UiCheckBox _chkDumpCookies;

        public bool Saved { get; private set; }

        public SettingsDialog()
        {
            Text = "高级设置";
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Color.White;
            Font = UiTheme.Regular9;
            ForeColor = UiTheme.Text;
            ClientSize = new Size(UiTheme.S(430), UiTheme.S(310));

            int xLabel = UiTheme.S(20);
            int xInput = UiTheme.S(112);
            int wLabel = UiTheme.S(86);
            int wInput = UiTheme.S(296);
            int hInput = UiTheme.S(30);
            int y = UiTheme.S(18);
            int step = UiTheme.S(40);

            _txtSsid = AddRow("目标 SSID", y, xLabel, wLabel, xInput, wInput, hInput);
            y += step;
            _txtPortal = AddRow("Portal 地址", y, xLabel, wLabel, xInput, wInput, hInput);
            y += step;
            _txtAcName = AddRow("AC 名称", y, xLabel, wLabel, xInput, wInput, hInput);
            y += step;
            _txtTrigger = AddRow("重定向触发", y, xLabel, wLabel, xInput, wInput, hInput);
            y += UiTheme.S(36);

            var lblTip = new Label
            {
                Location = new Point(xInput, y),
                Size = new Size(wInput, UiTheme.S(20)),
                Text = "Portal 与 AC 留空时自动从重定向识别并缓存",
                ForeColor = UiTheme.Muted,
                Font = UiTheme.Small8
            };
            Controls.Add(lblTip);
            y += UiTheme.S(28);

            _chkShutdownLogout = new UiCheckBox
            {
                Location = new Point(xLabel, y),
                Size = new Size(UiTheme.S(180), UiTheme.S(24)),
                Text = "关机/重启前自动下线",
                SurfaceColor = Color.White
            };
            Controls.Add(_chkShutdownLogout);

            _chkDumpCookies = new UiCheckBox
            {
                Location = new Point(UiTheme.S(220), y),
                Size = new Size(UiTheme.S(190), UiTheme.S(24)),
                Text = "调试：记录完整 Cookie",
                SurfaceColor = Color.White
            };
            Controls.Add(_chkDumpCookies);
            y += UiTheme.S(40);

            var btnSave = new UiButton
            {
                Text = "保存",
                Kind = UiButtonKind.Primary,
                SurfaceColor = Color.White,
                Location = new Point(ClientSize.Width - UiTheme.S(188), y),
                Size = new Size(UiTheme.S(80), UiTheme.S(30))
            };
            btnSave.Click += OnSaveClick;
            Controls.Add(btnSave);

            var btnCancel = new UiButton
            {
                Text = "取消",
                Kind = UiButtonKind.Secondary,
                SurfaceColor = Color.White,
                DialogResult = DialogResult.Cancel,
                Location = new Point(ClientSize.Width - UiTheme.S(100), y),
                Size = new Size(UiTheme.S(80), UiTheme.S(30))
            };
            Controls.Add(btnCancel);

            AcceptButton = btnSave;
            CancelButton = btnCancel;

            LoadValues();
            Shown += delegate { TitleBarTheme.Apply(Handle); };
        }

        private TextBox AddRow(string labelText, int y, int xLabel, int wLabel, int xInput, int wInput, int hInput)
        {
            var lbl = new Label
            {
                Location = new Point(xLabel, y + UiTheme.S(5)),
                Size = new Size(wLabel, UiTheme.S(22)),
                Text = labelText,
                ForeColor = UiTheme.Text
            };
            Controls.Add(lbl);

            var field = new RoundedField
            {
                Location = new Point(xInput, y),
                Size = new Size(wInput, hInput),
                SurfaceColor = Color.White,
                FillColor = Color.White
            };
            var txt = new TextBox
            {
                BorderStyle = BorderStyle.None,
                BackColor = Color.White,
                Font = UiTheme.Regular9
            };
            int innerH = txt.PreferredHeight;
            int top = Math.Max(0, (hInput - innerH) / 2);
            txt.Location = new Point(UiTheme.S(9), top);
            txt.Width = Math.Max(10, wInput - UiTheme.S(18));
            txt.GotFocus += delegate { field.SetFocused(true); };
            txt.LostFocus += delegate { field.SetFocused(false); };
            field.Controls.Add(txt);
            Controls.Add(field);
            return txt;
        }

        private void LoadValues()
        {
            try
            {
                var cfg = Config.Load();
                _txtSsid.Text = cfg.GetString("ssid");
                _txtPortal.Text = cfg.GetString("portal");
                _txtAcName.Text = cfg.GetString("acName");
                _txtTrigger.Text = cfg.GetString("triggerUrl");
                _chkShutdownLogout.Checked = cfg.GetBool("logoutOnShutdown", true);
                _chkDumpCookies.Checked = cfg.GetBool("dumpCookies", false);
            }
            catch (Exception ex)
            {
                AppLog.WriteErrorLog("加载高级设置失败: " + ex.Message);
            }
        }

        private void OnSaveClick(object sender, EventArgs e)
        {
            try
            {
                var cfg = Config.Load();
                string ssid = _txtSsid.Text.Trim();
                cfg.SetString("ssid", ssid.Length > 0 ? ssid : "CMCC-EDU");
                cfg.SetString("portal", _txtPortal.Text.Trim().TrimEnd('/'));
                cfg.SetString("acName", _txtAcName.Text.Trim());

                string trigger = _txtTrigger.Text.Trim();
                cfg.SetString("triggerUrl", trigger.Length > 0 ? trigger : "http://www.baidu.com/");
                cfg.SetBool("logoutOnShutdown", _chkShutdownLogout.Checked);
                cfg.SetBool("dumpCookies", _chkDumpCookies.Checked);
                cfg.Save();

                Saved = true;
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show("保存设置失败: " + ex.Message, "高级设置", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }
}
