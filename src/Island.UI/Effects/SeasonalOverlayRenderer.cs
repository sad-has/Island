using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Island.UI.Effects;

/// <summary>
/// Generates cached high-resolution seasonal edge/corner textures (winter frost, summer sunbeams, spring bloom, autumn maple, storm mist).
/// </summary>
public static class SeasonalOverlayRenderer
{
    public static BitmapSource CreateSeasonalOverlay(string seasonKey, int width, int height)
    {
        var w = Math.Max(200, width);
        var h = Math.Max(140, height);
        var key = string.IsNullOrWhiteSpace(seasonKey) ? "winter" : seasonKey.Trim().ToLowerInvariant();

        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            switch (key)
            {
                case "summer":
                    DrawSummerSunbeamsAndHaze(dc, w, h);
                    break;
                case "spring":
                    DrawSpringBloomMist(dc, w, h);
                    break;
                case "autumn":
                    DrawAutumnFoliageMist(dc, w, h);
                    break;
                case "rainy":
                    DrawRainStormMistAndDroplets(dc, w, h);
                    break;
                default:
                    DrawWinterFrost(dc, w, h);
                    break;
            }
        }

        var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        rtb.Freeze();
        return rtb;
    }

    private static void DrawSummerSunbeamsAndHaze(DrawingContext dc, double w, double h)
    {
        // Warm golden solar flare halo anchored softly in the top-right corner & bottom-left warmth
        DrawRadialGlow(dc, new Point(w * 0.92, h * 0.04), 0.44 * w, 0.72 * h, 108, 251, 191, 36);
        DrawRadialGlow(dc, new Point(w * 0.96, h * 0.08), 0.24 * w, 0.40 * h, 86, 253, 224, 130);
        DrawRadialGlow(dc, new Point(w * 0.06, h * 0.95), 0.30 * w, 0.48 * h, 56, 245, 158, 11);

        // Warm sunlit upper rim highlight along the top curve
        var topSun = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(0, 1)
        };
        topSun.GradientStops.Add(new GradientStop(Color.FromArgb(62, 253, 224, 130), 0.0));
        topSun.GradientStops.Add(new GradientStop(Color.FromArgb(24, 245, 158, 11), 0.45));
        topSun.GradientStops.Add(new GradientStop(Color.FromArgb(0, 245, 158, 11), 1.0));
        topSun.Freeze();
        dc.DrawRectangle(topSun, null, new Rect(0, 0, w, 24));

        // Diagonal volumetric golden sunbeams fanning from upper-right corner
        var beamAngles = new[]
        {
            (0.95, -0.02, 0.56, 0.48, 0.48, 0.34, 34),
            (0.92, -0.03, 0.64, 0.74, 0.56, 0.60, 26),
            (0.98, 0.05, 0.74, 0.92, 0.68, 0.80, 22),
            (0.86, -0.02, 0.42, 0.36, 0.36, 0.25, 20),
            (1.01, 0.14, 0.82, 0.98, 0.76, 0.90, 24)
        };

        foreach (var (sx, sy, x1, y1, x2, y2, alpha) in beamAngles)
        {
            var geom = new StreamGeometry();
            using (var ctx = geom.Open())
            {
                ctx.BeginFigure(new Point(sx * w, sy * h), isFilled: true, isClosed: true);
                ctx.LineTo(new Point(x1 * w, y1 * h), isStroked: false, isSmoothJoin: false);
                ctx.LineTo(new Point(x2 * w, y2 * h), isStroked: false, isSmoothJoin: false);
            }
            geom.Freeze();

            var rayBrush = new LinearGradientBrush
            {
                StartPoint = new Point(sx * w, sy * h),
                EndPoint = new Point(((x1 + x2) * 0.5) * w, ((y1 + y2) * 0.5) * h),
                MappingMode = BrushMappingMode.Absolute
            };
            rayBrush.GradientStops.Add(new GradientStop(Color.FromArgb((byte)alpha, 253, 224, 130), 0.0));
            rayBrush.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(alpha * 0.45), 251, 191, 36), 0.45));
            rayBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0, 245, 158, 11), 1.0));
            rayBrush.Freeze();

            dc.DrawGeometry(rayBrush, null, geom);
        }

        // Delicate sunlit lens bokeh & golden heat-shimmer glints near corners
        var rng = new Random(7741);
        for (var i = 0; i < 420; i++)
        {
            double x;
            double y;
            if (i < 280)
            {
                x = w - Math.Pow(rng.NextDouble(), 2.1) * (w * 0.44);
                y = Math.Pow(rng.NextDouble(), 1.8) * (h * 0.65);
            }
            else
            {
                x = Math.Pow(rng.NextDouble(), 2.0) * (w * 0.30);
                y = h - Math.Pow(rng.NextDouble(), 1.9) * (h * 0.45);
            }

            var isBokeh = i % 15 == 0;
            var radius = isBokeh ? (2.2 + rng.NextDouble() * 3.8) : (0.5 + rng.NextDouble() * 1.1);
            var alpha = (byte)(isBokeh ? (18 + rng.Next(26)) : (35 + rng.Next(95)));
            var gold = Solid(Color.FromArgb(alpha, 253, (byte)(200 + rng.Next(40)), 90));
            dc.DrawEllipse(gold, null, new Point(x, y), radius, radius);
        }
    }

    private static void DrawSpringBloomMist(DrawingContext dc, double w, double h)
    {
        DrawRadialGlow(dc, new Point(w, 0.16 * h), 0.34 * w, 0.56 * h, 78, 52, 211, 153);
        DrawRadialGlow(dc, new Point(0, 0.88 * h), 0.32 * w, 0.52 * h, 72, 16, 185, 129);
        DrawRadialGlow(dc, new Point(w * 0.96, h * 0.88), 0.24 * w, 0.42 * h, 52, 244, 114, 182);

        var rng = new Random(3312);
        for (var i = 0; i < 42; i++)
        {
            var isRight = i % 2 == 0;
            var x = isRight ? w - 6 - Math.Pow(rng.NextDouble(), 1.8) * 110 : 6 + Math.Pow(rng.NextDouble(), 1.8) * 95;
            var y = (i % 3 == 0) ? 4 + rng.NextDouble() * (h * 0.45) : h - 4 - rng.NextDouble() * (h * 0.45);
            var isBlossom = i % 4 == 0;
            var col = isBlossom
                ? Color.FromArgb((byte)(45 + rng.Next(55)), 249, 168, 212)
                : Color.FromArgb((byte)(40 + rng.Next(55)), 52, 211, 153);
            DrawRotatedPetal(dc, new Point(x, y), 2.5 + rng.NextDouble() * 3.5, 1.3 + rng.NextDouble() * 1.6, rng.NextDouble() * 180, col);
        }
    }

    private static void DrawAutumnFoliageMist(DrawingContext dc, double w, double h)
    {
        DrawRadialGlow(dc, new Point(0, 0.92 * h), 0.35 * w, 0.56 * h, 88, 234, 88, 12);
        DrawRadialGlow(dc, new Point(w, 0.86 * h), 0.34 * w, 0.54 * h, 86, 245, 158, 11);
        DrawRadialGlow(dc, new Point(w, 0.14 * h), 0.28 * w, 0.46 * h, 58, 217, 119, 6);

        var rng = new Random(8804);
        for (var i = 0; i < 48; i++)
        {
            var isRight = i % 2 == 0;
            var x = isRight ? w - 6 - Math.Pow(rng.NextDouble(), 1.7) * 120 : 6 + Math.Pow(rng.NextDouble(), 1.7) * 110;
            var y = h - 4 - Math.Pow(rng.NextDouble(), 1.6) * (h * 0.46);
            var col = (i % 3) switch
            {
                0 => Color.FromArgb((byte)(45 + rng.Next(65)), 234, 88, 12),
                1 => Color.FromArgb((byte)(40 + rng.Next(60)), 245, 158, 11),
                _ => Color.FromArgb((byte)(40 + rng.Next(55)), 180, 83, 9)
            };
            DrawRotatedPetal(dc, new Point(x, y), 3.2 + rng.NextDouble() * 4.0, 1.8 + rng.NextDouble() * 2.0, rng.NextDouble() * 180, col);
        }
    }

    private static void DrawRainStormMistAndDroplets(DrawingContext dc, double w, double h)
    {
        DrawRadialGlow(dc, new Point(w, 0.16 * h), 0.34 * w, 0.58 * h, 76, 56, 189, 248);
        DrawRadialGlow(dc, new Point(0, 0.86 * h), 0.30 * w, 0.52 * h, 64, 56, 189, 248);

        var rng = new Random(5519);
        // Subtle water droplet beads clinging inside left/right corners & upper perimeter
        for (var i = 0; i < 55; i++)
        {
            var zone = rng.Next(3);
            var x = zone switch
            {
                0 => 4 + rng.NextDouble() * (w * 0.20),
                1 => w - 4 - rng.NextDouble() * (w * 0.22),
                _ => 20 + rng.NextDouble() * (w - 40)
            };
            var y = zone == 2
                ? 3 + rng.NextDouble() * 28
                : 8 + rng.NextDouble() * (h - 16);
            var r = 1.1 + rng.NextDouble() * 2.2;
            var dropBrush = Solid(Color.FromArgb((byte)(38 + rng.Next(52)), 147, 217, 255));
            dc.DrawEllipse(dropBrush, null, new Point(x, y), r, r * 1.12);
            var glint = Solid(Color.FromArgb((byte)(70 + rng.Next(70)), 235, 248, 255));
            dc.DrawEllipse(glint, null, new Point(x - r * 0.28, y - r * 0.28), r * 0.28, r * 0.28);
        }
    }

    private static void DrawRotatedPetal(DrawingContext dc, Point center, double rx, double ry, double angleDeg, Color color)
    {
        dc.PushTransform(new RotateTransform(angleDeg, center.X, center.Y));
        dc.DrawEllipse(Solid(color), null, center, rx, ry);
        dc.Pop();
    }

    private static void DrawWinterFrost(DrawingContext dc, double w, double h)
    {
        DrawRadialGlow(dc, new Point(w, 0.18 * h), 0.36 * w, 0.62 * h, 96, 218, 236, 255);
        DrawRadialGlow(dc, new Point(w, 0.85 * h), 0.34 * w, 0.56 * h, 86, 214, 234, 255);
        DrawRadialGlow(dc, new Point(0, 0.88 * h), 0.32 * w, 0.54 * h, 78, 214, 234, 255);
        DrawRadialGlow(dc, new Point(0, 0.14 * h), 0.28 * w, 0.48 * h, 64, 218, 236, 255);

        DrawWinterEdgeRime(dc, w, h);
        DrawDendriticFrostFerns(dc, w, h);
        DrawIceGrainStippling(dc, w, h);
    }

    private static void DrawWinterEdgeRime(DrawingContext dc, double w, double h)
    {
        var leftEdge = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        leftEdge.GradientStops.Add(new GradientStop(Color.FromArgb(46, 224, 240, 255), 0.0));
        leftEdge.GradientStops.Add(new GradientStop(Color.FromArgb(0, 224, 240, 255), 1.0));
        leftEdge.Freeze();
        dc.DrawRectangle(leftEdge, null, new Rect(0, 0, 28, h));

        var rightEdge = new LinearGradientBrush { StartPoint = new Point(1, 0), EndPoint = new Point(0, 0) };
        rightEdge.GradientStops.Add(new GradientStop(Color.FromArgb(58, 224, 240, 255), 0.0));
        rightEdge.GradientStops.Add(new GradientStop(Color.FromArgb(0, 224, 240, 255), 1.0));
        rightEdge.Freeze();
        dc.DrawRectangle(rightEdge, null, new Rect(w - 34, 0, 34, h));

        var topRime = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        topRime.GradientStops.Add(new GradientStop(Color.FromArgb(42, 232, 244, 255), 0.0));
        topRime.GradientStops.Add(new GradientStop(Color.FromArgb(0, 232, 244, 255), 1.0));
        topRime.Freeze();
        dc.DrawRectangle(topRime, null, new Rect(0, 0, w, 14));
    }

    private static void DrawDendriticFrostFerns(DrawingContext dc, double w, double h)
    {
        var rng = new Random(20261230);
        var origins = new List<(Point Start, double BaseAngleDeg, double Length, double MaxAlpha)>();

        for (var i = 0; i < 16; i++)
        {
            var isTopHalf = i < 7;
            var y = isTopHalf ? rng.NextDouble() * (h * 0.44) : h - rng.NextDouble() * (h * 0.44);
            var inwardAngle = isTopHalf ? 135 + rng.NextDouble() * 85 : 145 + rng.NextDouble() * 85;
            origins.Add((new Point(w - 1, y), inwardAngle, 34 + rng.NextDouble() * 58, 0.42 + rng.NextDouble() * 0.25));
        }

        for (var i = 0; i < 6; i++)
        {
            var x = w - 8 - rng.NextDouble() * 92;
            origins.Add((new Point(x, 1), 105 + rng.NextDouble() * 55, 24 + rng.NextDouble() * 38, 0.36 + rng.NextDouble() * 0.20));
            origins.Add((new Point(x, h - 1), -105 - rng.NextDouble() * 55, 24 + rng.NextDouble() * 38, 0.36 + rng.NextDouble() * 0.20));
        }

        for (var i = 0; i < 14; i++)
        {
            var isTopHalf = i < 6;
            var y = isTopHalf ? rng.NextDouble() * (h * 0.40) : h - rng.NextDouble() * (h * 0.40);
            var inwardAngle = isTopHalf ? -45 + rng.NextDouble() * 85 : -40 + rng.NextDouble() * 85;
            origins.Add((new Point(1, y), inwardAngle, 28 + rng.NextDouble() * 48, 0.36 + rng.NextDouble() * 0.22));
        }

        for (var i = 0; i < 5; i++)
        {
            var x = 8 + rng.NextDouble() * 78;
            origins.Add((new Point(x, h - 1), -75 + rng.NextDouble() * 50, 22 + rng.NextDouble() * 34, 0.34 + rng.NextDouble() * 0.18));
            origins.Add((new Point(x, 1), 25 + rng.NextDouble() * 50, 20 + rng.NextDouble() * 30, 0.28 + rng.NextDouble() * 0.16));
        }

        foreach (var o in origins)
        {
            DrawBranchedFrond(dc, rng, o.Start, o.BaseAngleDeg, o.Length, o.MaxAlpha, depth: 0);
        }
    }

    private static void DrawBranchedFrond(
        DrawingContext dc,
        Random rng,
        Point start,
        double angleDeg,
        double totalLength,
        double baseAlpha,
        int depth)
    {
        var steps = depth == 0 ? 11 : (depth == 1 ? 6 : 3);
        var stepLen = totalLength / steps;
        var curr = start;
        var angle = angleDeg * (Math.PI / 180.0);
        var curvature = (rng.NextDouble() - 0.5) * 0.14;

        for (var s = 0; s < steps; s++)
        {
            var t = (double)s / steps;
            var alpha = (byte)Math.Clamp(baseAlpha * (1.0 - t * 0.88) * 255, 10, 210);
            var thickness = (depth == 0 ? 0.95 : depth == 1 ? 0.65 : 0.42) * (1.0 - t * 0.65);

            var next = new Point(
                curr.X + Math.Cos(angle) * stepLen,
                curr.Y + Math.Sin(angle) * stepLen);

            var pen = new Pen(Solid(Color.FromArgb(alpha, 232, 243, 255)), thickness)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round
            };
            pen.Freeze();
            dc.DrawLine(pen, curr, next);

            if (depth < 2 && s >= 1 && s < steps - 1 && rng.NextDouble() < (depth == 0 ? 0.82 : 0.55))
            {
                var sideSign = (s % 2 == 0) ? 1 : -1;
                var featherDeg = (angle * 180.0 / Math.PI) + sideSign * (36 + rng.NextDouble() * 22);
                var subLen = totalLength * (0.38 - t * 0.22);
                if (subLen > 6)
                {
                    DrawBranchedFrond(dc, rng, next, featherDeg, subLen, baseAlpha * 0.72 * (1.0 - t * 0.4), depth + 1);
                }

                if (depth == 0 && rng.NextDouble() < 0.48 && subLen > 8)
                {
                    var oppDeg = (angle * 180.0 / Math.PI) - sideSign * (38 + rng.NextDouble() * 20);
                    DrawBranchedFrond(dc, rng, next, oppDeg, subLen * 0.72, baseAlpha * 0.56 * (1.0 - t * 0.4), depth + 1);
                }
            }

            angle += curvature;
            curr = next;
        }
    }

    private static void DrawIceGrainStippling(DrawingContext dc, double w, double h)
    {
        var rng = new Random(90210);
        for (var i = 0; i < 2400; i++)
        {
            double x;
            double y;
            var zone = rng.NextDouble();
            if (zone < 0.54)
            {
                x = w - Math.Pow(rng.NextDouble(), 2.4) * (w * 0.28);
                y = rng.NextDouble() * h;
            }
            else if (zone < 0.90)
            {
                x = Math.Pow(rng.NextDouble(), 2.4) * (w * 0.24);
                y = rng.NextDouble() * h;
            }
            else
            {
                x = rng.NextDouble() * w;
                var edgeY = Math.Pow(rng.NextDouble(), 2.5) * (h * 0.16);
                y = rng.Next(2) == 0 ? edgeY : h - edgeY;
            }

            var edgeDistX = Math.Min(x, w - x) / Math.Max(1.0, w * 0.28);
            var edgeDistY = Math.Min(y, h - y) / Math.Max(1.0, h * 0.45);
            var intensity = Math.Clamp(1.0 - (edgeDistX * 0.8 + edgeDistY * 0.2), 0.08, 1.0);
            var alpha = (byte)Math.Clamp((30 + rng.NextDouble() * 130) * intensity, 12, 168);
            var radius = 0.45 + rng.NextDouble() * 0.95;

            dc.DrawEllipse(Solid(Color.FromArgb(alpha, 236, 246, 255)), null, new Point(x, y), radius, radius);
        }
    }

    private static void DrawRadialGlow(
        DrawingContext dc,
        Point origin,
        double radiusX,
        double radiusY,
        byte centerAlpha,
        byte r,
        byte g,
        byte b)
    {
        var brush = new RadialGradientBrush
        {
            Center = new Point(0.5, 0.5),
            GradientOrigin = new Point(0.5, 0.5),
            RadiusX = 0.5,
            RadiusY = 0.5
        };
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(centerAlpha, r, g, b), 0.0));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(centerAlpha * 0.45), r, g, b), 0.42));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(centerAlpha * 0.12), r, g, b), 0.74));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, r, g, b), 1.0));
        brush.Freeze();

        dc.DrawEllipse(brush, null, origin, radiusX, radiusY);
    }

    private static SolidColorBrush Solid(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
