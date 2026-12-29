using System.Windows;
using System.Windows.Media;
using Island.Core.Enums;
using Island.Core.Interfaces;
using Microsoft.Win32;

namespace Island.Themes;

/// <summary>
/// Manages dynamic WPF ResourceDictionary switching and accent/opacity customization.
/// </summary>
public sealed class ThemeService : IThemeService
{
    private const string DesignTokensUri = "pack://application:,,,/Island.Themes;component/Tokens/DesignTokens.xaml";
    private const string DarkThemeUri = "pack://application:,,,/Island.Themes;component/Themes/DarkTheme.xaml";
    private const string LightThemeUri = "pack://application:,,,/Island.Themes;component/Themes/LightTheme.xaml";

    private ResourceDictionary? _tokensDictionary;
    private ResourceDictionary? _activePaletteDictionary;

    public IslandThemeMode CurrentTheme { get; private set; } = IslandThemeMode.Dark;

    public void ApplyTheme(IslandThemeMode theme, string accentColorHex, double backgroundOpacity)
    {
        var app = Application.Current;
        if (app is null)
        {
            return;
        }

        var resolvedTheme = ResolveTheme(theme);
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

        ApplyOpacityOverride(app.Resources, nextPalette, backgroundOpacity);
        ApplyAccentOverride(app.Resources, accentColorHex);
    }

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

    private static void ApplyOpacityOverride(ResourceDictionary appResources, ResourceDictionary palette, double opacity)
    {
        var clampedOpacity = Math.Clamp(opacity, 0.45, 1.0);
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
            if (ColorConverter.ConvertFromString(accentColorHex) is Color accent)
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
}
