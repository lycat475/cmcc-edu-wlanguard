using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace CmccEdu
{
    internal enum UiButtonKind
    {
        Primary,
        Secondary,
        Danger
    }

    internal sealed class UiButton : Button
    {
        private bool _hover;
        private bool _down;

        public UiButtonKind Kind { get; set; }
        public int Radius { get; set; }
        public Color SurfaceColor { get; set; }

        public UiButton()
        {
            Kind = UiButtonKind.Secondary;
            Radius = UiTheme.S(8);
            SurfaceColor = UiTheme.Card;
            SetStyle(ControlStyles.UserPaint
                   | ControlStyles.AllPaintingInWmPaint
                   | ControlStyles.OptimizedDoubleBuffer
                   | ControlStyles.ResizeRedraw, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            Font = UiTheme.Regular9;
            Cursor = Cursors.Hand;
            UseVisualStyleBackColor = false;
        }

        private Color BackForState()
        {
            if (!Enabled) return Color.FromArgb(243, 244, 246);
            switch (Kind)
            {
                case UiButtonKind.Primary:
                    return _down ? UiTheme.AccentDown
                         : _hover ? UiTheme.AccentHover
                                  : UiTheme.Accent;
                case UiButtonKind.Danger:
                    return _down ? Color.FromArgb(254, 226, 226)
                         : _hover ? Color.FromArgb(254, 242, 242)
                                  : Color.White;
                default:
                    return _down ? Color.FromArgb(229, 231, 235)
                         : _hover ? Color.FromArgb(243, 244, 246)
                                  : Color.White;
            }
        }

        private Color BorderForState()
        {
            if (!Enabled) return Color.FromArgb(229, 231, 235);
            switch (Kind)
            {
                case UiButtonKind.Primary: return Color.Empty;
                case UiButtonKind.Danger: return Color.FromArgb(252, 205, 205);
                default: return UiTheme.InputBorder;
            }
        }

        private Color TextForState()
        {
            if (!Enabled) return Color.FromArgb(156, 163, 175);
            switch (Kind)
            {
                case UiButtonKind.Primary: return Color.White;
                case UiButtonKind.Danger: return UiTheme.Bad;
                default: return UiTheme.Text;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.Half;

            using (var surface = new SolidBrush(SurfaceColor))
                g.FillRectangle(surface, ClientRectangle);

            var rect = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            using (var path = UiTheme.RoundedPath(rect, Radius))
            {
                using (var brush = new SolidBrush(BackForState()))
                    g.FillPath(brush, path);

                Color border = BorderForState();
                if (border != Color.Empty)
                {
                    using (var pen = new Pen(border, 1f))
                        g.DrawPath(pen, path);
                }
            }

            TextRenderer.DrawText(
                g, Text, Font,
                new Rectangle(0, 0, Width, Height),
                TextForState(),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; _down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs mevent) { _down = true; Invalidate(); base.OnMouseDown(mevent); }
        protected override void OnMouseUp(MouseEventArgs mevent) { _down = false; Invalidate(); base.OnMouseUp(mevent); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
    }
}
