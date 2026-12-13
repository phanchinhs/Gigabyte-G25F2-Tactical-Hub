using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GigabyteG25F2Hub.Models;
using Color = System.Windows.Media.Color;
using ColorConverter = System.Windows.Media.ColorConverter;

namespace GigabyteG25F2Hub.Services;

/// <summary>
/// 1:1 Hardware Pixel Crosshair Renderer using BGRA32 WriteableBitmap.
/// Guarantees exact mathematical mirror symmetry across Left/Right and Top/Bottom arms
/// with zero WPF sub-pixel or DPI-scaling distortion.
/// </summary>
public static class CrosshairRenderer
{
    public const int BufferSize = 321; // Odd buffer size -> exact center pixel index = 160 (for odd thickness) or 159.5 boundary (159..160 for even thickness)

    public static Color ParseHexColor(string hex, double opacity = 1.0)
    {
        try
        {
            string clean = string.IsNullOrWhiteSpace(hex) ? "#00FFFF" : hex.Trim();
            if (!clean.StartsWith('#')) clean = "#" + clean;
            var baseColor = (Color)ColorConverter.ConvertFromString(clean);
            byte alpha = (byte)Math.Clamp(Math.Round(opacity * 255.0), 0, 255);
            return Color.FromArgb(alpha, baseColor.R, baseColor.G, baseColor.B);
        }
        catch
        {
            byte alpha = (byte)Math.Clamp(Math.Round(opacity * 255.0), 0, 255);
            return Color.FromArgb(alpha, 0, 255, 255);
        }
    }

    public static Color ColorFromHsv(double hueDeg, double saturation, double value, double opacity = 1.0)
    {
        double h = ((hueDeg % 360.0) + 360.0) % 360.0;
        double c = value * saturation;
        double x = c * (1.0 - Math.Abs(((h / 60.0) % 2.0) - 1.0));
        double m = value - c;

        (double r1, double g1, double b1) = (h / 60.0) switch
        {
            < 1 => (c, x, 0.0),
            < 2 => (x, c, 0.0),
            < 3 => (0.0, c, x),
            < 4 => (0.0, x, c),
            < 5 => (x, 0.0, c),
            _ => (c, 0.0, x)
        };

        byte a = (byte)Math.Clamp(Math.Round(opacity * 255.0), 0, 255);
        byte r = (byte)Math.Clamp(Math.Round((r1 + m) * 255.0), 0, 255);
        byte g = (byte)Math.Clamp(Math.Round((g1 + m) * 255.0), 0, 255);
        byte b = (byte)Math.Clamp(Math.Round((b1 + m) * 255.0), 0, 255);
        return Color.FromArgb(a, r, g, b);
    }

    /// <summary>
    /// Renders the crosshair into a 321x321 BGRA32 pixel array and returns a frozen WriteableBitmap.
    /// </summary>
    public static BitmapSource RenderBitmap(CrosshairProfile p, double? overrideHueDegrees = null)
    {
        double scale = Math.Clamp(p.Scale, 0.25, 5.0);

        // Custom PNG image override
        if (!string.IsNullOrWhiteSpace(p.CustomImagePath) && File.Exists(p.CustomImagePath))
        {
            try
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.UriSource = new Uri(p.CustomImagePath, UriKind.Absolute);
                bmp.EndInit();
                bmp.Freeze();
                return bmp;
            }
            catch
            {
                // Fallback to vector pixel buffer
            }
        }

        uint[] pixels = RenderPixelBuffer(p, scale, overrideHueDegrees, out _);

        var wb = new WriteableBitmap(BufferSize, BufferSize, 96, 96, PixelFormats.Pbgra32, null);
        wb.WritePixels(new Int32Rect(0, 0, BufferSize, BufferSize), pixels, BufferSize * 4, 0);
        wb.Freeze();
        return wb;
    }

    /// <summary>
    /// Pure pixel-buffer renderer. Also exposes useOddGrid so automated tests can assert 100% mirror symmetry.
    /// If useOddGrid == true: center pixel is (160, 160), mirror(x) = 320 - x.
    /// If useOddGrid == false: center boundary is (159.5, 159.5), mirror(x) = 319 - x.
    /// </summary>
    public static uint[] RenderPixelBuffer(CrosshairProfile p, double scale, double? overrideHueDegrees, out bool useOddGrid)
    {
        uint[] buf = new uint[BufferSize * BufferSize];

        // Determine unified symmetry grid parity from the primary visible feature
        int primaryThick = 2;
        if (p.InnerLinesEnabled && p.InnerThickness > 0)
            primaryThick = Math.Max(1, (int)Math.Round(p.InnerThickness * scale));
        else if (p.CenterDotEnabled && p.CenterDotThickness > 0)
            primaryThick = Math.Max(1, (int)Math.Round(p.CenterDotThickness * scale));
        else if (p.OuterLinesEnabled && p.OuterThickness > 0)
            primaryThick = Math.Max(1, (int)Math.Round(p.OuterThickness * scale));

        useOddGrid = (primaryThick % 2) == 1;
        double exactCenter = useOddGrid ? 160.0 : 159.5;

        Color baseRgb = overrideHueDegrees.HasValue
            ? ColorFromHsv(overrideHueDegrees.Value, 1.0, 1.0, 1.0)
            : ParseHexColor(p.ColorHex, 1.0);

        bool hasOutlines = p.OutlinesEnabled && p.OutlineOpacity > 0.005;
        int outlineThick = hasOutlines ? Math.Max(1, (int)Math.Round(p.OutlineThickness * scale)) : 0;
        Color outlineColor = Color.FromArgb(
            (byte)Math.Clamp(Math.Round(p.OutlineOpacity * 255.0), 0, 255), 0, 0, 0);

        // 0. Optional Tactical Circle Ring (anti-aliased SDF circle centered at exactCenter)
        if (p.CircleEnabled && p.CircleRadius > 0)
        {
            double radius = p.CircleRadius * scale;
            double halfStroke = Math.Max(0.5, (p.CircleThickness * scale) / 2.0);
            double circleAlpha = p.InnerLinesEnabled ? p.InnerOpacity : 1.0;
            Color ringColor = Color.FromArgb(
                (byte)Math.Clamp(Math.Round(circleAlpha * 255.0), 0, 255),
                baseRgb.R, baseRgb.G, baseRgb.B);

            if (hasOutlines)
            {
                DrawAntiAliasedRing(buf, exactCenter, exactCenter, radius, halfStroke + outlineThick, outlineColor);
            }
            DrawAntiAliasedRing(buf, exactCenter, exactCenter, radius, halfStroke, ringColor);
        }

        // 0b. Optional Diagonal X Crosshair (45-degree tactical X)
        if (p.DiagonalXEnabled && p.DiagonalXLength > 0)
        {
            int xLen = Math.Max(1, (int)Math.Round(p.DiagonalXLength * scale));
            int xGap = Math.Max(0, (int)Math.Round(p.DiagonalXGap * scale));
            int xThick = Math.Max(1, (int)Math.Round((p.InnerLinesEnabled ? p.InnerThickness : 2) * scale));
            double xAlpha = p.InnerLinesEnabled ? p.InnerOpacity : 1.0;
            Color xColor = Color.FromArgb(
                (byte)Math.Clamp(Math.Round(xAlpha * 255.0), 0, 255),
                baseRgb.R, baseRgb.G, baseRgb.B);

            DrawDiagonalX(buf, exactCenter, xGap, xLen, xThick * 0.5, xColor, hasOutlines, outlineThick, outlineColor);
        }

        // 1. Outer Lines Layer
        if (p.OuterLinesEnabled && p.OuterOpacity > 0.005 && p.OuterThickness > 0)
        {
            int outT = CoerceParity(Math.Max(1, (int)Math.Round(p.OuterThickness * scale)), useOddGrid);
            int outLenH = Math.Max(0, (int)Math.Round(p.OuterLengthH * scale));
            int outLenV = Math.Max(0, (int)Math.Round(p.OuterLengthV * scale));
            int outGap = Math.Max(0, (int)Math.Round(p.OuterOffset * scale));
            Color outColor = Color.FromArgb(
                (byte)Math.Clamp(Math.Round(p.OuterOpacity * 255.0), 0, 255),
                baseRgb.R, baseRgb.G, baseRgb.B);

            DrawSymmetricCrossLayer(buf, useOddGrid, outT, outLenH, outLenV, outGap, outColor, hasOutlines, outlineThick, outlineColor, p.TShape);
        }

        // 2. Inner Lines Layer
        if (p.InnerLinesEnabled && p.InnerOpacity > 0.005 && p.InnerThickness > 0)
        {
            int inT = CoerceParity(Math.Max(1, (int)Math.Round(p.InnerThickness * scale)), useOddGrid);
            int inLenH = Math.Max(0, (int)Math.Round(p.InnerLengthH * scale));
            int inLenV = Math.Max(0, (int)Math.Round(p.InnerLengthV * scale));
            int inGap = Math.Max(0, (int)Math.Round(p.InnerOffset * scale));
            Color inColor = Color.FromArgb(
                (byte)Math.Clamp(Math.Round(p.InnerOpacity * 255.0), 0, 255),
                baseRgb.R, baseRgb.G, baseRgb.B);

            DrawSymmetricCrossLayer(buf, useOddGrid, inT, inLenH, inLenV, inGap, inColor, hasOutlines, outlineThick, outlineColor, p.TShape);
        }

        // 3. Center Dot Layer
        if (p.CenterDotEnabled && p.CenterDotOpacity > 0.005 && p.CenterDotThickness > 0)
        {
            int dotSize = CoerceParity(Math.Max(1, (int)Math.Round(p.CenterDotThickness * scale)), useOddGrid);
            GetCenteredSpan(useOddGrid, dotSize, out int dotMin, out int dotMax);

            Color dotColor = Color.FromArgb(
                (byte)Math.Clamp(Math.Round(p.CenterDotOpacity * 255.0), 0, 255),
                baseRgb.R, baseRgb.G, baseRgb.B);

            if (hasOutlines)
            {
                FillInclusiveRect(buf, dotMin - outlineThick, dotMin - outlineThick, dotMax + outlineThick, dotMax + outlineThick, outlineColor);
            }
            FillInclusiveRect(buf, dotMin, dotMin, dotMax, dotMax, dotColor);
        }

        return buf;
    }

    /// <summary>
    /// Ensures secondary layers align cleanly with the active symmetry axis (160.0 vs 159.5)
    /// so dot + inner + outer layers never shift 0.5px relative to each other.
    /// </summary>
    private static int CoerceParity(int value, bool wantOdd)
    {
        bool isOdd = (value % 2) == 1;
        if (isOdd == wantOdd) return value;
        return value > 1 ? value : (wantOdd ? 1 : 2);
    }

    /// <summary>
    /// Returns inclusive pixel bounds [minIdx .. maxIdx] centered strictly on 160 (odd) or 159.5 (even).
    /// </summary>
    private static void GetCenteredSpan(bool useOddGrid, int thickness, out int minIdx, out int maxIdx)
    {
        if (useOddGrid)
        {
            // If thickness happens to be even on an odd grid, round up by 1 so it stays 100% symmetric around 160
            int t = (thickness % 2 == 1) ? thickness : thickness + 1;
            int half = (t - 1) / 2;
            minIdx = 160 - half;
            maxIdx = 160 + half;
        }
        else
        {
            int t = (thickness % 2 == 0) ? thickness : thickness + 1;
            int half = t / 2;
            minIdx = 160 - half;
            maxIdx = 159 + half;
        }
    }

    private readonly record struct PixelBox(int X0, int Y0, int X1, int Y1);

    private static void DrawSymmetricCrossLayer(
        uint[] buf,
        bool useOddGrid,
        int thickness,
        int lenH,
        int lenV,
        int gap,
        Color fillColor,
        bool outlines,
        int outlineThick,
        Color outlineColor,
        bool hideTop)
    {
        GetCenteredSpan(useOddGrid, thickness, out int stemMin, out int stemMax);
        var boxes = new List<PixelBox>(4);

        if (useOddGrid)
        {
            // Center pixel is 160; mirror of x is (320 - x).
            // stem occupies [stemMin .. stemMax] around 160.
            int halfStem = (stemMax - stemMin) / 2;

            if (lenH > 0)
            {
                if (gap == 0)
                {
                    // Closed '+' horizontal bar: extends lenH pixels past the central stem on BOTH sides!
                    // Left wing = [stemMin - lenH .. stemMin - 1] (lenH px)
                    // Center stem = [stemMin .. stemMax]
                    // Right wing = [stemMax + 1 .. stemMax + lenH] (lenH px)
                    boxes.Add(new PixelBox(stemMin - lenH, stemMin, stemMax + lenH, stemMax));
                }
                else
                {
                    // Left arm: [160 - gap - lenH + 1 .. 160 - gap] (exact length = lenH)
                    // Right arm: [160 + gap .. 160 + gap + lenH - 1] (exact length = lenH)
                    // Mirror check: 320 - (160 - gap) = 160 + gap! 100% symmetric!
                    boxes.Add(new PixelBox(160 - gap - lenH + 1, stemMin, 160 - gap, stemMax));
                    boxes.Add(new PixelBox(160 + gap, stemMin, 160 + gap + lenH - 1, stemMax));
                }
            }

            if (lenV > 0)
            {
                if (gap == 0 && !hideTop)
                {
                    // Closed '+' vertical bar: extends lenV pixels above & below central stem!
                    boxes.Add(new PixelBox(stemMin, stemMin - lenV, stemMax, stemMax + lenV));
                }
                else if (gap == 0 && hideTop)
                {
                    // Closed 'T' vertical bar: starts flush at stemMin and extends lenV pixels below stemMax
                    boxes.Add(new PixelBox(stemMin, stemMin, stemMax, stemMax + lenV));
                }
                else
                {
                    if (!hideTop)
                    {
                        boxes.Add(new PixelBox(stemMin, 160 - gap - lenV + 1, stemMax, 160 - gap));
                    }
                    boxes.Add(new PixelBox(stemMin, 160 + gap, stemMax, 160 + gap + lenV - 1));
                }
            }
        }
        else
        {
            // Center boundary is 159.5; mirror of x is (319 - x).
            // stem occupies [stemMin .. stemMax], e.g. [159 .. 160] for thickness = 2.
            if (lenH > 0)
            {
                if (gap == 0)
                {
                    // Closed '+' horizontal bar: extends lenH pixels past stemMin on left and lenH pixels past stemMax on right!
                    // Mirror check: 319 - (stemMin - lenH) = (319 - stemMin) + lenH = stemMax + lenH! 100% symmetric!
                    boxes.Add(new PixelBox(stemMin - lenH, stemMin, stemMax + lenH, stemMax));
                }
                else
                {
                    // Left arm: [160 - gap - lenH .. 159 - gap] (exact length = lenH)
                    // Right arm: [160 + gap .. 159 + gap + lenH] (exact length = lenH)
                    // Mirror check: 319 - (159 - gap) = 160 + gap! 100% symmetric!
                    boxes.Add(new PixelBox(160 - gap - lenH, stemMin, 159 - gap, stemMax));
                    boxes.Add(new PixelBox(160 + gap, stemMin, 159 + gap + lenH, stemMax));
                }
            }

            if (lenV > 0)
            {
                if (gap == 0 && !hideTop)
                {
                    boxes.Add(new PixelBox(stemMin, stemMin - lenV, stemMax, stemMax + lenV));
                }
                else if (gap == 0 && hideTop)
                {
                    boxes.Add(new PixelBox(stemMin, stemMin, stemMax, stemMax + lenV));
                }
                else
                {
                    if (!hideTop)
                    {
                        boxes.Add(new PixelBox(stemMin, 160 - gap - lenV, stemMax, 159 - gap));
                    }
                    boxes.Add(new PixelBox(stemMin, 160 + gap, stemMax, 159 + gap + lenV));
                }
            }
        }

        if (boxes.Count == 0) return;

        // Pass 1: Outlines (drawn into a layer mask first so overlapping outlines never double-darken!)
        if (outlines && outlineThick > 0)
        {
            bool[] outlineMask = new bool[BufferSize * BufferSize];
            foreach (var b in boxes)
            {
                MarkMaskRect(outlineMask, b.X0 - outlineThick, b.Y0 - outlineThick, b.X1 + outlineThick, b.Y1 + outlineThick);
            }
            ApplyMask(buf, outlineMask, outlineColor);
        }

        // Pass 2: Crisp Foreground Fill (drawn via layer mask so intersecting '+' arms never double-blend semi-transparent alpha!)
        bool[] fillMask = new bool[BufferSize * BufferSize];
        foreach (var b in boxes)
        {
            MarkMaskRect(fillMask, b.X0, b.Y0, b.X1, b.Y1);
        }
        ApplyMask(buf, fillMask, fillColor);
    }

    private static void DrawAntiAliasedRing(uint[] buf, double cx, double cy, double radius, double halfStroke, Color color)
    {
        int minX = Math.Max(0, (int)Math.Floor(cx - radius - halfStroke - 2));
        int maxX = Math.Min(BufferSize - 1, (int)Math.Ceiling(cx + radius + halfStroke + 2));
        int minY = Math.Max(0, (int)Math.Floor(cy - radius - halfStroke - 2));
        int maxY = Math.Min(BufferSize - 1, (int)Math.Ceiling(cy + radius + halfStroke + 2));

        for (int y = minY; y <= maxY; y++)
        {
            for (int x = minX; x <= maxX; x++)
            {
                double dx = x - cx;
                double dy = y - cy;
                double dist = Math.Sqrt(dx * dx + dy * dy);
                double sdf = Math.Abs(dist - radius) - halfStroke;
                if (sdf < 0.75)
                {
                    double cov = Math.Clamp(0.5 - sdf, 0.0, 1.0);
                    byte a = (byte)Math.Round(color.A * cov);
                    if (a > 0)
                    {
                        BlendPixel(buf, x, y, Color.FromArgb(a, color.R, color.G, color.B));
                    }
                }
            }
        }
    }

    private static void DrawDiagonalX(
        uint[] buf,
        double center,
        int gap,
        int len,
        double halfThick,
        Color fillColor,
        bool outlines,
        int outlineThick,
        Color outlineColor)
    {
        double startDist = gap;
        double endDist = gap + len;
        (double sx, double sy)[] dirs = { (-1, -1), (1, -1), (-1, 1), (1, 1) };
        const double invSqrt2 = 0.7071067811865475;

        if (outlines && outlineThick > 0)
        {
            DrawDiagonalPass(buf, center, dirs, startDist, endDist, halfThick + outlineThick, outlineColor, invSqrt2);
        }
        DrawDiagonalPass(buf, center, dirs, startDist, endDist, halfThick, fillColor, invSqrt2);
    }

    private static void DrawDiagonalPass(
        uint[] buf,
        double center,
        (double sx, double sy)[] dirs,
        double startDist,
        double endDist,
        double halfThick,
        Color color,
        double invSqrt2)
    {
        int reach = (int)Math.Ceiling(endDist + halfThick + 3);
        int minIdx = Math.Max(0, (int)Math.Floor(center - reach));
        int maxIdx = Math.Min(BufferSize - 1, (int)Math.Ceiling(center + reach));

        for (int y = minIdx; y <= maxIdx; y++)
        {
            for (int x = minIdx; x <= maxIdx; x++)
            {
                double maxCov = 0.0;
                foreach (var (sx, sy) in dirs)
                {
                    double ax = center + sx * startDist * invSqrt2;
                    double ay = center + sy * startDist * invSqrt2;
                    double bx = center + sx * endDist * invSqrt2;
                    double by = center + sy * endDist * invSqrt2;

                    double dist = DistanceToSegment(x, y, ax, ay, bx, by);
                    double sdf = dist - halfThick;
                    if (sdf < 0.75)
                    {
                        double cov = Math.Clamp(0.5 - sdf, 0.0, 1.0);
                        if (cov > maxCov) maxCov = cov;
                    }
                }

                if (maxCov > 0.005)
                {
                    byte a = (byte)Math.Round(color.A * maxCov);
                    if (a > 0)
                    {
                        BlendPixel(buf, x, y, Color.FromArgb(a, color.R, color.G, color.B));
                    }
                }
            }
        }
    }

    private static double DistanceToSegment(double px, double py, double ax, double ay, double bx, double by)
    {
        double vx = bx - ax;
        double vy = by - ay;
        double wx = px - ax;
        double wy = py - ay;
        double c1 = vx * wx + vy * wy;
        if (c1 <= 0) return Math.Sqrt(wx * wx + wy * wy);
        double c2 = vx * vx + vy * vy;
        if (c2 <= c1)
        {
            double dx = px - bx;
            double dy = py - by;
            return Math.Sqrt(dx * dx + dy * dy);
        }
        double t = c1 / c2;
        double projX = ax + t * vx;
        double projY = ay + t * vy;
        double ex = px - projX;
        double ey = py - projY;
        return Math.Sqrt(ex * ex + ey * ey);
    }

    private static void MarkMaskRect(bool[] mask, int x0, int y0, int x1, int y1)
    {
        int cx0 = Math.Max(0, Math.Min(x0, x1));
        int cx1 = Math.Min(BufferSize - 1, Math.Max(x0, x1));
        int cy0 = Math.Max(0, Math.Min(y0, y1));
        int cy1 = Math.Min(BufferSize - 1, Math.Max(y0, y1));
        if (cx0 > cx1 || cy0 > cy1) return;

        for (int y = cy0; y <= cy1; y++)
        {
            int row = y * BufferSize;
            for (int x = cx0; x <= cx1; x++)
            {
                mask[row + x] = true;
            }
        }
    }

    private static void ApplyMask(uint[] buf, bool[] mask, Color color)
    {
        for (int i = 0; i < mask.Length; i++)
        {
            if (mask[i])
            {
                BlendPixelAt(buf, i, color);
            }
        }
    }

    private static void FillInclusiveRect(uint[] buf, int x0, int y0, int x1, int y1, Color color)
    {
        int cx0 = Math.Max(0, Math.Min(x0, x1));
        int cx1 = Math.Min(BufferSize - 1, Math.Max(x0, x1));
        int cy0 = Math.Max(0, Math.Min(y0, y1));
        int cy1 = Math.Min(BufferSize - 1, Math.Max(y0, y1));
        if (cx0 > cx1 || cy0 > cy1) return;

        for (int y = cy0; y <= cy1; y++)
        {
            int row = y * BufferSize;
            for (int x = cx0; x <= cx1; x++)
            {
                BlendPixelAt(buf, row + x, color);
            }
        }
    }

    private static void BlendPixel(uint[] buf, int x, int y, Color src)
    {
        if ((uint)x >= BufferSize || (uint)y >= BufferSize) return;
        BlendPixelAt(buf, y * BufferSize + x, src);
    }

    // Premultiplied BGRA32 (Pbgra32) alpha-over blending
    private static void BlendPixelAt(uint[] buf, int idx, Color src)
    {
        if (src.A == 0) return;

        uint sa = src.A;
        uint sr = (src.R * sa + 127) / 255;
        uint sg = (src.G * sa + 127) / 255;
        uint sb = (src.B * sa + 127) / 255;

        if (sa == 255 || buf[idx] == 0)
        {
            buf[idx] = (sa << 24) | (sr << 16) | (sg << 8) | sb;
            return;
        }

        uint dst = buf[idx];
        uint da = (dst >> 24) & 0xFF;
        uint dr = (dst >> 16) & 0xFF;
        uint dg = (dst >> 8) & 0xFF;
        uint db = dst & 0xFF;

        uint invSa = 255 - sa;
        uint oa = sa + ((da * invSa + 127) / 255);
        uint or = sr + ((dr * invSa + 127) / 255);
        uint og = sg + ((dg * invSa + 127) / 255);
        uint ob = sb + ((db * invSa + 127) / 255);

        buf[idx] = (Math.Min(255u, oa) << 24) |
                   (Math.Min(255u, or) << 16) |
                   (Math.Min(255u, og) << 8) |
                   Math.Min(255u, ob);
    }
}
