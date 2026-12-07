using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace CmccEdu
{
    internal sealed class UiCheckBox : CheckBox
    {
        private bool _hover;

        public int BoxSize { get; set; }
        public int BoxGap { get; set; }
        public Color SurfaceColor { get; set; }

        public UiCheckBox()
        {
            BoxSize = UiTheme.S(16);
            BoxGap = UiTheme.S(8);
            AutoSize = false;
            Font = UiTheme.Regular9;
            ForeColor = UiTheme.Text;
            Cursor = Cursors.Hand;
            SurfaceColor = UiTheme.Card;
            SetStyle(ControlStyles.UserPaint
                   | ControlStyles.AllPaintingInWmPaint
                   | ControlStyles.OptimizedDoubleBuffer
                   | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.Half;

            using (var bg = new SolidBrush(SurfaceColor.IsEmpty ? BackColor : SurfaceColor))
                g.FillRectangle(bg, ClientRectangle);

            int box = BoxSize;
            float top = (Height - box) / 2f;
            var boxRect = new RectangleF(0.5f, top + 0.5f, box - 1f, box - 1f);

            using (var path = UiTheme.RoundedPath(boxRect, UiTheme.Sf(4f)))
            {
                Color fill = Checked ? UiTheme.Accent : Color.White;
                Color edge = Checked ? UiTheme.Accent
                           : _hover ? Color.FromArgb(156, 163, 175)
                                    : Color.FromArgb(203, 208, 214);

                using (var brush = new SolidBrush(Enabled ? fill : Color.FromArgb(243, 244, 246)))
                    g.FillPath(brush, path);
                using (var pen = new Pen(Enabled ? edge : Color.FromArgb(229, 231, 235), 1f))
                    g.DrawPath(pen, path);
            }

            if (Checked)
            {
                using (var pen = new Pen(Color.White, UiTheme.Sf(1.9f)))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    g.DrawLines(pen, new PointF[]
                    {
                        new PointF(box * 0.28f, top + box * 0.52f),
                        new PointF(box * 0.44f, top + box * 0.72f),
                        new PointF(box * 0.78f, top + box * 0.26f)
                    });
                }
            }

            int textLeft = box + BoxGap;
            TextRenderer.DrawText(
                g, Text, Font,
                new Rectangle(textLeft, 0, Math.Max(0, Width - textLeft), Height),
                Enabled ? ForeColor : Color.FromArgb(156, 163, 175),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnCheckedChanged(EventArgs e) { Invalidate(); base.OnCheckedChanged(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
    }
}
