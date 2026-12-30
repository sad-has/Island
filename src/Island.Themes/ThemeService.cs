using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using Island.Core.Enums;
using Island.Core.Interfaces;
using Island.Core.Models;
using Microsoft.Win32;

namespace Island.Themes;

/// <summary>
/// Manages dynamic WPF ResourceDictionary switching, community theme overrides, font family/scale, icon sizing, and opacity.
/// </summary>
public sealed partial class ThemeService : IThemeService
{
    private const string DesignTokensUri = "pack://application:,,,/Island.Themes;component/Tokens/DesignTokens.xaml";
    private const string DarkThemeUri = "pack://application:,,,/Island.Themes;component/Themes/DarkTheme.xaml";
    private const string LightThemeUri = "pack://application:,,,/Island.Themes;component/Themes/LightTheme.xaml";

    private ResourceDictionary? _tokensDictionary;
    private ResourceDictionary? _activePaletteDictionary;

    public IslandThemeMode CurrentTheme { get; private set; } = IslandThemeMode.Dark;

    public void ApplyTheme(
        IslandThemeMode theme,
        string accentColorHex,
        double backgroundOpacity,
        double fontScale = 1.0,
        double iconSize = 16.0,
        string? fontFamilyName = null,
        ThemeDefinition? communityTheme = null)
    {
        var app = Application.Current;
        if (app is null)
        {
            return;
        }

        var resolvedTheme = communityTheme is not null
            ? (communityTheme.IsDark ? IslandThemeMode.Dark : IslandThemeMode.Light)
            : ResolveTheme(theme);
        CurrentTheme = resolvedTheme;

        var merged = app.Resources.MergedDictionaries;

        if (_tokensDictionary is null)
        {
            _tokensDictionary = new ResourceDictionary { Source = new Uri(DesignTokensUri, UriKind.Absolute) };
            merged.Add(_tokensDictionary);
        }

        var targetUri = resolvedTheme == IslandThemeMode.Light ? LightThemeUri : DarkThemeUri;
        var nextPalette = new ResourceDictionary { Source = new Uri(targetUri, UriKind.Absolute) };

        if (_activePaletteDictionary is not null)
        {
            merged.Remove(_activePaletteDictionary);
        }

        merged.Add(nextPalette);
        _activePaletteDictionary = nextPalette;

        if (communityTheme is not null)
        {
            ApplyCommunityThemeOverrides(app.Resources, nextPalette, communityTheme);
        }

        var effectiveAccent = communityTheme is not null && IsValidHexColor(communityTheme.AccentColorHex)
            ? communityTheme.AccentColorHex
            : accentColorHex;

        ApplyOpacityOverride(app.Resources, nextPalette, backgroundOpacity);
        ApplyAccentOverride(app.Resources, effectiveAccent);
        ApplyFontScaleAndFamily(app.Resources, fontScale, fontFamilyName);
        ApplyIconSize(app.Resources, iconSize);
    }

    public bool IsValidHexColor(string? hex) =>
        !string.IsNullOrWhiteSpace(hex) && HexColorRegex().IsMatch(hex.Trim());

    [GeneratedRegex("^#(?:[0-9A-Fa-f]{6}|[0-9A-Fa-f]{8})$")]
    private static partial Regex HexColorRegex();

    private static IslandThemeMode ResolveTheme(IslandThemeMode requested)
    {
        if (requested != IslandThemeMode.System)
        {
            return requested;
        }

        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            if (key?.GetValue("AppsUseLightTheme") is int value)
            {
                return value == 1 ? IslandThemeMode.Light : IslandThemeMode.Dark;
            }
        }
        catch
        {
            // Fall back to dark-first theme when registry lookup is unavailable.
        }

        return IslandThemeMode.Dark;
    }

    private static void ApplyCommunityThemeOverrides(ResourceDictionary appResources, ResourceDictionary palette, ThemeDefinition def)
    {
        TryOverrideColorAndBrush(appResources, palette, "IslandSurfaceBaseColor", null, def.SurfaceColorHex);
        TryOverrideColorAndBrush(appResources, palette, "IslandCardColor", "IslandCardBrush", def.CardColorHex);
        TryOverrideColorAndBrush(appResources, palette, "IslandChipColor", "IslandChipBrush", def.ChipColorHex);
        TryOverrideColorAndBrush(appResources, palette, "IslandBorderColor", "IslandBorderBrush", def.BorderColorHex);
        TryOverrideColorAndBrush(appResources, palette, "IslandTextPrimaryColor", "IslandTextPrimaryBrush", def.TextPrimaryColorHex);
        TryOverrideColorAndBrush(appResources, palette, "IslandTextSecondaryColor", "IslandTextSecondaryBrush", def.TextSecondaryColorHex);
        TryOverrideColorAndBrush(appResources, palette, "IslandTextMutedColor", "IslandTextMutedBrush", def.TextMutedColorHex);
    }

    private static void TryOverrideColorAndBrush(
        ResourceDictionary appResources,
        ResourceDictionary palette,
        string colorKey,
        string? brushKey,
        string hex)
    {
        if (string.IsNullOrWhiteSpace(hex))
        {
            return;
        }

        try
        {
            if (ColorConverter.ConvertFromString(hex.Trim()) is Color c)
            {
                palette[colorKey] = c;
                if (brushKey is not null)
                {
                    var brush = new SolidColorBrush(c);
                    brush.Freeze();
                    appResources[brushKey] = brush;
                }
            }
        }
        catch
        {
            // Ignore invalid color entries cleanly.
        }
    }

    private static void ApplyOpacityOverride(ResourceDictionary appResources, ResourceDictionary palette, double opacity)
    {
        var clampedOpacity = Math.Clamp(opacity, IslandSettings.MinOpacity, IslandSettings.MaxOpacity);
        var alpha = (byte)Math.Round(clampedOpacity * 255);

        if (palette["IslandSurfaceBaseColor"] is Color baseColor)
        {
            var surfaceBrush = new SolidColorBrush(Color.FromArgb(alpha, baseColor.R, baseColor.G, baseColor.B));
            surfaceBrush.Freeze();
            appResources["IslandSurfaceBrush"] = surfaceBrush;
        }

        if (palette["IslandSurfaceHoverColor"] is Color hoverColor)
        {
            var hoverAlpha = (byte)Math.Round(Math.Min(1.0, clampedOpacity + 0.03) * 255);
            var hoverBrush = new SolidColorBrush(Color.FromArgb(hoverAlpha, hoverColor.R, hoverColor.G, hoverColor.B));
            hoverBrush.Freeze();
            appResources["IslandSurfaceHoverBrush"] = hoverBrush;
        }
    }

    private static void ApplyAccentOverride(ResourceDictionary appResources, string accentColorHex)
    {
        if (string.IsNullOrWhiteSpace(accentColorHex))
        {
            return;
        }

        try
        {
            if (ColorConverter.ConvertFromString(accentColorHex.Trim()) is Color accent)
            {
                var solid = new SolidColorBrush(accent);
                solid.Freeze();
                appResources["IslandAccentBrush"] = solid;

                var subtle = new SolidColorBrush(Color.FromArgb(36, accent.R, accent.G, accent.B));
                subtle.Freeze();
                appResources["IslandAccentSubtleBrush"] = subtle;
            }
        }
        catch
        {
            // Ignore malformed custom color strings and keep theme default accent.
        }
    }

    private static void ApplyFontScaleAndFamily(ResourceDictionary appResources, double fontScale, string? fontFamilyName)
    {
        var clamped = Math.Clamp(fontScale, IslandSettings.MinFontScale, IslandSettings.MaxFontScale);
        appResources["IslandFontSizeMicro"] = Math.Round(11.0 * clamped, 1);
        appResources["IslandFontSizeSmall"] = Math.Round(12.0 * clamped, 1);
        appResources["IslandFontSizeBody"] = Math.Round(13.0 * clamped, 1);
        appResources["IslandFontSizeTitle"] = Math.Round(15.0 * clamped, 1);
        appResources["IslandFontSizeHeading"] = Math.Round(18.0 * clamped, 1);
        appResources["IslandFontSizeMetric"] = Math.Round(22.0 * clamped, 1);

        var familySpec = fontFamilyName switch
        {
            "Segoe UI" => "Segoe UI",
            "Cascadia Mono" => "Cascadia Mono, Consolas",
            "Consolas" => "Consolas",
            _ => "Segoe UI Variable Display, Segoe UI"
        };

        var textSpec = fontFamilyName switch
        {
            "Segoe UI" => "Segoe UI",
            "Cascadia Mono" => "Cascadia Mono, Consolas",
            "Consolas" => "Consolas",
            _ => "Segoe UI Variable Text, Segoe UI"
        };

        appResources["IslandDisplayFontFamily"] = new FontFamily(familySpec);
        appResources["IslandTextFontFamily"] = new FontFamily(textSpec);
    }

    private static void ApplyIconSize(ResourceDictionary appResources, double iconSize)
    {
        appResources["IslandIconSize"] = Math.Clamp(iconSize, IslandSettings.MinIconSize, IslandSettings.MaxIconSize);
    }
}
