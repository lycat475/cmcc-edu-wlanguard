using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace CmccEdu
{
    internal sealed class ThinScrollBar : Control
    {
        private const uint EM_GETFIRSTVISIBLELINE = 0x00CE;
        private const uint EM_LINESCROLL = 0x00B6;
        private const uint EM_GETLINECOUNT = 0x00BA;

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern IntPtr SendMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        private readonly TextBox _target;
        private float _cachedLineHeight;
        private bool _hover;
        private bool _dragging;
        private int _dragOffset;

        public ThinScrollBar(TextBox target)
        {
            _target = target;
            Width = UiTheme.S(8);
            SetStyle(ControlStyles.UserPaint
                   | ControlStyles.AllPaintingInWmPaint
                   | ControlStyles.OptimizedDoubleBuffer
                   | ControlStyles.ResizeRedraw, true);
            BackColor = Color.White;
            Cursor = Cursors.Default;

            target.TextChanged += delegate { Sync(); };
            target.MouseWheel += delegate { if (IsHandleCreated) BeginInvoke(new Action(Sync)); };
            target.KeyUp += delegate { Sync(); };
            target.Resize += delegate { Sync(); };
            target.FontChanged += delegate { _cachedLineHeight = 0f; Sync(); };
        }

        private float LineHeight
        {
            get
            {
                if (_cachedLineHeight <= 0f)
                {
                    var sz = TextRenderer.MeasureText("汉", _target.Font);
                    _cachedLineHeight = Math.Max(1f, sz.Height);
                }
                return _cachedLineHeight;
            }
        }

        private int TotalLines()
        {
            if (!_target.IsHandleCreated) return 0;
            return (int)SendMessage(_target.Handle, EM_GETLINECOUNT, IntPtr.Zero, IntPtr.Zero);
        }

        private int FirstVisibleLine()
        {
            if (!_target.IsHandleCreated) return 0;
            return (int)SendMessage(_target.Handle, EM_GETFIRSTVISIBLELINE, IntPtr.Zero, IntPtr.Zero);
        }

        private int VisibleLines()
        {
            int n = (int)(_target.ClientSize.Height / LineHeight);
            return Math.Max(1, n);
        }

        public void Sync()
        {
            Visible = TotalLines() > VisibleLines();
            Invalidate();
        }

        private RectangleF Track()
        {
            return new RectangleF(0, 2, Width, Math.Max(1, Height - 4));
        }

        private RectangleF Thumb()
        {
            var track = Track();
            int total = Math.Max(1, TotalLines());
            int visible = VisibleLines();
            if (total <= visible) return track;

            float ratio = (float)visible / total;
            float thumbH = Math.Max(UiTheme.Sf(24f), track.Height * ratio);
            float maxTop = track.Height - thumbH;

            int first = FirstVisibleLine();
            float progress = total - visible <= 0 ? 0f : (float)first / (total - visible);
            if (progress < 0f) progress = 0f;
            if (progress > 1f) progress = 1f;

            return new RectangleF(track.X, track.Y + maxTop * progress, track.Width, thumbH);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            using (var bg = new SolidBrush(BackColor))
                g.FillRectangle(bg, ClientRectangle);

            if (!Visible) return;

            var thumb = Thumb();
            Color color = _dragging ? Color.FromArgb(120, 126, 134)
                        : _hover ? Color.FromArgb(160, 166, 174)
                                 : Color.FromArgb(205, 210, 216);

            using (var path = UiTheme.RoundedPath(thumb, Width / 2f))
            using (var brush = new SolidBrush(color))
                g.FillPath(brush, path);
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            var thumb = Thumb();
            if (thumb.Contains(e.Location))
            {
                _dragging = true;
                _dragOffset = (int)(e.Y - thumb.Y);
            }
            else
            {
                _dragging = true;
                _dragOffset = (int)(thumb.Height / 2);
                DragTo(e.Y);
            }
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_dragging) DragTo(e.Y);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            _dragging = false;
            Invalidate();
        }

        private void DragTo(int mouseY)
        {
            var track = Track();
            float thumbH = Thumb().Height;
            float maxTop = track.Height - thumbH;
            if (maxTop <= 0) return;

            float top = mouseY - _dragOffset - track.Y;
            if (top < 0) top = 0;
            if (top > maxTop) top = maxTop;

            float progress = top / maxTop;
            int total = TotalLines();
            int visible = VisibleLines();
            int maxFirst = Math.Max(0, total - visible);
            int wantFirst = (int)Math.Round(progress * maxFirst);

            int delta = wantFirst - FirstVisibleLine();
            if (delta != 0)
                SendMessage(_target.Handle, EM_LINESCROLL, IntPtr.Zero, (IntPtr)delta);

            Invalidate();
        }
    }
}
