using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace PurePlay
{
    public enum Glyph
    {
        Play, Pause, Prev, Next, Back15, Fwd15,
        VolumeHigh, VolumeLow, VolumeMute,
        Playlist, Fullscreen, ExitFullscreen, Subtitle, AudioTrack, Info,
        Minimize, Maximize, Restore, Close,
        Warning, Folder, Check, Minus, Plus
    }

    public static class Ui
    {
        public static readonly FontFamily FontFamily = new FontFamily("Microsoft YaHei UI, Microsoft YaHei, Segoe UI");
        public static readonly Typeface Regular = new Typeface(FontFamily, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        public static readonly Typeface Medium = new Typeface(FontFamily, FontStyles.Normal, FontWeights.Medium, FontStretches.Normal);
        public static readonly Typeface SemiBold = new Typeface(FontFamily, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        public static readonly Typeface Bold = new Typeface(FontFamily, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);

        public static readonly Color ColBg = Color.FromRgb(9, 11, 15);
        public static readonly Color ColPanel = Color.FromRgb(18, 21, 27);
        public static readonly Color ColAccent = Color.FromRgb(255, 178, 38);
        public static readonly Color ColAccent2 = Color.FromRgb(255, 139, 31);
        public static readonly Color ColText = Color.FromRgb(244, 246, 250);
        public static readonly Color ColText2 = Color.FromRgb(160, 171, 187);
        public static readonly Color ColText3 = Color.FromRgb(112, 123, 139);
        public static readonly Color ColDanger = Color.FromRgb(255, 107, 94);
        public static readonly Color ColVideo = Color.FromRgb(255, 178, 38);
        public static readonly Color ColAudio = Color.FromRgb(83, 199, 246);
        public static readonly Color ColImage = Color.FromRgb(199, 155, 255);

        public static readonly SolidColorBrush BrAccent = Frozen(Color.FromRgb(255, 178, 38));
        public static readonly SolidColorBrush BrAccent2 = Frozen(Color.FromRgb(255, 139, 31));
        public static readonly SolidColorBrush BrText = Frozen(ColText);
        public static readonly SolidColorBrush BrText2 = Frozen(ColText2);
        public static readonly SolidColorBrush BrText3 = Frozen(ColText3);
        public static readonly SolidColorBrush BrWhite = Frozen(Colors.White);
        public static readonly SolidColorBrush BrDark = Frozen(Color.FromRgb(22, 25, 31));
        public static readonly SolidColorBrush BrDanger = Frozen(ColDanger);
        public static readonly SolidColorBrush BrTransparent = Frozen(Colors.Transparent);

        public static readonly LinearGradientBrush BrAccentGrad = MakeGrad(0, ColAccent, 1, ColAccent2, 0);
        public static readonly LinearGradientBrush BrAccentGradHover = MakeGrad(0, Color.FromRgb(255, 198, 86), 1, Color.FromRgb(255, 158, 54), 0);
        public static readonly LinearGradientBrush BrAccentGradDown = MakeGrad(0, Color.FromRgb(244, 160, 24), 1, Color.FromRgb(236, 124, 18), 0);

        public static SolidColorBrush Frozen(Color c)
        {
            SolidColorBrush b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        public static SolidColorBrush AlphaBrush(Color c, byte a)
        {
            SolidColorBrush b = new SolidColorBrush(Color.FromArgb(a, c.R, c.G, c.B));
            b.Freeze();
            return b;
        }

        public static LinearGradientBrush MakeGrad(double x1, Color c1, double x2, Color c2, double angleY)
        {
            LinearGradientBrush b = new LinearGradientBrush(c1, c2, new Point(x1, angleY), new Point(x2, 1 - angleY));
            b.Freeze();
            return b;
        }

        public static LinearGradientBrush VerticalGrad(Color c1, Color c2)
        {
            LinearGradientBrush b = new LinearGradientBrush();
            b.StartPoint = new Point(0.5, 0);
            b.EndPoint = new Point(0.5, 1);
            b.GradientStops.Add(new GradientStop(c1, 0));
            b.GradientStops.Add(new GradientStop(c2, 1));
            b.Freeze();
            return b;
        }

        public static Color KindColor(MediaKind kind)
        {
            switch (kind)
            {
                case MediaKind.Image: return ColImage;
                case MediaKind.Audio: return ColAudio;
                default: return ColVideo;
            }
        }

        public static FormattedText Text(Visual visual, string text, double size, Brush brush, Typeface typeface)
        {
            return Text(visual, text, size, brush, typeface, 0, TextAlignment.Left, false);
        }

        public static FormattedText Text(Visual visual, string text, double size, Brush brush, Typeface typeface, double maxWidth, TextAlignment align, bool trim)
        {
            double dpi = 1.0;
            try { dpi = VisualTreeHelper.GetDpi(visual).PixelsPerDip; } catch { }
            FormattedText ft = new FormattedText(
                text ?? "",
                CultureInfo.CurrentUICulture,
                FlowDirection.LeftToRight,
                typeface,
                size,
                brush,
                dpi);
            if (maxWidth > 0)
            {
                ft.MaxTextWidth = maxWidth;
                ft.MaxLineCount = 1;
                ft.TextAlignment = align;
                if (trim)
                {
                    ft.Trimming = TextTrimming.CharacterEllipsis;
                }
            }
            return ft;
        }

        public static DrawingBrush MakeDotGridBrush()
        {
            DrawingGroup g = new DrawingGroup();
            GeometryDrawing bg = new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 22, 22)));
            GeometryDrawing dot = new GeometryDrawing(AlphaBrush(Colors.White, 22), null, new EllipseGeometry(new Point(2, 2), 1.0, 1.0));
            g.Children.Add(bg);
            g.Children.Add(dot);
            DrawingBrush b = new DrawingBrush(g);
            b.TileMode = TileMode.Tile;
            b.Viewport = new Rect(0, 0, 22, 22);
            b.ViewportUnits = BrushMappingMode.Absolute;
            b.Freeze();
            return b;
        }

        private static DrawingBrush _dotGrid;
        public static DrawingBrush DotGrid
        {
            get
            {
                if (_dotGrid == null) _dotGrid = MakeDotGridBrush();
                return _dotGrid;
            }
        }

        // 应用图标（与 assets/app_icon.png 同一造型，矢量重绘，任意尺寸清晰）
        public static void DrawLogoMark(DrawingContext dc, Rect r, bool shadow)
        {
            double s = Math.Min(r.Width, r.Height);
            double x = r.X + (r.Width - s) / 2;
            double y = r.Y + (r.Height - s) / 2;
            double radius = s * 0.235;
            if (shadow)
            {
                for (int i = 3; i >= 1; i--)
                {
                    double grow = s * 0.035 * i;
                    Rect sr = new Rect(x - grow * 0.4, y + s * 0.04 + grow * 0.25, s + grow * 0.8, s + grow * 0.8);
                    dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb((byte)(22 / i), 0, 0, 0)), null, sr, radius + grow * 0.5, radius + grow * 0.5);
                }
            }
            LinearGradientBrush grad = new LinearGradientBrush();
            grad.StartPoint = new Point(0.1, 0);
            grad.EndPoint = new Point(0.85, 1);
            grad.GradientStops.Add(new GradientStop(Color.FromRgb(255, 208, 92), 0));
            grad.GradientStops.Add(new GradientStop(Color.FromRgb(255, 172, 36), 0.45));
            grad.GradientStops.Add(new GradientStop(Color.FromRgb(255, 127, 22), 1));
            Rect tile = new Rect(x, y, s, s);
            dc.DrawRoundedRectangle(grad, null, tile, radius, radius);
            // 顶部柔光
            dc.PushClip(new RectangleGeometry(tile, radius, radius));
            RadialGradientBrush gloss = new RadialGradientBrush(Color.FromArgb(80, 255, 255, 255), Color.FromArgb(0, 255, 255, 255));
            gloss.GradientOrigin = new Point(0.25, 0.05);
            gloss.Center = new Point(0.25, 0.05);
            gloss.RadiusX = 0.8;
            gloss.RadiusY = 0.75;
            dc.DrawRectangle(gloss, null, new Rect(x, y, s, s));
            dc.Pop();
            Pen border = new Pen(new SolidColorBrush(Color.FromArgb(95, 255, 255, 255)), Math.Max(1, s * 0.012));
            dc.DrawRoundedRectangle(null, border, new Rect(x + s * 0.012, y + s * 0.012, s - s * 0.024, s - s * 0.024), radius - s * 0.01, radius - s * 0.01);
            // 白色播放三角（圆角）
            Point p1 = new Point(x + s * 0.392, y + s * 0.298);
            Point p2 = new Point(x + s * 0.392, y + s * 0.702);
            Point p3 = new Point(x + s * 0.744, y + s * 0.5);
            StreamGeometry tri = new StreamGeometry();
            using (StreamGeometryContext c = tri.Open())
            {
                c.BeginFigure(p1, true, true);
                c.LineTo(p2, true, true);
                c.LineTo(p3, true, true);
            }
            tri.Freeze();
            double stroke = s * 0.05;
            Pen triPen = new Pen(BrWhite, stroke);
            triPen.LineJoin = PenLineJoin.Round;
            dc.DrawGeometry(BrWhite, triPen, tri);
        }
    }

    public static class GlyphPainter
    {
        private static Geometry _back15;
        private static Geometry _fwd15;
        private static Geometry _playTri;
        private static Geometry _prevTri;
        private static Geometry _nextTri;

        public static Geometry Back15Geometry
        {
            get
            {
                if (_back15 == null)
                {
                    _back15 = Geometry.Parse("M12,5 V1 L7,6 L12,11 V7 C15.31,7 18,9.69 18,13 C18,16.31 15.31,19 12,19 C8.69,19 6,16.31 6,13 H4 C4,17.42 7.58,21 12,21 C16.42,21 20,17.42 20,13 C20,8.58 16.42,5 12,5 Z");
                    _back15.Freeze();
                }
                return _back15;
            }
        }

        public static Geometry Fwd15Geometry
        {
            get
            {
                if (_fwd15 == null)
                {
                    Geometry g = Back15Geometry.Clone();
                    g.Transform = new ScaleTransform(-1, 1, 12, 12);
                    g.Freeze();
                    _fwd15 = g;
                }
                return _fwd15;
            }
        }

        private static Geometry MakeTri(params double[] coords)
        {
            StreamGeometry g = new StreamGeometry();
            using (StreamGeometryContext c = g.Open())
            {
                c.BeginFigure(new Point(coords[0], coords[1]), true, true);
                for (int i = 2; i + 1 < coords.Length; i += 2) c.LineTo(new Point(coords[i], coords[i + 1]), true, true);
            }
            g.Freeze();
            return g;
        }

        public static void Draw(DrawingContext dc, Glyph glyph, Rect box, Brush brush)
        {
            double size = Math.Min(box.Width, box.Height);
            double scale = size / 24.0;
            double ox = box.X + (box.Width - size) / 2;
            double oy = box.Y + (box.Height - size) / 2;
            dc.PushTransform(new TranslateTransform(ox, oy));
            dc.PushTransform(new ScaleTransform(scale, scale));
            Pen pen1 = new Pen(brush, 1.8);
            pen1.StartLineCap = PenLineCap.Round;
            pen1.EndLineCap = PenLineCap.Round;
            pen1.LineJoin = PenLineJoin.Round;
            switch (glyph)
            {
                case Glyph.Play:
                    if (_playTri == null) _playTri = MakeTri(8.0, 4.9, 19.2, 12.0, 8.0, 19.1);
                    Pen pp = new Pen(brush, 2.6);
                    pp.LineJoin = PenLineJoin.Round;
                    dc.DrawGeometry(brush, pp, _playTri);
                    break;
                case Glyph.Pause:
                    dc.DrawRoundedRectangle(brush, null, new Rect(6.6, 5.0, 3.9, 14.0), 1.4, 1.4);
                    dc.DrawRoundedRectangle(brush, null, new Rect(13.5, 5.0, 3.9, 14.0), 1.4, 1.4);
                    break;
                case Glyph.Prev:
                    dc.DrawRoundedRectangle(brush, null, new Rect(5.2, 5.6, 2.4, 12.8), 1.0, 1.0);
                    if (_prevTri == null) _prevTri = MakeTri(18.6, 5.5, 9.3, 12.0, 18.6, 18.5);
                    Pen pprev = new Pen(brush, 2.4); pprev.LineJoin = PenLineJoin.Round;
                    dc.DrawGeometry(brush, pprev, _prevTri);
                    break;
                case Glyph.Next:
                    dc.DrawRoundedRectangle(brush, null, new Rect(16.4, 5.6, 2.4, 12.8), 1.0, 1.0);
                    if (_nextTri == null) _nextTri = MakeTri(5.4, 5.5, 14.7, 12.0, 5.4, 18.5);
                    Pen pnext = new Pen(brush, 2.4); pnext.LineJoin = PenLineJoin.Round;
                    dc.DrawGeometry(brush, pnext, _nextTri);
                    break;
                case Glyph.Back15:
                case Glyph.Fwd15:
                    {
                        Geometry ring = glyph == Glyph.Back15 ? Back15Geometry : Fwd15Geometry;
                        dc.DrawGeometry(brush, null, ring);
                        FormattedText ft = new FormattedText("15", CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                            new Typeface(Ui.FontFamily, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), 7.1, brush, 1.0);
                        ft.TextAlignment = TextAlignment.Center;
                        ft.MaxTextWidth = 24;
                        dc.DrawText(ft, new Point(0, 13.55 - ft.Height / 2 - 0.4));
                        break;
                    }
                case Glyph.VolumeHigh:
                case Glyph.VolumeLow:
                case Glyph.VolumeMute:
                    {
                        StreamGeometry sp = new StreamGeometry();
                        using (StreamGeometryContext c = sp.Open())
                        {
                            c.BeginFigure(new Point(3.6, 9.3), true, true);
                            c.LineTo(new Point(7.3, 9.3), true, true);
                            c.LineTo(new Point(12.2, 5.2), true, true);
                            c.LineTo(new Point(12.2, 18.8), true, true);
                            c.LineTo(new Point(7.3, 14.7), true, true);
                            c.LineTo(new Point(3.6, 14.7), true, true);
                        }
                        sp.Freeze();
                        Pen spPen = new Pen(brush, 1.5); spPen.LineJoin = PenLineJoin.Round;
                        dc.DrawGeometry(brush, spPen, sp);
                        if (glyph == Glyph.VolumeHigh || glyph == Glyph.VolumeLow)
                        {
                            StreamGeometry a1 = new StreamGeometry();
                            using (StreamGeometryContext c = a1.Open())
                            {
                                c.BeginFigure(new Point(15.2, 9.2), false, false);
                                c.QuadraticBezierTo(new Point(17.3, 12.0), new Point(15.2, 14.8), true, true);
                            }
                            a1.Freeze();
                            dc.DrawGeometry(null, pen1, a1);
                        }
                        if (glyph == Glyph.VolumeHigh)
                        {
                            StreamGeometry a2 = new StreamGeometry();
                            using (StreamGeometryContext c = a2.Open())
                            {
                                c.BeginFigure(new Point(17.8, 6.3), false, false);
                                c.QuadraticBezierTo(new Point(21.7, 12.0), new Point(17.8, 17.7), true, true);
                            }
                            a2.Freeze();
                            dc.DrawGeometry(null, pen1, a2);
                        }
                        if (glyph == Glyph.VolumeMute)
                        {
                            dc.DrawLine(pen1, new Point(15.1, 9.5), new Point(20.0, 14.4));
                            dc.DrawLine(pen1, new Point(20.0, 9.5), new Point(15.1, 14.4));
                        }
                        break;
                    }
                case Glyph.Playlist:
                    for (int i = 0; i < 3; i++)
                    {
                        double yy = 6.6 + i * 5.4;
                        dc.DrawEllipse(brush, null, new Point(5.1, yy), 1.25, 1.25);
                        dc.DrawLine(pen1, new Point(9.0, yy), new Point(i == 2 ? 17.6 : 19.4, yy));
                    }
                    break;
                case Glyph.Subtitle:
                    {
                        // 字幕图标：圆角矩形框 + “CC”
                        Pen p = new Pen(brush, 1.6);
                        p.LineJoin = PenLineJoin.Round;
                        dc.DrawRoundedRectangle(null, p, new Rect(3.4, 5.2, 17.2, 13.6), 3.4, 3.4);
                        FormattedText ft = new FormattedText("CC", CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                            new Typeface(Ui.FontFamily, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), 7.3, brush, 1.0);
                        ft.TextAlignment = TextAlignment.Center;
                        ft.MaxTextWidth = 24;
                        dc.DrawText(ft, new Point(0, 12.0 - ft.Height / 2 - 0.2));
                        break;
                    }
                case Glyph.AudioTrack:
                    {
                        // 音轨 / 配音图标：声波条（中间高、两侧低）
                        double[] hs = { 6.4, 11.2, 17.0, 11.2, 6.4 };
                        Pen ap = new Pen(brush, 2.2);
                        ap.StartLineCap = PenLineCap.Round; ap.EndLineCap = PenLineCap.Round;
                        for (int i = 0; i < hs.Length; i++)
                        {
                            double x = 4.2 + i * 3.9;
                            dc.DrawLine(ap, new Point(x, 12.0 - hs[i] / 2), new Point(x, 12.0 + hs[i] / 2));
                        }
                        break;
                    }
                case Glyph.Info:
                    {
                        // 文件详情图标：圆圈 + 字母 i
                        Pen ip = new Pen(brush, 1.7);
                        dc.DrawEllipse(null, ip, new Point(12, 12), 8.4, 8.4);
                        dc.DrawEllipse(brush, null, new Point(12, 8.15), 1.15, 1.15);
                        Pen stem = new Pen(brush, 1.9);
                        stem.StartLineCap = PenLineCap.Round; stem.EndLineCap = PenLineCap.Round;
                        dc.DrawLine(stem, new Point(12, 11.4), new Point(12, 16.6));
                        break;
                    }
                case Glyph.Fullscreen:
                    {
                        Pen p = pen1;
                        dc.DrawLine(p, new Point(4.2, 9.0), new Point(4.2, 4.2));
                        dc.DrawLine(p, new Point(4.2, 4.2), new Point(9.0, 4.2));
                        dc.DrawLine(p, new Point(15.0, 4.2), new Point(19.8, 4.2));
                        dc.DrawLine(p, new Point(19.8, 4.2), new Point(19.8, 9.0));
                        dc.DrawLine(p, new Point(4.2, 15.0), new Point(4.2, 19.8));
                        dc.DrawLine(p, new Point(4.2, 19.8), new Point(9.0, 19.8));
                        dc.DrawLine(p, new Point(15.0, 19.8), new Point(19.8, 19.8));
                        dc.DrawLine(p, new Point(19.8, 19.8), new Point(19.8, 15.0));
                        break;
                    }
                case Glyph.ExitFullscreen:
                    {
                        Pen p = pen1;
                        dc.DrawLine(p, new Point(4.2, 9.4), new Point(9.4, 9.4));
                        dc.DrawLine(p, new Point(9.4, 9.4), new Point(9.4, 4.2));
                        dc.DrawLine(p, new Point(14.6, 4.2), new Point(14.6, 9.4));
                        dc.DrawLine(p, new Point(14.6, 9.4), new Point(19.8, 9.4));
                        dc.DrawLine(p, new Point(4.2, 14.6), new Point(9.4, 14.6));
                        dc.DrawLine(p, new Point(9.4, 14.6), new Point(9.4, 19.8));
                        dc.DrawLine(p, new Point(14.6, 19.8), new Point(14.6, 14.6));
                        dc.DrawLine(p, new Point(14.6, 14.6), new Point(19.8, 14.6));
                        break;
                    }
                case Glyph.Minimize:
                    dc.DrawLine(new Pen(brush, 1.45), new Point(5.8, 12.2), new Point(18.2, 12.2));
                    break;
                case Glyph.Maximize:
                    dc.DrawRoundedRectangle(null, new Pen(brush, 1.4), new Rect(5.8, 5.8, 12.4, 12.4), 1.8, 1.8);
                    break;
                case Glyph.Restore:
                    dc.DrawRoundedRectangle(null, new Pen(brush, 1.4), new Rect(8.2, 5.2, 10.8, 10.8), 1.6, 1.6);
                    Pen rp = new Pen(brush, 1.4); rp.LineJoin = PenLineJoin.Round; dc.DrawLine(rp, new Point(15.2, 16.2), new Point(5.2, 16.2)); dc.DrawLine(rp, new Point(5.2, 16.2), new Point(5.2, 8.2)); dc.DrawLine(rp, new Point(5.2, 8.2), new Point(7.0, 8.2));
                    break;
                case Glyph.Close:
                    {
                        Pen p = new Pen(brush, 1.55);
                        p.StartLineCap = PenLineCap.Round; p.EndLineCap = PenLineCap.Round;
                        dc.DrawLine(p, new Point(6.0, 6.0), new Point(18.0, 18.0));
                        dc.DrawLine(p, new Point(18.0, 6.0), new Point(6.0, 18.0));
                        break;
                    }
                case Glyph.Warning:
                    {
                        Pen p = new Pen(brush, 1.8);
                        p.LineJoin = PenLineJoin.Round; p.StartLineCap = PenLineCap.Round; p.EndLineCap = PenLineCap.Round;
                        dc.DrawGeometry(null, p, Geometry.Parse("M12,3.8 L21.2,19.8 L2.8,19.8 Z"));
                        dc.DrawLine(p, new Point(12, 9.4), new Point(12, 14.0));
                        dc.DrawEllipse(brush, null, new Point(12, 16.9), 1.05, 1.05);
                        break;
                    }
                case Glyph.Folder:
                    {
                        Pen p = new Pen(brush, 1.7);
                        p.LineJoin = PenLineJoin.Round; p.StartLineCap = PenLineCap.Round; p.EndLineCap = PenLineCap.Round;
                        dc.DrawGeometry(null, p, Geometry.Parse("M3.5,7.2 C3.5,6.2 4.3,5.4 5.3,5.4 H9.5 L11.6,7.8 H18.7 C19.7,7.8 20.5,8.6 20.5,9.6 V17.2 C20.5,18.2 19.7,19 18.7,19 H5.3 C4.3,19 3.5,18.2 3.5,17.2 Z"));
                        break;
                    }
                case Glyph.Check:
                    Pen chk = new Pen(brush, 2.0); chk.StartLineCap = PenLineCap.Round; chk.EndLineCap = PenLineCap.Round; chk.LineJoin = PenLineJoin.Round; dc.DrawLine(chk, new Point(5, 12.5), new Point(10, 17.5)); dc.DrawLine(chk, new Point(10, 17.5), new Point(19, 7.5));
                    break;
                case Glyph.Minus:
                    {
                        Pen mp = new Pen(brush, 1.9); mp.StartLineCap = PenLineCap.Round; mp.EndLineCap = PenLineCap.Round;
                        dc.DrawLine(mp, new Point(5.5, 12), new Point(18.5, 12));
                        break;
                    }
                case Glyph.Plus:
                    {
                        Pen plp = new Pen(brush, 1.9); plp.StartLineCap = PenLineCap.Round; plp.EndLineCap = PenLineCap.Round;
                        dc.DrawLine(plp, new Point(5.5, 12), new Point(18.5, 12));
                        dc.DrawLine(plp, new Point(12, 5.5), new Point(12, 18.5));
                        break;
                    }
            }
            dc.Pop();
            dc.Pop();
        }
    }

    public sealed class LogoMark : FrameworkElement
    {
        public LogoMark()
        {
            IsHitTestVisible = false;
            Width = 24; Height = 24;
        }

        protected override void OnRender(DrawingContext dc)
        {
            Ui.DrawLogoMark(dc, new Rect(0, 0, ActualWidth, ActualHeight), false);
        }
    }

    /// <summary>矢量图标按钮（播放、上一首、窗口按钮等）。</summary>
    public sealed class IconButton : FrameworkElement
    {
        public Glyph Glyph;
        public double IconSize = 22;
        public double HoverRadius = 10;
        public bool Primary;       // 橙色圆形主按钮
        public bool Active;        // 处于开启状态（如播放列表按钮）
        public bool DangerHover;   // 关闭按钮悬停变红
        public bool Compact;       // 窗口右上角按钮：方形浅圆角
        public event EventHandler Click;

        private bool _hover;
        private bool _pressed;

        public IconButton(Glyph glyph, double width, double height, double iconSize, string tooltip)
        {
            Glyph = glyph;
            Width = width;
            Height = height;
            IconSize = iconSize;
            Focusable = false;
            Cursor = Cursors.Hand;
            SnapsToDevicePixels = true;
            if (!string.IsNullOrEmpty(tooltip))
            {
                ToolTip = tooltip;
                ToolTipService.SetInitialShowDelay(this, 500);
                ToolTipService.SetShowDuration(this, 6000);
                ToolTipService.SetBetweenShowDelay(this, 100);
            }
        }

        public void SetGlyph(Glyph g)
        {
            if (Glyph != g) { Glyph = g; InvalidateVisual(); }
        }

        public void SetActive(bool active)
        {
            if (Active != active) { Active = active; InvalidateVisual(); }
        }

        // 自绘控件默认只对已绘制像素命中；这里把整个按钮矩形都设为可点击，避免点在图标空隙处无响应
        protected override HitTestResult HitTestCore(PointHitTestParameters hitTestParameters)
        {
            Point p = hitTestParameters.HitPoint;
            if (p.X >= 0 && p.Y >= 0 && p.X <= ActualWidth && p.Y <= ActualHeight) return new PointHitTestResult(this, p);
            return null;
        }

        protected override void OnMouseEnter(MouseEventArgs e)
        {
            _hover = true; InvalidateVisual(); base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(MouseEventArgs e)
        {
            _hover = false;
            if (!_pressed) InvalidateVisual();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            _pressed = true;
            CaptureMouse();
            InvalidateVisual();
            e.Handled = true;
            base.OnMouseLeftButtonDown(e);
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            bool fire = _pressed;
            _pressed = false;
            if (IsMouseCaptured) ReleaseMouseCapture();
            if (IsMouseOver) _hover = true;
            InvalidateVisual();
            if (fire && IsMouseOver)
            {
                e.Handled = true;
                if (Click != null) Click(this, EventArgs.Empty);
            }
            base.OnMouseLeftButtonUp(e);
        }

        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            _pressed = false; InvalidateVisual(); base.OnLostMouseCapture(e);
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            bool enabled = IsEnabled;
            if (Primary)
            {
                double d = Math.Min(w, h) - 2;
                Rect r = new Rect((w - d) / 2, (h - d) / 2, d, d);
                Brush bg;
                if (!enabled) bg = Ui.AlphaBrush(Ui.ColAccent, 70);
                else if (_pressed) bg = Ui.BrAccentGradDown;
                else if (_hover) bg = Ui.BrAccentGradHover;
                else bg = Ui.BrAccentGrad;
                dc.DrawEllipse(bg, null, new Point(w / 2, h / 2), d / 2, d / 2);
                // 细微高光边缘
                dc.DrawEllipse(null, new Pen(new SolidColorBrush(Color.FromArgb(70, 255, 255, 255)), 1), new Point(w / 2, h / 2), d / 2 - 0.5, d / 2 - 0.5);
                Rect ib = new Rect((w - IconSize) / 2, (h - IconSize) / 2, IconSize, IconSize);
                if (Glyph == Glyph.Pause) ib = new Rect(ib.X - 0.3, ib.Y, ib.Width, ib.Height);
                if (Glyph == Glyph.Play) ib = new Rect(ib.X + 1.1, ib.Y, ib.Width, ib.Height);
                GlyphPainter.Draw(dc, Glyph, ib, Ui.BrDark);
                return;
            }
            double opacity = enabled ? 1.0 : 0.35;
            if (_hover || _pressed || Active)
            {
                Brush bg = null;
                if (_pressed) bg = new SolidColorBrush(Color.FromArgb(36, 255, 255, 255));
                else if (DangerHover && _hover) bg = new SolidColorBrush(Color.FromRgb(232, 17, 35));
                else if (Active) bg = Ui.AlphaBrush(Ui.ColAccent, (byte)(_hover ? 56 : 40));
                else if (_hover) bg = new SolidColorBrush(Color.FromArgb(26, 255, 255, 255));
                double inset = Compact ? 3 : 2;
                double radius = Compact ? 6 : HoverRadius;
                dc.DrawRoundedRectangle(bg, null, new Rect(inset, inset, w - inset * 2, h - inset * 2), radius, radius);
            }
            Brush fg;
            if (DangerHover && _hover) fg = Ui.BrWhite;
            else if (Active) fg = Ui.BrAccent;
            else if (_hover || _pressed) fg = Ui.BrWhite;
            else fg = new SolidColorBrush(Color.FromRgb(206, 214, 226));
            if (opacity < 1) fg = Ui.AlphaBrush(Colors.White, 80);
            if (Compact)
            {
                DrawWindowSymbol(dc, w, h, fg);
                return;
            }
            Rect iconRect = new Rect((w - IconSize) / 2, (h - IconSize) / 2, IconSize, IconSize);
            GlyphPainter.Draw(dc, Glyph, iconRect, fg);
        }

        // 右上角的最小化、最大化、还原、关闭：直接绘制简洁符号，16px 下也清晰锐利
        private void DrawWindowSymbol(DrawingContext dc, double w, double h, Brush fg)
        {
            double cx = Math.Round(w / 2) + 0.5;
            double cy = Math.Round(h / 2) + 0.5;
            Pen p = new Pen(fg, 1.25);
            p.StartLineCap = PenLineCap.Square;
            p.EndLineCap = PenLineCap.Square;
            p.LineJoin = PenLineJoin.Miter;
            switch (Glyph)
            {
                case Glyph.Minimize:
                    dc.DrawLine(p, new Point(cx - 5, cy + 0.5), new Point(cx + 5, cy + 0.5));
                    break;
                case Glyph.Maximize:
                    dc.DrawRectangle(null, p, new Rect(cx - 4.5, cy - 4.5, 9, 9));
                    break;
                case Glyph.Restore:
                    dc.DrawRectangle(null, p, new Rect(cx - 3.5, cy - 5.0, 8.4, 8.4));
                    dc.DrawLine(p, new Point(cx + 0.0, cy + 5.0), new Point(cx - 5.0, cy + 5.0));
                    dc.DrawLine(p, new Point(cx - 5.0, cy + 5.0), new Point(cx - 5.0, cy - 0.2));
                    dc.DrawLine(p, new Point(cx - 5.0, cy - 0.2), new Point(cx - 3.5, cy - 0.2));
                    break;
                case Glyph.Close:
                    dc.DrawLine(p, new Point(cx - 5, cy - 5), new Point(cx + 5, cy + 5));
                    dc.DrawLine(p, new Point(cx + 5, cy - 5), new Point(cx - 5, cy + 5));
                    break;
            }
        }
    }

    /// <summary>胶囊文字按钮（用于“选择文件”“清空”等）。</summary>
    public sealed class PillButton : FrameworkElement
    {
        public string Label;
        public bool Accent;
        public Glyph? IconGlyph;
        public double FontSize = 12.5;
        public double PadH = 15;
        public double Radius = 18;
        public event EventHandler Click;
        private bool _hover;
        private bool _pressed;

        public PillButton(string label, bool accent, double height, double fontSize)
        {
            Label = label;
            Accent = accent;
            Height = height;
            FontSize = fontSize;
            Focusable = false;
            Cursor = Cursors.Hand;
            SnapsToDevicePixels = true;
        }

        protected override HitTestResult HitTestCore(PointHitTestParameters hitTestParameters)
        {
            Point p = hitTestParameters.HitPoint;
            if (p.X >= 0 && p.Y >= 0 && p.X <= ActualWidth && p.Y <= ActualHeight) return new PointHitTestResult(this, p);
            return null;
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            double dpi = 1.0;
            try { dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip; } catch { }
            FormattedText ft = new FormattedText(Label, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Ui.Medium, FontSize, Brushes.White, dpi);
            double w = ft.Width + PadH * 2 + (IconGlyph.HasValue ? 21 : 0);
            double h = double.IsNaN(Height) ? 32 : Height;
            return new Size(Math.Max(40, Math.Ceiling(w)), h);
        }

        protected override void OnMouseEnter(MouseEventArgs e) { _hover = true; InvalidateVisual(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(MouseEventArgs e) { _hover = false; if (!_pressed) InvalidateVisual(); base.OnMouseLeave(e); }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            _pressed = true; CaptureMouse(); InvalidateVisual(); e.Handled = true; base.OnMouseLeftButtonDown(e);
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            bool fire = _pressed; _pressed = false;
            if (IsMouseCaptured) ReleaseMouseCapture();
            if (IsMouseOver) _hover = true;
            InvalidateVisual();
            if (fire && IsMouseOver) { e.Handled = true; if (Click != null) Click(this, EventArgs.Empty); }
            base.OnMouseLeftButtonUp(e);
        }

        protected override void OnLostMouseCapture(MouseEventArgs e) { _pressed = false; InvalidateVisual(); base.OnLostMouseCapture(e); }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            double r = Math.Min(Radius, h / 2);
            Brush bg;
            Brush fg;
            Pen border = null;
            if (Accent)
            {
                bg = _pressed ? Ui.BrAccentGradDown : (_hover ? Ui.BrAccentGradHover : Ui.BrAccentGrad);
                fg = Ui.BrDark;
            }
            else
            {
                bg = new SolidColorBrush(Color.FromArgb((byte)(_pressed ? 38 : (_hover ? 28 : 14)), 255, 255, 255));
                fg = _hover ? Ui.BrWhite : new SolidColorBrush(Color.FromRgb(218, 225, 235));
                border = new Pen(new SolidColorBrush(Color.FromArgb(26, 255, 255, 255)), 1);
            }
            dc.DrawRoundedRectangle(bg, border, new Rect(0.5, 0.5, w - 1, h - 1), r, r);
            Typeface tf = Accent ? Ui.SemiBold : Ui.Regular;
            FormattedText ft = Ui.Text(this, Label, FontSize, fg, tf);
            double contentW = ft.Width + (IconGlyph.HasValue ? 20 : 0);
            double startX = (w - contentW) / 2;
            if (IconGlyph.HasValue)
            {
                Rect ir = new Rect(startX, (h - 15) / 2, 15, 15);
                GlyphPainter.Draw(dc, IconGlyph.Value, ir, fg);
                startX += 20;
            }
            dc.DrawText(ft, new Point(startX, (h - ft.Height) / 2));
        }
    }

    /// <summary>播放进度条：支持点击、拖动、悬停放大。</summary>
    public sealed class SeekBar : FrameworkElement
    {
        public event EventHandler SeekStarted;
        public event Action<double> SeekChanged;
        public event Action<double> SeekCompleted;

        private double _ratio;
        private bool _enabled;
        private bool _hover;
        private bool _dragging;

        public SeekBar()
        {
            Height = 26;
            Focusable = false;
            Cursor = Cursors.Hand;
            SnapsToDevicePixels = true;
            ToolTip = "拖动调整进度";
            ToolTipService.SetInitialShowDelay(this, 700);
        }

        protected override HitTestResult HitTestCore(PointHitTestParameters hitTestParameters)
        {
            Point p = hitTestParameters.HitPoint;
            if (p.X >= 0 && p.Y >= 0 && p.X <= ActualWidth && p.Y <= ActualHeight) return new PointHitTestResult(this, p);
            return null;
        }

        public bool Enabled { get { return _enabled; } set { if (_enabled != value) { _enabled = value; InvalidateVisual(); } } }
        public bool IsDragging { get { return _dragging; } }
        public double Ratio { get { return _ratio; } }

        public void SetRatio(double ratio)
        {
            if (_dragging) return;
            ratio = double.IsNaN(ratio) || double.IsInfinity(ratio) ? 0 : Math.Max(0, Math.Min(1, ratio));
            if (Math.Abs(ratio - _ratio) > 0.0002)
            {
                _ratio = ratio;
                InvalidateVisual();
            }
        }

        protected override void OnMouseEnter(MouseEventArgs e) { _hover = true; InvalidateVisual(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(MouseEventArgs e) { _hover = false; InvalidateVisual(); base.OnMouseLeave(e); }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            if (!_enabled) return;
            _dragging = true;
            _hover = true;
            CaptureMouse();
            UpdateFromX(e.GetPosition(this).X, true);
            if (SeekStarted != null) SeekStarted(this, EventArgs.Empty);
            if (SeekChanged != null) SeekChanged(_ratio);
            e.Handled = true;
            base.OnMouseLeftButtonDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (_dragging) UpdateFromX(e.GetPosition(this).X, true);
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            if (!_dragging) return;
            _dragging = false;
            if (IsMouseCaptured) ReleaseMouseCapture();
            UpdateFromX(e.GetPosition(this).X, true);
            if (SeekChanged != null) SeekChanged(_ratio);
            if (SeekCompleted != null) SeekCompleted(_ratio);
            InvalidateVisual();
            e.Handled = true;
            base.OnMouseLeftButtonUp(e);
        }

        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            if (_dragging)
            {
                _dragging = false;
                InvalidateVisual();
            }
            base.OnLostMouseCapture(e);
        }

        private void UpdateFromX(double x, bool fromUser)
        {
            double pad = 7;
            double usable = Math.Max(1, ActualWidth - pad * 2);
            double r = Math.Max(0, Math.Min(1, (x - pad) / usable));
            _ratio = r;
            InvalidateVisual();
            if (_dragging && SeekChanged != null) SeekChanged(_ratio);
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w <= 0) return;
            double pad = 7;
            double usable = Math.Max(1, w - pad * 2);
            double cy = h / 2;
            bool hot = _hover || _dragging;
            double trackH = _dragging ? 6 : (hot ? 5 : 4);
            Rect track = new Rect(pad, cy - trackH / 2, usable, trackH);
            Brush bg = _enabled ? new SolidColorBrush(Color.FromArgb(hot ? (byte)70 : (byte)48, 255, 255, 255)) : new SolidColorBrush(Color.FromArgb(30, 255, 255, 255));
            dc.DrawRoundedRectangle(bg, null, track, trackH / 2, trackH / 2);
            double px = pad + usable * _ratio;
            if (_ratio > 0.0005)
            {
                Rect fill = new Rect(pad, cy - trackH / 2, Math.Max(trackH, usable * _ratio), trackH);
                Brush fillBrush = _enabled ? (Brush)Ui.BrAccentGrad : Ui.AlphaBrush(Colors.White, 60);
                dc.DrawRoundedRectangle(fillBrush, null, fill, trackH / 2, trackH / 2);
            }
            if (_enabled)
            {
                double kr = _dragging ? 6.5 : (hot ? 5.8 : 0);
                if (kr > 0)
                {
                    dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(55, 0, 0, 0)), null, new Point(px, cy + 1.5), kr + 2, kr + 2);
                    dc.DrawEllipse(Ui.BrWhite, null, new Point(px, cy), kr, kr);
                    dc.DrawEllipse(Ui.BrAccent, null, new Point(px, cy), Math.Max(1.5, kr - 3.2), Math.Max(1.5, kr - 3.2));
                }
            }
        }
    }

    /// <summary>音量条。</summary>
    public sealed class VolumeBar : FrameworkElement
    {
        public event Action<double> VolumeChanged;
        private double _ratio;
        private bool _hover;
        private bool _dragging;

        public VolumeBar()
        {
            Width = 86;
            Height = 26;
            Focusable = false;
            Cursor = Cursors.Hand;
            ToolTip = "音量（上下方向键调节）";
            ToolTipService.SetInitialShowDelay(this, 700);
        }

        protected override HitTestResult HitTestCore(PointHitTestParameters hitTestParameters)
        {
            Point p = hitTestParameters.HitPoint;
            if (p.X >= 0 && p.Y >= 0 && p.X <= ActualWidth && p.Y <= ActualHeight) return new PointHitTestResult(this, p);
            return null;
        }

        public bool IsDragging { get { return _dragging; } }

        public void SetRatio(double r)
        {
            if (_dragging) return;
            r = Math.Max(0, Math.Min(1, double.IsNaN(r) ? 0 : r));
            if (Math.Abs(r - _ratio) > 0.001) { _ratio = r; InvalidateVisual(); }
        }

        protected override void OnMouseEnter(MouseEventArgs e) { _hover = true; InvalidateVisual(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(MouseEventArgs e) { _hover = false; InvalidateVisual(); base.OnMouseLeave(e); }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            _dragging = true; CaptureMouse();
            UpdateFromX(e.GetPosition(this).X);
            e.Handled = true;
            base.OnMouseLeftButtonDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (_dragging) UpdateFromX(e.GetPosition(this).X);
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            if (!_dragging) return;
            _dragging = false;
            if (IsMouseCaptured) ReleaseMouseCapture();
            UpdateFromX(e.GetPosition(this).X);
            InvalidateVisual();
            e.Handled = true;
            base.OnMouseLeftButtonUp(e);
        }

        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            if (_dragging) { _dragging = false; InvalidateVisual(); }
            base.OnLostMouseCapture(e);
        }

        private void UpdateFromX(double x)
        {
            double pad = 6;
            double usable = Math.Max(1, ActualWidth - pad * 2);
            _ratio = Math.Max(0, Math.Min(1, (x - pad) / usable));
            InvalidateVisual();
            if (VolumeChanged != null) VolumeChanged(_ratio);
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w <= 0) return;
            double pad = 6, usable = Math.Max(1, w - pad * 2), cy = h / 2;
            bool hot = _hover || _dragging;
            double th = _dragging ? 5.5 : (hot ? 4.8 : 4);
            dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(hot ? (byte)76 : (byte)48, 255, 255, 255)), null, new Rect(pad, cy - th / 2, usable, th), th / 2, th / 2);
            double px = pad + usable * _ratio;
            if (_ratio > 0.0005)
            {
                Brush volFill = _ratio < 0.02 ? (Brush)Ui.BrText2 : Ui.BrAccentGrad;
                dc.DrawRoundedRectangle(volFill, null, new Rect(pad, cy - th / 2, Math.Max(th, usable * _ratio), th), th / 2, th / 2);
            }
            double kr = _dragging ? 5.8 : (hot ? 5.2 : 4.2);
            dc.DrawEllipse(Ui.BrWhite, null, new Point(px, cy), kr, kr);
            dc.DrawEllipse(Ui.BrAccent, null, new Point(px, cy), Math.Max(1.4, kr - 2.9), Math.Max(1.4, kr - 2.9));
        }
    }

    /// <summary>播放顺序分段按钮：顺序 / 倒序 / 单曲循环 / 随机顺序。</summary>
    public sealed class ModeButton : FrameworkElement
    {
        public PlayMode Mode;
        public string Label;
        public event EventHandler Click;
        private bool _hover;
        private bool _pressed;
        private bool _active;

        public ModeButton(PlayMode mode, string label, string tooltip)
        {
            Mode = mode;
            Label = label;
            Height = 34;
            Focusable = false;
            Cursor = Cursors.Hand;
            SnapsToDevicePixels = true;
            ToolTip = tooltip;
            ToolTipService.SetInitialShowDelay(this, 450);
            ToolTipService.SetShowDuration(this, 6000);
        }

        protected override HitTestResult HitTestCore(PointHitTestParameters hitTestParameters)
        {
            Point p = hitTestParameters.HitPoint;
            if (p.X >= 0 && p.Y >= 0 && p.X <= ActualWidth && p.Y <= ActualHeight) return new PointHitTestResult(this, p);
            return null;
        }

        public void SetActive(bool a)
        {
            if (_active != a) { _active = a; InvalidateVisual(); }
        }

        protected override void OnMouseEnter(MouseEventArgs e) { _hover = true; InvalidateVisual(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(MouseEventArgs e) { _hover = false; if (!_pressed) InvalidateVisual(); base.OnMouseLeave(e); }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            _pressed = true; CaptureMouse(); InvalidateVisual(); e.Handled = true; base.OnMouseLeftButtonDown(e);
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            bool fire = _pressed; _pressed = false;
            if (IsMouseCaptured) ReleaseMouseCapture();
            if (IsMouseOver) _hover = true;
            InvalidateVisual();
            if (fire && IsMouseOver) { e.Handled = true; if (Click != null) Click(this, EventArgs.Empty); }
            base.OnMouseLeftButtonUp(e);
        }

        protected override void OnLostMouseCapture(MouseEventArgs e) { _pressed = false; InvalidateVisual(); base.OnLostMouseCapture(e); }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w <= 0) return;
            if (_active)
            {
                Brush bg = _pressed ? Ui.BrAccentGradDown : (_hover ? Ui.BrAccentGradHover : Ui.BrAccentGrad);
                dc.DrawRoundedRectangle(bg, null, new Rect(0, 0, w, h), 8, 8);
            }
            else if (_hover || _pressed)
            {
                dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb((byte)(_pressed ? 34 : 22), 255, 255, 255)), null, new Rect(0, 0, w, h), 8, 8);
            }
            Brush fg = _active ? Ui.BrDark : (_hover ? Ui.BrWhite : new SolidColorBrush(Color.FromRgb(165, 176, 192)));
            Typeface tf = _active ? Ui.SemiBold : Ui.Regular;
            FormattedText ft = Ui.Text(this, Label, 11.2, fg, tf, w, TextAlignment.Center, false);
            dc.DrawText(ft, new Point(0, (h - ft.Height) / 2));
        }
    }

    /// <summary>播放列表：自绘行、悬停、当前项动态指示、滚轮、右键菜单。</summary>
    public sealed class PlaylistView : FrameworkElement
    {
        public const double RowH = 60;
        public IList<MediaItem> Items;
        public Func<int> GetCurrentIndex;
        public Func<int> GetSlideshowSeconds;
        public Func<bool> IsPlaying;
        public event Action<int> ItemActivated;
        public event Action<int> RemoveRequested;
        public event Action ClearRequested;
        public event Action<int> RevealRequested;

        private double _scroll;
        private double _animPhase;
        private int _hoverIndex = -1;
        private int _pressedIndex = -1;
        private bool _dragScroll;
        private double _dragOffset;
        private bool _menuOpen;

        protected override HitTestResult HitTestCore(PointHitTestParameters hitTestParameters)
        {
            Point p = hitTestParameters.HitPoint;
            if (p.X >= 0 && p.Y >= 0 && p.X <= ActualWidth && p.Y <= ActualHeight) return new PointHitTestResult(this, p);
            return null;
        }

        public bool IsMenuOpen { get { return _menuOpen; } }

        private static Style _menuStyle;
        private static Style _sepStyle;

        public PlaylistView()
        {
            Focusable = false;
            ClipToBounds = true;
            SnapsToDevicePixels = true;
            ToolTipService.SetInitialShowDelay(this, 600);
            ToolTipService.SetShowDuration(this, 8000);
        }

        private double MaxScroll
        {
            get
            {
                int n = Items == null ? 0 : Items.Count;
                return Math.Max(0, n * RowH - ActualHeight);
            }
        }

        public void NotifyItemsChanged()
        {
            _scroll = Math.Max(0, Math.Min(MaxScroll, _scroll));
            InvalidateVisual();
        }

        public void ScrollToTop()
        {
            _scroll = 0;
            InvalidateVisual();
        }

        public void EnsureVisible(int idx)
        {
            if (idx < 0 || ActualHeight <= 0) return;
            double top = idx * RowH;
            double bottom = top + RowH;
            if (top < _scroll) _scroll = top;
            else if (bottom > _scroll + ActualHeight) _scroll = bottom - ActualHeight + 4;
            _scroll = Math.Max(0, Math.Min(MaxScroll, Math.Round(_scroll)));
            InvalidateVisual();
        }

        public void TickAnimation(double phase, bool playing)
        {
            _animPhase = phase;
            int cur = GetCurrentIndex != null ? GetCurrentIndex() : -1;
            if (cur >= 0 && playing)
            {
                double top = cur * RowH - _scroll;
                if (top + RowH >= 0 && top <= ActualHeight) InvalidateVisual();
            }
        }

        public void InvalidatePlayState()
        {
            InvalidateVisual();
        }

        private int HitRow(double y)
        {
            if (Items == null) return -1;
            int idx = (int)Math.Floor((y + _scroll) / RowH);
            if (idx < 0 || idx >= Items.Count) return -1;
            return idx;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            Point p = e.GetPosition(this);
            if (_dragScroll)
            {
                double contentH = Math.Max(1, (Items == null ? 0 : Items.Count) * RowH);
                double thumbH = ThumbHeight(contentH);
                double max = MaxScroll;
                double trackH = Math.Max(1, ActualHeight - 12 - thumbH);
                double t = (p.Y - 6 - _dragOffset) / trackH;
                _scroll = Math.Max(0, Math.Min(max, t * max));
                InvalidateVisual();
                return;
            }
            int idx = p.X >= ActualWidth - 12 && MaxScroll > 0 ? -1 : HitRow(p.Y);
            if (idx != _hoverIndex)
            {
                _hoverIndex = idx;
                if (idx >= 0 && Items != null)
                {
                    ToolTip = Items[idx].Path;
                }
                else
                {
                    ToolTip = null;
                }
                InvalidateVisual();
            }
            Cursor = idx >= 0 ? Cursors.Hand : Cursors.Arrow;
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(MouseEventArgs e)
        {
            if (_hoverIndex != -1) { _hoverIndex = -1; InvalidateVisual(); }
            base.OnMouseLeave(e);
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            Point p = e.GetPosition(this);
            if (p.X >= ActualWidth - 15 && MaxScroll > 0)
            {
                double contentH = Math.Max(1, Items.Count * RowH);
                double thumbH = ThumbHeight(contentH);
                double thumbY = ThumbY(contentH, thumbH);
                if (p.Y >= thumbY && p.Y <= thumbY + thumbH)
                {
                    _dragScroll = true;
                    _dragOffset = p.Y - thumbY;
                    CaptureMouse();
                }
                else
                {
                    // 点击空白轨道翻页
                    double page = ActualHeight * 0.85;
                    _scroll = Math.Max(0, Math.Min(MaxScroll, _scroll + (p.Y > thumbY ? page : -page)));
                    InvalidateVisual();
                }
                e.Handled = true;
                return;
            }
            int idx = HitRow(p.Y);
            if (idx >= 0)
            {
                _pressedIndex = idx;
                // 单击即播放
                if (ItemActivated != null) ItemActivated(idx);
            }
            base.OnMouseLeftButtonDown(e);
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            _pressedIndex = -1;
            if (_dragScroll)
            {
                _dragScroll = false;
                if (IsMouseCaptured) ReleaseMouseCapture();
            }
            base.OnMouseLeftButtonUp(e);
        }

        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            _dragScroll = false;
            base.OnLostMouseCapture(e);
        }

        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            if (MaxScroll > 0)
            {
                _scroll = Math.Max(0, Math.Min(MaxScroll, _scroll - (e.Delta / 120.0) * RowH * 3));
                _hoverIndex = HitRow(e.GetPosition(this).Y);
                InvalidateVisual();
            }
            e.Handled = true;
            base.OnMouseWheel(e);
        }

        protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
        {
            int idx = HitRow(e.GetPosition(this).Y);
            ShowContextMenu(idx);
            e.Handled = true;
            base.OnMouseRightButtonUp(e);
        }

        internal static void EnsureMenuStyles()
        {
            if (_menuStyle != null) return;
            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border));
            border.Name = "Bd";
            border.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
            border.SetValue(Border.PaddingProperty, new Thickness(12, 6, 18, 6));
            border.SetValue(Border.MarginProperty, new Thickness(3, 1, 3, 1));
            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.ContentSourceProperty, "Header");
            cp.SetValue(ContentPresenter.RecognizesAccessKeyProperty, true);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            border.AppendChild(cp);
            ControlTemplate tpl = new ControlTemplate(typeof(MenuItem));
            tpl.VisualTree = border;
            Trigger trig = new Trigger { Property = MenuItem.IsHighlightedProperty, Value = true };
            trig.Setters.Add(new Setter(Border.BackgroundProperty, new SolidColorBrush(Color.FromArgb(44, 255, 178, 38)), "Bd"));
            tpl.Triggers.Add(trig);
            Trigger trig2 = new Trigger { Property = MenuItem.IsEnabledProperty, Value = false };
            trig2.Setters.Add(new Setter(UIElement.OpacityProperty, 0.4, "Bd"));
            tpl.Triggers.Add(trig2);
            _menuStyle = new Style(typeof(MenuItem));
            _menuStyle.Setters.Add(new Setter(MenuItem.TemplateProperty, tpl));
            _menuStyle.Setters.Add(new Setter(MenuItem.ForegroundProperty, new SolidColorBrush(Color.FromRgb(232, 237, 244))));
            _menuStyle.Setters.Add(new Setter(MenuItem.FontFamilyProperty, Ui.FontFamily));
            _menuStyle.Setters.Add(new Setter(MenuItem.FontSizeProperty, 12.5));
            _menuStyle.Setters.Add(new Setter(MenuItem.CursorProperty, Cursors.Hand));
            _menuStyle.Seal();

            FrameworkElementFactory line = new FrameworkElementFactory(typeof(Border));
            line.SetValue(Border.HeightProperty, 1.0);
            line.SetValue(Border.BackgroundProperty, new SolidColorBrush(Color.FromArgb(24, 255, 255, 255)));
            line.SetValue(Border.MarginProperty, new Thickness(8, 4, 8, 4));
            ControlTemplate setpl = new ControlTemplate(typeof(Separator));
            setpl.VisualTree = line;
            _sepStyle = new Style(typeof(Separator));
            _sepStyle.Setters.Add(new Setter(Separator.TemplateProperty, setpl));
            _sepStyle.Seal();
        }

        internal static MenuItem MakeMenuItem(string header, bool enabled, Action action)
        {
            EnsureMenuStyles();
            MenuItem mi = new MenuItem();
            mi.Header = header;
            mi.IsEnabled = enabled;
            mi.Style = _menuStyle;
            mi.Click += delegate { if (action != null) action(); };
            return mi;
        }

        internal static Separator MakeMenuSeparator()
        {
            EnsureMenuStyles();
            return new Separator { Style = _sepStyle };
        }

        // 与播放列表菜单同款的暗色弹出菜单（控件区右键菜单复用）
        internal static ContextMenu CreateMenu()
        {
            EnsureMenuStyles();
            ContextMenu menu = new ContextMenu();
            menu.Placement = PlacementMode.MousePoint;
            menu.Background = new SolidColorBrush(Color.FromRgb(24, 28, 35));
            menu.BorderBrush = new SolidColorBrush(Color.FromArgb(38, 255, 255, 255));
            menu.BorderThickness = new Thickness(1);
            menu.Padding = new Thickness(4);
            menu.HasDropShadow = true;
            menu.FontFamily = Ui.FontFamily;
            // 自定义弹出层外观：默认 ContextMenu 模板在 Windows 11 下会在左侧多出一条白色滚动区域并遮住文字
            ControlTemplate tpl = new ControlTemplate(typeof(ContextMenu));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.SetValue(Border.BackgroundProperty, new SolidColorBrush(Color.FromRgb(24, 28, 35)));
            bd.SetValue(Border.BorderBrushProperty, new SolidColorBrush(Color.FromArgb(38, 255, 255, 255)));
            bd.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            bd.SetValue(Border.PaddingProperty, new Thickness(4));
            FrameworkElementFactory host = new FrameworkElementFactory(typeof(StackPanel));
            host.SetValue(StackPanel.IsItemsHostProperty, true);
            bd.AppendChild(host);
            tpl.VisualTree = bd;
            menu.Template = tpl;
            return menu;
        }

        private void ShowContextMenu(int idx)
        {
            ContextMenu menu = CreateMenu();
            menu.PlacementTarget = this;
            _menuOpen = true;
            menu.Closed += delegate { _menuOpen = false; };
            if (idx >= 0)
            {
                int captured = idx;
                MenuItem play = MakeMenuItem("播放", true, delegate { if (ItemActivated != null) ItemActivated(captured); });
                play.FontWeight = FontWeights.SemiBold;
                menu.Items.Add(play);
                menu.Items.Add(MakeMenuItem("从列表中移除", true, delegate { if (RemoveRequested != null) RemoveRequested(captured); }));
                menu.Items.Add(MakeMenuSeparator());
                menu.Items.Add(MakeMenuItem("在资源管理器中显示", true, delegate { if (RevealRequested != null) RevealRequested(captured); }));
                menu.Items.Add(MakeMenuSeparator());
            }
            int count = Items == null ? 0 : Items.Count;
            menu.Items.Add(MakeMenuItem("清空播放列表", count > 0, delegate { if (ClearRequested != null) ClearRequested(); }));
            menu.IsOpen = true;
        }

        private double ThumbHeight(double contentH)
        {
            double viewH = Math.Max(1, ActualHeight - 12);
            return Math.Max(34, viewH * (viewH / contentH));
        }

        private double ThumbY(double contentH, double thumbH)
        {
            double viewH = Math.Max(1, ActualHeight - 12);
            double max = MaxScroll;
            double t = max > 0 ? _scroll / max : 0;
            return 6 + (viewH - thumbH) * t;
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w <= 0 || h <= 0) return;
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
            int n = Items == null ? 0 : Items.Count;
            if (n == 0)
            {
                FormattedText em = Ui.Text(this, "播放列表为空", 12.5, Ui.BrText3, Ui.Regular, w, TextAlignment.Center, false);
                dc.DrawText(em, new Point(0, h / 2 - em.Height / 2));
                return;
            }
            int cur = GetCurrentIndex != null ? GetCurrentIndex() : -1;
            bool playing = IsPlaying != null && IsPlaying();
            int slideshow = GetSlideshowSeconds != null ? GetSlideshowSeconds() : 5;
            double rightPad = MaxScroll > 0 ? 8 : 0;
            int first = Math.Max(0, (int)Math.Floor(_scroll / RowH));
            int last = Math.Min(n - 1, (int)Math.Floor((_scroll + h) / RowH));
            for (int i = first; i <= last; i++)
            {
                MediaItem it = Items[i];
                double y = i * RowH - _scroll;
                double rowX = 8, rowW = w - 16 - rightPad, rowH = RowH - 6;
                Rect row = new Rect(rowX, y + 3, rowW, rowH);
                bool isCur = i == cur;
                bool isHover = i == _hoverIndex;
                if (isCur)
                {
                    LinearGradientBrush rb = new LinearGradientBrush(Color.FromArgb(48, 255, 178, 38), Color.FromArgb(10, 255, 178, 38), new Point(0, 0.5), new Point(1, 0.5));
                    dc.DrawRoundedRectangle(rb, null, row, 10, 10);
                    dc.DrawRoundedRectangle(Ui.BrAccent, null, new Rect(rowX, y + 3 + 14, 3, rowH - 28), 1.5, 1.5);
                }
                else if (isHover)
                {
                    dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(20, 255, 255, 255)), null, row, 10, 10);
                }
                // 序号 / 播放指示
                double ix = 29;
                if (isCur)
                {
                    if (playing)
                    {
                        for (int b = 0; b < 3; b++)
                        {
                            double ph = _animPhase * 7.5 + b * 1.7;
                            double bh = 5 + 9 * Math.Abs(Math.Sin(ph));
                            dc.DrawRoundedRectangle(Ui.BrAccent, null, new Rect(ix - 6 + b * 4.6, y + RowH / 2 - bh / 2, 2.8, bh), 1.4, 1.4);
                        }
                    }
                    else
                    {
                        Pen pp = new Pen(Ui.BrAccent, 1.8); pp.LineJoin = PenLineJoin.Round;
                        StreamGeometry tri = new StreamGeometry();
                        using (StreamGeometryContext c = tri.Open())
                        {
                            c.BeginFigure(new Point(ix - 4.5, y + RowH / 2 - 5.5), true, true);
                            c.LineTo(new Point(ix + 5.0, y + RowH / 2), true, true);
                            c.LineTo(new Point(ix - 4.5, y + RowH / 2 + 5.5), true, true);
                        }
                        dc.DrawGeometry(Ui.BrAccent, pp, tri);
                    }
                }
                else
                {
                    FormattedText num = Ui.Text(this, (i + 1).ToString(), 11, new SolidColorBrush(Color.FromRgb(99, 110, 126)), Ui.Regular, 26, TextAlignment.Center, false);
                    dc.DrawText(num, new Point(ix - 19, y + RowH / 2 - num.Height / 2));
                }
                // 类型徽标
                Color kc = Ui.KindColor(it.Kind);
                Rect badge = new Rect(45, y + RowH / 2 - 12, 41, 24);
                dc.DrawRoundedRectangle(Ui.AlphaBrush(kc, 26), new Pen(Ui.AlphaBrush(kc, 70), 1), badge, 6, 6);
                string ext = it.Extension.Length > 4 ? it.Extension.Substring(0, 4) : it.Extension;
                FormattedText extFt = Ui.Text(this, ext, 8.8, Ui.AlphaBrush(kc, 255), Ui.Bold, 41, TextAlignment.Center, false);
                dc.DrawText(extFt, new Point(45, y + RowH / 2 - extFt.Height / 2));
                // 文件名
                double tx = 96;
                double maxTextW = Math.Max(40, w - tx - 14 - rightPad);
                FormattedText name = Ui.Text(this, it.FileName, 12.8, isCur ? Ui.BrWhite : new SolidColorBrush(Color.FromRgb(222, 228, 238)), isCur ? Ui.SemiBold : Ui.Regular, maxTextW, TextAlignment.Left, true);
                dc.DrawText(name, new Point(tx, y + RowH / 2 - 22));
                // 副标题
                string sub = MediaCatalog.KindLabel(it.Kind) + " · " + it.Extension;
                if (it.Kind == MediaKind.Image) sub += " · 每张 " + slideshow + " 秒";
                else if (it.DurationKnown && it.Duration > 0.01) sub += " · " + FormatUtil.Time(it.Duration);
                FormattedText subFt = Ui.Text(this, sub, 10.6, isCur ? new SolidColorBrush(Color.FromRgb(203, 180, 137)) : Ui.BrText3, Ui.Regular, maxTextW, TextAlignment.Left, true);
                dc.DrawText(subFt, new Point(tx, y + RowH / 2 + 3));
                if (i < last)
                {
                    dc.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb(11, 255, 255, 255)), 1), new Point(16, y + RowH), new Point(w - 18 - rightPad, y + RowH));
                }
            }
            // 自定义细滚动条
            if (MaxScroll > 0)
            {
                double contentH = n * RowH;
                double thumbH = ThumbHeight(contentH);
                double thumbY = ThumbY(contentH, thumbH);
                double sx = w - 6;
                dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(16, 255, 255, 255)), null, new Rect(sx, 8, 3, h - 16), 1.5, 1.5);
                dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(_dragScroll ? (byte)150 : (byte)92, 255, 255, 255)), null, new Rect(sx, thumbY, 3, thumbH), 1.5, 1.5);
            }
        }
    }

    /// <summary>音频播放时的可视化舞台：唱片 + 曲名 + 动态均衡条。</summary>
    public sealed class AudioStage : FrameworkElement
    {
        private string _title = "";
        private string _ext = "";
        private string _subtitle = "";
        private bool _playing;
        private double _angle;
        private double _phase;

        public AudioStage()
        {
            IsHitTestVisible = false;
            ClipToBounds = true;
        }

        public void SetInfo(string title, string ext, string subtitle, bool playing)
        {
            _title = title ?? "";
            _ext = ext ?? "";
            _subtitle = subtitle ?? "";
            _playing = playing;
            InvalidateVisual();
        }

        public void Tick(double dt, bool playing)
        {
            _playing = playing;
            if (playing)
            {
                _angle += dt * 26.0;
                _phase += dt;
                if (_angle > 360) _angle -= 360;
                InvalidateVisual();
            }
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w <= 0 || h <= 0) return;
            // 基底渐变
            LinearGradientBrush baseBg = Ui.VerticalGrad(Color.FromRgb(14, 17, 24), Color.FromRgb(7, 9, 13));
            dc.DrawRectangle(baseBg, null, new Rect(0, 0, w, h));
            // 柔光
            double minWH = Math.Min(w, h);
            RadialGradientBrush glow1 = new RadialGradientBrush(Color.FromArgb(42, 255, 158, 42), Color.FromArgb(0, 255, 158, 42));
            glow1.Center = new Point(0.25, 0.24); glow1.GradientOrigin = new Point(0.25, 0.24); glow1.RadiusX = 0.55; glow1.RadiusY = 0.55;
            dc.DrawRectangle(glow1, null, new Rect(0, 0, w, h));
            RadialGradientBrush glow2 = new RadialGradientBrush(Color.FromArgb(34, 72, 140, 232), Color.FromArgb(0, 72, 140, 232));
            glow2.Center = new Point(0.78, 0.8); glow2.GradientOrigin = new Point(0.78, 0.8); glow2.RadiusX = 0.55; glow2.RadiusY = 0.55;
            dc.DrawRectangle(glow2, null, new Rect(0, 0, w, h));

            double s = Math.Min(1.0, Math.Min(w / 760.0, h / 560.0));
            if (s < 0.66) s = 0.66;
            double cx = w / 2, cy = h / 2 - 6 * s;
            double R = 92 * s;
            double discCy = cy - 44 * s;

            // 唱片阴影
            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(40, 0, 0, 0)), null, new Point(cx, discCy + 14 * s), R + 16 * s, R + 14 * s);
            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(70, 0, 0, 0)), null, new Point(cx, discCy + 8 * s), R + 6 * s, R + 4 * s);

            // 唱片本体
            LinearGradientBrush discBrush = new LinearGradientBrush(Color.FromRgb(40, 46, 58), Color.FromRgb(14, 17, 23), new Point(0.2, 0), new Point(0.85, 1));
            dc.DrawEllipse(discBrush, new Pen(new SolidColorBrush(Color.FromArgb(62, 255, 255, 255)), 1), new Point(cx, discCy), R, R);
            dc.PushClip(new EllipseGeometry(new Point(cx, discCy), R - 0.8, R - 0.8));
            dc.PushTransform(new RotateTransform(_angle, cx, discCy));
            // 纹路
            for (int i = 1; i <= 4; i++)
            {
                double rr = R * (1 - i * 0.13);
                dc.DrawEllipse(null, new Pen(new SolidColorBrush(Color.FromArgb((byte)(i == 1 ? 26 : 16), 255, 255, 255)), 1), new Point(cx, discCy), rr, rr);
            }
            // 旋转反光弧
            StreamGeometry arc = new StreamGeometry();
            using (StreamGeometryContext c = arc.Open())
            {
                c.BeginFigure(new Point(cx - R * 0.72, discCy - R * 0.12), false, false);
                c.ArcTo(new Point(cx + R * 0.12, discCy - R * 0.72), new Size(R * 0.74, R * 0.74), 0, false, SweepDirection.Clockwise, true, true);
            }
            Pen arcPen = new Pen(new SolidColorBrush(Color.FromArgb(42, 255, 255, 255)), 5 * s);
            arcPen.StartLineCap = PenLineCap.Round; arcPen.EndLineCap = PenLineCap.Round;
            dc.DrawGeometry(null, arcPen, arc);
            StreamGeometry arc2 = new StreamGeometry();
            using (StreamGeometryContext c = arc2.Open())
            {
                c.BeginFigure(new Point(cx + R * 0.76, discCy + R * 0.1), false, false);
                c.ArcTo(new Point(cx + R * 0.36, discCy + R * 0.72), new Size(R * 0.74, R * 0.74), 0, false, SweepDirection.Clockwise, true, true);
            }
            Pen arcPen2 = new Pen(new SolidColorBrush(Color.FromArgb(26, 255, 178, 38)), 3 * s);
            arcPen2.StartLineCap = PenLineCap.Round; arcPen2.EndLineCap = PenLineCap.Round;
            dc.DrawGeometry(null, arcPen2, arc2);
            // 中央标签
            double lr = R * 0.385;
            dc.DrawEllipse(Ui.BrAccentGrad, new Pen(new SolidColorBrush(Color.FromArgb(70, 255, 255, 255)), 1), new Point(cx, discCy), lr, lr);
            dc.DrawEllipse(null, new Pen(new SolidColorBrush(Color.FromArgb(50, 0, 0, 0)), 1), new Point(cx, discCy), lr * 0.82, lr * 0.82);
            DrawMusicNote(dc, new Point(cx, discCy), lr * 0.62, Ui.BrDark);
            dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(18, 20, 26)), new Pen(new SolidColorBrush(Color.FromArgb(100, 255, 255, 255)), 1), new Point(cx, discCy), 4.2 * s, 4.2 * s);
            dc.Pop();
            dc.Pop();

            // 顶部胶囊：AUDIO · 格式
            string pill = "AUDIO" + (_ext.Length > 0 ? " · " + _ext : "");
            FormattedText pft = Ui.Text(this, pill, 10.2 * Math.Max(0.9, s), Ui.BrAccent, Ui.SemiBold);
            double pw = pft.Width + 36, ph = 24;
            double py = discCy - R - 44 * s;
            dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(38, 255, 178, 38)), new Pen(new SolidColorBrush(Color.FromArgb(72, 255, 178, 38)), 1), new Rect(cx - pw / 2, py, pw, ph), 12, 12);
            // 小圆点（播放状态）
            dc.DrawEllipse(_playing ? Ui.BrAccent : Ui.BrText3, null, new Point(cx - pw / 2 + 12, py + ph / 2), 2.6, 2.6);
            dc.DrawText(pft, new Point(cx - pw / 2 + 21, py + (ph - pft.Height) / 2));

            // 标题
            double titleY = discCy + R + 26 * s;
            double maxTW = Math.Max(120, w - 120);
            FormattedText tf = Ui.Text(this, _title, 22.5 * s, Ui.BrText, Ui.SemiBold, maxTW, TextAlignment.Center, true);
            dc.DrawText(tf, new Point(cx - maxTW / 2, titleY));
            // 副标题
            FormattedText sf = Ui.Text(this, _subtitle, 11.8 * s, Ui.BrText2, Ui.Regular, maxTW, TextAlignment.Center, true);
            dc.DrawText(sf, new Point(cx - maxTW / 2, titleY + tf.Height + 7 * s));

            // 均衡器
            double eqY = titleY + tf.Height + sf.Height + 26 * s;
            int bars = 9;
            double bw = 3.6 * s, gap = 4.6 * s;
            double totalW = bars * bw + (bars - 1) * gap;
            double startX = cx - totalW / 2;
            for (int i = 0; i < bars; i++)
            {
                double hgt;
                if (_playing)
                {
                    double a = Math.Sin(_phase * 6.2 + i * 0.82);
                    double b = Math.Sin(_phase * 3.1 + i * 1.7);
                    hgt = 5 * s + (10 + 9 * Math.Abs(a) + 5 * Math.Abs(b)) * s * (0.72 + 0.28 * Math.Sin(i * 1.3 + 0.5));
                    if (hgt > 29 * s) hgt = 29 * s;
                }
                else
                {
                    hgt = 5 * s;
                }
                double bx = startX + i * (bw + gap);
                Brush bb = _playing ? Ui.AlphaBrush(i % 2 == 0 ? Ui.ColAccent : Color.FromRgb(255, 205, 120), 210) : Ui.AlphaBrush(Colors.White, 52);
                dc.DrawRoundedRectangle(bb, null, new Rect(bx, eqY - hgt, bw, hgt), bw / 2, bw / 2);
            }
        }

        private static void DrawMusicNote(DrawingContext dc, Point center, double size, Brush brush)
        {
            // 双音符，以 center 为中心，总高约 size*2
            double s = size / 10.0;
            dc.PushTransform(new TranslateTransform(center.X, center.Y));
            dc.PushTransform(new ScaleTransform(s, s));
            // 两个符头
            dc.PushTransform(new RotateTransform(-22, -5.6, 5.2));
            dc.DrawEllipse(brush, null, new Point(-5.6, 5.2), 4.0, 3.0);
            dc.Pop();
            dc.PushTransform(new RotateTransform(-22, 4.8, 3.2));
            dc.DrawEllipse(brush, null, new Point(4.8, 3.2), 4.0, 3.0);
            dc.Pop();
            Pen sp = new Pen(brush, 1.9);
            sp.StartLineCap = PenLineCap.Round; sp.EndLineCap = PenLineCap.Round;
            dc.DrawLine(sp, new Point(-2.0, 4.6), new Point(-2.0, -7.8));
            dc.DrawLine(sp, new Point(8.4, 2.6), new Point(8.4, -9.8));
            Pen beam = new Pen(brush, 3.1);
            beam.StartLineCap = PenLineCap.Round; beam.EndLineCap = PenLineCap.Round;
            dc.DrawLine(beam, new Point(-2.0, -7.6), new Point(8.4, -9.7));
            dc.Pop();
            dc.Pop();
        }
    }

    /// <summary>空状态拖放舞台。</summary>
    public sealed class DropStageView : FrameworkElement
    {
        public event EventHandler ChooseFilesRequested;
        public event EventHandler DoubleClickRequested;

        private Rect _btnRect;
        private bool _hoverBtn;
        private bool _pressedBtn;

        public DropStageView()
        {
            ClipToBounds = true;
        }

        // 该点是否落在“选择文件”按钮上（按钮需要响应点击；其余空白区域可用来拖动窗口）
        public bool IsPointOnButton(Point p)
        {
            return _btnRect.Contains(p);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            Point p = e.GetPosition(this);
            bool over = _btnRect.Contains(p);
            if (over != _hoverBtn)
            {
                _hoverBtn = over;
                Cursor = over ? Cursors.Hand : Cursors.Arrow;
                InvalidateVisual();
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(MouseEventArgs e)
        {
            if (_hoverBtn || _pressedBtn) { _hoverBtn = false; _pressedBtn = false; Cursor = Cursors.Arrow; InvalidateVisual(); }
            base.OnMouseLeave(e);
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            Point p = e.GetPosition(this);
            if (e.ClickCount == 2 && !_btnRect.Contains(p))
            {
                if (DoubleClickRequested != null) DoubleClickRequested(this, EventArgs.Empty);
                e.Handled = true;
                return;
            }
            if (_btnRect.Contains(p))
            {
                _pressedBtn = true;
                CaptureMouse();
                InvalidateVisual();
                e.Handled = true;
            }
            base.OnMouseLeftButtonDown(e);
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            if (_pressedBtn)
            {
                _pressedBtn = false;
                if (IsMouseCaptured) ReleaseMouseCapture();
                Point p = e.GetPosition(this);
                if (_btnRect.Contains(p))
                {
                    InvalidateVisual();
                    if (ChooseFilesRequested != null) ChooseFilesRequested(this, EventArgs.Empty);
                }
                e.Handled = true;
            }
            base.OnMouseLeftButtonUp(e);
        }

        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            _pressedBtn = false; InvalidateVisual(); base.OnLostMouseCapture(e);
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w <= 0 || h <= 0) return;
            // 背景
            LinearGradientBrush bg = new LinearGradientBrush(Color.FromRgb(13, 16, 22), Color.FromRgb(7, 9, 13), new Point(0.2, 0), new Point(0.8, 1));
            dc.DrawRectangle(bg, null, new Rect(0, 0, w, h));
            dc.DrawRectangle(Ui.DotGrid, null, new Rect(0, 0, w, h));
            RadialGradientBrush glow = new RadialGradientBrush(Color.FromArgb(34, 255, 162, 40), Color.FromArgb(0, 255, 162, 40));
            glow.Center = new Point(0.5, 0.42); glow.GradientOrigin = new Point(0.5, 0.42); glow.RadiusX = 0.5; glow.RadiusY = 0.5;
            dc.DrawRectangle(glow, null, new Rect(0, 0, w, h));

            double cx = w / 2;
            double s = Math.Min(1.0, Math.Min(w / 1020.0, h / 690.0));
            if (s < 0.82) s = 0.82;
            double cy = h / 2 + 28 * s;

            // 图标
            double logoSize = 88 * s;
            Rect logoRect = new Rect(cx - logoSize / 2, cy - 190 * s, logoSize, logoSize);
            Ui.DrawLogoMark(dc, logoRect, true);

            // 主标题
            FormattedText title = Ui.Text(this, "把文件拖到这里播放", 27 * s, Ui.BrText, Ui.SemiBold, w - 100, TextAlignment.Center, false);
            dc.DrawText(title, new Point(50, cy - 72 * s));
            // 副标题
            FormattedText sub = Ui.Text(this, "单个文件直接播放  ·  多个文件自动排入播放列表待播", 13 * s, Ui.BrText2, Ui.Regular, w - 100, TextAlignment.Center, false);
            dc.DrawText(sub, new Point(50, cy - 28 * s));

            // 格式胶囊
            string[] labels = { "视频  MP4 · MKV · HEVC · FLV · WebM", "音频  MP3 · AAC · FLAC · OGG", "图片  JPG · PNG · BMP" };
            Color[] cols = { Ui.ColVideo, Ui.ColAudio, Ui.ColImage };
            double chipH = 28, chipFont = 10.8 * Math.Max(0.92, s), gap = 9;
            FormattedText[] fts = new FormattedText[3];
            double totalW = 0;
            for (int i = 0; i < 3; i++)
            {
                fts[i] = Ui.Text(this, labels[i], chipFont, Ui.AlphaBrush(cols[i], 235), Ui.Medium);
                totalW += fts[i].Width + 26;
            }
            totalW += gap * 2;
            double chipX = cx - totalW / 2;
            double chipY = cy + 14 * s;
            for (int i = 0; i < 3; i++)
            {
                double cw = fts[i].Width + 26;
                Rect cr = new Rect(chipX, chipY, cw, chipH);
                dc.DrawRoundedRectangle(Ui.AlphaBrush(cols[i], 20), new Pen(Ui.AlphaBrush(cols[i], 56), 1), cr, 14, 14);
                dc.DrawText(fts[i], new Point(chipX + 13, chipY + (chipH - fts[i].Height) / 2));
                chipX += cw + gap;
            }

            // 选择按钮
            double bw = 178, bh = 46;
            _btnRect = new Rect(cx - bw / 2, cy + 70 * s, bw, bh);
            Brush btnBg = _pressedBtn ? Ui.BrAccentGradDown : (_hoverBtn ? Ui.BrAccentGradHover : Ui.BrAccentGrad);
            dc.DrawRoundedRectangle(btnBg, null, _btnRect, bh / 2, bh / 2);
            FormattedText bft = Ui.Text(this, "选择文件", 14.5, Ui.BrDark, Ui.SemiBold);
            double contentW = bft.Width + 24;
            double bx = _btnRect.X + (bw - contentW) / 2;
            GlyphPainter.Draw(dc, Glyph.Folder, new Rect(bx, _btnRect.Y + (bh - 17) / 2, 17, 17), Ui.BrDark);
            dc.DrawText(bft, new Point(bx + 24, _btnRect.Y + (bh - bft.Height) / 2));

            // 底部提示
            FormattedText hint = Ui.Text(this, "也可以按 Ctrl+O 选择文件，或拖入整个文件夹", 11.5, Ui.BrText3, Ui.Regular, w - 100, TextAlignment.Center, false);
            dc.DrawText(hint, new Point(50, _btnRect.Bottom + 22));
        }
    }

    /// <summary>鼠标移入拖放时的强调遮罩。</summary>
    public sealed class DropOverlayView : FrameworkElement
    {
        public DropOverlayView()
        {
            IsHitTestVisible = false;
            Visibility = Visibility.Collapsed;
        }

        // 拖到播放列表上方时为“追加”模式：文案改为加入待播，并高亮播放列表面板区域
        public bool AppendMode;
        public Rect AppendRect;

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w <= 0 || h <= 0) return;
            if (AppendMode)
            {
                dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(96, 8, 10, 14)), null, new Rect(0, 0, w, h));
                if (AppendRect.Width > 8 && AppendRect.Height > 8)
                {
                    Rect hl = new Rect(AppendRect.X - 3, AppendRect.Y - 3, AppendRect.Width + 6, AppendRect.Height + 6);
                    dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(30, 255, 178, 38)), new Pen(Ui.BrAccent, 2), hl, 14, 14);
                    double tx = AppendRect.X + AppendRect.Width / 2;
                    // 文案放在列表下方的空白区（约 72% 高度处），避免遮住列表项文字
                    double ty = AppendRect.Y + AppendRect.Height * 0.72;
                    double tw = Math.Max(120, AppendRect.Width - 24);
                    FormattedText at = Ui.Text(this, "松开鼠标", 20, Ui.BrWhite, Ui.SemiBold, tw, TextAlignment.Center, false);
                    dc.DrawText(at, new Point(tx - tw / 2, ty - 30));
                    FormattedText asub = Ui.Text(this, "加入播放列表末尾", 12.5, Ui.BrText2, Ui.Regular, tw, TextAlignment.Center, false);
                    dc.DrawText(asub, new Point(tx - tw / 2, ty + 4));
                }
                return;
            }
            dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(150, 8, 10, 14)), null, new Rect(0, 0, w, h));
            Pen p = new Pen(Ui.BrAccent, 2.2);
            p.DashStyle = new DashStyle(new double[] { 5, 3 }, 0);
            dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(26, 255, 178, 38)), p, new Rect(8, 8, w - 16, h - 16), 14, 14);
            double cx = w / 2, cy = h / 2;
            Ui.DrawLogoMark(dc, new Rect(cx - 42, cy - 112, 84, 84), true);
            FormattedText t = Ui.Text(this, "松开鼠标，立即播放", 26, Ui.BrWhite, Ui.SemiBold, w - 80, TextAlignment.Center, false);
            dc.DrawText(t, new Point(40, cy - 6));
            FormattedText s = Ui.Text(this, "单个文件直接播放  ·  多个文件排入播放列表待播", 13, Ui.BrText2, Ui.Regular, w - 80, TextAlignment.Center, false);
            dc.DrawText(s, new Point(40, cy + 38));
        }
    }

    }
