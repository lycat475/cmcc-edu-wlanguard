using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace CmccEdu
{
    internal sealed class DotLabel : Label
    {
        private Color _dot = Color.Gray;

        public int DotSize { get; set; }
        public int DotGap { get; set; }

        public Color DotColor
        {
            get { return _dot; }
            set { _dot = value; Invalidate(); }
        }

        public DotLabel()
        {
            DotSize = UiTheme.S(11);
            DotGap = UiTheme.S(10);
            SetStyle(ControlStyles.UserPaint
                   | ControlStyles.AllPaintingInWmPaint
                   | ControlStyles.OptimizedDoubleBuffer
                   | ControlStyles.ResizeRedraw, true);
        }

        private int TextLeft { get { return DotSize + DotGap + UiTheme.S(4); } }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            using (var bg = new SolidBrush(BackColor))
                g.FillRectangle(bg, ClientRectangle);

            Color dot = DotColor;
            int cy = Height / 2;
            float d = DotSize;
            float hd = d + UiTheme.Sf(4f);
            float dotX = (hd - d) / 2f;

            using (var halo = new SolidBrush(Color.FromArgb(38, dot)))
                g.FillEllipse(halo, 0f, cy - hd / 2f, hd, hd);

            using (var brush = new SolidBrush(dot))
                g.FillEllipse(brush, dotX, cy - d / 2f, d, d);

            int textWidth = Math.Max(0, Width - TextLeft);
            TextRenderer.DrawText(
                g, Text, Font,
                new Rectangle(TextLeft, 0, textWidth, Height),
                Enabled ? ForeColor : Color.Gray,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }

        protected override void OnForeColorChanged(EventArgs e)
        {
            if (_dot == Color.Gray) _dot = ForeColor;
            Invalidate();
            base.OnForeColorChanged(e);
        }
    }
}
