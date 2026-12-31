using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Island.Core.Enums;
using Island.Core.Interfaces;
using Island.Core.Models;
using Island.Core.Modules;
using Island.Core.Services;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;

namespace Island.UI.ViewModels;

public sealed record MonitorOption(string? DeviceName, string Label)
{
    public override string ToString() => Label;
}

public sealed record EnumOption<T>(T Value, string Label) where T : struct, Enum
{
    public override string ToString() => Label;
}

public sealed record StringOption(string? Value, string Label)
{
    public override string ToString() => Label;
}

public sealed record StudioModuleItem(
    string Id,
    string DisplayName,
    string Description,
    string Version,
    ModuleLifecycleState State,
    bool IsEnabled,
    bool CanMoveUp,
    bool CanMoveDown,
    string? ErrorMessage);

/// <summary>
/// ViewModel for ISLAND's Customization Studio covering Appearance, Community Themes, Layout, Behavior, Hotkeys, Modules, and About.
/// </summary>
public sealed partial class SettingsViewModel : ObservableObject, IDisposable
{
    private readonly ISettingsService _settingsService;
    private readonly IDisplayService _displayService;
    private readonly IThemeService _themeService;
    private readonly ICommunityThemeService _communityThemeService;
    private readonly IStartupService _startupService;
    private readonly IGlobalHotkeyService _hotkeyService;
    private readonly IIslandStateCoordinator _stateCoordinator;
    private readonly IModuleRegistry _moduleRegistry;
    private readonly IAppWindowCoordinator _windowCoordinator;
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger<SettingsViewModel> _logger;
    private readonly IClimateStateProvider? _climateStateProvider;
    private readonly IWindowInteropService? _windowInterop;
    private readonly IApplicationUpdateService? _updateService;
    private readonly IStartMenuShortcutService? _startMenuService;
    private readonly DispatcherTimer _saveDebounceTimer;

    private AppUpdateCheckResult? _latestUpdateResult;
    private CancellationTokenSource? _updateCts;
    private bool _suppressSave;
    private int _selfSaveDepth;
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

    // Appearance
    [ObservableProperty]
    private IslandThemeMode _selectedTheme = IslandThemeMode.Dark;

    [ObservableProperty]
    private IslandStyleMode _selectedIslandStyle = IslandStyleMode.DynamicPill;

    [ObservableProperty]
    private StringOption? _selectedCommunityTheme;

    [ObservableProperty]
    private bool _hasActiveClimateStatus;

    [ObservableProperty]
    private string _activeClimateStatusText = string.Empty;

    [ObservableProperty]
    private CornerRadius _previewCornerRadius = new(17);

    [ObservableProperty]
    private Thickness _previewBorderThickness = new(1);

    [ObservableProperty]
    private double _previewHeight = 34;

    [ObservableProperty]
    private bool _previewIsNotch;

    [ObservableProperty]
    private bool _previewIsWinterSnow;

    [ObservableProperty]
    private bool _previewIsFloatingWinterSnow;

    [ObservableProperty]
    private string _previewSeasonalLabel = "Live";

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
    private double _borderThickness = 1.0;

    [ObservableProperty]
    private double _fontScale = 1.0;

    [ObservableProperty]
    private double _iconSize = 16;

    [ObservableProperty]
    private StringOption? _selectedFontFamily;

    // Layout
    [ObservableProperty]
    private WidgetDensity _widgetDensity = WidgetDensity.Comfortable;

    [ObservableProperty]
    private ExpandedLayoutMode _expandedLayout = ExpandedLayoutMode.Standard;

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

    // Behavior & Hotkeys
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
    private bool _startWithWindows;

    [ObservableProperty]
    private bool _showInStartMenu = true;

    [ObservableProperty]
    private int _notificationDurationSeconds = 5;

    [ObservableProperty]
    private string _toggleIslandHotkey = "Ctrl+Alt+Space";

    [ObservableProperty]
    private string _openClipboardHotkey = "Ctrl+Alt+V";

    [ObservableProperty]
    private string _openQuickActionsHotkey = "Ctrl+Alt+A";

    [ObservableProperty]
    private string _hotkeyStatusText = string.Empty;

    [ObservableProperty]
    private bool _hasHotkeyError;

    // Module Preferences
    [ObservableProperty]
    private int _clipboardCapacity = 30;

    [ObservableProperty]
    private bool _persistClipboardHistory;

    [ObservableProperty]
    private bool _pauseClipboardMonitoring;

    [ObservableProperty]
    private bool _weatherUseFahrenheit;

    [ObservableProperty]
    private bool _allowAutomaticLocation;

    [ObservableProperty]
    private int _systemMonitorRefreshSeconds = 2;

    [ObservableProperty]
    private bool _enableHardwareSensors;

    [ObservableProperty]
    private bool _enableSystemNotificationListener = true;

    [ObservableProperty]
    private bool _enableCollapsedAudioVisualizer = true;

    [ObservableProperty]
    private bool _enableSpotifyLyrics = true;

    // Modules Health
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

    [ObservableProperty]
    private string _positionModeLabel = "Center";

    [ObservableProperty]
    private bool _hasMultipleMonitors;

    [ObservableProperty]
    private string _displayButtonLabel = "1 Display";

    // Updates
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CheckForUpdatesCommand))]
    [NotifyCanExecuteChangedFor(nameof(InstallUpdateCommand))]
    private bool _isUpdateBusy;

    [ObservableProperty]
    private bool _isInstallingUpdate;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(InstallUpdateCommand))]
    private bool _isUpdateAvailable;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(InstallUpdateCommand))]
    private bool _canInstallUpdateInPlace;

    [ObservableProperty]
    private bool _hasUpdateError;

    [ObservableProperty]
    private bool _hasUpdateReleaseNotes;

    [ObservableProperty]
    private string _updateStatusMessage = "Click Check for Updates to check GitHub Releases.";

    [ObservableProperty]
    private string _updateReleaseNotes = string.Empty;

    [ObservableProperty]
    private string? _updateInstallBlockReason;

    [ObservableProperty]
    private bool _hasUpdateInstallBlockReason;

    [ObservableProperty]
    private double _updateProgressPercentage;

    public IReadOnlyList<AccentPreset> AccentPresets => ThemePresets.Accents;

    public IReadOnlyList<EnumOption<IslandThemeMode>> ThemeOptions { get; } =
    [
        new(IslandThemeMode.Dark, "Dark (Graphite)"),
        new(IslandThemeMode.Light, "Light (Alabaster)"),
        new(IslandThemeMode.Glassmorphism, "Glassmorphism (Frosted Dark)"),
        new(IslandThemeMode.Neumorphism, "Neumorphism (Soft Stone)"),
        new(IslandThemeMode.Claymorphism, "Claymorphism (Sculpted Matte)"),
        new(IslandThemeMode.System, "Follow Windows")
    ];

    public IReadOnlyList<EnumOption<IslandStyleMode>> IslandStyleOptions { get; } =
    [
        new(IslandStyleMode.DynamicPill, "Dynamic Pill (Floating)"),
        new(IslandStyleMode.AppleNotch, "Apple Notch (Flush Top)"),
        new(IslandStyleMode.ArchitecturalHud, "Architectural HUD"),
        new(IslandStyleMode.CompactCapsule, "Compact Capsule")
    ];

    public IReadOnlyList<StringOption> FontFamilyOptions { get; } =
    [
        new("Segoe UI Variable", "Segoe UI Variable (Default)"),
        new("Segoe UI", "Segoe UI Classic"),
        new("Cascadia Mono", "Cascadia Mono"),
        new("Consolas", "Consolas")
    ];

    public IReadOnlyList<EnumOption<IslandPositionMode>> PositionOptions { get; } =
    [
        new(IslandPositionMode.TopCenter, "Top Center"),
        new(IslandPositionMode.TopLeft, "Top Left"),
        new(IslandPositionMode.TopRight, "Top Right")
    ];

    public IReadOnlyList<EnumOption<ExpandedLayoutMode>> ExpandedLayoutOptions { get; } =
    [
        new(ExpandedLayoutMode.Standard, "Standard Overview + Chips"),
        new(ExpandedLayoutMode.CompactGrid, "2-Column Dashboard Grid")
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

    public ObservableCollection<StringOption> CommunityThemeOptions { get; } = [];
    public ObservableCollection<MonitorOption> AvailableMonitors { get; } = [];
    public ObservableCollection<StudioModuleItem> Modules { get; } = [];

    public string AppVersionText { get; }
    public string DeploymentKindText { get; }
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
        ICommunityThemeService communityThemeService,
        IStartupService startupService,
        IGlobalHotkeyService hotkeyService,
        IIslandStateCoordinator stateCoordinator,
        IModuleRegistry moduleRegistry,
        IAppWindowCoordinator windowCoordinator,
        IServiceProvider serviceProvider,
        ILogger<SettingsViewModel> logger)
    {
        _settingsService = settingsService;
        _displayService = displayService;
        _themeService = themeService;
        _communityThemeService = communityThemeService;
        _startupService = startupService;
        _hotkeyService = hotkeyService;
        _stateCoordinator = stateCoordinator;
        _moduleRegistry = moduleRegistry;
        _windowCoordinator = windowCoordinator;
        _serviceProvider = serviceProvider;
        _logger = logger;
        _climateStateProvider = serviceProvider.GetService(typeof(IClimateStateProvider)) as IClimateStateProvider;
        _windowInterop = serviceProvider.GetService(typeof(IWindowInteropService)) as IWindowInteropService;
        _updateService = serviceProvider.GetService(typeof(IApplicationUpdateService)) as IApplicationUpdateService;
        _startMenuService = serviceProvider.GetService(typeof(IStartMenuShortcutService)) as IStartMenuShortcutService;

        var version = _updateService?.CurrentVersion ?? Assembly.GetEntryAssembly()?.GetName().Version;
        AppVersionText = version is not null ? $"v{version.Major}.{version.Minor}.{Math.Max(0, version.Build)}" : "v1.0.0";
        DeploymentKindText = _updateService?.DeploymentKindLabel ?? "Standalone";

        _saveDebounceTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(140) };
        _saveDebounceTimer.Tick += OnSaveDebounceTick;

        _displayService.DisplaysChanged += OnDisplaysChanged;
        _moduleRegistry.ModulesChanged += OnModulesChanged;
        _settingsService.SettingsChanged += OnExternalSettingsChanged;
        if (_climateStateProvider is not null)
        {
            _climateStateProvider.ClimateChanged += OnClimateChanged;
        }

        RefreshMonitors();
        RefreshCommunityThemes();
        RefreshModules();
        LoadFromSettings(_settingsService.Current);
        RefreshHotkeyStatus();
        UpdatePreviewAndClimateState();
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
    private void PickCustomAccentColor()
    {
        var picker = new Island.UI.Views.ColorPickerWindow(AccentColorHex)
        {
            Owner = System.Windows.Application.Current?.Windows
                .OfType<Island.UI.Views.SettingsWindow>()
                .FirstOrDefault()
        };

        picker.SourceInitialized += (_, _) =>
        {
            var handle = new WindowInteropHelper(picker).Handle;
            _windowInterop?.ConfigureStandardWindowTheme(handle, IsDarkResolved);
        };

        if (picker.ShowDialog() == true)
        {
            AccentColorHex = picker.SelectedHexColor;
            StatusBannerMessage = $"Applied custom color {picker.SelectedHexColor}";
        }
    }

    [RelayCommand]
    private async Task ImportCommunityThemeAsync()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Import ISLAND Community Theme JSON",
            Filter = "JSON Theme Files (*.json)|*.json",
            CheckFileExists = true
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        try
        {
            var imported = await _communityThemeService.ImportThemeAsync(dialog.FileName);
            RefreshCommunityThemes();
            SelectedCommunityTheme = CommunityThemeOptions.FirstOrDefault(o =>
                string.Equals(o.Value, imported.Name, StringComparison.OrdinalIgnoreCase));
            StatusBannerMessage = $"Imported theme '{imported.Name}'";
        }
        catch (Exception ex)
        {
            SaveErrorMessage = $"Unable to import theme: {ex.Message}";
            HasSaveError = true;
        }
    }

    [RelayCommand]
    private async Task ExportCurrentThemeAsync()
    {
        try
        {
            var currentMode = _themeService.CurrentTheme;
            var isDark = _themeService.IsDarkSurface;
            var name = $"Custom {currentMode} {DateTime.Now:HHmmss}";
            var def = currentMode switch
            {
                IslandThemeMode.Glassmorphism => Island.Themes.MaterialThemePackFactory.CreateGlassmorphismPack(),
                IslandThemeMode.Neumorphism => Island.Themes.MaterialThemePackFactory.CreateNeumorphismPack(),
                IslandThemeMode.Claymorphism => Island.Themes.MaterialThemePackFactory.CreateClaymorphismPack(),
                _ => new ThemeDefinition
                {
                    BaseTheme = currentMode.ToString(),
                    IsDark = isDark,
                    SurfaceColorHex = isDark ? "#111215" : "#F3F5F8",
                    CardColorHex = isDark ? "#1A1C22" : "#FFFFFF",
                    ChipColorHex = isDark ? "#22252D" : "#E8ECF2",
                    BorderColorHex = isDark ? "#2C303A" : "#CFD6E1",
                    TextPrimaryColorHex = isDark ? "#F4F5F7" : "#111827",
                    TextSecondaryColorHex = isDark ? "#9CA3AF" : "#4B5563",
                    TextMutedColorHex = "#6B7280"
                }
            };

            def.Name = name;
            def.Author = "User";
            def.Version = "1.0.0";
            def.Description = null;
            def.AccentColorHex = _themeService.IsValidHexColor(AccentColorHex) ? AccentColorHex : def.AccentColorHex;

            await _communityThemeService.ExportThemeAsync(def);
            RefreshCommunityThemes();
            SelectedCommunityTheme = CommunityThemeOptions.FirstOrDefault(o => o.Value == def.Name);
            StatusBannerMessage = $"Exported theme '{def.Name}'";
        }
        catch (Exception ex)
        {
            SaveErrorMessage = $"Unable to export theme: {ex.Message}";
            HasSaveError = true;
        }
    }

    [RelayCommand]
    private void RefreshCommunityThemesList()
    {
        RefreshCommunityThemes();
        StatusBannerMessage = $"Loaded {Math.Max(0, CommunityThemeOptions.Count - 1)} theme pack(s) from Themes folder";
    }

    [RelayCommand]
    private void OpenThemesFolder()
    {
        RefreshCommunityThemes();
        OpenExternalTarget(_communityThemeService.ThemesDirectory);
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
            UpdateMonitorQuickStatus(monitors);
        }
        finally
        {
            _suppressSave = false;
        }
    }

    private void UpdateMonitorQuickStatus(IReadOnlyList<DisplayMonitorInfo>? cachedMonitors = null)
    {
        var monitors = cachedMonitors ?? _displayService.GetMonitors();
        HasMultipleMonitors = monitors.Count > 1;
        if (!HasMultipleMonitors)
        {
            DisplayButtonLabel = "1 Display";
            return;
        }

        var target = _displayService.GetTargetMonitor(SelectedMonitor?.DeviceName);
        var idx = 1;
        for (var i = 0; i < monitors.Count; i++)
        {
            if (string.Equals(monitors[i].DeviceName, target.DeviceName, StringComparison.OrdinalIgnoreCase))
            {
                idx = i + 1;
                break;
            }
        }

        DisplayButtonLabel = $"Display {idx}";
    }

    [RelayCommand]
    private async Task ApplyHotkeysAsync()
    {
        var chords = new[] { ToggleIslandHotkey, OpenClipboardHotkey, OpenQuickActionsHotkey };
        foreach (var chord in chords)
        {
            if (!string.IsNullOrWhiteSpace(chord) && !HotkeyChordParser.TryParse(chord, out _, out _, out var err))
            {
                HasHotkeyError = true;
                HotkeyStatusText = $"Invalid chord '{chord}': {err}";
                return;
            }
        }

        HasHotkeyError = false;
        await PersistCurrentValuesAsync();
        RefreshHotkeyStatus();
    }

    [RelayCommand]
    private async Task ToggleModuleEnabledAsync(StudioModuleItem? item)
    {
        if (item is null)
        {
            return;
        }

        var nextEnabled = !item.IsEnabled;
        _selfSaveDepth++;
        try
        {
            await _moduleRegistry.SetModuleEnabledAsync(item.Id, nextEnabled, _serviceProvider);

            var updated = _settingsService.Current.Clone();
            if (nextEnabled)
            {
                updated.DisabledModuleIds.RemoveAll(id => string.Equals(id, item.Id, StringComparison.OrdinalIgnoreCase));
            }
            else if (!updated.DisabledModuleIds.Any(id => string.Equals(id, item.Id, StringComparison.OrdinalIgnoreCase)))
            {
                updated.DisabledModuleIds.Add(item.Id);
            }

            await _settingsService.SaveAsync(updated);
        }
        finally
        {
            _selfSaveDepth--;
        }

        RefreshModules();
        StatusBannerMessage = $"{item.DisplayName} {(nextEnabled ? "enabled" : "disabled")}";
    }

    [RelayCommand]
    private async Task MoveModuleUpAsync(StudioModuleItem? item) => await MoveModuleAsync(item, -1);

    [RelayCommand]
    private async Task MoveModuleDownAsync(StudioModuleItem? item) => await MoveModuleAsync(item, +1);

    private async Task MoveModuleAsync(StudioModuleItem? item, int delta)
    {
        if (item is null)
        {
            return;
        }

        var currentOrder = Modules.Select(m => m.Id).ToList();
        var index = currentOrder.FindIndex(id => string.Equals(id, item.Id, StringComparison.OrdinalIgnoreCase));
        var targetIndex = index + delta;
        if (index < 0 || targetIndex < 0 || targetIndex >= currentOrder.Count)
        {
            return;
        }

        (currentOrder[index], currentOrder[targetIndex]) = (currentOrder[targetIndex], currentOrder[index]);

        var updated = _settingsService.Current.Clone();
        updated.ModuleOrder = currentOrder;
        _selfSaveDepth++;
        try
        {
            await _settingsService.SaveAsync(updated);
        }
        finally
        {
            _selfSaveDepth--;
        }

        RefreshModules();
    }

    [RelayCommand]
    private void PreviewIsland()
    {
        _stateCoordinator.ToggleExpanded();
    }

    [RelayCommand]
    private void ToggleQuickTheme()
    {
        var next = _themeService.IsDarkSurface
            ? IslandThemeMode.Light
            : IslandThemeMode.Dark;
        if (!string.IsNullOrWhiteSpace(SelectedCommunityTheme?.Value))
        {
            SelectedCommunityTheme = CommunityThemeOptions.FirstOrDefault();
        }

        SelectedTheme = next;
        IsDarkResolved = next == IslandThemeMode.Dark;
        StatusBannerMessage = next == IslandThemeMode.Dark ? "Switched to Dark Graphite theme" : "Switched to Matte Light theme";
    }

    [RelayCommand]
    private void CycleQuickPosition()
    {
        PositionMode = PositionMode switch
        {
            IslandPositionMode.TopCenter => IslandPositionMode.TopRight,
            IslandPositionMode.TopRight => IslandPositionMode.TopLeft,
            _ => IslandPositionMode.TopCenter
        };
        StatusBannerMessage = $"Aligned to {PositionModeLabel}";
    }

    [RelayCommand]
    private void SwitchQuickDisplay()
    {
        var next = _displayService.GetNextMonitor(SelectedMonitor?.DeviceName);
        if (next is null)
        {
            return;
        }

        var matched = AvailableMonitors.FirstOrDefault(m =>
            string.Equals(m.DeviceName, next.DeviceName, StringComparison.OrdinalIgnoreCase));
        if (matched is not null)
        {
            SelectedMonitor = matched;
            StatusBannerMessage = $"Moved to {next.FriendlyName}";
        }
    }

    [RelayCommand]
    private void ExitApplication()
    {
        System.Windows.Application.Current?.Shutdown();
    }

    [RelayCommand]
    private async Task ResetToDefaultsAsync()
    {
        _selfSaveDepth++;
        try
        {
            _saveDebounceTimer.Stop();
            _startupService.SetEnabled(false);
            _startMenuService?.SetEnabled(true);

            var defaults = await _settingsService.ResetToDefaultsAsync();
            defaults.HasCompletedOnboarding = true;
            await _settingsService.SaveAsync(defaults);

            await _moduleRegistry.InitializeEnabledModulesAsync(_serviceProvider, defaults.EnabledModuleIds, defaults.DisabledModuleIds);
            LoadFromSettings(defaults);
            RefreshModules();
            RefreshHotkeyStatus();
            var resolvedDark = _themeService.IsDarkSurface;
            ThemeResolvedChanged?.Invoke(this, resolvedDark);
            HasSaveError = false;
            StatusBannerMessage = "All settings reset to defaults";
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to reset settings.");
            SaveErrorMessage = $"Failed to reset settings: {ex.Message}";
            HasSaveError = true;
        }
        finally
        {
            _selfSaveDepth--;
        }
    }

    [RelayCommand]
    private async Task RetryModulesAsync()
    {
        await _moduleRegistry.InitializeEnabledModulesAsync(
            _serviceProvider,
            _settingsService.Current.EnabledModuleIds,
            _settingsService.Current.DisabledModuleIds);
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
    private void OpenReleasesPage() =>
        OpenExternalTarget(_latestUpdateResult?.ReleaseHtmlUrl ?? "https://github.com/sad-has/Island/releases");

    private bool CanCheckUpdates() => !IsUpdateBusy && _updateService is not null;

    private bool CanInstallPendingUpdate() => !IsUpdateBusy && IsUpdateAvailable && CanInstallUpdateInPlace && _latestUpdateResult is not null && _updateService is not null;

    [RelayCommand(CanExecute = nameof(CanCheckUpdates))]
    private async Task CheckForUpdatesAsync()
    {
        if (_updateService is null || IsUpdateBusy)
        {
            return;
        }

        _updateCts?.Cancel();
        _updateCts?.Dispose();
        _updateCts = new CancellationTokenSource();

        IsUpdateBusy = true;
        HasUpdateError = false;
        IsUpdateAvailable = false;
        CanInstallUpdateInPlace = false;
        HasUpdateReleaseNotes = false;
        HasUpdateInstallBlockReason = false;
        UpdateReleaseNotes = string.Empty;
        UpdateInstallBlockReason = null;
        UpdateStatusMessage = "Checking GitHub Releases...";

        try
        {
            var result = await _updateService.CheckForUpdatesAsync(_updateCts.Token);
            if (_disposed)
            {
                return;
            }

            _latestUpdateResult = result;
            HasUpdateError = !result.IsSuccess;
            IsUpdateAvailable = result.IsUpdateAvailable;
            CanInstallUpdateInPlace = result.IsUpdateAvailable && result.CanInstallInPlace;
            UpdateStatusMessage = result.StatusMessage;

            if (result.IsUpdateAvailable && !string.IsNullOrWhiteSpace(result.ReleaseNotesSummary))
            {
                UpdateReleaseNotes = result.ReleaseNotesSummary;
                HasUpdateReleaseNotes = true;
            }

            if (result.IsUpdateAvailable && !string.IsNullOrWhiteSpace(result.InstallBlockReason))
            {
                UpdateInstallBlockReason = result.InstallBlockReason;
                HasUpdateInstallBlockReason = true;
            }
        }
        catch (OperationCanceledException)
        {
            UpdateStatusMessage = "Update check canceled.";
        }
        finally
        {
            IsUpdateBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanInstallPendingUpdate))]
    private async Task InstallUpdateAsync()
    {
        if (_updateService is null || _latestUpdateResult is null || IsUpdateBusy)
        {
            return;
        }

        _updateCts?.Cancel();
        _updateCts?.Dispose();
        _updateCts = new CancellationTokenSource();

        IsUpdateBusy = true;
        IsInstallingUpdate = true;
        HasUpdateError = false;
        UpdateProgressPercentage = 2;
        UpdateStatusMessage = "Preparing download...";

        var progress = new Progress<AppUpdateProgress>(p =>
        {
            UpdateProgressPercentage = p.Percentage;
            UpdateStatusMessage = p.StageMessage;
        });

        try
        {
            var outcome = await _updateService.DownloadAndInstallAsync(_latestUpdateResult, progress, _updateCts.Token);
            if (_disposed)
            {
                return;
            }

            UpdateStatusMessage = outcome.Message;
            if (!outcome.IsLaunched)
            {
                HasUpdateError = true;
                if (!string.IsNullOrWhiteSpace(outcome.ErrorMessage))
                {
                    UpdateStatusMessage = $"{outcome.Message} {outcome.ErrorMessage}";
                }
            }
        }
        catch (OperationCanceledException)
        {
            UpdateStatusMessage = "Update download canceled.";
        }
        finally
        {
            IsInstallingUpdate = false;
            IsUpdateBusy = false;
        }
    }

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

    private void RefreshCommunityThemes()
    {
        var previous = _settingsService.Current.CommunityThemeName;
        _communityThemeService.EnsureDefaultCommunityPacks();
        var themes = _communityThemeService.GetAvailableThemes();

        _suppressSave = true;
        try
        {
            CommunityThemeOptions.Clear();
            var builtIn = new StringOption(null, "Built-in Theme (None)");
            CommunityThemeOptions.Add(builtIn);

            foreach (var theme in themes)
            {
                var suffix = string.Equals(theme.ClimateMode, "auto-season", StringComparison.OrdinalIgnoreCase)
                    ? $"{theme.Author} • Adaptive"
                    : !string.IsNullOrWhiteSpace(theme.BaseTheme) && !string.Equals(theme.BaseTheme, theme.Name, StringComparison.OrdinalIgnoreCase)
                        ? $"{theme.Author} • {theme.BaseTheme}"
                        : theme.Author;
                CommunityThemeOptions.Add(new StringOption(theme.Name, $"{theme.Name} ({suffix})"));
            }

            SelectedCommunityTheme = CommunityThemeOptions.FirstOrDefault(o =>
                string.Equals(o.Value, previous, StringComparison.OrdinalIgnoreCase))
                ?? builtIn;
        }
        finally
        {
            _suppressSave = false;
        }
    }

    private void LoadFromSettings(IslandSettings settings)
    {
        _suppressSave = true;
        try
        {
            SelectedTheme = settings.Theme;
            SelectedIslandStyle = settings.IslandStyle;
            SelectedCommunityTheme = CommunityThemeOptions.FirstOrDefault(o =>
                string.Equals(o.Value, settings.CommunityThemeName, StringComparison.OrdinalIgnoreCase))
                ?? CommunityThemeOptions.FirstOrDefault();
            AccentColorHex = settings.AccentColorHex;
            HasAccentError = false;
            AccentErrorMessage = string.Empty;
            BackgroundOpacity = Math.Round(settings.BackgroundOpacity, 2);
            ExpandedCornerRadius = settings.ExpandedCornerRadius;
            BorderThickness = Math.Round(settings.BorderThickness, 1);
            FontScale = Math.Round(settings.FontScale, 2);
            IconSize = settings.IconSize;
            SelectedFontFamily = FontFamilyOptions.FirstOrDefault(o =>
                string.Equals(o.Value, settings.FontFamilyName, StringComparison.OrdinalIgnoreCase))
                ?? FontFamilyOptions[0];

            WidgetDensity = settings.WidgetDensity;
            ExpandedLayout = settings.ExpandedLayout;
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
            StartWithWindows = _startupService.IsEnabled || settings.StartWithWindows;
            ShowInStartMenu = settings.ShowInStartMenu;
            NotificationDurationSeconds = settings.NotificationDurationSeconds;

            ToggleIslandHotkey = settings.ToggleIslandHotkey;
            OpenClipboardHotkey = settings.OpenClipboardHotkey;
            OpenQuickActionsHotkey = settings.OpenQuickActionsHotkey;

            ClipboardCapacity = settings.ClipboardCapacity;
            PersistClipboardHistory = settings.PersistClipboardHistory;
            PauseClipboardMonitoring = settings.PauseClipboardMonitoring;
            WeatherUseFahrenheit = settings.WeatherUseFahrenheit;
            AllowAutomaticLocation = settings.AllowAutomaticLocation;
            SystemMonitorRefreshSeconds = settings.SystemMonitorRefreshSeconds;
            EnableHardwareSensors = settings.EnableHardwareSensors;
            EnableSystemNotificationListener = settings.EnableSystemNotificationListener;
            EnableCollapsedAudioVisualizer = settings.EnableCollapsedAudioVisualizer;
            EnableSpotifyLyrics = settings.EnableSpotifyLyrics;

            IsDarkResolved = _themeService.IsDarkSurface;
            UpdatePreviewAndClimateState();
        }
        finally
        {
            _suppressSave = false;
        }
    }

    partial void OnSelectedThemeChanged(IslandThemeMode value)
    {
        if (!_suppressSave)
        {
            if (!string.IsNullOrWhiteSpace(SelectedCommunityTheme?.Value))
            {
                SelectedCommunityTheme = CommunityThemeOptions.FirstOrDefault();
            }

            if (IsStockThemeAccent(AccentColorHex))
            {
                _suppressSave = true;
                try
                {
                    AccentColorHex = GetDefaultAccentForTheme(value);
                }
                finally
                {
                    _suppressSave = false;
                }
            }
        }

        SchedulePersist();
    }

    private static bool IsStockThemeAccent(string? hex) =>
        string.IsNullOrWhiteSpace(hex) ||
        hex.Trim().ToUpperInvariant() is "#5B8DEF" or "#7DD3FC" or "#2563EB" or "#34D399" or "#F59E0B" or "#EA580C" or "#38BDF8" or "#60A5FA" or "#4B7BEC" or "#5282F2";

    private static string GetDefaultAccentForTheme(IslandThemeMode mode) => mode switch
    {
        IslandThemeMode.Glassmorphism => "#60A5FA",
        IslandThemeMode.Neumorphism => "#4B7BEC",
        IslandThemeMode.Claymorphism => "#5282F2",
        _ => "#5B8DEF"
    };

    partial void OnSelectedIslandStyleChanged(IslandStyleMode value)
    {
        UpdatePreviewAndClimateState();
        SchedulePersist();
    }

    partial void OnSelectedCommunityThemeChanged(StringOption? value)
    {
        if (!_suppressSave && !string.IsNullOrWhiteSpace(value?.Value))
        {
            var climate = _climateStateProvider?.GetCurrentClimate(_settingsService.Current.WeatherLatitude)
                ?? new ThemeClimateContext(DateTimeOffset.Now, Latitude: _settingsService.Current.WeatherLatitude);
            var resolved = _communityThemeService.ResolveTheme(value.Value, climate);
            if (resolved is not null && _themeService.IsValidHexColor(resolved.AccentColorHex))
            {
                _suppressSave = true;
                try
                {
                    AccentColorHex = resolved.AccentColorHex;
                }
                finally
                {
                    _suppressSave = false;
                }
            }
        }

        UpdatePreviewAndClimateState();
        SchedulePersist();
    }
    partial void OnBackgroundOpacityChanged(double value) => SchedulePersist();
    partial void OnExpandedCornerRadiusChanged(double value) => SchedulePersist();

    partial void OnBorderThicknessChanged(double value)
    {
        UpdatePreviewAndClimateState();
        SchedulePersist();
    }
    partial void OnFontScaleChanged(double value) => SchedulePersist();
    partial void OnIconSizeChanged(double value) => SchedulePersist();
    partial void OnSelectedFontFamilyChanged(StringOption? value) => SchedulePersist();
    partial void OnWidgetDensityChanged(WidgetDensity value) => SchedulePersist();
    partial void OnExpandedLayoutChanged(ExpandedLayoutMode value) => SchedulePersist();
    partial void OnCollapsedWidthChanged(double value) => SchedulePersist();
    partial void OnCollapsedHeightChanged(double value) => SchedulePersist();
    partial void OnExpandedWidthChanged(double value) => SchedulePersist();
    partial void OnExpandedHeightChanged(double value) => SchedulePersist();
    partial void OnTopMarginChanged(double value) => SchedulePersist();
    partial void OnPositionModeChanged(IslandPositionMode value)
    {
        PositionModeLabel = value switch
        {
            IslandPositionMode.TopLeft => "Left",
            IslandPositionMode.TopRight => "Right",
            _ => "Center"
        };
        SchedulePersist();
    }

    partial void OnSelectedMonitorChanged(MonitorOption? value)
    {
        UpdateMonitorQuickStatus();
        SchedulePersist();
    }
    partial void OnExpandOnHoverChanged(bool value) => SchedulePersist();
    partial void OnHoverExpandDelayMsChanged(int value) => SchedulePersist();
    partial void OnAutoCollapseDelayMsChanged(int value) => SchedulePersist();
    partial void OnAnimationIntensityChanged(AnimationIntensity value) => SchedulePersist();
    partial void OnShowSecondsInClockChanged(bool value) => SchedulePersist();
    partial void OnNotificationDurationSecondsChanged(int value) => SchedulePersist();
    partial void OnClipboardCapacityChanged(int value) => SchedulePersist();
    partial void OnPersistClipboardHistoryChanged(bool value) => SchedulePersist();
    partial void OnPauseClipboardMonitoringChanged(bool value) => SchedulePersist();
    partial void OnWeatherUseFahrenheitChanged(bool value) => SchedulePersist();
    partial void OnAllowAutomaticLocationChanged(bool value) => SchedulePersist();
    partial void OnSystemMonitorRefreshSecondsChanged(int value) => SchedulePersist();
    partial void OnEnableHardwareSensorsChanged(bool value) => SchedulePersist();
    partial void OnEnableSystemNotificationListenerChanged(bool value) => SchedulePersist();
    partial void OnEnableCollapsedAudioVisualizerChanged(bool value) => SchedulePersist();
    partial void OnEnableSpotifyLyricsChanged(bool value) => SchedulePersist();

    partial void OnStartWithWindowsChanged(bool value)
    {
        if (_suppressSave)
        {
            return;
        }

        var (ok, err) = _startupService.SetEnabled(value);
        if (!ok)
        {
            SaveErrorMessage = $"Unable to update Windows startup setting: {err}";
            HasSaveError = true;
            return;
        }

        SchedulePersist();
    }

    partial void OnShowInStartMenuChanged(bool value)
    {
        if (_suppressSave)
        {
            return;
        }

        if (_startMenuService is not null)
        {
            var (ok, err) = _startMenuService.SetEnabled(value);
            if (!ok)
            {
                SaveErrorMessage = $"Unable to update Start Menu shortcut: {err}";
                HasSaveError = true;
                return;
            }
        }

        StatusBannerMessage = value
            ? "Added ISLAND to Windows Start Menu"
            : "Removed ISLAND from Windows Start Menu";
        SchedulePersist();
    }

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
        updated.IslandStyle = SelectedIslandStyle;
        updated.CommunityThemeName = SelectedCommunityTheme?.Value;
        if (_themeService.IsValidHexColor(AccentColorHex))
        {
            updated.AccentColorHex = AccentColorHex.Trim();
        }
        updated.BackgroundOpacity = BackgroundOpacity;
        updated.ExpandedCornerRadius = ExpandedCornerRadius;
        updated.BorderThickness = BorderThickness;
        updated.FontScale = FontScale;
        updated.IconSize = IconSize;
        updated.FontFamilyName = SelectedFontFamily?.Value ?? "Segoe UI Variable";

        updated.WidgetDensity = WidgetDensity;
        updated.ExpandedLayout = ExpandedLayout;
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
        updated.StartWithWindows = StartWithWindows;
        updated.ShowInStartMenu = ShowInStartMenu;
        updated.NotificationDurationSeconds = NotificationDurationSeconds;

        updated.ToggleIslandHotkey = ToggleIslandHotkey?.Trim() ?? string.Empty;
        updated.OpenClipboardHotkey = OpenClipboardHotkey?.Trim() ?? string.Empty;
        updated.OpenQuickActionsHotkey = OpenQuickActionsHotkey?.Trim() ?? string.Empty;

        updated.ClipboardCapacity = ClipboardCapacity;
        updated.PersistClipboardHistory = PersistClipboardHistory;
        updated.PauseClipboardMonitoring = PauseClipboardMonitoring;
        updated.WeatherUseFahrenheit = WeatherUseFahrenheit;
        updated.AllowAutomaticLocation = AllowAutomaticLocation;
        updated.SystemMonitorRefreshSeconds = SystemMonitorRefreshSeconds;
        updated.EnableHardwareSensors = EnableHardwareSensors;
        updated.EnableSystemNotificationListener = EnableSystemNotificationListener;
        updated.EnableCollapsedAudioVisualizer = EnableCollapsedAudioVisualizer;
        updated.EnableSpotifyLyrics = EnableSpotifyLyrics;
        updated.Normalize();

        _selfSaveDepth++;
        try
        {
            await _settingsService.SaveAsync(updated);
            HasSaveError = false;
            var resolvedDark = _themeService.IsDarkSurface;
            if (IsDarkResolved != resolvedDark)
            {
                IsDarkResolved = resolvedDark;
                ThemeResolvedChanged?.Invoke(this, resolvedDark);
            }

            UpdatePreviewAndClimateState();
            RefreshHotkeyStatus();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to persist settings from Customization Studio.");
            SaveErrorMessage = $"Unable to save settings: {ex.Message}";
            HasSaveError = true;
        }
        finally
        {
            _selfSaveDepth--;
        }
    }

    private void RefreshHotkeyStatus()
    {
        var regs = _hotkeyService.Registrations;
        if (regs.Count == 0)
        {
            HasHotkeyError = false;
            HotkeyStatusText = "Global hotkeys activate when ISLAND shell is running.";
            return;
        }

        var failed = regs.Where(r => !r.IsRegistered && !string.Equals(r.ErrorMessage, "Disabled", StringComparison.Ordinal)).ToArray();
        if (failed.Length > 0)
        {
            HasHotkeyError = true;
            HotkeyStatusText = string.Join(" | ", failed.Select(f => $"{f.ActionId} ({f.Chord}): {f.ErrorMessage}"));
        }
        else
        {
            HasHotkeyError = false;
            var activeCount = regs.Count(r => r.IsRegistered);
            HotkeyStatusText = $"{activeCount} global shortcut(s) active.";
        }
    }

    private void RefreshModules()
    {
        var order = _settingsService.Current.ModuleOrder;
        var entries = _moduleRegistry.Entries
            .OrderBy(e =>
            {
                var idx = order.FindIndex(id => string.Equals(id, e.Descriptor.Id, StringComparison.OrdinalIgnoreCase));
                return idx >= 0 ? idx : int.MaxValue;
            })
            .ThenBy(e => e.Descriptor.DefaultOrder)
            .ToArray();

        Modules.Clear();
        for (var i = 0; i < entries.Length; i++)
        {
            var entry = entries[i];
            var isEnabled = entry.State == ModuleLifecycleState.Active ||
                            (entry.State != ModuleLifecycleState.Stopped &&
                             !_settingsService.Current.DisabledModuleIds.Any(id => string.Equals(id, entry.Descriptor.Id, StringComparison.OrdinalIgnoreCase)));

            Modules.Add(new StudioModuleItem(
                entry.Descriptor.Id,
                entry.Descriptor.DisplayName,
                entry.Descriptor.Description,
                entry.Descriptor.Version,
                entry.State,
                isEnabled,
                CanMoveUp: i > 0,
                CanMoveDown: i < entries.Length - 1,
                entry.LastError?.Message));
        }

        HasRegisteredModules = entries.Length > 0;
        var faulted = entries.FirstOrDefault(e => e.State == ModuleLifecycleState.Faulted);
        HasModuleError = faulted is not null;
        ModuleErrorMessage = faulted is not null
            ? $"{faulted.Descriptor.DisplayName}: {faulted.LastError?.Message ?? "Initialization failed."}"
            : string.Empty;
    }

    private void OnDisplaysChanged(object? sender, EventArgs e) => RunOnDispatcher(RefreshMonitors);

    private void OnModulesChanged(object? sender, EventArgs e)
    {
        if (_selfSaveDepth > 0 || _disposed)
        {
            return;
        }

        RunOnDispatcher(RefreshModules);
    }

    private void OnExternalSettingsChanged(object? sender, IslandSettings updated)
    {
        if (_selfSaveDepth > 0 || _saveDebounceTimer.IsEnabled || _disposed)
        {
            return;
        }

        RunOnDispatcher(() =>
        {
            if (_disposed)
            {
                return;
            }

            LoadFromSettings(updated);
            RefreshModules();
            RefreshHotkeyStatus();
            ThemeResolvedChanged?.Invoke(this, _themeService.IsDarkSurface);
        });
    }

    private static void RunOnDispatcher(Action action)
    {
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
        {
            action();
            return;
        }

        dispatcher.BeginInvoke(action);
    }

    private void UpdatePreviewAndClimateState()
    {
        PreviewIsNotch = SelectedIslandStyle == IslandStyleMode.AppleNotch;
        PreviewCornerRadius = SelectedIslandStyle switch
        {
            IslandStyleMode.AppleNotch => new CornerRadius(0, 0, 15, 15),
            IslandStyleMode.ArchitecturalHud => new CornerRadius(7),
            IslandStyleMode.CompactCapsule => new CornerRadius(14),
            _ => new CornerRadius(17)
        };
        var b = Math.Clamp(BorderThickness, IslandSettings.MinBorderThickness, IslandSettings.MaxBorderThickness);
        PreviewBorderThickness = SelectedIslandStyle switch
        {
            IslandStyleMode.AppleNotch => new Thickness(b, 0, b, b),
            _ => new Thickness(b)
        };
        PreviewHeight = SelectedIslandStyle switch
        {
            IslandStyleMode.CompactCapsule => 28,
            IslandStyleMode.AppleNotch => 34,
            _ => 34
        };

        var climate = _climateStateProvider?.GetCurrentClimate(_settingsService.Current.WeatherLatitude)
            ?? new ThemeClimateContext(DateTimeOffset.Now, Latitude: _settingsService.Current.WeatherLatitude);
        var resolved = _communityThemeService.ResolveTheme(SelectedCommunityTheme?.Value, climate);

        if (resolved is not null && !string.IsNullOrWhiteSpace(resolved.ActiveClimateLabel))
        {
            HasActiveClimateStatus = true;
            ActiveClimateStatusText = $"Active Climate: {resolved.ActiveClimateLabel}";
            PreviewIsWinterSnow = string.Equals(resolved.ActiveSeasonKey, "winter", StringComparison.OrdinalIgnoreCase);
            PreviewIsFloatingWinterSnow = PreviewIsWinterSnow && !PreviewIsNotch;
            PreviewSeasonalLabel = resolved.ActiveSeasonKey switch
            {
                "winter" => "Snowy",
                "rainy" => "Rain",
                "spring" => "Spring",
                "summer" => "Summer",
                "autumn" => "Autumn",
                _ => "Live"
            };
        }
        else
        {
            HasActiveClimateStatus = false;
            ActiveClimateStatusText = string.Empty;
            PreviewIsWinterSnow = false;
            PreviewIsFloatingWinterSnow = false;
            PreviewSeasonalLabel = "Live";
        }
    }

    private void OnClimateChanged(object? sender, EventArgs e)
    {
        RunOnDispatcher(UpdatePreviewAndClimateState);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _updateCts?.Cancel();
        _updateCts?.Dispose();
        _saveDebounceTimer.Stop();
        _saveDebounceTimer.Tick -= OnSaveDebounceTick;
        _displayService.DisplaysChanged -= OnDisplaysChanged;
        _moduleRegistry.ModulesChanged -= OnModulesChanged;
        _settingsService.SettingsChanged -= OnExternalSettingsChanged;
        if (_climateStateProvider is not null)
        {
            _climateStateProvider.ClimateChanged -= OnClimateChanged;
        }
    }
}
