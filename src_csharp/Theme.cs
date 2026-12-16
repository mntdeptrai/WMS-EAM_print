using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;

namespace WmsNative
{
    public static class Theme
    {
        public static readonly Color Ground = Color.FromArgb(246, 244, 238);
        public static readonly Color Surface = Color.White;
        public static readonly Color SurfaceTint = Color.FromArgb(250, 249, 245);
        public static readonly Color Hairline = Color.FromArgb(229, 226, 217);
        public static readonly Color InputBorder = Color.FromArgb(208, 204, 192);
        public static readonly Color Ink = Color.FromArgb(22, 27, 38);
        public static readonly Color Muted = Color.FromArgb(68, 77, 94);
        public static readonly Color Faint = Color.FromArgb(98, 107, 124);

        public static readonly Color Rail = Color.White;
        public static readonly Color RailText = Color.FromArgb(22, 27, 38);
        public static readonly Color RailHover = Color.FromArgb(245, 245, 247);
        public static readonly Color RailActive = Color.FromArgb(22, 27, 38);
        public static readonly Color RailActiveText = Color.White;
        public static readonly Color RailHairline = Color.FromArgb(229, 226, 217);

        public static readonly Color Accent = Color.FromArgb(37, 99, 235);
        public static readonly Color AccentHover = Color.FromArgb(29, 78, 216);
        public static readonly Color AccentPress = Color.FromArgb(30, 64, 175);
        public static readonly Color AccentSoft = Color.FromArgb(232, 239, 254);

        public static readonly Color Success = Color.FromArgb(21, 128, 61);
        public static readonly Color SuccessSoft = Color.FromArgb(225, 244, 232);
        public static readonly Color Warn = Color.FromArgb(166, 73, 7);
        public static readonly Color WarnSoft = Color.FromArgb(253, 240, 221);
        public static readonly Color Danger = Color.FromArgb(185, 28, 28);
        public static readonly Color DangerSoft = Color.FromArgb(252, 233, 233);

        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
        private static extern int AddFontResourceEx(string lpszFilename, uint fl, IntPtr pdv);

        private static readonly PrivateFontCollection _privateFonts = new PrivateFontCollection();
        private static readonly bool _hasInter = LoadBundledFonts();

        private static bool LoadBundledFonts()
        {
            bool loaded = false;
            try
            {
                string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "fonts");
                if (!Directory.Exists(dir)) return false;
                string[] files = Directory.GetFiles(dir, "*.ttf");
                for (int i = 0; i < files.Length; i++)
                {
                    try
                    {
                        AddFontResourceEx(files[i], 0x10u, IntPtr.Zero);
                        _privateFonts.AddFontFile(files[i]);
                        loaded = true;
                    }
                    catch
                    {
                    }
                }
            }
            catch
            {
            }
            return loaded;
        }

        private static float ComputeFontScale()
        {
            try
            {
                var wa = System.Windows.Forms.Screen.PrimaryScreen.WorkingArea;
                float dpi = 1f;
                using (var g = Graphics.FromHwnd(IntPtr.Zero))
                {
                    dpi = Math.Max(1f, g.DpiX / 96f);
                }
                float logicalW = wa.Width / dpi;
                float logicalH = wa.Height / dpi;
                if (logicalW <= 1280f || logicalH <= 720f) return 0.86f;
                if (logicalW <= 1440f || logicalH <= 820f) return 0.93f;
            }
            catch
            {
            }
            return 1f;
        }

        private static readonly float FontScale = ComputeFontScale();
        private static Font MakeFont(string family, float pt, FontStyle style)
        {
            float scaledPt = Math.Max(8f, pt * FontScale);
            if (_hasInter)
            {
                try
                {
                    var fams = _privateFonts.Families;
                    for (int i = 0; i < fams.Length; i++)
                    {
                        if (string.Equals(fams[i].Name, family, StringComparison.OrdinalIgnoreCase))
                        {
                            return new Font(fams[i], scaledPt, style);
                        }
                    }
                }
                catch
                {
                }
            }
            string fallback = family.IndexOf("SemiBold", StringComparison.OrdinalIgnoreCase) >= 0 || family.IndexOf("Medium", StringComparison.OrdinalIgnoreCase) >= 0
                ? "Segoe UI Semibold"
                : "Segoe UI";
            return new Font(fallback, scaledPt, style);
        }

        public static readonly Font Body = MakeFont("Inter", 10.5f, FontStyle.Regular);
        public static readonly Font BodyStrong = MakeFont("Inter Medium", 10.5f, FontStyle.Regular);
        public static readonly Font Small = MakeFont("Inter", 9.5f, FontStyle.Regular);
        public static readonly Font Label = MakeFont("Inter SemiBold", 9.75f, FontStyle.Regular);
        public static readonly Font Caption = MakeFont("Inter", 9f, FontStyle.Regular);
        public static readonly Font Heading = MakeFont("Inter SemiBold", 13.5f, FontStyle.Regular);
        public static readonly Font Title = MakeFont("Inter SemiBold", 15f, FontStyle.Regular);
        public static readonly Font Figure = MakeFont("Inter", 18f, FontStyle.Bold);
        public static readonly Font Total = MakeFont("Inter", 21f, FontStyle.Bold);
        public static readonly Font Mono = new Font("Consolas", Math.Max(8f, 10.5f * FontScale), FontStyle.Regular);
    }

    public static class Gfx
    {
        public static GraphicsPath Round(RectangleF rect, float radius)
        {
            var path = new GraphicsPath();
            float d = Math.Min(radius * 2f, Math.Min(rect.Width, rect.Height));
            if (d <= 0.5f)
            {
                path.AddRectangle(rect);
                return path;
            }
            path.AddArc(rect.X, rect.Y, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static void Smooth(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.CompositingQuality = CompositingQuality.HighQuality;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        }

        public static Bitmap ResizeSmooth(Image src, int w, int h)
        {
            if (src == null || w <= 0 || h <= 0) return null;
            Image cur = new Bitmap(src);
            bool ownCur = true;
            try
            {
                while (cur.Width / 2 >= w && cur.Height / 2 >= h)
                {
                    int nw = Math.Max(w, cur.Width / 2);
                    int nh = Math.Max(h, cur.Height / 2);
                    var next = new Bitmap(nw, nh, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                    using (var g = Graphics.FromImage(next))
                    {
                        Smooth(g);
                        g.DrawImage(cur, new Rectangle(0, 0, nw, nh));
                    }
                    if (ownCur) cur.Dispose();
                    cur = next;
                    ownCur = true;
                }
                var finalBmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(finalBmp))
                {
                    Smooth(g);
                    g.DrawImage(cur, new Rectangle(0, 0, w, h));
                }
                return finalBmp;
            }
            finally
            {
                if (ownCur) cur.Dispose();
            }
        }

        public static Bitmap CreateRoundedBadge(Image logo, int size, float radius, float insetPx)
        {
            int ss = 4;
            int big = Math.Max(4, size * ss);
            var bigBmp = new Bitmap(big, big, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bigBmp))
            {
                g.Clear(Color.Transparent);
                Smooth(g);
                using (var path = Round(new RectangleF(0.5f, 0.5f, big - 1f, big - 1f), radius * ss))
                using (var white = new SolidBrush(Color.White))
                {
                    g.FillPath(white, path);
                }
                int inset = (int)Math.Round(insetPx * ss);
                int iconW = Math.Max(4, big - inset * 2);
                using (var iconMip = ResizeSmooth(logo, iconW, iconW))
                {
                    if (iconMip != null)
                    {
                        g.DrawImage(iconMip, new Rectangle(inset, inset, iconW, iconW));
                    }
                }
            }
            var outBmp = ResizeSmooth(bigBmp, size, size);
            bigBmp.Dispose();
            return outBmp;
        }

        public static void FillRoundedRectSS(Graphics target, RectangleF rect, float radius, Color fill, Color border, float borderWidth = 1f)
        {
            if (rect.Width <= 0f || rect.Height <= 0f) return;
            var prevSmoothing = target.SmoothingMode;
            var prevPixelOffset = target.PixelOffsetMode;
            target.SmoothingMode = SmoothingMode.AntiAlias;
            target.PixelOffsetMode = PixelOffsetMode.HighQuality;
            try
            {
                using (var path = Round(rect, radius))
                {
                    if (fill != Color.Transparent)
                    {
                        using (var brush = new SolidBrush(fill)) target.FillPath(brush, path);
                    }
                    if (border != Color.Transparent)
                    {
                        using (var pen = new Pen(border, borderWidth)) target.DrawPath(pen, path);
                    }
                }
            }
            finally
            {
                target.SmoothingMode = prevSmoothing;
                target.PixelOffsetMode = prevPixelOffset;
            }
        }

        public static void DrawRoundedImage(Graphics g, Image image, RectangleF destRect, float radius, bool cover)
        {
            if (image == null || destRect.Width <= 0f || destRect.Height <= 0f) return;
            int dstW = Math.Max(1, (int)Math.Round(destRect.Width));
            int dstH = Math.Max(1, (int)Math.Round(destRect.Height));
            float srcW = Math.Max(1f, image.Width);
            float srcH = Math.Max(1f, image.Height);
            float scaleX = dstW / srcW;
            float scaleY = dstH / srcH;
            float scale = cover ? Math.Max(scaleX, scaleY) : Math.Min(scaleX, scaleY);
            int fitW = Math.Max(1, (int)Math.Round(srcW * scale));
            int fitH = Math.Max(1, (int)Math.Round(srcH * scale));
            using (var resized = ResizeSmooth(image, fitW, fitH))
            {
                if (resized == null) return;
                float drawX = destRect.X + (destRect.Width - fitW) / 2f;
                float drawY = destRect.Y + (destRect.Height - fitH) / 2f;
                using (var path = Round(destRect, radius))
                using (var tex = new TextureBrush(resized, WrapMode.Clamp))
                using (var matrix = new Matrix())
                {
                    matrix.Translate(drawX, drawY);
                    tex.Transform = matrix;
                    g.FillPath(tex, path);
                }
            }
        }

        public static void DrawSmoothText(Graphics g, string text, Font font, RectangleF bounds, Color color, StringAlignment align = StringAlignment.Near, StringAlignment lineAlign = StringAlignment.Center, bool darkBackground = false)
        {
            if (string.IsNullOrEmpty(text) || bounds.Width <= 0f || bounds.Height <= 0f) return;
            var prevHint = g.TextRenderingHint;
            g.TextRenderingHint = darkBackground ? TextRenderingHint.AntiAliasGridFit : TextRenderingHint.ClearTypeGridFit;
            using (var brush = new SolidBrush(color))
            using (var fmt = new StringFormat(StringFormatFlags.NoWrap))
            {
                fmt.Alignment = align;
                fmt.LineAlignment = lineAlign;
                fmt.Trimming = StringTrimming.EllipsisCharacter;
                g.DrawString(text, font, brush, bounds, fmt);
            }
            g.TextRenderingHint = prevHint;
        }

        public static Color Blend(Color from, Color to, float t)
        {
            return Color.FromArgb(
                (int)(from.R + (to.R - from.R) * t),
                (int)(from.G + (to.G - from.G) * t),
                (int)(from.B + (to.B - from.B) * t));
        }
    }

    public static class Icons
    {
        public static void Draw(Graphics g, string name, RectangleF box, Color color, float stroke = 2f)
        {
            var state = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float s = Math.Min(box.Width, box.Height) / 24f;
            g.TranslateTransform(box.X + (box.Width - 24f * s) / 2f, box.Y + (box.Height - 24f * s) / 2f);
            g.ScaleTransform(s, s);
            using (var pen = new Pen(color, stroke))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                switch (name)
                {
                    case "bag":
                        using (var body = Gfx.Round(new RectangleF(4, 8, 16, 13), 2.5f)) g.DrawPath(pen, body);
                        g.DrawArc(pen, 8f, 3.5f, 8f, 9f, 180, 180);
                        break;
                    case "box":
                        g.DrawPolygon(pen, new[] { new PointF(12, 2.8f), new PointF(20, 7.4f), new PointF(20, 16.6f), new PointF(12, 21.2f), new PointF(4, 16.6f), new PointF(4, 7.4f) });
                        g.DrawLines(pen, new[] { new PointF(4, 7.4f), new PointF(12, 12), new PointF(20, 7.4f) });
                        g.DrawLine(pen, 12, 12, 12, 21.2f);
                        break;
                    case "inbound":
                        g.DrawLines(pen, new[] { new PointF(4, 14), new PointF(4, 20), new PointF(20, 20), new PointF(20, 14) });
                        g.DrawLine(pen, 12, 3, 12, 15);
                        g.DrawLines(pen, new[] { new PointF(7.5f, 10.5f), new PointF(12, 15), new PointF(16.5f, 10.5f) });
                        break;
                    case "outbound":
                        g.DrawLines(pen, new[] { new PointF(4, 14), new PointF(4, 20), new PointF(20, 20), new PointF(20, 14) });
                        g.DrawLine(pen, 12, 15, 12, 3);
                        g.DrawLines(pen, new[] { new PointF(7.5f, 7.5f), new PointF(12, 3), new PointF(16.5f, 7.5f) });
                        break;
                    case "pin":
                        using (var p = new GraphicsPath())
                        {
                            p.AddArc(6f, 3f, 12f, 12f, 140, 260);
                            p.AddLine(16.6f, 12.9f, 12f, 21f);
                            p.AddLine(12f, 21f, 7.4f, 12.9f);
                            p.CloseFigure();
                            g.DrawPath(pen, p);
                        }
                        g.DrawEllipse(pen, 10f, 7f, 4f, 4f);
                        break;
                    case "bars":
                        g.DrawLine(pen, 5, 20, 5, 12);
                        g.DrawLine(pen, 12, 20, 12, 5);
                        g.DrawLine(pen, 19, 20, 19, 9);
                        break;
                    case "chart":
                        g.DrawLine(pen, 4, 19, 20, 19);
                        g.DrawLine(pen, 5, 15, 10, 10);
                        g.DrawLine(pen, 10, 10, 14, 14);
                        g.DrawLine(pen, 14, 14, 19, 6);
                        g.DrawLine(pen, 15, 6, 19, 6);
                        g.DrawLine(pen, 19, 6, 19, 10);
                        break;
                    case "sliders":
                        g.DrawLine(pen, 4, 8, 6.5f, 8);
                        g.DrawLine(pen, 11.5f, 8, 20, 8);
                        g.DrawEllipse(pen, 6.5f, 5.5f, 5f, 5f);
                        g.DrawLine(pen, 4, 16, 12.5f, 16);
                        g.DrawLine(pen, 17.5f, 16, 20, 16);
                        g.DrawEllipse(pen, 12.5f, 13.5f, 5f, 5f);
                        break;
                    case "printer":
                        g.DrawRectangle(pen, 7f, 3f, 10f, 6f);
                        using (var body = Gfx.Round(new RectangleF(3, 9, 18, 8), 2.5f)) g.DrawPath(pen, body);
                        g.DrawRectangle(pen, 7f, 14f, 10f, 7f);
                        break;
                    case "excel":
                        g.DrawLines(pen, new[] { new PointF(5, 3), new PointF(15, 3), new PointF(19, 7), new PointF(19, 21), new PointF(5, 21), new PointF(5, 3) });
                        g.DrawLine(pen, 15, 3, 15, 7);
                        g.DrawLine(pen, 15, 7, 19, 7);
                        g.DrawLine(pen, 8.5f, 11, 14.5f, 17);
                        g.DrawLine(pen, 14.5f, 11, 8.5f, 17);
                        break;
                    case "plus":
                        g.DrawLine(pen, 12, 5, 12, 19);
                        g.DrawLine(pen, 5, 12, 19, 12);
                        break;
                    case "search":
                        g.DrawEllipse(pen, 4f, 4f, 12f, 12f);
                        g.DrawLine(pen, 14.2f, 14.2f, 20, 20);
                        break;
                    case "chevron":
                        g.DrawLines(pen, new[] { new PointF(6, 9), new PointF(12, 15), new PointF(18, 9) });
                        break;
                    case "close":
                        g.DrawLine(pen, 7, 7, 17, 17);
                        g.DrawLine(pen, 17, 7, 7, 17);
                        break;
                    case "check":
                        g.DrawLines(pen, new[] { new PointF(5, 12.5f), new PointF(10, 17.5f), new PointF(19, 7) });
                        break;
                    case "scan":
                        g.DrawLines(pen, new[] { new PointF(4, 8), new PointF(4, 4), new PointF(8, 4) });
                        g.DrawLines(pen, new[] { new PointF(16, 4), new PointF(20, 4), new PointF(20, 8) });
                        g.DrawLines(pen, new[] { new PointF(20, 16), new PointF(20, 20), new PointF(16, 20) });
                        g.DrawLines(pen, new[] { new PointF(8, 20), new PointF(4, 20), new PointF(4, 16) });
                        g.DrawLine(pen, 4, 12, 20, 12);
                        break;
                    case "trash":
                        g.DrawLine(pen, 4, 7, 20, 7);
                        g.DrawLines(pen, new[] { new PointF(6.5f, 7), new PointF(7.5f, 20), new PointF(16.5f, 20), new PointF(17.5f, 7) });
                        g.DrawLines(pen, new[] { new PointF(9.5f, 7), new PointF(9.5f, 4), new PointF(14.5f, 4), new PointF(14.5f, 7) });
                        break;
                    case "return":
                    case "refresh":
                        g.DrawArc(pen, 4.5f, 4.5f, 15f, 15f, -35f, 285f);
                        g.DrawLines(pen, new[] { new PointF(15f, 3.5f), new PointF(19.2f, 7.5f), new PointF(14.2f, 8.8f) });
                        break;
                    case "users":
                        g.DrawEllipse(pen, 5.5f, 4.5f, 6f, 6f);
                        g.DrawArc(pen, 2.5f, 13f, 12f, 11f, 195, 150);
                        g.DrawEllipse(pen, 14f, 6f, 5f, 5f);
                        g.DrawArc(pen, 13.5f, 13.5f, 8.5f, 9f, 245, 100);
                        break;
                    case "user":
                        g.DrawEllipse(pen, 8f, 4f, 8f, 8f);
                        g.DrawArc(pen, 4.5f, 14f, 15f, 10f, 195, 150);
                        break;
                    case "receipt":
                        g.DrawPolygon(pen, new[]
                        {
                            new PointF(5, 3), new PointF(19, 3),
                            new PointF(19, 21), new PointF(16.5f, 19), new PointF(14, 21),
                            new PointF(12, 19), new PointF(10, 21), new PointF(7.5f, 19), new PointF(5, 21)
                        });
                        g.DrawLine(pen, 8.5f, 8, 15.5f, 8);
                        g.DrawLine(pen, 8.5f, 12, 15.5f, 12);
                        g.DrawLine(pen, 8.5f, 15.5f, 12.5f, 15.5f);
                        break;
                    case "coupon":
                        g.DrawPolygon(pen, new[]
                        {
                            new PointF(3, 6.5f), new PointF(21, 6.5f),
                            new PointF(21, 10f), new PointF(19, 12), new PointF(21, 14),
                            new PointF(21, 17.5f), new PointF(3, 17.5f),
                            new PointF(3, 14), new PointF(5, 12), new PointF(3, 10)
                        });
                        g.DrawLine(pen, 9.5f, 7.2f, 9.5f, 9.2f);
                        g.DrawLine(pen, 9.5f, 11.2f, 9.5f, 12.8f);
                        g.DrawLine(pen, 9.5f, 14.8f, 9.5f, 16.8f);
                        g.DrawLine(pen, 13f, 14.5f, 17.5f, 9.5f);
                        g.DrawEllipse(pen, 12.6f, 9.5f, 1.5f, 1.5f);
                        g.DrawEllipse(pen, 16.2f, 13f, 1.5f, 1.5f);
                        break;
                    case "tag":
                        g.DrawPolygon(pen, new[]
                        {
                            new PointF(3.5f, 12.2f), new PointF(12.2f, 3.5f),
                            new PointF(19.5f, 3.5f), new PointF(20.5f, 4.5f),
                            new PointF(20.5f, 11.8f), new PointF(11.8f, 20.5f)
                        });
                        g.DrawEllipse(pen, 14.6f, 6.4f, 3f, 3f);
                        break;
                    case "settings":
                        using (var s1 = Gfx.Round(new RectangleF(3.5f, 4.5f, 17f, 6f), 2f)) g.DrawPath(pen, s1);
                        using (var s2 = Gfx.Round(new RectangleF(3.5f, 13.5f, 17f, 6f), 2f)) g.DrawPath(pen, s2);
                        g.DrawLine(pen, 7f, 7.5f, 7.5f, 7.5f);
                        g.DrawLine(pen, 7f, 16.5f, 7.5f, 16.5f);
                        g.DrawLine(pen, 11f, 7.5f, 17f, 7.5f);
                        g.DrawLine(pen, 11f, 16.5f, 17f, 16.5f);
                        break;
                    case "monitor":
                        using (var scr = Gfx.Round(new RectangleF(2.5f, 4f, 19f, 12.5f), 2f)) g.DrawPath(pen, scr);
                        g.DrawLine(pen, 12f, 16.5f, 12f, 20f);
                        g.DrawLine(pen, 8f, 20f, 16f, 20f);
                        break;
                }
            }
            g.Restore(state);
        }
    }
}

