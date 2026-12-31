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
    public const double MinIconSize = 12;
    public const double MaxIconSize = 22;
    public const double MinBorderThickness = 0.0;
    public const double MaxBorderThickness = 4.0;
    public const double MinCollapsedWidth = 160;
    public const double MaxCollapsedWidth = 340;
    public const double MinCollapsedHeight = 30;
    public const double MaxCollapsedHeight = 56;
    public const double MinExpandedWidth = 340;
    public const double MaxExpandedWidth = 760;
    public const double MinExpandedHeight = 140;
    public const double MaxExpandedHeight = 560;
    public const int MinClipboardCapacity = 5;
    public const int MaxClipboardCapacity = 200;

    public IslandThemeMode Theme { get; set; } = IslandThemeMode.Dark;
    public string? CommunityThemeName { get; set; }
    public string AccentColorHex { get; set; } = "#5B8DEF";
    public double BackgroundOpacity { get; set; } = 0.94;
    public double ExpandedCornerRadius { get; set; } = 24;
    public double BorderThickness { get; set; } = 1.0;
    public string FontFamilyName { get; set; } = "Segoe UI Variable";
    public double IconSize { get; set; } = 16;
    public double CollapsedWidth { get; set; } = 216;
    public double CollapsedHeight { get; set; } = 36;
    public double ExpandedWidth { get; set; } = 520;
    public double ExpandedHeight { get; set; } = 336;
    public double TopMargin { get; set; } = 10;
    public IslandPositionMode PositionMode { get; set; } = IslandPositionMode.TopCenter;
    public IslandStyleMode IslandStyle { get; set; } = IslandStyleMode.DynamicPill;
    public ExpandedLayoutMode ExpandedLayout { get; set; } = ExpandedLayoutMode.Standard;
    public string? TargetMonitorDeviceName { get; set; }
    public bool ExpandOnHover { get; set; } = true;
    public int HoverExpandDelayMs { get; set; } = 180;
    public int AutoCollapseDelayMs { get; set; } = 1400;
    public AnimationIntensity AnimationIntensity { get; set; } = AnimationIntensity.Full;
    public WidgetDensity WidgetDensity { get; set; } = WidgetDensity.Comfortable;
    public double FontScale { get; set; } = 1.0;
    public bool ShowSecondsInClock { get; set; }
    public bool StartWithWindows { get; set; }
    public bool ShowInStartMenu { get; set; } = true;
    public bool HasCompletedOnboarding { get; set; }
    public List<string> EnabledModuleIds { get; set; } = [];
    public List<string> DisabledModuleIds { get; set; } = [];
    public List<string> ModuleOrder { get; set; } = [];

    // Global Keyboard Shortcuts
    public string ToggleIslandHotkey { get; set; } = "Ctrl+Alt+Space";
    public string OpenClipboardHotkey { get; set; } = "Ctrl+Alt+V";
    public string OpenQuickActionsHotkey { get; set; } = "Ctrl+Alt+A";

    // Module 1: Clipboard (privacy-first defaults)
    public int ClipboardCapacity { get; set; } = 30;
    public bool PersistClipboardHistory { get; set; }
    public bool PauseClipboardMonitoring { get; set; }

    // Module 2: Weather (privacy-first location default)
    public string? WeatherLocationName { get; set; }
    public double? WeatherLatitude { get; set; }
    public double? WeatherLongitude { get; set; }
    public bool WeatherUseFahrenheit { get; set; }
    public bool AllowAutomaticLocation { get; set; }

    // Module 3: System Monitor
    public int SystemMonitorRefreshSeconds { get; set; } = 2;
    public bool EnableHardwareSensors { get; set; }

    // Module 4: Quick Actions
    public List<QuickActionShortcut> QuickShortcuts { get; set; } = [];

    // Module 5: Notifications
    public int NotificationDurationSeconds { get; set; } = 5;
    public bool EnableSystemNotificationListener { get; set; } = true;

    // Collapsed Media & Audio Activity
    public bool EnableCollapsedAudioVisualizer { get; set; } = true;
    public bool EnableSpotifyLyrics { get; set; } = true;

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
        CommunityThemeName = CommunityThemeName,
        AccentColorHex = AccentColorHex,
        BackgroundOpacity = BackgroundOpacity,
        ExpandedCornerRadius = ExpandedCornerRadius,
        BorderThickness = BorderThickness,
        FontFamilyName = FontFamilyName,
        IconSize = IconSize,
        CollapsedWidth = CollapsedWidth,
        CollapsedHeight = CollapsedHeight,
        ExpandedWidth = ExpandedWidth,
        ExpandedHeight = ExpandedHeight,
        TopMargin = TopMargin,
        PositionMode = PositionMode,
        IslandStyle = IslandStyle,
        ExpandedLayout = ExpandedLayout,
        TargetMonitorDeviceName = TargetMonitorDeviceName,
        ExpandOnHover = ExpandOnHover,
        HoverExpandDelayMs = HoverExpandDelayMs,
        AutoCollapseDelayMs = AutoCollapseDelayMs,
        AnimationIntensity = AnimationIntensity,
        WidgetDensity = WidgetDensity,
        FontScale = FontScale,
        ShowSecondsInClock = ShowSecondsInClock,
        StartWithWindows = StartWithWindows,
        ShowInStartMenu = ShowInStartMenu,
        HasCompletedOnboarding = HasCompletedOnboarding,
        EnabledModuleIds = [.. EnabledModuleIds],
        DisabledModuleIds = [.. DisabledModuleIds],
        ModuleOrder = [.. ModuleOrder],
        ToggleIslandHotkey = ToggleIslandHotkey,
        OpenClipboardHotkey = OpenClipboardHotkey,
        OpenQuickActionsHotkey = OpenQuickActionsHotkey,
        ClipboardCapacity = ClipboardCapacity,
        PersistClipboardHistory = PersistClipboardHistory,
        PauseClipboardMonitoring = PauseClipboardMonitoring,
        WeatherLocationName = WeatherLocationName,
        WeatherLatitude = WeatherLatitude,
        WeatherLongitude = WeatherLongitude,
        WeatherUseFahrenheit = WeatherUseFahrenheit,
        AllowAutomaticLocation = AllowAutomaticLocation,
        SystemMonitorRefreshSeconds = SystemMonitorRefreshSeconds,
        EnableHardwareSensors = EnableHardwareSensors,
        QuickShortcuts = QuickShortcuts.Select(s => s.Clone()).ToList(),
        NotificationDurationSeconds = NotificationDurationSeconds,
        EnableSystemNotificationListener = EnableSystemNotificationListener,
        EnableCollapsedAudioVisualizer = EnableCollapsedAudioVisualizer,
        EnableSpotifyLyrics = EnableSpotifyLyrics
    };

    /// <summary>
    /// Clamps persisted settings to safe ranges to avoid broken geometry or zero timers.
    /// </summary>
    public void Normalize()
    {
        BackgroundOpacity = Math.Clamp(BackgroundOpacity, MinOpacity, MaxOpacity);
        ExpandedCornerRadius = Math.Clamp(ExpandedCornerRadius, 12, 36);
        BorderThickness = Math.Clamp(BorderThickness, MinBorderThickness, MaxBorderThickness);
        CollapsedWidth = Math.Clamp(CollapsedWidth, MinCollapsedWidth, MaxCollapsedWidth);
        CollapsedHeight = Math.Clamp(CollapsedHeight, MinCollapsedHeight, MaxCollapsedHeight);
        ExpandedWidth = Math.Clamp(ExpandedWidth, Math.Max(MinExpandedWidth, CollapsedWidth + 60), MaxExpandedWidth);
        ExpandedHeight = Math.Clamp(ExpandedHeight, Math.Max(MinExpandedHeight, CollapsedHeight + 60), MaxExpandedHeight);
        TopMargin = Math.Clamp(TopMargin, 0, 80);
        HoverExpandDelayMs = Math.Clamp(HoverExpandDelayMs, 0, 2000);
        AutoCollapseDelayMs = Math.Clamp(AutoCollapseDelayMs, 300, 15000);
        FontScale = Math.Clamp(FontScale, MinFontScale, MaxFontScale);
        IconSize = Math.Clamp(IconSize, MinIconSize, MaxIconSize);
        if (string.IsNullOrWhiteSpace(FontFamilyName))
        {
            FontFamilyName = "Segoe UI Variable";
        }

        if (string.IsNullOrWhiteSpace(AccentColorHex) || !AccentColorHex.StartsWith('#'))
        {
            AccentColorHex = "#5B8DEF";
        }

        ClipboardCapacity = Math.Clamp(ClipboardCapacity, MinClipboardCapacity, MaxClipboardCapacity);
        SystemMonitorRefreshSeconds = Math.Clamp(SystemMonitorRefreshSeconds, 1, 30);
        NotificationDurationSeconds = Math.Clamp(NotificationDurationSeconds, 2, 30);
        EnabledModuleIds ??= [];
        DisabledModuleIds ??= [];
        ModuleOrder ??= [];
        QuickShortcuts ??= [];
    }
}
