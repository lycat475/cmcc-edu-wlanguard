using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;

namespace CmccEdu
{
    internal static class IconFactory
    {
        private const string EmbeddedResourceName = "CmccEdu.app.ico";

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool DestroyIcon(IntPtr hIcon);

        private sealed class CachedIconEntry
        {
            public Icon ManagedIcon;
            public IntPtr NativeHandle;
        }

        private static readonly object Gate = new object();
        private static readonly Dictionary<string, CachedIconEntry> IconCache = new Dictionary<string, CachedIconEntry>();

        private static Rectangle _content = Rectangle.Empty;
        private static Bitmap _source;

        public static readonly Color DotOk = Color.FromArgb(52, 199, 89);
        public static readonly Color DotWarn = Color.FromArgb(255, 159, 10);
        public static readonly Color DotBad = Color.FromArgb(255, 69, 58);
        public static readonly Color DotIdle = Color.FromArgb(175, 175, 175);

        private static Bitmap Source
        {
            get
            {
                lock (Gate)
                {
                    if (_source == null)
                    {
                        _source = LoadSourceBitmap();
                        _content = ComputeContentRect(_source);
                    }
                    return _source;
                }
            }
        }

        private static Bitmap LoadSourceBitmap()
        {
            try
            {
                var asm = Assembly.GetExecutingAssembly();
                using (var stream = asm.GetManifestResourceStream(EmbeddedResourceName))
                {
                    if (stream != null)
                    {
                        using (var icon = new Icon(stream, 256, 256))
                            return icon.ToBitmap();
                    }
                }
            }
            catch { }

            try
            {
                string diskPath = Path.Combine(AppEnv.Root, "assets", "app.ico");
                if (File.Exists(diskPath))
                {
                    using (var raw = Image.FromFile(diskPath))
                    {
                        var copy = new Bitmap(raw.Width, raw.Height, PixelFormat.Format32bppArgb);
                        using (var g = Graphics.FromImage(copy))
                        {
                            g.Clear(Color.Transparent);
                            g.DrawImage(raw, 0, 0, raw.Width, raw.Height);
                        }
                        return copy;
                    }
                }
            }
            catch { }

            return CreateFallbackWifiBitmap();
        }

        private static Bitmap CreateFallbackWifiBitmap()
        {
            var bmp = new Bitmap(64, 64, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                using (var pen = new Pen(UiTheme.Accent, 5f))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    g.DrawArc(pen, 8, 12, 48, 48, 225, 90);
                    g.DrawArc(pen, 18, 22, 28, 28, 225, 90);
                }
                using (var br = new SolidBrush(UiTheme.Accent))
                {
                    g.FillEllipse(br, 27, 42, 10, 10);
                }
            }
            return bmp;
        }

        private static Rectangle ComputeContentRect(Bitmap bmp)
        {
            int minX = bmp.Width, minY = bmp.Height, maxX = -1, maxY = -1;
            for (int y = 0; y < bmp.Height; y++)
            {
                for (int x = 0; x < bmp.Width; x++)
                {
                    if (bmp.GetPixel(x, y).A <= 8) continue;
                    if (x < minX) minX = x;
                    if (y < minY) minY = y;
                    if (x > maxX) maxX = x;
                    if (y > maxY) maxY = y;
                }
            }
            if (maxX < 0) return new Rectangle(0, 0, bmp.Width, bmp.Height);
            return new Rectangle(minX, minY, maxX - minX + 1, maxY - minY + 1);
        }

        public static Bitmap CreateBitmap(int size, Color? dot)
        {
            var src = Source;
            var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.HighQuality;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.Clear(Color.Transparent);

                double scale = Math.Min((double)size / _content.Width, (double)size / _content.Height);
                int w = Math.Max(1, (int)Math.Round(_content.Width * scale));
                int h = Math.Max(1, (int)Math.Round(_content.Height * scale));
                int x = (size - w) / 2;
                int y = (size - h) / 2;

                g.DrawImage(src, new Rectangle(x, y, w, h), _content, GraphicsUnit.Pixel);

                if (dot.HasValue)
                {
                    int d = Math.Max(4, (int)Math.Round(size * 0.24));
                    using (var brush = new SolidBrush(dot.Value))
                        g.FillEllipse(brush, size - d, 0, d, d);
                }
            }
            return bmp;
        }

        public static Icon CreateIcon(int size, Color? dot = null)
        {
            string key = size + "|" + (dot.HasValue ? dot.Value.ToArgb().ToString() : "none");
            lock (Gate)
            {
                CachedIconEntry cached;
                if (IconCache.TryGetValue(key, out cached) && cached != null) return cached.ManagedIcon;

                using (var bmp = CreateBitmap(size, dot))
                {
                    IntPtr hIcon = bmp.GetHicon();
                    var icon = Icon.FromHandle(hIcon);
                    IconCache[key] = new CachedIconEntry
                    {
                        ManagedIcon = icon,
                        NativeHandle = hIcon
                    };
                    return icon;
                }
            }
        }

        public static void ReleaseAll()
        {
            lock (Gate)
            {
                foreach (var entry in IconCache.Values)
                {
                    if (entry == null) continue;
                    try { if (entry.ManagedIcon != null) entry.ManagedIcon.Dispose(); } catch { }
                    try { if (entry.NativeHandle != IntPtr.Zero) DestroyIcon(entry.NativeHandle); } catch { }
                }
                IconCache.Clear();

                if (_source != null)
                {
                    try { _source.Dispose(); } catch { }
                    _source = null;
                }
            }
        }
    }
}
