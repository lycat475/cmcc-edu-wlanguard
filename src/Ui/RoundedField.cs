using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace CmccEdu
{
    internal sealed class RoundedField : Panel
    {
        private Color _border = UiTheme.InputBorder;
        private Color _fill = Color.White;
        private bool _focused;

        public int Radius { get; set; }
        public Color SurfaceColor { get; set; }

        public Color FillColor
        {
            get { return _fill; }
            set { _fill = value; Invalidate(); }
        }

        public Color BorderColor
        {
            get { return _focused ? UiTheme.FocusBorder : _border; }
            set { _border = value; Invalidate(); }
        }

        public RoundedField()
        {
            Radius = UiTheme.S(8);
            SurfaceColor = UiTheme.Card;
            SetStyle(ControlStyles.UserPaint
                   | ControlStyles.AllPaintingInWmPaint
                   | ControlStyles.OptimizedDoubleBuffer
                   | ControlStyles.ResizeRedraw, true);
            BackColor = Color.White;
        }

        public void SetFocused(bool on)
        {
            if (_focused == on) return;
            _focused = on;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.Half;

            using (var surface = new SolidBrush(SurfaceColor.IsEmpty ? BackColor : SurfaceColor))
                g.FillRectangle(surface, ClientRectangle);

            var rect = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            using (var path = UiTheme.RoundedPath(rect, Radius))
            {
                using (var brush = new SolidBrush(_fill))
                    g.FillPath(brush, path);
                using (var pen = new Pen(BorderColor, 1f))
                    g.DrawPath(pen, path);
            }
        }
    }
}
