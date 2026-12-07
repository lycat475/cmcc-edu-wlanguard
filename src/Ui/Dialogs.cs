using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace CmccEdu
{
    internal sealed class InputDialog : Form
    {
        private readonly TextBox _txt;
        private Image _captchaImg;
        public string Value { get; private set; }

        private InputDialog(string title, string hint, bool showImage, byte[] image, bool isSms)
        {
            Text = title;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            TopMost = true;
            BackColor = Color.White;
            Font = UiTheme.Regular9;
            ForeColor = UiTheme.Text;
            ClientSize = new Size(UiTheme.S(showImage ? 400 : 380), UiTheme.S(showImage ? 268 : 178));
            ShowInTaskbar = true;

            int y = UiTheme.S(16);
            int pad = UiTheme.S(16);
            int contentW = ClientSize.Width - pad * 2;

            var lblHint = new Label
            {
                Location = new Point(pad, y),
                Size = new Size(contentW, UiTheme.S(24)),
                Text = hint,
                ForeColor = UiTheme.Text
            };
            Controls.Add(lblHint);
            y += UiTheme.S(26);

            if (isSms)
            {
                var lblValid = new Label
                {
                    Location = new Point(pad, y),
                    Size = new Size(contentW, UiTheme.S(20)),
                    Text = "短信验证码通常 15 分钟内有效",
                    ForeColor = UiTheme.Muted
                };
                Controls.Add(lblValid);
                y += UiTheme.S(24);
            }

            if (showImage && image != null)
            {
                var pic = new PictureBox
                {
                    Location = new Point(pad, y),
                    Size = new Size(contentW, UiTheme.S(70)),
                    BorderStyle = BorderStyle.FixedSingle,
                    SizeMode = PictureBoxSizeMode.CenterImage
                };
                try
                {
                    using (var ms = new MemoryStream(image))
                    using (var tmp = Image.FromStream(ms))
                    {
                        _captchaImg = new Bitmap(tmp);
                        pic.Image = _captchaImg;
                    }
                }
                catch (Exception ex)
                {
                    AppLog.WriteErrorLog("验证码图片解码失败: " + ex.Message);
                }
                Controls.Add(pic);
                y += UiTheme.S(78);
            }

            int inputW = UiTheme.S(172);
            int inputX = (ClientSize.Width - inputW) / 2;
            var field = new RoundedField
            {
                Location = new Point(inputX, y),
                Size = new Size(inputW, UiTheme.S(36)),
                SurfaceColor = Color.White,
                FillColor = Color.White
            };
            _txt = new TextBox
            {
                BorderStyle = BorderStyle.None,
                TextAlign = HorizontalAlignment.Center,
                Font = UiTheme.Mono14,
                MaxLength = isSms ? 8 : 6,
                Location = new Point(UiTheme.S(8), UiTheme.S(6)),
                Width = inputW - UiTheme.S(16)
            };
            _txt.GotFocus += delegate { field.SetFocused(true); };
            _txt.LostFocus += delegate { field.SetFocused(false); };
            field.Controls.Add(_txt);
            Controls.Add(field);
            y += UiTheme.S(48);

            int btnW = UiTheme.S(82);
            int btnH = UiTheme.S(30);
            int gap = UiTheme.S(8);
            var ok = new UiButton
            {
                Text = "确定",
                DialogResult = DialogResult.OK,
                Kind = UiButtonKind.Primary,
                SurfaceColor = Color.White,
                Location = new Point(inputX, y),
                Size = new Size(btnW, btnH)
            };
            var cancel = new UiButton
            {
                Text = "取消",
                DialogResult = DialogResult.Cancel,
                Kind = UiButtonKind.Secondary,
                SurfaceColor = Color.White,
                Location = new Point(inputX + btnW + gap, y),
                Size = new Size(btnW, btnH)
            };
            Controls.Add(ok);
            Controls.Add(cancel);
            AcceptButton = ok;
            CancelButton = cancel;

            Shown += delegate
            {
                TitleBarTheme.Apply(Handle);
                _txt.Focus();
            };
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (DialogResult == DialogResult.OK) Value = _txt.Text.Trim();
            base.OnFormClosed(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _captchaImg != null)
            {
                _captchaImg.Dispose();
                _captchaImg = null;
            }
            base.Dispose(disposing);
        }

        public static string Ask(string title, string hint, bool isSms, bool showImage = false, byte[] image = null)
        {
            using (var dlg = new InputDialog(title, hint, showImage, image, isSms))
            {
                return dlg.ShowDialog() == DialogResult.OK ? dlg.Value : null;
            }
        }
    }

    internal sealed class FormPrompter : ILoginPrompter
    {
        private readonly Form _owner;

        public FormPrompter(Form owner)
        {
            _owner = owner;
        }

        public string AskCode(string hint, bool isSms)
        {
            if (_owner.IsDisposed) return null;
            return (string)_owner.Invoke(new Func<string>(delegate
            {
                return InputDialog.Ask(
                    isSms ? "输入短信验证码" : "输入图形验证码",
                    string.IsNullOrWhiteSpace(hint)
                        ? (isSms ? "请输入手机收到的短信验证码" : "请输入图片中的验证码")
                        : hint,
                    isSms);
            }));
        }

        public string AskCaptcha(byte[] imageBytes)
        {
            if (_owner.IsDisposed) return null;
            return (string)_owner.Invoke(new Func<string>(delegate
            {
                return InputDialog.Ask("输入图形验证码", "请输入图片中的验证码", false, true, imageBytes);
            }));
        }
    }
}
