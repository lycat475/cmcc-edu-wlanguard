using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace CmccEdu
{
    internal static class UiTheme
    {
        public static readonly Color Text = Color.FromArgb(31, 35, 40);
        public static readonly Color Muted = Color.FromArgb(107, 114, 128);
        public static readonly Color Line = Color.FromArgb(232, 235, 239);
        public static readonly Color Ok = Color.FromArgb(5, 150, 105);
        public static readonly Color Warn = Color.FromArgb(217, 119, 6);
        public static readonly Color Bad = Color.FromArgb(220, 38, 38);
        public static readonly Color Card = Color.FromArgb(243, 245, 248);
        public static readonly Color CardEdge = Color.FromArgb(232, 235, 239);
        public static readonly Color Accent = Color.FromArgb(37, 99, 235);
        public static readonly Color AccentHover = Color.FromArgb(29, 78, 216);
        public static readonly Color AccentDown = Color.FromArgb(30, 64, 175);
        public static readonly Color FocusBorder = Color.FromArgb(147, 180, 245);
        public static readonly Color InputBorder = Color.FromArgb(227, 230, 234);

        private static float _scale = -1f;
        private static Font _regular9;
        private static Font _regular10;
        private static Font _bold14;
        private static Font _small8;
        private static Font _small75;
        private static Font _mono14;

        [DllImport("user32.dll")]
        private static extern IntPtr GetDC(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

        [DllImport("gdi32.dll")]
        private static extern int GetDeviceCaps(IntPtr hdc, int nIndex);

        private const int LOGPIXELSX = 88;

        public static float Scale
        {
            get
            {
                if (_scale < 0f)
                {
                    IntPtr dc = IntPtr.Zero;
                    try
                    {
                        dc = GetDC(IntPtr.Zero);
                        int dpi = dc != IntPtr.Zero ? GetDeviceCaps(dc, LOGPIXELSX) : 96;
                        _scale = dpi >= 96 ? dpi / 96f : 1f;
                    }
                    catch
                    {
                        _scale = 1f;
                    }
                    finally
                    {
                        if (dc != IntPtr.Zero) ReleaseDC(IntPtr.Zero, dc);
                    }
                }
                return _scale;
            }
        }

        public static int S(int px)
        {
            return (int)Math.Round(px * Scale);
        }

        public static float Sf(float px)
        {
            return px * Scale;
        }

        public static Font Regular9
        {
            get { return _regular9 ?? (_regular9 = new Font("微软雅黑", 9f)); }
        }

        public static Font Regular10
        {
            get { return _regular10 ?? (_regular10 = new Font("微软雅黑", 10f)); }
        }

        public static Font Bold14
        {
            get { return _bold14 ?? (_bold14 = new Font("微软雅黑", 14f, FontStyle.Bold)); }
        }

        public static Font Small8
        {
            get { return _small8 ?? (_small8 = new Font("微软雅黑", 8f)); }
        }

        public static Font Small75
        {
            get { return _small75 ?? (_small75 = new Font("微软雅黑", 7.5f)); }
        }

        public static Font Mono14
        {
            get { return _mono14 ?? (_mono14 = new Font("Consolas", 14f)); }
        }

        public static void DisposeFonts()
        {
            DisposeFont(ref _regular9);
            DisposeFont(ref _regular10);
            DisposeFont(ref _bold14);
            DisposeFont(ref _small8);
            DisposeFont(ref _small75);
            DisposeFont(ref _mono14);
        }

        private static void DisposeFont(ref Font f)
        {
            if (f != null)
            {
                try { f.Dispose(); } catch { }
                f = null;
            }
        }

        public static GraphicsPath RoundedPath(RectangleF r, float radius)
        {
            var path = new GraphicsPath();
            float d = Math.Min(radius * 2f, Math.Min(r.Width, r.Height));
            if (d <= 2f)
            {
                path.AddRectangle(r);
                return path;
            }
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static GraphicsPath RoundedPath(Rectangle r, float radius)
        {
            return RoundedPath(new RectangleF(r.X, r.Y, r.Width, r.Height), radius);
        }
    }
}
