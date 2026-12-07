using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace CmccEdu
{
    internal sealed class DropDownField : Control
    {
        private readonly List<string> _items = new List<string>();
        private int _index = -1;
        private bool _hover;
        private LayeredMenu _menu;

        public event EventHandler SelectedIndexChanged;

        public int Radius { get; set; }
        public Color SurfaceColor { get; set; }

        public DropDownField()
        {
            Radius = UiTheme.S(8);
            SurfaceColor = UiTheme.Card;
            SetStyle(ControlStyles.UserPaint
                   | ControlStyles.AllPaintingInWmPaint
                   | ControlStyles.OptimizedDoubleBuffer
                   | ControlStyles.ResizeRedraw, true);
            Font = UiTheme.Regular9;
            BackColor = Color.White;
            Cursor = Cursors.Hand;
        }

        public void AddRange(object[] items)
        {
            if (items == null) return;
            foreach (var it in items) _items.Add(it == null ? "" : it.ToString());
            Invalidate();
        }

        public int SelectedIndex
        {
            get { return _index; }
            set
            {
                if (value < -1 || value >= _items.Count) return;
                if (_index == value) return;
                _index = value;
                Invalidate();
                var h = SelectedIndexChanged;
                if (h != null) h(this, EventArgs.Empty);
            }
        }

        public string SelectedText
        {
            get { return (_index >= 0 && _index < _items.Count) ? _items[_index] : ""; }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.Half;

            Color surface = SurfaceColor.IsEmpty
                ? (Parent != null ? Parent.BackColor : Color.White)
                : SurfaceColor;
            using (var bg = new SolidBrush(surface))
                g.FillRectangle(bg, ClientRectangle);

            var rect = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            using (var path = UiTheme.RoundedPath(rect, Radius))
            {
                using (var fill = new SolidBrush(Color.White))
                    g.FillPath(fill, path);
                using (var pen = new Pen(BorderColor(), 1f))
                    g.DrawPath(pen, path);
            }

            float arrowX = Width - UiTheme.Sf(18f);
            float cy = Height / 2f;
            float half = UiTheme.Sf(4f);
            float dy = UiTheme.Sf(2.2f);
            using (var pen = new Pen(UiTheme.Muted, UiTheme.Sf(1.6f)))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                g.DrawLines(pen, new PointF[]
                {
                    new PointF(arrowX, cy - dy),
                    new PointF(arrowX + half, cy + dy),
                    new PointF(arrowX + half * 2f, cy - dy)
                });
            }

            int padL = UiTheme.S(10);
            int padR = UiTheme.S(26);
            var textRect = new Rectangle(padL, 0, Math.Max(0, Width - padL - padR), Height);
            TextRenderer.DrawText(g, SelectedText, Font, textRect, UiTheme.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }

        private Color BorderColor()
        {
            if (Focused) return UiTheme.FocusBorder;
            if (_hover) return Color.FromArgb(199, 203, 207);
            return UiTheme.InputBorder;
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            ShowMenu();
        }

        private void ShowMenu()
        {
            if (_items.Count == 0) return;

            var entries = new List<MenuEntry>();
            for (int i = 0; i < _items.Count; i++)
            {
                int idx = i;
                entries.Add(new MenuEntry
                {
                    Text = _items[i],
                    Checked = (i == _index),
                    Click = delegate { SelectedIndex = idx; }
                });
            }

            if (_menu != null && !_menu.IsDisposed)
            {
                try { _menu.Close(); } catch { }
            }

            _menu = new LayeredMenu(entries);
            _menu.FormClosed += delegate { Invalidate(); };
            _menu.ShowAt(PointToScreen(new Point(0, Height + UiTheme.S(4))));
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _menu != null)
            {
                try { _menu.Dispose(); } catch { }
                _menu = null;
            }
            base.Dispose(disposing);
        }
    }
}
