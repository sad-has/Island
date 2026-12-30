using Island.Core.Enums;

namespace Island.Core.Models;

/// <summary>
/// Persistent user settings for ISLAND appearance, layout, and interaction behavior.
/// </summary>
public sealed class IslandSettings
{
    public const double MinOpacity = 0.45;
    public const double MaxOpacity = 1.0;
    public const double MinFontScale = 0.85;
    public const double MaxFontScale = 1.25;
    public const double MinCollapsedWidth = 160;
    public const double MaxCollapsedWidth = 340;
    public const double MinCollapsedHeight = 30;
    public const double MaxCollapsedHeight = 56;
    public const double MinExpandedWidth = 340;
    public const double MaxExpandedWidth = 680;
    public const double MinExpandedHeight = 140;
    public const double MaxExpandedHeight = 480;

    public IslandThemeMode Theme { get; set; } = IslandThemeMode.Dark;
    public string AccentColorHex { get; set; } = "#5B8DEF";
    public double BackgroundOpacity { get; set; } = 0.94;
    public double ExpandedCornerRadius { get; set; } = 24;
    public double CollapsedWidth { get; set; } = 216;
    public double CollapsedHeight { get; set; } = 36;
    public double ExpandedWidth { get; set; } = 448;
    public double ExpandedHeight { get; set; } = 268;
    public double TopMargin { get; set; } = 10;
    public IslandPositionMode PositionMode { get; set; } = IslandPositionMode.TopCenter;
    public string? TargetMonitorDeviceName { get; set; }
    public bool ExpandOnHover { get; set; } = true;
    public int HoverExpandDelayMs { get; set; } = 180;
    public int AutoCollapseDelayMs { get; set; } = 1400;
    public AnimationIntensity AnimationIntensity { get; set; } = AnimationIntensity.Full;
    public WidgetDensity WidgetDensity { get; set; } = WidgetDensity.Comfortable;
    public double FontScale { get; set; } = 1.0;
    public bool ShowSecondsInClock { get; set; }
    public bool StartWithWindows { get; set; }
    public bool HasCompletedOnboarding { get; set; }
    public List<string> EnabledModuleIds { get; set; } = [];

    /// <summary>
    /// Creates a fresh instance populated with default values.
    /// </summary>
    public static IslandSettings CreateDefault() => new();

    /// <summary>
    /// Returns a deep copy safe to edit independently before saving.
    /// </summary>
    public IslandSettings Clone() => new()
    {
        Theme = Theme,
        AccentColorHex = AccentColorHex,
        BackgroundOpacity = BackgroundOpacity,
        ExpandedCornerRadius = ExpandedCornerRadius,
        CollapsedWidth = CollapsedWidth,
        CollapsedHeight = CollapsedHeight,
        ExpandedWidth = ExpandedWidth,
        ExpandedHeight = ExpandedHeight,
        TopMargin = TopMargin,
        PositionMode = PositionMode,
        TargetMonitorDeviceName = TargetMonitorDeviceName,
        ExpandOnHover = ExpandOnHover,
        HoverExpandDelayMs = HoverExpandDelayMs,
        AutoCollapseDelayMs = AutoCollapseDelayMs,
        AnimationIntensity = AnimationIntensity,
        WidgetDensity = WidgetDensity,
        FontScale = FontScale,
        ShowSecondsInClock = ShowSecondsInClock,
        StartWithWindows = StartWithWindows,
        HasCompletedOnboarding = HasCompletedOnboarding,
        EnabledModuleIds = [.. EnabledModuleIds]
    };

    /// <summary>
    /// Clamps persisted settings to safe ranges to avoid broken geometry or zero timers.
    /// </summary>
    public void Normalize()
    {
        BackgroundOpacity = Math.Clamp(BackgroundOpacity, MinOpacity, MaxOpacity);
        ExpandedCornerRadius = Math.Clamp(ExpandedCornerRadius, 12, 36);
        CollapsedWidth = Math.Clamp(CollapsedWidth, MinCollapsedWidth, MaxCollapsedWidth);
        CollapsedHeight = Math.Clamp(CollapsedHeight, MinCollapsedHeight, MaxCollapsedHeight);
        ExpandedWidth = Math.Clamp(ExpandedWidth, Math.Max(MinExpandedWidth, CollapsedWidth + 60), MaxExpandedWidth);
        ExpandedHeight = Math.Clamp(ExpandedHeight, Math.Max(MinExpandedHeight, CollapsedHeight + 60), MaxExpandedHeight);
        TopMargin = Math.Clamp(TopMargin, 0, 80);
        HoverExpandDelayMs = Math.Clamp(HoverExpandDelayMs, 0, 2000);
        AutoCollapseDelayMs = Math.Clamp(AutoCollapseDelayMs, 300, 15000);
        FontScale = Math.Clamp(FontScale, MinFontScale, MaxFontScale);

        if (string.IsNullOrWhiteSpace(AccentColorHex) || !AccentColorHex.StartsWith('#'))
        {
            AccentColorHex = "#5B8DEF";
        }

        EnabledModuleIds ??= [];
    }
}
