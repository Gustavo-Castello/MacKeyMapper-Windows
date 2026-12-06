using System;
using System.Collections.Generic;
using System.Globalization;

namespace MacKeyMapper.Core;

/// <summary>
/// Cores do app nos temas claro e escuro (inspiradas no Windows 11). As chaves são os
/// nomes dos pincéis em App.xaml; o app troca os valores quando o tema muda. Fica no Core
/// para os testes conferirem que os dois temas têm as mesmas chaves e contraste legível.
/// </summary>
public static class ThemePalette
{
    /// <summary>Opções de aparência: "auto" segue o Windows.</summary>
    public static readonly string[] Choices = { "auto", "light", "dark" };

    public static readonly IReadOnlyDictionary<string, string> Light = new Dictionary<string, string>
    {
        ["WindowBg"] = "#F3F3F3",
        ["CardBg"] = "#FFFFFF",
        ["CardBorder"] = "#E5E5E5",
        ["TextPrimary"] = "#1A1A1A",
        ["TextSecondary"] = "#5F5F5F",
        ["Accent"] = "#2563EB",
        ["AccentHover"] = "#1D4ED8",
        ["AccentText"] = "#1D4ED8",
        ["Subtle"] = "#F7F7F7",
        ["SubtleHover"] = "#EDEDED",
        ["Selection"] = "#E8F0FE",
        ["AccentSoft"] = "#EAF1FF",
        ["SwitchTrack"] = "#C4C9D2",
        ["PanelBg"] = "#FAFBFC",
        ["ControlBorder"] = "#D6D6D6",
        ["InputBg"] = "#FFFFFF",
        ["RowAlt"] = "#FAFAFA",
        ["GridLine"] = "#EFEFEF",
    };

    public static readonly IReadOnlyDictionary<string, string> Dark = new Dictionary<string, string>
    {
        ["WindowBg"] = "#202020",
        ["CardBg"] = "#2B2B2B",
        ["CardBorder"] = "#3A3A3A",
        ["TextPrimary"] = "#F3F3F3",
        ["TextSecondary"] = "#ABABAB",
        ["Accent"] = "#2563EB",
        ["AccentHover"] = "#3B74F0",
        ["AccentText"] = "#93B8FF",
        ["Subtle"] = "#343434",
        ["SubtleHover"] = "#3E3E3E",
        ["Selection"] = "#22354F",
        ["AccentSoft"] = "#24324A",
        ["SwitchTrack"] = "#5A5A5A",
        ["PanelBg"] = "#262626",
        ["ControlBorder"] = "#4A4A4A",
        ["InputBg"] = "#1F1F1F",
        ["RowAlt"] = "#2F2F2F",
        ["GridLine"] = "#383838",
    };

    /// <summary>Decide o tema: "light"/"dark" forçam; qualquer outro valor segue o Windows.</summary>
    public static bool ResolveDark(string? preference, bool windowsIsDark)
        => (preference ?? "auto").Trim().ToLowerInvariant() switch
        {
            "dark" => true,
            "light" => false,
            _ => windowsIsDark,
        };

    public static IReadOnlyDictionary<string, string> For(bool dark) => dark ? Dark : Light;

    /// <summary>"#RRGGBB" → (r, g, b).</summary>
    public static (byte R, byte G, byte B) Parse(string hex)
    {
        string h = hex.TrimStart('#');
        if (h.Length != 6) throw new FormatException("Cor deve ser #RRGGBB: " + hex);
        return (byte.Parse(h[..2], NumberStyles.HexNumber),
                byte.Parse(h[2..4], NumberStyles.HexNumber),
                byte.Parse(h[4..6], NumberStyles.HexNumber));
    }

    /// <summary>Razão de contraste WCAG 2 entre duas cores (1 a 21).</summary>
    public static double Contrast(string a, string b)
    {
        double la = Luminance(a), lb = Luminance(b);
        if (la < lb) (la, lb) = (lb, la);
        return (la + 0.05) / (lb + 0.05);
    }

    private static double Luminance(string hex)
    {
        var (r, g, b) = Parse(hex);
        static double Ch(byte c)
        {
            double s = c / 255.0;
            return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Ch(r) + 0.7152 * Ch(g) + 0.0722 * Ch(b);
    }
}
