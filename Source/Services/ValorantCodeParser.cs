using System.Globalization;
using System.Text;
using GigabyteG25F2Hub.Models;

namespace GigabyteG25F2Hub.Services;

public static class ValorantCodeParser
{
    public static readonly IReadOnlyDictionary<int, string> ValorantPalette = new Dictionary<int, string>
    {
        { 0, "#FFFFFF" }, // White
        { 1, "#00FF00" }, // Green
        { 2, "#7FFF00" }, // Yellow Green
        { 3, "#DFFF00" }, // Green Yellow
        { 4, "#FFFF00" }, // Yellow
        { 5, "#00FFFF" }, // Cyan
        { 6, "#FF00FF" }, // Pink
        { 7, "#FF0000" }, // Red
    };

    /// <summary>
    /// Parses a Valorant crosshair profile string (e.g. "0;s;1;P;c;5;h;0;0l;4;0o;2;0a;1;0f;0;1b;0").
    /// Returns true if valid, along with the populated CrosshairProfile.
    /// </summary>
    public static bool TryParse(string rawCode, out CrosshairProfile profile, out string error)
    {
        profile = CreateValorantDefaults();
        error = string.Empty;

        if (string.IsNullOrWhiteSpace(rawCode))
        {
            error = "Mã tâm trống. Hãy dán mã tâm Valorant (ví dụ: 0;P;c;5;h;0;0l;4;0o;2;0a;1;0f;0;1b;0).";
            return false;
        }

        string cleaned = rawCode.Trim().Trim('"', '\'', ' ');
        string[] tokens = cleaned.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        if (tokens.Length == 0 || tokens[0] != "0")
        {
            error = "Mã tâm Valorant không hợp lệ (phải bắt đầu bằng '0;', ví dụ: 0;P;...).";
            return false;
        }

        // Locate Primary ('P') section; if absent, allow direct key-value pairs after '0'
        int startIdx = -1;
        int endIdx = tokens.Length;

        for (int i = 1; i < tokens.Length; i++)
        {
            if (tokens[i] == "P")
            {
                startIdx = i + 1;
                for (int j = startIdx; j < tokens.Length; j++)
                {
                    if (tokens[j] is "A" or "S")
                    {
                        endIdx = j;
                        break;
                    }
                }
                break;
            }
        }

        if (startIdx == -1)
        {
            // Check if it is simply "0" or "0;P"
            if (tokens.Length == 1)
            {
                profile.ValorantCode = "0;P";
                return true;
            }
            error = "Không tìm thấy phần tâm chính ';P;' trong mã Valorant.";
            return false;
        }

        bool hasExplicit0v = false;
        bool hasExplicit1v = false;
        string? customHexRaw = null;

        int idx = startIdx;
        while (idx < endIdx)
        {
            string key = tokens[idx];
            if (idx + 1 >= endIdx)
            {
                break;
            }

            string val = tokens[idx + 1];
            idx += 2;

            switch (key)
            {
                case "c":
                    if (TryInt(val, out int cIdx) && cIdx >= 0 && cIdx <= 8)
                    {
                        profile.ColorIndex = cIdx;
                        if (ValorantPalette.TryGetValue(cIdx, out string? presetHex))
                        {
                            profile.ColorHex = presetHex;
                        }
                    }
                    break;

                case "u":
                    customHexRaw = val;
                    break;

                case "h":
                    profile.OutlinesEnabled = ParseBool(val, true);
                    break;

                case "t":
                    if (TryDouble(val, out double ot))
                        profile.OutlineThickness = Clamp(ot, 1, 6);
                    break;

                case "o":
                    if (TryDouble(val, out double oo))
                        profile.OutlineOpacity = Clamp(oo, 0, 1);
                    break;

                case "d":
                    profile.CenterDotEnabled = ParseBool(val, false);
                    break;

                case "z":
                    if (TryDouble(val, out double dz))
                        profile.CenterDotThickness = Clamp(dz, 1, 10);
                    break;

                case "a":
                    if (TryDouble(val, out double da))
                        profile.CenterDotOpacity = Clamp(da, 0, 1);
                    break;

                // Inner Lines (0...)
                case "0b":
                    profile.InnerLinesEnabled = ParseBool(val, true);
                    break;

                case "0t":
                    if (TryDouble(val, out double it))
                        profile.InnerThickness = Clamp(it, 0, 20);
                    break;

                case "0l":
                    if (TryDouble(val, out double il))
                        profile.InnerLengthH = Clamp(il, 0, 40);
                    break;

                case "0v":
                    if (TryDouble(val, out double iv))
                    {
                        profile.InnerLengthV = Clamp(iv, 0, 40);
                        hasExplicit0v = true;
                    }
                    break;

                case "0g":
                    profile.InnerUnlinkedLength = ParseBool(val, false);
                    break;

                case "0o":
                    if (TryDouble(val, out double io))
                        profile.InnerOffset = Clamp(io, 0, 40);
                    break;

                case "0a":
                    if (TryDouble(val, out double ia))
                        profile.InnerOpacity = Clamp(ia, 0, 1);
                    break;

                // Outer Lines (1...)
                case "1b":
                    profile.OuterLinesEnabled = ParseBool(val, true);
                    break;

                case "1t":
                    if (TryDouble(val, out double outT))
                        profile.OuterThickness = Clamp(outT, 0, 20);
                    break;

                case "1l":
                    if (TryDouble(val, out double outL))
                        profile.OuterLengthH = Clamp(outL, 0, 40);
                    break;

                case "1v":
                    if (TryDouble(val, out double outV))
                    {
                        profile.OuterLengthV = Clamp(outV, 0, 40);
                        hasExplicit1v = true;
                    }
                    break;

                case "1g":
                    profile.OuterUnlinkedLength = ParseBool(val, false);
                    break;

                case "1o":
                    if (TryDouble(val, out double outO))
                        profile.OuterOffset = Clamp(outO, 0, 60);
                    break;

                case "1a":
                    if (TryDouble(val, out double outA))
                        profile.OuterOpacity = Clamp(outA, 0, 1);
                    break;

                // Known Valorant behavioral keys (f, m, s, 0f, 0m, 0s, 0e, 1f, 1m, 1s, 1e)
                default:
                    break;
            }
        }

        // Resolve linked vs unlinked vertical line lengths
        if (!profile.InnerUnlinkedLength && !hasExplicit0v)
        {
            profile.InnerLengthV = profile.InnerLengthH;
        }
        else if (profile.InnerUnlinkedLength && !hasExplicit0v)
        {
            // In Valorant, if 0g;1 is present and 0v is omitted, 0v uses Valorant's default 6
            profile.InnerLengthV = 6;
        }

        if (!profile.OuterUnlinkedLength && !hasExplicit1v)
        {
            profile.OuterLengthV = profile.OuterLengthH;
        }
        else if (profile.OuterUnlinkedLength && !hasExplicit1v)
        {
            profile.OuterLengthV = 2;
        }

        // Resolve custom color u;RRGGBBAA when c == 8 (or whenever customHexRaw is provided with c == 8)
        if (profile.ColorIndex == 8 && !string.IsNullOrWhiteSpace(customHexRaw))
        {
            string hex = customHexRaw.TrimStart('#');
            if (hex.Length >= 6 && IsValidHex(hex[..6]))
            {
                profile.ColorHex = "#" + hex[..6].ToUpperInvariant();
            }
        }
        else if (ValorantPalette.TryGetValue(profile.ColorIndex, out string? mappedHex))
        {
            profile.ColorHex = mappedHex;
        }

        profile.ValorantCode = cleaned;
        return true;
    }

    /// <summary>
    /// Generates a valid Valorant crosshair import string from a CrosshairProfile.
    /// </summary>
    public static string ExportToValorantCode(CrosshairProfile p)
    {
        var sb = new StringBuilder("0;P");

        // Determine color index or custom hex
        int colorIdx = MatchValorantPaletteIndex(p.ColorHex);
        if (colorIdx != 0)
        {
            sb.Append(";c;").Append(colorIdx);
        }
        if (colorIdx == 8)
        {
            string cleanHex = p.ColorHex.TrimStart('#');
            if (cleanHex.Length == 8) cleanHex = cleanHex[2..]; // strip ARGB -> RGB if needed
            if (cleanHex.Length != 6) cleanHex = "00FFFF";
            sb.Append(";u;").Append(cleanHex.ToUpperInvariant()).Append("FF");
        }

        if (!p.OutlinesEnabled)
            sb.Append(";h;0");
        else
        {
            if (Math.Abs(p.OutlineThickness - 1) > 0.01)
                sb.Append(";t;").Append(FormatNum(Math.Round(p.OutlineThickness)));
            if (Math.Abs(p.OutlineOpacity - 0.5) > 0.01)
                sb.Append(";o;").Append(FormatNum(p.OutlineOpacity));
        }

        if (p.CenterDotEnabled)
        {
            sb.Append(";d;1");
            if (Math.Abs(p.CenterDotThickness - 2) > 0.01)
                sb.Append(";z;").Append(FormatNum(Math.Round(p.CenterDotThickness)));
            if (Math.Abs(p.CenterDotOpacity - 1.0) > 0.01)
                sb.Append(";a;").Append(FormatNum(p.CenterDotOpacity));
        }

        // Inner lines
        if (!p.InnerLinesEnabled)
        {
            sb.Append(";0b;0");
        }
        else
        {
            if (Math.Abs(p.InnerThickness - 2) > 0.01)
                sb.Append(";0t;").Append(FormatNum(Math.Round(p.InnerThickness)));
            if (Math.Abs(p.InnerLengthH - 6) > 0.01)
                sb.Append(";0l;").Append(FormatNum(Math.Round(p.InnerLengthH)));
            if (Math.Abs(p.InnerLengthV - p.InnerLengthH) > 0.01)
            {
                sb.Append(";0v;").Append(FormatNum(Math.Round(p.InnerLengthV)));
                sb.Append(";0g;1");
            }
            if (Math.Abs(p.InnerOffset - 3) > 0.01)
                sb.Append(";0o;").Append(FormatNum(Math.Round(p.InnerOffset)));
            if (Math.Abs(p.InnerOpacity - 1.0) > 0.01)
                sb.Append(";0a;").Append(FormatNum(p.InnerOpacity));
            sb.Append(";0f;0");
        }

        // Outer lines
        if (!p.OuterLinesEnabled)
        {
            sb.Append(";1b;0");
        }
        else
        {
            if (Math.Abs(p.OuterThickness - 2) > 0.01)
                sb.Append(";1t;").Append(FormatNum(Math.Round(p.OuterThickness)));
            if (Math.Abs(p.OuterLengthH - 2) > 0.01)
                sb.Append(";1l;").Append(FormatNum(Math.Round(p.OuterLengthH)));
            if (Math.Abs(p.OuterLengthV - p.OuterLengthH) > 0.01)
            {
                sb.Append(";1v;").Append(FormatNum(Math.Round(p.OuterLengthV)));
                sb.Append(";1g;1");
            }
            if (Math.Abs(p.OuterOffset - 10) > 0.01)
                sb.Append(";1o;").Append(FormatNum(Math.Round(p.OuterOffset)));
            if (Math.Abs(p.OuterOpacity - 0.35) > 0.01)
                sb.Append(";1a;").Append(FormatNum(p.OuterOpacity));
            sb.Append(";1m;0;1f;0");
        }

        return sb.ToString();
    }

    public static CrosshairProfile CreateValorantDefaults()
    {
        return new CrosshairProfile
        {
            ColorIndex = 0,
            ColorHex = "#FFFFFF",
            OutlinesEnabled = true,
            OutlineThickness = 1,
            OutlineOpacity = 0.5,
            CenterDotEnabled = false,
            CenterDotThickness = 2,
            CenterDotOpacity = 1.0,
            InnerLinesEnabled = true,
            InnerThickness = 2,
            InnerLengthH = 6,
            InnerLengthV = 6,
            InnerUnlinkedLength = false,
            InnerOffset = 3,
            InnerOpacity = 1.0,
            OuterLinesEnabled = true,
            OuterThickness = 2,
            OuterLengthH = 2,
            OuterLengthV = 2,
            OuterUnlinkedLength = false,
            OuterOffset = 10,
            OuterOpacity = 0.35
        };
    }

    public static List<CrosshairProfile> GetBuiltInPresets()
    {
        var specs = new (string Name, string Category, string Code, bool Circle, double CircleR)[]
        {
            ("TenZ — Cyan Classic (1-4-2-2)", "Valorant Pro", "0;s;1;P;c;5;h;0;m;1;0l;4;0o;2;0a;1;0f;0;1b;0", false, 8),
            ("Aspas — White Mini Cross", "Valorant Pro", "0;P;c;0;h;0;0l;3;0o;2;0a;1;0f;0;1b;0", false, 8),
            ("Demon1 — Crisp Outlined Mini", "Valorant Pro", "0;P;o;1;0t;1;0l;3;0o;2;0a;1;0f;0;1b;0", false, 8),
            ("Yay — Solid White Plus (+)", "Valorant Pro", "0;P;h;0;f;0;0l;4;0o;0;0a;1;0f;0;1b;0", false, 8),
            ("Scream — Cyan Headshot Dot", "Valorant Pro", "0;s;1;P;c;5;o;1;d;1;z;3;0b;0;1b;0", false, 8),
            ("Boaster — Green Precision", "Valorant Pro", "0;s;1;P;c;1;o;1;0t;1;0l;4;0o;2;0a;1;0f;0;1b;0", false, 8),
            ("f0rsakeN — Black/White Box Dot", "Valorant Pro", "0;P;o;1;0t;1;0l;1;0o;4;0a;1;0f;0;1b;0", false, 8),
            ("Shuriken / Ninja Star", "Valorant Fun/Tactical", "0;P;c;7;h;0;f;0;0l;4;0v;2;0g;1;0o;1;0a;1;0f;0;1t;3;1l;1;1o;2;1a;1;1m;0;1f;0", false, 8),
            ("G25F 2 Tactical Circle + Dot", "Gigabyte Custom", "0;P;c;1;o;0.8;d;1;z;2;0b;0;1b;0", true, 9),
            ("G25F 2 Tactical Red Cross", "Gigabyte Custom", "0;P;c;7;o;0.9;d;1;z;2;0t;2;0l;5;0o;4;0a;1;0f;0;1b;0", true, 12)
        };

        var list = new List<CrosshairProfile>();
        foreach (var item in specs)
        {
            if (TryParse(item.Code, out var p, out _))
            {
                p.Name = item.Name;
                p.Category = item.Category;
                p.CircleEnabled = item.Circle;
                p.CircleRadius = item.CircleR;
                list.Add(p);
            }
        }
        return list;
    }

    private static int MatchValorantPaletteIndex(string hex)
    {
        string normalized = hex.Trim().ToUpperInvariant();
        if (!normalized.StartsWith('#')) normalized = "#" + normalized;
        foreach (var kv in ValorantPalette)
        {
            if (string.Equals(kv.Value, normalized, StringComparison.OrdinalIgnoreCase))
                return kv.Key;
        }
        return 8;
    }

    private static bool ParseBool(string val, bool fallback)
    {
        if (val == "1" || val.Equals("true", StringComparison.OrdinalIgnoreCase)) return true;
        if (val == "0" || val.Equals("false", StringComparison.OrdinalIgnoreCase)) return false;
        return fallback;
    }

    private static bool TryInt(string val, out int result) =>
        int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out result);

    private static bool TryDouble(string val, out double result) =>
        double.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out result);

    private static double Clamp(double v, double min, double max) =>
        v < min ? min : (v > max ? max : v);

    private static bool IsValidHex(string s) =>
        s.All(ch => (ch >= '0' && ch <= '9') || (ch >= 'a' && ch <= 'f') || (ch >= 'A' && ch <= 'F'));

    private static string FormatNum(double v) =>
        v.ToString("0.###", CultureInfo.InvariantCulture);
}
