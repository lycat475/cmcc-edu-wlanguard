using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace CmccEdu
{
    internal sealed class MenuEntry
    {
        public string Text;
        public bool IsSeparator;
        public bool Checked;
        public Action Click;

        public static MenuEntry Sep()
        {
            return new MenuEntry { IsSeparator = true };
        }
    }

    internal sealed class LayeredMenu : Form
    {
        private const int WS_EX_LAYERED = 0x00080000;
        private const int ULW_ALPHA = 0x00000002;
        private const byte AC_SRC_ALPHA = 0x01;

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT { public int X, Y; }

        [StructLayout(LayoutKind.Sequential)]
        private struct SIZE { public int cx, cy; }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct BLENDFUNCTION
        {
            public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst,
            ref POINT pptDst, ref SIZE psize, IntPtr hdcSrc, ref POINT pptSrc,
            int crKey, ref BLENDFUNCTION pblend, int dwFlags);

        [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hWnd, IntPtr hdc);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr hdc);
        [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr hdc);
        [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr hdc, IntPtr h);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr h);

        private readonly List<MenuEntry> _entries = new List<MenuEntry>();
        private readonly int _rowHeight;
        private readonly int _sepHeight;
        private readonly int _padY;
        private readonly int _padX;
        private readonly int _checkW;
        private readonly float _radius;
        private readonly int _width;
        private readonly int _height;
        private readonly bool _hasCheck;

        private int _hover = -1;
        private Timer _closeWatch;
        private bool _armed;

        public LayeredMenu(IEnumerable<MenuEntry> entries)
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            AutoScaleMode = AutoScaleMode.None;

            _rowHeight = UiTheme.S(30);
            _sepHeight = UiTheme.S(11);
            _padY = UiTheme.S(6);
            _padX = UiTheme.S(14);
            _checkW = UiTheme.S(22);
            _radius = UiTheme.Sf(8f);

            foreach (var e in entries) _entries.Add(e);
            foreach (var e in _entries)
            {
                if (!e.IsSeparator && e.Checked) { _hasCheck = true; break; }
            }

            int textW = 0;
            using (var bmp = new Bitmap(1, 1))
            using (var g = Graphics.FromImage(bmp))
            {
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                foreach (var e in _entries)
                {
                    if (e.IsSeparator) continue;
                    var sz = g.MeasureString(e.Text, UiTheme.Regular10);
                    int w = (int)Math.Ceiling(sz.Width);
                    if (w > textW) textW = w;
                }
            }

            int contentW = _padX * 2 + textW + UiTheme.S(10) + (_hasCheck ? _checkW : 0);
            _width = Math.Max(UiTheme.S(144), contentW);

            int h = _padY * 2;
            foreach (var e in _entries) h += e.IsSeparator ? _sepHeight : _rowHeight;
            _height = h;
            Size = new Size(_width, _height);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= WS_EX_LAYERED;
                return cp;
            }
        }

        protected override bool ShowWithoutActivation { get { return false; } }

        public void ShowAt(Point screenPoint)
        {
            var wa = Screen.FromPoint(screenPoint).WorkingArea;
            int x = Math.Min(screenPoint.X, wa.Right - _width);
            int y = Math.Min(screenPoint.Y, wa.Bottom - _height);
            if (x < wa.Left) x = wa.Left;
            if (y < wa.Top) y = wa.Top;

            Location = new Point(x, y);
            Show();
            Render();

            try { Activate(); SetForegroundWindow(Handle); }
            catch { }

            _closeWatch = new Timer { Interval = 80 };
            _closeWatch.Tick += delegate
            {
                if (Control.MouseButtons == MouseButtons.None) { _armed = true; return; }
                if (!_armed) return;
                if (Bounds.Contains(Cursor.Position)) return;
                Close();
            };
            _closeWatch.Start();
        }

        private void Render()
        {
            using (var bmp = new Bitmap(_width, _height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb))
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    g.Clear(Color.Transparent);

                    using (var path = UiTheme.RoundedPath(new RectangleF(0.5f, 0.5f, _width - 1f, _height - 1f), _radius))
                    {
                        using (var fill = new SolidBrush(Color.White))
                            g.FillPath(fill, path);
                        using (var pen = new Pen(UiTheme.InputBorder, 1f))
                            g.DrawPath(pen, path);
                    }

                    float y = _padY;
                    for (int i = 0; i < _entries.Count; i++)
                    {
                        var e = _entries[i];
                        if (e.IsSeparator)
                        {
                            using (var pen = new Pen(UiTheme.Line, 1f))
                                g.DrawLine(pen, UiTheme.Sf(12f), y + _sepHeight / 2f, _width - UiTheme.Sf(12f), y + _sepHeight / 2f);
                            y += _sepHeight;
                            continue;
                        }

                        if (i == _hover)
                        {
                            using (var hp = UiTheme.RoundedPath(
                                new RectangleF(UiTheme.Sf(4.5f), y + 1f, _width - UiTheme.Sf(9f), _rowHeight - 2f), UiTheme.Sf(6f)))
                            using (var hb = new SolidBrush(Color.FromArgb(239, 244, 255)))
                                g.FillPath(hb, hp);
                        }

                        float tx = _padX + (_hasCheck ? _checkW : 0);
                        if (_hasCheck && e.Checked)
                        {
                            float cx = _padX + UiTheme.Sf(3f);
                            float cy = y + _rowHeight / 2f;
                            using (var pen = new Pen(UiTheme.Accent, UiTheme.Sf(1.7f)))
                            {
                                pen.StartCap = LineCap.Round;
                                pen.EndCap = LineCap.Round;
                                g.DrawLines(pen, new PointF[]
                                {
                                    new PointF(cx, cy),
                                    new PointF(cx + UiTheme.Sf(3.8f), cy + UiTheme.Sf(3.6f)),
                                    new PointF(cx + UiTheme.Sf(9.2f), cy - UiTheme.Sf(4.2f))
                                });
                            }
                        }

                        var textSize = g.MeasureString(e.Text, UiTheme.Regular10);
                        float ty = y + (_rowHeight - textSize.Height) / 2f;
                        using (var tb = new SolidBrush(UiTheme.Text))
                            g.DrawString(e.Text, UiTheme.Regular10, tb, new PointF(tx, ty));

                        y += _rowHeight;
                    }
                }

                ApplyLayered(bmp);
            }
        }

        private void ApplyLayered(Bitmap bmp)
        {
            IntPtr screenDc = GetDC(IntPtr.Zero);
            IntPtr memDc = CreateCompatibleDC(screenDc);
            IntPtr hBitmap = bmp.GetHbitmap(Color.FromArgb(0));
            IntPtr oldBitmap = SelectObject(memDc, hBitmap);

            try
            {
                var size = new SIZE { cx = bmp.Width, cy = bmp.Height };
                var src = new POINT { X = 0, Y = 0 };
                var dst = new POINT { X = Left, Y = Top };
                var blend = new BLENDFUNCTION
                {
                    BlendOp = 0,
                    BlendFlags = 0,
                    SourceConstantAlpha = 255,
                    AlphaFormat = AC_SRC_ALPHA
                };
                UpdateLayeredWindow(Handle, screenDc, ref dst, ref size, memDc, ref src, 0, ref blend, ULW_ALPHA);
            }
            finally
            {
                SelectObject(memDc, oldBitmap);
                DeleteObject(hBitmap);
                DeleteDC(memDc);
                ReleaseDC(IntPtr.Zero, screenDc);
            }
        }

        private int IndexAt(int clientY)
        {
            float y = _padY;
            for (int i = 0; i < _entries.Count; i++)
            {
                float h = _entries[i].IsSeparator ? _sepHeight : _rowHeight;
                if (clientY >= y && clientY < y + h)
                    return _entries[i].IsSeparator ? -1 : i;
                y += h;
            }
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int idx = IndexAt(e.Y);
            if (idx != _hover) { _hover = idx; Render(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hover != -1) { _hover = -1; Render(); }
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            int idx = IndexAt(e.Y);
            if (idx < 0 || idx >= _entries.Count) { Close(); return; }

            var entry = _entries[idx];
            Close();
            if (entry.Click != null) entry.Click();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape) { Close(); return; }

            if (e.KeyCode == Keys.Down || e.KeyCode == Keys.Up)
            {
                bool hasItem = false;
                foreach (var it in _entries) { if (!it.IsSeparator) { hasItem = true; break; } }
                if (!hasItem) return;

                int dir = e.KeyCode == Keys.Down ? 1 : -1;
                int idx = _hover;
                int guard = 0;
                do
                {
                    idx += dir;
                    if (idx < 0) idx = _entries.Count - 1;
                    if (idx >= _entries.Count) idx = 0;
                    if (++guard > _entries.Count * 2) return;
                }
                while (_entries[idx].IsSeparator);

                _hover = idx;
                Render();
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Enter && _hover >= 0 && _hover < _entries.Count)
            {
                var entry = _entries[_hover];
                Close();
                if (entry.Click != null) entry.Click();
                e.Handled = true;
            }
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            Close();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _closeWatch != null)
            {
                _closeWatch.Stop();
                _closeWatch.Dispose();
                _closeWatch = null;
            }
            base.Dispose(disposing);
        }
    }
}
