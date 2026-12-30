using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Island.UI.Effects;

/// <summary>
/// Generates a cached high-resolution frozen glass rime, dendritic ice-fern, and micro-frost stipple overlay.
/// </summary>
public static class FrostOverlayRenderer
{
    public static BitmapSource CreateFrozenOverlay(int width, int height)
    {
        var w = Math.Max(200, width);
        var h = Math.Max(140, height);

        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            DrawCornerMist(dc, w, h);
            DrawEdgeRime(dc, w, h);
            DrawDendriticFrostFerns(dc, w, h);
            DrawIceGrainStippling(dc, w, h);
        }

        var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        rtb.Freeze();
        return rtb;
    }

    private static void DrawCornerMist(DrawingContext dc, double w, double h)
    {
        DrawRadialGlow(dc, new Point(w, 0.18 * h), 0.36 * w, 0.62 * h, 96, 218, 236, 255);
        DrawRadialGlow(dc, new Point(w, 0.85 * h), 0.34 * w, 0.56 * h, 86, 214, 234, 255);
        DrawRadialGlow(dc, new Point(0, 0.88 * h), 0.32 * w, 0.54 * h, 78, 214, 234, 255);
        DrawRadialGlow(dc, new Point(0, 0.14 * h), 0.28 * w, 0.48 * h, 64, 218, 236, 255);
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

    private static void DrawEdgeRime(DrawingContext dc, double w, double h)
    {
        var leftEdge = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(1, 0)
        };
        leftEdge.GradientStops.Add(new GradientStop(Color.FromArgb(46, 224, 240, 255), 0.0));
        leftEdge.GradientStops.Add(new GradientStop(Color.FromArgb(0, 224, 240, 255), 1.0));
        leftEdge.Freeze();
        dc.DrawRectangle(leftEdge, null, new Rect(0, 0, 28, h));

        var rightEdge = new LinearGradientBrush
        {
            StartPoint = new Point(1, 0),
            EndPoint = new Point(0, 0)
        };
        rightEdge.GradientStops.Add(new GradientStop(Color.FromArgb(58, 224, 240, 255), 0.0));
        rightEdge.GradientStops.Add(new GradientStop(Color.FromArgb(0, 224, 240, 255), 1.0));
        rightEdge.Freeze();
        dc.DrawRectangle(rightEdge, null, new Rect(w - 34, 0, 34, h));

        var topRime = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(0, 1)
        };
        topRime.GradientStops.Add(new GradientStop(Color.FromArgb(42, 232, 244, 255), 0.0));
        topRime.GradientStops.Add(new GradientStop(Color.FromArgb(0, 232, 244, 255), 1.0));
        topRime.Freeze();
        dc.DrawRectangle(topRime, null, new Rect(0, 0, w, 14));
    }

    private static void DrawDendriticFrostFerns(DrawingContext dc, double w, double h)
    {
        var rng = new Random(20261230);

        // Concentrate lush ice fronds in all 4 corners + right/left edges (heavier on right side)
        var origins = new List<(Point Start, double BaseAngleDeg, double Length, double MaxAlpha)>();

        // Right edge & corners (16 main fronds)
        for (var i = 0; i < 16; i++)
        {
            var isTopHalf = i < 7;
            var y = isTopHalf
                ? rng.NextDouble() * (h * 0.44)
                : h - rng.NextDouble() * (h * 0.44);
            var inwardAngle = isTopHalf
                ? 135 + rng.NextDouble() * 85
                : 145 + rng.NextDouble() * 85;
            origins.Add((new Point(w - 1, y), inwardAngle, 34 + rng.NextDouble() * 58, 0.42 + rng.NextDouble() * 0.25));
        }

        // Top-right & bottom-right curved rims
        for (var i = 0; i < 6; i++)
        {
            var x = w - 8 - rng.NextDouble() * 92;
            origins.Add((new Point(x, 1), 105 + rng.NextDouble() * 55, 24 + rng.NextDouble() * 38, 0.36 + rng.NextDouble() * 0.20));
            origins.Add((new Point(x, h - 1), -105 - rng.NextDouble() * 55, 24 + rng.NextDouble() * 38, 0.36 + rng.NextDouble() * 0.20));
        }

        // Left edge & corners (14 main fronds)
        for (var i = 0; i < 14; i++)
        {
            var isTopHalf = i < 6;
            var y = isTopHalf
                ? rng.NextDouble() * (h * 0.40)
                : h - rng.NextDouble() * (h * 0.40);
            var inwardAngle = isTopHalf
                ? -45 + rng.NextDouble() * 85
                : -40 + rng.NextDouble() * 85;
            origins.Add((new Point(1, y), inwardAngle, 28 + rng.NextDouble() * 48, 0.36 + rng.NextDouble() * 0.22));
        }

        // Bottom-left & top-left curved rims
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

            var pen = new Pen(new SolidColorBrush(Color.FromArgb(alpha, 232, 243, 255)), thickness)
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

                // Occasional opposite feathery barb for natural fern symmetry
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
        const int speckCount = 2400;

        for (var i = 0; i < speckCount; i++)
        {
            // Concentrate speckles in corner/edge strips while fading toward open center
            double x;
            double y;
            var zone = rng.NextDouble();
            if (zone < 0.54)
            {
                // Right edge & corners
                var distFromEdge = Math.Pow(rng.NextDouble(), 2.4) * (w * 0.28);
                x = w - distFromEdge;
                y = rng.NextDouble() * h;
            }
            else if (zone < 0.90)
            {
                // Left edge & corners
                var distFromEdge = Math.Pow(rng.NextDouble(), 2.4) * (w * 0.24);
                x = distFromEdge;
                y = rng.NextDouble() * h;
            }
            else
            {
                // Subtle top/bottom perimeter frost dust
                x = rng.NextDouble() * w;
                var edgeY = Math.Pow(rng.NextDouble(), 2.5) * (h * 0.16);
                y = rng.Next(2) == 0 ? edgeY : h - edgeY;
            }

            var edgeDistX = Math.Min(x, w - x) / Math.Max(1.0, w * 0.28);
            var edgeDistY = Math.Min(y, h - y) / Math.Max(1.0, h * 0.45);
            var intensity = Math.Clamp(1.0 - (edgeDistX * 0.8 + edgeDistY * 0.2), 0.08, 1.0);
            var alpha = (byte)Math.Clamp((30 + rng.NextDouble() * 130) * intensity, 12, 168);
            var radius = 0.45 + rng.NextDouble() * 0.95;

            var speckBrush = new SolidColorBrush(Color.FromArgb(alpha, 236, 246, 255));
            speckBrush.Freeze();
            dc.DrawEllipse(speckBrush, null, new Point(x, y), radius, radius);
        }
    }
}
