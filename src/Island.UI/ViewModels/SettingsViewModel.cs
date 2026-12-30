using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Island.Core.Enums;
using Island.Core.Interfaces;
using Island.Core.Models;
using Island.Core.Modules;
using Microsoft.Extensions.Logging;

namespace Island.UI.ViewModels;

public sealed record MonitorOption(string? DeviceName, string Label)
{
    public override string ToString() => Label;
}

public sealed record EnumOption<T>(T Value, string Label) where T : struct, Enum
{
    public override string ToString() => Label;
}

/// <summary>
/// ViewModel for ISLAND's Customization Studio (Appearance, Layout, Behavior, Modules, and About).
/// Applies visual changes instantaneously and debounces local JSON persistence.
/// </summary>
public sealed partial class SettingsViewModel : ObservableObject, IDisposable
{
    private readonly ISettingsService _settingsService;
    private readonly IDisplayService _displayService;
    private readonly IThemeService _themeService;
    private readonly IIslandStateCoordinator _stateCoordinator;
    private readonly IModuleRegistry _moduleRegistry;
    private readonly IAppWindowCoordinator _windowCoordinator;
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger<SettingsViewModel> _logger;
    private readonly DispatcherTimer _saveDebounceTimer;

    private bool _suppressSave;
    private bool _disposed;

    [ObservableProperty]
    private string _selectedSection = "appearance";

    [ObservableProperty]
    private bool _isAppearanceSelected = true;

    [ObservableProperty]
    private bool _isLayoutSelected;

    [ObservableProperty]
    private bool _isBehaviorSelected;

    [ObservableProperty]
    private bool _isModulesSelected;

    [ObservableProperty]
    private bool _isAboutSelected;

    [ObservableProperty]
    private IslandThemeMode _selectedTheme = IslandThemeMode.Dark;

    [ObservableProperty]
    private string _accentColorHex = "#5B8DEF";

    [ObservableProperty]
    private bool _hasAccentError;

    [ObservableProperty]
    private string _accentErrorMessage = string.Empty;

    [ObservableProperty]
    private double _backgroundOpacity = 0.94;

    [ObservableProperty]
    private double _expandedCornerRadius = 24;

    [ObservableProperty]
    private double _fontScale = 1.0;

    [ObservableProperty]
    private WidgetDensity _widgetDensity = WidgetDensity.Comfortable;

    [ObservableProperty]
    private double _collapsedWidth = 216;

    [ObservableProperty]
    private double _collapsedHeight = 36;

    [ObservableProperty]
    private double _expandedWidth = 520;

    [ObservableProperty]
    private double _expandedHeight = 336;

    [ObservableProperty]
    private double _topMargin = 10;

    [ObservableProperty]
    private IslandPositionMode _positionMode = IslandPositionMode.TopCenter;

    [ObservableProperty]
    private MonitorOption? _selectedMonitor;

    [ObservableProperty]
    private bool _expandOnHover = true;

    [ObservableProperty]
    private int _hoverExpandDelayMs = 180;

    [ObservableProperty]
    private int _autoCollapseDelayMs = 1400;

    [ObservableProperty]
    private AnimationIntensity _animationIntensity = AnimationIntensity.Full;

    [ObservableProperty]
    private bool _showSecondsInClock;

    [ObservableProperty]
    private bool _hasRegisteredModules;

    [ObservableProperty]
    private bool _hasModuleError;

    [ObservableProperty]
    private string _moduleErrorMessage = string.Empty;

    [ObservableProperty]
    private string? _statusBannerMessage;

    [ObservableProperty]
    private string? _saveErrorMessage;

    [ObservableProperty]
    private bool _hasSaveError;

    [ObservableProperty]
    private bool _isDarkResolved = true;

    public IReadOnlyList<AccentPreset> AccentPresets => ThemePresets.Accents;

    public IReadOnlyList<EnumOption<IslandThemeMode>> ThemeOptions { get; } =
    [
        new(IslandThemeMode.Dark, "Dark (Graphite)"),
        new(IslandThemeMode.Light, "Light (Alabaster)"),
        new(IslandThemeMode.System, "Follow Windows")
    ];

    public IReadOnlyList<EnumOption<IslandPositionMode>> PositionOptions { get; } =
    [
        new(IslandPositionMode.TopCenter, "Top Center"),
        new(IslandPositionMode.TopLeft, "Top Left"),
        new(IslandPositionMode.TopRight, "Top Right")
    ];

    public IReadOnlyList<EnumOption<WidgetDensity>> DensityOptions { get; } =
    [
        new(WidgetDensity.Compact, "Compact"),
        new(WidgetDensity.Comfortable, "Comfortable"),
        new(WidgetDensity.Spacious, "Spacious")
    ];

    public IReadOnlyList<EnumOption<AnimationIntensity>> AnimationOptions { get; } =
    [
        new(AnimationIntensity.Full, "Full Motion"),
        new(AnimationIntensity.Reduced, "Reduced"),
        new(AnimationIntensity.None, "Instant (None)")
    ];

    public ObservableCollection<MonitorOption> AvailableMonitors { get; } = [];
    public ObservableCollection<ModuleCardItem> Modules { get; } = [];

    public string AppVersionText { get; }
    public string RuntimeText { get; } = $".NET {Environment.Version}";
    public string OsText { get; } = RuntimeInformation.OSDescription;
    public string SettingsDirectoryPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "ISLAND");

    public event EventHandler<bool>? ThemeResolvedChanged;

    public SettingsViewModel(
        ISettingsService settingsService,
        IDisplayService displayService,
        IThemeService themeService,
        IIslandStateCoordinator stateCoordinator,
        IModuleRegistry moduleRegistry,
        IAppWindowCoordinator windowCoordinator,
        IServiceProvider serviceProvider,
        ILogger<SettingsViewModel> logger)
    {
        _settingsService = settingsService;
        _displayService = displayService;
        _themeService = themeService;
        _stateCoordinator = stateCoordinator;
        _moduleRegistry = moduleRegistry;
        _windowCoordinator = windowCoordinator;
        _serviceProvider = serviceProvider;
        _logger = logger;

        var version = Assembly.GetEntryAssembly()?.GetName().Version;
        AppVersionText = version is not null ? $"v{version.Major}.{version.Minor}.{version.Build}" : "v0.2.0";

        _saveDebounceTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(140) };
        _saveDebounceTimer.Tick += OnSaveDebounceTick;

        _displayService.DisplaysChanged += OnDisplaysChanged;
        _moduleRegistry.ModulesChanged += OnModulesChanged;
        _settingsService.SettingsChanged += OnExternalSettingsChanged;

        RefreshMonitors();
        RefreshModules();
        LoadFromSettings(_settingsService.Current);
    }

    [RelayCommand]
    private void SelectSection(string? section)
    {
        var key = string.IsNullOrWhiteSpace(section) ? "appearance" : section.Trim().ToLowerInvariant();
        SelectedSection = key;
        IsAppearanceSelected = key == "appearance";
        IsLayoutSelected = key == "layout";
        IsBehaviorSelected = key == "behavior";
        IsModulesSelected = key == "modules";
        IsAboutSelected = key == "about";
    }

    partial void OnIsAppearanceSelectedChanged(bool value) { if (value && SelectedSection != "appearance") SelectSection("appearance"); }
    partial void OnIsLayoutSelectedChanged(bool value) { if (value && SelectedSection != "layout") SelectSection("layout"); }
    partial void OnIsBehaviorSelectedChanged(bool value) { if (value && SelectedSection != "behavior") SelectSection("behavior"); }
    partial void OnIsModulesSelectedChanged(bool value) { if (value && SelectedSection != "modules") SelectSection("modules"); }
    partial void OnIsAboutSelectedChanged(bool value) { if (value && SelectedSection != "about") SelectSection("about"); }

    [RelayCommand]
    private void SelectAccent(string? hex)
    {
        if (string.IsNullOrWhiteSpace(hex))
        {
            return;
        }

        AccentColorHex = hex;
        StatusBannerMessage = "Accent color updated";
    }

    [RelayCommand]
    private void RefreshMonitors()
    {
        var previousDevice = _settingsService.Current.TargetMonitorDeviceName;
        var monitors = _displayService.GetMonitors();

        _suppressSave = true;
        try
        {
            AvailableMonitors.Clear();
            var primaryDefault = new MonitorOption(null, "Primary Display (Automatic)");
            AvailableMonitors.Add(primaryDefault);

            foreach (var m in monitors)
            {
                AvailableMonitors.Add(new MonitorOption(m.DeviceName, m.Summary));
            }

            SelectedMonitor = AvailableMonitors.FirstOrDefault(o =>
                string.Equals(o.DeviceName, previousDevice, StringComparison.OrdinalIgnoreCase))
                ?? primaryDefault;
        }
        finally
        {
            _suppressSave = false;
        }
    }

    [RelayCommand]
    private void PreviewIsland()
    {
        _stateCoordinator.ToggleExpanded();
    }

    [RelayCommand]
    private async Task ResetToDefaultsAsync()
    {
        try
        {
            _saveDebounceTimer.Stop();
            var defaults = await _settingsService.ResetToDefaultsAsync();
            // Keep onboarding completed so resetting style doesn't immediately pop welcome wizard.
            defaults.HasCompletedOnboarding = true;
            await _settingsService.SaveAsync(defaults);
            LoadFromSettings(defaults);
            HasSaveError = false;
            StatusBannerMessage = "All settings reset to defaults";
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to reset settings.");
            SaveErrorMessage = $"Failed to reset settings: {ex.Message}";
            HasSaveError = true;
        }
    }

    [RelayCommand]
    private async Task RetryModulesAsync()
    {
        await _moduleRegistry.InitializeEnabledModulesAsync(_serviceProvider, _settingsService.Current.EnabledModuleIds);
        RefreshModules();
    }

    [RelayCommand]
    private void OpenOnboarding()
    {
        _windowCoordinator.ShowOnboarding();
    }

    [RelayCommand]
    private void DismissSaveError()
    {
        HasSaveError = false;
        SaveErrorMessage = null;
    }

    [RelayCommand]
    private void OpenGitHub() => OpenExternalTarget("https://github.com/sad-has/Island");

    [RelayCommand]
    private void OpenSettingsFolder()
    {
        Directory.CreateDirectory(SettingsDirectoryPath);
        OpenExternalTarget(SettingsDirectoryPath);
    }

    private void OpenExternalTarget(string target)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = target,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to open external target {Target}.", target);
            SaveErrorMessage = $"Unable to open target: {ex.Message}";
            HasSaveError = true;
        }
    }

    private void LoadFromSettings(IslandSettings settings)
    {
        _suppressSave = true;
        try
        {
            SelectedTheme = settings.Theme;
            AccentColorHex = settings.AccentColorHex;
            HasAccentError = false;
            AccentErrorMessage = string.Empty;
            BackgroundOpacity = Math.Round(settings.BackgroundOpacity, 2);
            ExpandedCornerRadius = settings.ExpandedCornerRadius;
            FontScale = Math.Round(settings.FontScale, 2);
            WidgetDensity = settings.WidgetDensity;
            CollapsedWidth = settings.CollapsedWidth;
            CollapsedHeight = settings.CollapsedHeight;
            ExpandedWidth = settings.ExpandedWidth;
            ExpandedHeight = settings.ExpandedHeight;
            TopMargin = settings.TopMargin;
            PositionMode = settings.PositionMode;
            SelectedMonitor = AvailableMonitors.FirstOrDefault(o =>
                string.Equals(o.DeviceName, settings.TargetMonitorDeviceName, StringComparison.OrdinalIgnoreCase))
                ?? AvailableMonitors.FirstOrDefault();
            ExpandOnHover = settings.ExpandOnHover;
            HoverExpandDelayMs = settings.HoverExpandDelayMs;
            AutoCollapseDelayMs = settings.AutoCollapseDelayMs;
            AnimationIntensity = settings.AnimationIntensity;
            ShowSecondsInClock = settings.ShowSecondsInClock;
            IsDarkResolved = _themeService.CurrentTheme == IslandThemeMode.Dark;
        }
        finally
        {
            _suppressSave = false;
        }
    }

    partial void OnSelectedThemeChanged(IslandThemeMode value) => SchedulePersist();
    partial void OnBackgroundOpacityChanged(double value) => SchedulePersist();
    partial void OnExpandedCornerRadiusChanged(double value) => SchedulePersist();
    partial void OnFontScaleChanged(double value) => SchedulePersist();
    partial void OnWidgetDensityChanged(WidgetDensity value) => SchedulePersist();
    partial void OnCollapsedWidthChanged(double value) => SchedulePersist();
    partial void OnCollapsedHeightChanged(double value) => SchedulePersist();
    partial void OnExpandedWidthChanged(double value) => SchedulePersist();
    partial void OnExpandedHeightChanged(double value) => SchedulePersist();
    partial void OnTopMarginChanged(double value) => SchedulePersist();
    partial void OnPositionModeChanged(IslandPositionMode value) => SchedulePersist();
    partial void OnSelectedMonitorChanged(MonitorOption? value) => SchedulePersist();
    partial void OnExpandOnHoverChanged(bool value) => SchedulePersist();
    partial void OnHoverExpandDelayMsChanged(int value) => SchedulePersist();
    partial void OnAutoCollapseDelayMsChanged(int value) => SchedulePersist();
    partial void OnAnimationIntensityChanged(AnimationIntensity value) => SchedulePersist();
    partial void OnShowSecondsInClockChanged(bool value) => SchedulePersist();

    partial void OnAccentColorHexChanged(string value)
    {
        if (_suppressSave)
        {
            return;
        }

        if (!_themeService.IsValidHexColor(value))
        {
            HasAccentError = true;
            AccentErrorMessage = "Enter a valid #RRGGBB hex color (e.g. #5B8DEF).";
            return;
        }

        HasAccentError = false;
        AccentErrorMessage = string.Empty;
        SchedulePersist();
    }

    private void SchedulePersist()
    {
        if (_suppressSave || _disposed)
        {
            return;
        }

        _saveDebounceTimer.Stop();
        _saveDebounceTimer.Start();
    }

    private async void OnSaveDebounceTick(object? sender, EventArgs e)
    {
        _saveDebounceTimer.Stop();
        await PersistCurrentValuesAsync();
    }

    private async Task PersistCurrentValuesAsync()
    {
        var updated = _settingsService.Current.Clone();
        updated.Theme = SelectedTheme;
        if (_themeService.IsValidHexColor(AccentColorHex))
        {
            updated.AccentColorHex = AccentColorHex.Trim();
        }
        updated.BackgroundOpacity = BackgroundOpacity;
        updated.ExpandedCornerRadius = ExpandedCornerRadius;
        updated.FontScale = FontScale;
        updated.WidgetDensity = WidgetDensity;
        updated.CollapsedWidth = CollapsedWidth;
        updated.CollapsedHeight = CollapsedHeight;
        updated.ExpandedWidth = Math.Max(ExpandedWidth, CollapsedWidth + 60);
        updated.ExpandedHeight = Math.Max(ExpandedHeight, CollapsedHeight + 60);
        updated.TopMargin = TopMargin;
        updated.PositionMode = PositionMode;
        updated.TargetMonitorDeviceName = SelectedMonitor?.DeviceName;
        updated.ExpandOnHover = ExpandOnHover;
        updated.HoverExpandDelayMs = HoverExpandDelayMs;
        updated.AutoCollapseDelayMs = AutoCollapseDelayMs;
        updated.AnimationIntensity = AnimationIntensity;
        updated.ShowSecondsInClock = ShowSecondsInClock;
        updated.Normalize();

        try
        {
            await _settingsService.SaveAsync(updated);
            HasSaveError = false;
            var resolvedDark = _themeService.CurrentTheme == IslandThemeMode.Dark;
            if (IsDarkResolved != resolvedDark)
            {
                IsDarkResolved = resolvedDark;
                ThemeResolvedChanged?.Invoke(this, resolvedDark);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to persist settings from Customization Studio.");
            SaveErrorMessage = $"Unable to save settings: {ex.Message}";
            HasSaveError = true;
        }
    }

    private void RefreshModules()
    {
        var entries = _moduleRegistry.Entries;
        Modules.Clear();
        foreach (var entry in entries)
        {
            Modules.Add(new ModuleCardItem(
                entry.Descriptor.Id,
                entry.Descriptor.DisplayName,
                entry.Descriptor.Description,
                entry.Descriptor.Version,
                entry.State,
                entry.LastError?.Message));
        }

        HasRegisteredModules = entries.Count > 0;
        var faulted = entries.FirstOrDefault(e => e.State == ModuleLifecycleState.Faulted);
        HasModuleError = faulted is not null;
        ModuleErrorMessage = faulted is not null
            ? $"{faulted.Descriptor.DisplayName}: {faulted.LastError?.Message ?? "Initialization failed."}"
            : string.Empty;
    }

    private void OnDisplaysChanged(object? sender, EventArgs e)
    {
        RefreshMonitors();
    }

    private void OnModulesChanged(object? sender, EventArgs e)
    {
        RefreshModules();
    }

    private void OnExternalSettingsChanged(object? sender, IslandSettings updated)
    {
        // Only sync if not actively debouncing edits from this window.
        if (_saveDebounceTimer.IsEnabled)
        {
            return;
        }

        LoadFromSettings(updated);
        ThemeResolvedChanged?.Invoke(this, _themeService.CurrentTheme == IslandThemeMode.Dark);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _saveDebounceTimer.Stop();
        _saveDebounceTimer.Tick -= OnSaveDebounceTick;
        _displayService.DisplaysChanged -= OnDisplaysChanged;
        _moduleRegistry.ModulesChanged -= OnModulesChanged;
        _settingsService.SettingsChanged -= OnExternalSettingsChanged;
    }
}
