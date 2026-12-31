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
    private const string GlassmorphismThemeUri = "pack://application:,,,/Island.Themes;component/Themes/GlassmorphismTheme.xaml";
    private const string NeumorphismThemeUri = "pack://application:,,,/Island.Themes;component/Themes/NeumorphismTheme.xaml";
    private const string ClaymorphismThemeUri = "pack://application:,,,/Island.Themes;component/Themes/ClaymorphismTheme.xaml";

    private ResourceDictionary? _tokensDictionary;
    private ResourceDictionary? _activePaletteDictionary;
    private ResourceDictionary? _activeOverridesDictionary;

    public IslandThemeMode CurrentTheme { get; private set; } = IslandThemeMode.Dark;
    public bool IsDarkSurface { get; private set; } = true;
    public string? ActiveClimateLabel { get; private set; }
    public string? ActiveSeasonKey { get; private set; }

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
            ActiveClimateLabel = communityTheme?.ActiveClimateLabel;
            ActiveSeasonKey = communityTheme?.ActiveSeasonKey;
            CurrentTheme = communityTheme is not null
                ? (communityTheme.IsDark ? IslandThemeMode.Dark : IslandThemeMode.Light)
                : ResolveTheme(theme);
            IsDarkSurface = IsDarkThemeMode(CurrentTheme);
            return;
        }

        ApplyThemeToResources(
            app.Resources,
            uri => new ResourceDictionary { Source = new Uri(uri, UriKind.Absolute) },
            theme,
            accentColorHex,
            backgroundOpacity,
            fontScale,
            iconSize,
            fontFamilyName,
            communityTheme);
    }

    public void ApplyThemeToResources(
        ResourceDictionary targetResources,
        Func<string, ResourceDictionary> dictionaryLoader,
        IslandThemeMode theme,
        string accentColorHex,
        double backgroundOpacity,
        double fontScale = 1.0,
        double iconSize = 16.0,
        string? fontFamilyName = null,
        ThemeDefinition? communityTheme = null)
    {
        ArgumentNullException.ThrowIfNull(targetResources);
        ArgumentNullException.ThrowIfNull(dictionaryLoader);

        ActiveClimateLabel = communityTheme?.ActiveClimateLabel;
        ActiveSeasonKey = communityTheme?.ActiveSeasonKey;

        var resolvedTheme = communityTheme is not null
            ? (communityTheme.IsDark ? IslandThemeMode.Dark : IslandThemeMode.Light)
            : ResolveTheme(theme);
        CurrentTheme = resolvedTheme;
        IsDarkSurface = IsDarkThemeMode(resolvedTheme);

        var merged = targetResources.MergedDictionaries;

        if (_tokensDictionary is null)
        {
            _tokensDictionary = dictionaryLoader(DesignTokensUri);
            merged.Add(_tokensDictionary);
        }

        var targetUri = resolvedTheme switch
        {
            IslandThemeMode.Light => LightThemeUri,
            IslandThemeMode.Glassmorphism => GlassmorphismThemeUri,
            IslandThemeMode.Neumorphism => NeumorphismThemeUri,
            IslandThemeMode.Claymorphism => ClaymorphismThemeUri,
            _ => DarkThemeUri
        };
        var nextPalette = dictionaryLoader(targetUri);
        var nextOverrides = new ResourceDictionary();

        if (communityTheme is not null)
        {
            ApplyCommunityThemeOverrides(nextOverrides, nextPalette, communityTheme);
        }

        var effectiveAccent = communityTheme is not null &&
                              IsValidHexColor(communityTheme.AccentColorHex) &&
                              IsDefaultOrSeasonalAccent(accentColorHex)
            ? communityTheme.AccentColorHex
            : accentColorHex;

        ApplyOpacityOverride(nextOverrides, nextPalette, backgroundOpacity);
        ApplyAccentOverride(nextOverrides, effectiveAccent);
        ApplyFontScaleAndFamily(nextOverrides, fontScale, fontFamilyName);
        ApplyIconSize(nextOverrides, iconSize);

        // Replace trailing palette and dynamic override dictionaries cleanly without leaving
        // stale root entries in targetResources that would shadow subsequent theme switches.
        if (_activeOverridesDictionary is not null)
        {
            merged.Remove(_activeOverridesDictionary);
        }

        if (_activePaletteDictionary is not null)
        {
            merged.Remove(_activePaletteDictionary);
        }

        merged.Add(nextPalette);
        merged.Add(nextOverrides);
        _activePaletteDictionary = nextPalette;
        _activeOverridesDictionary = nextOverrides;
    }

    public bool IsValidHexColor(string? hex) =>
        !string.IsNullOrWhiteSpace(hex) && HexColorRegex().IsMatch(hex.Trim());

    private static bool IsDefaultOrSeasonalAccent(string? hex) =>
        string.IsNullOrWhiteSpace(hex) ||
        hex.Trim().ToUpperInvariant() is "#5B8DEF" or "#7DD3FC" or "#2563EB" or "#34D399" or "#F59E0B" or "#EA580C" or "#38BDF8";

    [GeneratedRegex("^#(?:[0-9A-Fa-f]{6}|[0-9A-Fa-f]{8})$")]
    private static partial Regex HexColorRegex();

    public static bool IsDarkThemeMode(IslandThemeMode mode) =>
        mode is IslandThemeMode.Dark or IslandThemeMode.Glassmorphism;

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

        // Derive secondary surfaces & hover shades so SettingsWindow & menus feel cohesive with seasonal packs.
        if (TryParseColor(def.SurfaceColorHex, out var surface))
        {
            var winBg = Blend(surface, def.IsDark ? Colors.Black : Colors.White, def.IsDark ? 0.16 : 0.35);
            var sidebarBg = Blend(surface, def.IsDark ? Colors.White : Colors.Black, 0.04);
            SetColorAndBrush(appResources, palette, "IslandWindowBackgroundColor", "IslandWindowBackgroundBrush", winBg);
            SetColorAndBrush(appResources, palette, "IslandSidebarColor", "IslandSidebarBrush", sidebarBg);
            SetColorAndBrush(appResources, palette, "IslandSurfaceHoverColor", null, Blend(surface, def.IsDark ? Colors.White : Colors.Black, 0.05));
            SetColorAndBrush(appResources, palette, "IslandMenuBackgroundColor", "IslandMenuBackgroundBrush", Blend(surface, def.IsDark ? Colors.Black : Colors.White, 0.08));
        }

        if (TryParseColor(def.ChipColorHex, out var chip))
        {
            SetColorAndBrush(appResources, palette, "IslandChipHoverColor", "IslandChipHoverBrush", Blend(chip, def.IsDark ? Colors.White : Colors.Black, 0.08));
            SetColorAndBrush(appResources, palette, "IslandChipPressedColor", "IslandChipPressedBrush", Blend(chip, def.IsDark ? Colors.White : Colors.Black, 0.15));
        }

        if (TryParseColor(def.BorderColorHex, out var border))
        {
            SetColorAndBrush(appResources, palette, "IslandBorderHoverColor", "IslandBorderHoverBrush", Blend(border, def.IsDark ? Colors.White : Colors.Black, 0.14));
            SetColorAndBrush(appResources, palette, "IslandDividerColor", "IslandDividerBrush", Blend(border, def.IsDark ? Colors.Black : Colors.White, 0.25));
        }
    }

    private static bool TryParseColor(string? hex, out Color color)
    {
        color = default;
        if (string.IsNullOrWhiteSpace(hex))
        {
            return false;
        }

        try
        {
            if (ColorConverter.ConvertFromString(hex.Trim()) is Color parsed)
            {
                color = parsed;
                return true;
            }
        }
        catch
        {
            // Ignore malformed colors.
        }

        return false;
    }

    private static Color Blend(Color a, Color b, double amount)
    {
        var t = Math.Clamp(amount, 0.0, 1.0);
        return Color.FromArgb(
            a.A,
            (byte)Math.Round(a.R + ((b.R - a.R) * t)),
            (byte)Math.Round(a.G + ((b.G - a.G) * t)),
            (byte)Math.Round(a.B + ((b.B - a.B) * t)));
    }

    private static void SetColorAndBrush(ResourceDictionary appResources, ResourceDictionary palette, string colorKey, string? brushKey, Color c)
    {
        palette[colorKey] = c;
        if (brushKey is not null)
        {
            var brush = new SolidColorBrush(c);
            brush.Freeze();
            appResources[brushKey] = brush;
        }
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
        var scale = Math.Clamp(clampedOpacity / 0.94, 0.35, 1.0);

        if (palette["IslandSurfaceBrush"] is LinearGradientBrush surfaceGrad)
        {
            appResources["IslandSurfaceBrush"] = ScaleGradientOpacity(surfaceGrad, scale);
        }
        else if (palette["IslandSurfaceBaseColor"] is Color baseColor)
        {
            var alpha = (byte)Math.Round(clampedOpacity * 255);
            var surfaceBrush = new SolidColorBrush(Color.FromArgb(alpha, baseColor.R, baseColor.G, baseColor.B));
            surfaceBrush.Freeze();
            appResources["IslandSurfaceBrush"] = surfaceBrush;
        }

        if (palette["IslandSurfaceHoverBrush"] is LinearGradientBrush hoverGrad)
        {
            appResources["IslandSurfaceHoverBrush"] = ScaleGradientOpacity(hoverGrad, Math.Min(1.0, scale + 0.05));
        }
        else if (palette["IslandSurfaceHoverColor"] is Color hoverColor)
        {
            var hoverAlpha = (byte)Math.Round(Math.Min(1.0, clampedOpacity + 0.03) * 255);
            var hoverBrush = new SolidColorBrush(Color.FromArgb(hoverAlpha, hoverColor.R, hoverColor.G, hoverColor.B));
            hoverBrush.Freeze();
            appResources["IslandSurfaceHoverBrush"] = hoverBrush;
        }
    }

    private static LinearGradientBrush ScaleGradientOpacity(LinearGradientBrush source, double factor)
    {
        var clone = source.Clone();
        foreach (var stop in clone.GradientStops)
        {
            var c = stop.Color;
            stop.Color = Color.FromArgb((byte)Math.Clamp(Math.Round(c.A * factor), 0, 255), c.R, c.G, c.B);
        }

        clone.Freeze();
        return clone;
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
