using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Island.Core.Enums;
using Island.Core.Interfaces;
using Island.Core.Models;
using Island.Core.Modules;
using Microsoft.Extensions.Logging;

namespace Island.UI.ViewModels;

/// <summary>
/// Presentation summary for a registered module displayed inside the Modules navigation tab.
/// </summary>
public sealed record ModuleCardItem(
    string Id,
    string DisplayName,
    string Description,
    string Version,
    ModuleLifecycleState State,
    string? ErrorMessage);

/// <summary>
/// Live overview summary chip contributed by an active module.
/// </summary>
public sealed record OverviewBadgeItem(string TabId, string Label, string Value);

/// <summary>
/// Interactive navigation pill entry inside the expanded Island header strip.
/// </summary>
public sealed partial class NavigationTabItem : ObservableObject
{
    private readonly Action<string> _onSelected;

    public string Id { get; }
    public string Label { get; }

    [ObservableProperty]
    private bool _isSelected;

    public NavigationTabItem(string id, string label, bool isSelected, Action<string> onSelected)
    {
        Id = id;
        Label = label;
        _isSelected = isSelected;
        _onSelected = onSelected;
    }

    partial void OnIsSelectedChanged(bool value)
    {
        if (value)
        {
            _onSelected(Id);
        }
    }
}

/// <summary>
/// Primary ViewModel for the floating Dynamic Island shell across Collapsed, CompactActivity, and Expanded states.
/// </summary>
public sealed partial class IslandShellViewModel : ObservableObject, IDisposable
{
    private readonly ISettingsService _settingsService;
    private readonly IDisplayService _displayService;
    private readonly IThemeService _themeService;
    private readonly IIslandStateCoordinator _stateCoordinator;
    private readonly IActivityCoordinator _activityCoordinator;
    private readonly IModuleRegistry _moduleRegistry;
    private readonly IReadOnlyList<IModulePanelContributor> _panelContributors;
    private readonly ICommunityThemeService _communityThemeService;
    private readonly IGlobalHotkeyService _hotkeyService;
    private readonly IAppWindowCoordinator _windowCoordinator;
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger<IslandShellViewModel> _logger;
    private readonly IClimateStateProvider? _climateStateProvider;
    private readonly DispatcherTimer _clockTimer;
    private readonly DispatcherTimer _overviewRefreshTimer;
    private readonly Dictionary<string, (IModulePanelContributor Contributor, object ViewModel)> _modulePanels = new(StringComparer.OrdinalIgnoreCase);

    private IModulePanelContributor? _visibleContributor;
    private bool _hotkeysInitialized;
    private bool _disposed;

    [ObservableProperty]
    private string _currentTimeText = string.Empty;

    [ObservableProperty]
    private string _currentDateText = string.Empty;

    [ObservableProperty]
    private string _currentCompactDateText = string.Empty;

    [ObservableProperty]
    private IslandVisualState _visualState = IslandVisualState.Collapsed;

    [ObservableProperty]
    private bool _isExpanded;

    [ObservableProperty]
    private bool _isActivityState;

    [ObservableProperty]
    private bool _isPinned;

    [ObservableProperty]
    private bool _isHoverExpandEnabled = true;

    [ObservableProperty]
    private bool _isDarkTheme = true;

    [ObservableProperty]
    private IslandPositionMode _positionMode = IslandPositionMode.TopCenter;

    [ObservableProperty]
    private string _positionModeLabel = "Center";

    [ObservableProperty]
    private HorizontalAlignment _islandHorizontalAlignment = HorizontalAlignment.Center;

    [ObservableProperty]
    private WidgetDensity _widgetDensity = WidgetDensity.Comfortable;

    [ObservableProperty]
    private string _activeMonitorSummary = string.Empty;

    [ObservableProperty]
    private string _displayButtonLabel = "Primary";

    [ObservableProperty]
    private bool _hasMultipleMonitors;

    [ObservableProperty]
    private string _moduleStatusText = "No feature modules enabled yet";

    [ObservableProperty]
    private bool _hasRegisteredModules;

    [ObservableProperty]
    private bool _hasModuleError;

    [ObservableProperty]
    private string _moduleErrorMessage = string.Empty;

    [ObservableProperty]
    private string? _lastOperationalError;

    [ObservableProperty]
    private bool _hasOperationalError;

    [ObservableProperty]
    private bool _hasActivity;

    [ObservableProperty]
    private string _activityTitle = string.Empty;

    [ObservableProperty]
    private string _activitySubtitle = string.Empty;

    [ObservableProperty]
    private string _selectedTabId = "overview";

    [ObservableProperty]
    private bool _isOverviewTabSelected = true;

    [ObservableProperty]
    private bool _isModulesTabSelected;

    [ObservableProperty]
    private bool _isModulePanelSelected;

    [ObservableProperty]
    private object? _activeModuleViewModel;

    [ObservableProperty]
    private bool _hasOverviewBadges;

    [ObservableProperty]
    private double _collapsedWidth = 216;

    [ObservableProperty]
    private double _collapsedHeight = 36;

    [ObservableProperty]
    private double _expandedWidth = 520;

    [ObservableProperty]
    private double _expandedHeight = 336;

    [ObservableProperty]
    private double _expandedCornerRadius = 24;

    [ObservableProperty]
    private bool _isCompactGridLayout;

    [ObservableProperty]
    private IslandStyleMode _islandStyle = IslandStyleMode.DynamicPill;

    [ObservableProperty]
    private bool _isAppleNotchStyle;

    [ObservableProperty]
    private Thickness _hostSurfaceMargin = new(24, 8, 24, 28);

    [ObservableProperty]
    private Thickness _surfaceBorderThickness = new(1);

    [ObservableProperty]
    private bool _hasVisibleBorder = true;

    [ObservableProperty]
    private bool _hasSeasonalFlavor;

    [ObservableProperty]
    private bool _isWinterSnowFlavor;

    [ObservableProperty]
    private bool _isFloatingWinterSnow;

    [ObservableProperty]
    private bool _isNotchWinterSnow;

    [ObservableProperty]
    private string _seasonalSeasonKey = string.Empty;

    [ObservableProperty]
    private string _seasonalBadgeText = string.Empty;

    [ObservableProperty]
    private string _seasonalIconGeometry = string.Empty;

    public ObservableCollection<ModuleCardItem> Modules { get; } = [];
    public ObservableCollection<NavigationTabItem> NavigationTabs { get; } = [];
    public ObservableCollection<OverviewBadgeItem> OverviewBadges { get; } = [];

    public double CollapsedCornerRadius => CollapsedHeight / 2.0;

    public IslandSettings Settings => _settingsService.Current;

    public event EventHandler? PlacementInvalidated;
    public event EventHandler? ExitRequested;

    public IslandShellViewModel(
        ISettingsService settingsService,
        IDisplayService displayService,
        IThemeService themeService,
        IIslandStateCoordinator stateCoordinator,
        IActivityCoordinator activityCoordinator,
        IModuleRegistry moduleRegistry,
        IEnumerable<IModulePanelContributor> panelContributors,
        ICommunityThemeService communityThemeService,
        IGlobalHotkeyService hotkeyService,
        IAppWindowCoordinator windowCoordinator,
        IServiceProvider serviceProvider,
        ILogger<IslandShellViewModel> logger)
    {
        _settingsService = settingsService;
        _displayService = displayService;
        _themeService = themeService;
        _stateCoordinator = stateCoordinator;
        _activityCoordinator = activityCoordinator;
        _moduleRegistry = moduleRegistry;
        _panelContributors = panelContributors.OrderBy(c => c.NavigationTab.Order).ToArray();
        _communityThemeService = communityThemeService;
        _hotkeyService = hotkeyService;
        _windowCoordinator = windowCoordinator;
        _serviceProvider = serviceProvider;
        _logger = logger;
        _climateStateProvider = serviceProvider.GetService(typeof(IClimateStateProvider)) as IClimateStateProvider;

        _clockTimer = new DispatcherTimer(DispatcherPriority.Background);
        _clockTimer.Tick += OnClockTimerTick;

        _overviewRefreshTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromSeconds(2)
        };
        _overviewRefreshTimer.Tick += (_, _) => RefreshOverviewBadges();

        _stateCoordinator.StateChanged += OnStateCoordinatorChanged;
        _stateCoordinator.PinChanged += OnPinCoordinatorChanged;
        _activityCoordinator.ActivitiesChanged += OnActivitiesChanged;
        _moduleRegistry.ModulesChanged += OnModulesChanged;
        _displayService.DisplaysChanged += OnDisplaysChanged;
        _settingsService.SettingsChanged += OnSettingsChanged;
        _hotkeyService.HotkeyTriggered += OnHotkeyTriggered;
        if (_climateStateProvider is not null)
        {
            _climateStateProvider.ClimateChanged += OnClimateChanged;
        }

        ApplySettingsToProperties(_settingsService.Current);
        RefreshMonitorInfo();
        RefreshModuleStatusAndTabs();
        RefreshActivity();
        UpdateClockAndScheduleNextTick();
    }

    public void InitializeHotkeys(nint hwnd)
    {
        _hotkeyService.Initialize(hwnd);
        _hotkeysInitialized = true;
        ApplyConfiguredHotkeys(_settingsService.Current);
    }

    private void ApplyConfiguredHotkeys(IslandSettings settings)
    {
        if (!_hotkeysInitialized)
        {
            return;
        }

        _hotkeyService.ApplyHotkeys(new Dictionary<string, string>
        {
            ["toggle"] = settings.ToggleIslandHotkey,
            ["clipboard"] = settings.OpenClipboardHotkey,
            ["quick-actions"] = settings.OpenQuickActionsHotkey
        });
    }

    private void OnHotkeyTriggered(object? sender, string actionId)
    {
        RunOnDispatcher(() =>
        {
            switch (actionId)
            {
                case "toggle":
                    _stateCoordinator.ToggleExpanded();
                    break;
                case "clipboard":
                    _stateCoordinator.Expand(causedByHover: false);
                    SelectTab("clipboard");
                    break;
                case "quick-actions":
                    _stateCoordinator.Expand(causedByHover: false);
                    SelectTab("quick-actions");
                    break;
            }
        });
    }

    public DisplayMonitorInfo ResolveTargetMonitor() =>
        _displayService.GetTargetMonitor(_settingsService.Current.TargetMonitorDeviceName);

    public void ExpandFromHover() => _stateCoordinator.Expand(causedByHover: true);

    public void ExpandFromClick() => _stateCoordinator.Expand(causedByHover: false);

    public void CollapseFromTimeout() => _stateCoordinator.Collapse(force: false);

    [RelayCommand]
    private void SelectTab(string? tabId)
    {
        var normalized = string.IsNullOrWhiteSpace(tabId) ? "overview" : tabId.Trim();
        if (!NavigationTabs.Any(t => string.Equals(t.Id, normalized, StringComparison.OrdinalIgnoreCase)))
        {
            normalized = "overview";
        }

        SelectedTabId = normalized;

        foreach (var tab in NavigationTabs)
        {
            var match = string.Equals(tab.Id, normalized, StringComparison.OrdinalIgnoreCase);
            if (tab.IsSelected != match)
            {
                tab.IsSelected = match;
            }
        }

        IsOverviewTabSelected = string.Equals(normalized, "overview", StringComparison.OrdinalIgnoreCase);
        IsModulesTabSelected = string.Equals(normalized, "modules", StringComparison.OrdinalIgnoreCase);

        if (_modulePanels.TryGetValue(normalized, out var entry))
        {
            ActiveModuleViewModel = entry.ViewModel;
            IsModulePanelSelected = true;
            UpdateVisibleModuleNotification(entry.Contributor);
        }
        else
        {
            ActiveModuleViewModel = null;
            IsModulePanelSelected = false;
            UpdateVisibleModuleNotification(null);
        }

        if (IsOverviewTabSelected && IsExpanded)
        {
            RefreshOverviewBadges();
        }

        UpdateOverviewTimerState();
    }

    public void CycleNavigationTab(int direction)
    {
        if (NavigationTabs.Count <= 1)
        {
            return;
        }

        var currentIndex = -1;
        for (var i = 0; i < NavigationTabs.Count; i++)
        {
            if (string.Equals(NavigationTabs[i].Id, SelectedTabId, StringComparison.OrdinalIgnoreCase))
            {
                currentIndex = i;
                break;
            }
        }

        var nextIndex = ((currentIndex + direction) % NavigationTabs.Count + NavigationTabs.Count) % NavigationTabs.Count;
        SelectTab(NavigationTabs[nextIndex].Id);
    }

    public void SelectTabAtIndex(int index)
    {
        if (index >= 0 && index < NavigationTabs.Count)
        {
            SelectTab(NavigationTabs[index].Id);
        }
    }

    [RelayCommand]
    private void ToggleExpand() => _stateCoordinator.ToggleExpanded();

    [RelayCommand]
    private void Expand() => _stateCoordinator.Expand(causedByHover: false);

    [RelayCommand]
    private void Collapse() => _stateCoordinator.Collapse(force: true);

    [RelayCommand]
    private void TogglePin() => _stateCoordinator.IsPinned = !_stateCoordinator.IsPinned;

    [RelayCommand]
    private void OpenSettings(string? section = null)
    {
        _stateCoordinator.Collapse(force: true);
        _windowCoordinator.ShowSettings(section);
    }

    [RelayCommand]
    private void OpenOnboarding()
    {
        _stateCoordinator.Collapse(force: true);
        _windowCoordinator.ShowOnboarding();
    }

    [RelayCommand]
    private async Task RetryModulesAsync()
    {
        await _moduleRegistry.InitializeEnabledModulesAsync(_serviceProvider, _settingsService.Current.EnabledModuleIds);
        RefreshModuleStatusAndTabs();
    }

    [RelayCommand]
    private void DismissOperationalError()
    {
        LastOperationalError = null;
        HasOperationalError = false;
    }

    [RelayCommand]
    private async Task ToggleHoverExpandAsync()
    {
        var updated = _settingsService.Current.Clone();
        updated.ExpandOnHover = !updated.ExpandOnHover;
        await SaveSettingsSafelyAsync(updated);
    }

    [RelayCommand]
    private async Task ToggleThemeAsync()
    {
        var updated = _settingsService.Current.Clone();
        updated.Theme = _themeService.CurrentTheme == IslandThemeMode.Dark ? IslandThemeMode.Light : IslandThemeMode.Dark;
        await SaveSettingsSafelyAsync(updated);
    }

    [RelayCommand]
    private async Task CyclePositionAsync()
    {
        var updated = _settingsService.Current.Clone();
        updated.PositionMode = updated.PositionMode switch
        {
            IslandPositionMode.TopCenter => IslandPositionMode.TopLeft,
            IslandPositionMode.TopLeft => IslandPositionMode.TopRight,
            _ => IslandPositionMode.TopCenter
        };
        await SaveSettingsSafelyAsync(updated);
    }

    [RelayCommand]
    private async Task SwitchDisplayAsync()
    {
        var current = ResolveTargetMonitor();
        var next = _displayService.GetNextMonitor(current.DeviceName);
        if (next is null)
        {
            return;
        }

        var updated = _settingsService.Current.Clone();
        updated.TargetMonitorDeviceName = next.DeviceName;
        await SaveSettingsSafelyAsync(updated);
    }

    [RelayCommand]
    private async Task RecenterOnPrimaryAsync()
    {
        var updated = _settingsService.Current.Clone();
        updated.TargetMonitorDeviceName = null;
        updated.PositionMode = IslandPositionMode.TopCenter;
        await SaveSettingsSafelyAsync(updated);
    }

    [RelayCommand]
    private void RequestExit()
    {
        ExitRequested?.Invoke(this, EventArgs.Empty);
    }

    private async Task SaveSettingsSafelyAsync(IslandSettings updated)
    {
        try
        {
            await _settingsService.SaveAsync(updated);
            DismissOperationalError();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to persist updated settings.");
            LastOperationalError = $"Could not save settings: {ex.Message}";
            HasOperationalError = true;
        }
    }

    private void ApplySettingsToProperties(IslandSettings settings)
    {
        CollapsedWidth = settings.CollapsedWidth;
        CollapsedHeight = settings.CollapsedHeight;
        ExpandedWidth = settings.ExpandedWidth;
        ExpandedHeight = settings.ExpandedHeight;
        ExpandedCornerRadius = settings.ExpandedCornerRadius;
        WidgetDensity = settings.WidgetDensity;
        OnPropertyChanged(nameof(CollapsedCornerRadius));

        IsHoverExpandEnabled = settings.ExpandOnHover;
        PositionMode = settings.PositionMode;
        PositionModeLabel = settings.PositionMode switch
        {
            IslandPositionMode.TopLeft => "Left",
            IslandPositionMode.TopRight => "Right",
            _ => "Center"
        };
        IslandHorizontalAlignment = settings.PositionMode switch
        {
            IslandPositionMode.TopLeft => HorizontalAlignment.Left,
            IslandPositionMode.TopRight => HorizontalAlignment.Right,
            _ => HorizontalAlignment.Center
        };

        IslandStyle = settings.IslandStyle;
        IsAppleNotchStyle = settings.IslandStyle == IslandStyleMode.AppleNotch;
        HostSurfaceMargin = IsAppleNotchStyle
            ? new Thickness(24, 0, 24, 28)
            : new Thickness(24, 8, 24, 28);
        var b = Math.Clamp(settings.BorderThickness, IslandSettings.MinBorderThickness, IslandSettings.MaxBorderThickness);
        HasVisibleBorder = b > 0.05;
        SurfaceBorderThickness = settings.IslandStyle switch
        {
            IslandStyleMode.AppleNotch => new Thickness(b, 0, b, b),
            _ => new Thickness(b)
        };

        var climateContext = _climateStateProvider?.GetCurrentClimate(settings.WeatherLatitude)
            ?? new ThemeClimateContext(DateTimeOffset.Now, Latitude: settings.WeatherLatitude);
        var community = _communityThemeService.ResolveTheme(settings.CommunityThemeName, climateContext);
        _themeService.ApplyTheme(
            settings.Theme,
            settings.AccentColorHex,
            settings.BackgroundOpacity,
            settings.FontScale,
            settings.IconSize,
            settings.FontFamilyName,
            community);
        IsDarkTheme = _themeService.CurrentTheme == IslandThemeMode.Dark;
        IsCompactGridLayout = settings.ExpandedLayout == ExpandedLayoutMode.CompactGrid;

        ApplySeasonalFlavorState(community?.ActiveSeasonKey, community?.ActiveClimateLabel);
    }

    private void ApplySeasonalFlavorState(string? seasonKey, string? climateLabel)
    {
        if (string.IsNullOrWhiteSpace(seasonKey))
        {
            HasSeasonalFlavor = false;
            IsWinterSnowFlavor = false;
            IsFloatingWinterSnow = false;
            IsNotchWinterSnow = false;
            SeasonalSeasonKey = string.Empty;
            SeasonalBadgeText = string.Empty;
            SeasonalIconGeometry = string.Empty;
            return;
        }

        HasSeasonalFlavor = true;
        var key = seasonKey.Trim().ToLowerInvariant();
        SeasonalSeasonKey = key;
        IsWinterSnowFlavor = key == "winter";
        IsFloatingWinterSnow = IsWinterSnowFlavor && !IsAppleNotchStyle;
        IsNotchWinterSnow = IsWinterSnowFlavor && IsAppleNotchStyle;
        SeasonalBadgeText = key switch
        {
            "winter" => "Snowy",
            "rainy" => "Rain",
            "spring" => "Spring",
            "summer" => "Summer",
            "autumn" => "Autumn",
            _ => climateLabel ?? string.Empty
        };
        SeasonalIconGeometry = key switch
        {
            // 6-branch snow crystal
            "winter" => "M 6,0.5 V 11.5 M 1.2,3.2 L 10.8,8.8 M 10.8,3.2 L 1.2,8.8",
            // Raindrops
            "rainy" => "M 6,1 C 6,1 9.5,5.2 9.5,7.6 A 3.5,3.5 0 1 1 2.5,7.6 C 2.5,5.2 6,1 6,1 Z",
            // Spring sprout leaf
            "spring" => "M 6,11 V 4 M 6,6 C 2,6 1.5,2 6,2 C 10.5,2 10,6 6,6 Z",
            // Summer sun disc + rays
            "summer" => "M 6,3 A 3,3 0 1 0 6,9 A 3,3 0 1 0 6,3 Z M 6,0.5 V 1.5 M 6,10.5 V 11.5 M 0.5,6 H 1.5 M 10.5,6 H 11.5",
            // Autumn maple/leaf diamond
            _ => "M 6,1 L 10,5 L 8,10 L 6,8.5 L 4,10 L 2,5 Z"
        };
    }

    private void OnClimateChanged(object? sender, EventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_settingsService.Current.CommunityThemeName))
        {
            return;
        }

        RunOnDispatcher(() => ApplySettingsToProperties(_settingsService.Current));
    }

    private void RefreshMonitorInfo()
    {
        var monitors = _displayService.GetMonitors();
        var target = ResolveTargetMonitor();

        HasMultipleMonitors = monitors.Count > 1;
        ActiveMonitorSummary = target.Summary;
        DisplayButtonLabel = HasMultipleMonitors ? $"Display {GetDisplayIndex(monitors, target)}" : "1 Display";
    }

    private static int GetDisplayIndex(IReadOnlyList<DisplayMonitorInfo> monitors, DisplayMonitorInfo target)
    {
        for (var i = 0; i < monitors.Count; i++)
        {
            if (string.Equals(monitors[i].DeviceName, target.DeviceName, StringComparison.OrdinalIgnoreCase))
            {
                return i + 1;
            }
        }

        return 1;
    }

    private void RefreshModuleStatusAndTabs()
    {
        var entries = _moduleRegistry.Entries;
        if (entries.Any(e => e.State == ModuleLifecycleState.Initializing))
        {
            return;
        }

        Modules.Clear();
        var activeIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var entry in entries)
        {
            Modules.Add(new ModuleCardItem(
                entry.Descriptor.Id,
                entry.Descriptor.DisplayName,
                entry.Descriptor.Description,
                entry.Descriptor.Version,
                entry.State,
                entry.LastError?.Message));

            if (entry.State == ModuleLifecycleState.Active)
            {
                activeIds.Add(entry.Descriptor.Id);
            }
        }

        HasRegisteredModules = entries.Count > 0;
        var faulted = entries.FirstOrDefault(e => e.State == ModuleLifecycleState.Faulted);
        HasModuleError = faulted is not null;
        ModuleErrorMessage = faulted is not null
            ? $"{faulted.Descriptor.DisplayName}: {faulted.LastError?.Message ?? "Initialization failed."}"
            : string.Empty;

        if (entries.Count == 0)
        {
            ModuleStatusText = "No feature modules enabled yet";
        }
        else
        {
            var activeCount = entries.Count(e => e.State == ModuleLifecycleState.Active);
            ModuleStatusText = $"{activeCount} of {entries.Count} modules active";
        }

        RebuildNavigationTabs(activeIds);
        if (IsExpanded)
        {
            RefreshOverviewBadges();
        }
    }

    private void RebuildNavigationTabs(HashSet<string> activeModuleIds)
    {
        NavigationTabs.Clear();
        NavigationTabs.Add(new NavigationTabItem("overview", "Overview", SelectedTabId == "overview", id => SelectTab(id)));

        var order = _settingsService.Current.ModuleOrder;
        var orderedContributors = _panelContributors
            .OrderBy(c =>
            {
                var idx = order.FindIndex(id => string.Equals(id, c.NavigationTab.Id, StringComparison.OrdinalIgnoreCase));
                return idx >= 0 ? idx : int.MaxValue;
            })
            .ThenBy(c => c.NavigationTab.Order);

        foreach (var contributor in orderedContributors)
        {
            var tab = contributor.NavigationTab;
            if (!activeModuleIds.Contains(tab.Id))
            {
                continue;
            }

            if (!_modulePanels.ContainsKey(tab.Id))
            {
                try
                {
                    var vm = contributor.CreatePanelViewModel(_serviceProvider);
                    _modulePanels[tab.Id] = (contributor, vm);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Failed to create panel ViewModel for module {ModuleId}.", tab.Id);
                    continue;
                }
            }

            NavigationTabs.Add(new NavigationTabItem(
                tab.Id,
                tab.Label,
                string.Equals(SelectedTabId, tab.Id, StringComparison.OrdinalIgnoreCase),
                id => SelectTab(id)));
        }

        NavigationTabs.Add(new NavigationTabItem("modules", "Modules", SelectedTabId == "modules", id => SelectTab(id)));
        SelectTab(SelectedTabId);
    }

    private void RefreshOverviewBadges()
    {
        OverviewBadges.Clear();
        foreach (var tab in NavigationTabs)
        {
            if (!_modulePanels.TryGetValue(tab.Id, out var pair))
            {
                continue;
            }

            var badgeText = pair.Contributor.GetOverviewBadge();
            if (!string.IsNullOrWhiteSpace(badgeText))
            {
                OverviewBadges.Add(new OverviewBadgeItem(tab.Id, tab.Label, badgeText));
            }
        }

        HasOverviewBadges = OverviewBadges.Count > 0;
    }

    private void UpdateVisibleModuleNotification(IModulePanelContributor? nextVisible)
    {
        if (ReferenceEquals(_visibleContributor, nextVisible))
        {
            return;
        }

        _visibleContributor?.OnPanelVisibilityChanged(false);
        _visibleContributor = nextVisible;
        _visibleContributor?.OnPanelVisibilityChanged(IsExpanded);
    }

    private void UpdateOverviewTimerState()
    {
        if (IsExpanded && IsOverviewTabSelected && _modulePanels.Count > 0 && !_disposed)
        {
            if (!_overviewRefreshTimer.IsEnabled)
            {
                _overviewRefreshTimer.Start();
            }
        }
        else if (_overviewRefreshTimer.IsEnabled)
        {
            _overviewRefreshTimer.Stop();
        }
    }

    private void RefreshActivity()
    {
        var primary = _activityCoordinator.PrimaryActivity;
        HasActivity = primary is not null;
        ActivityTitle = primary?.Title ?? string.Empty;
        ActivitySubtitle = primary?.Subtitle ?? string.Empty;
        _stateCoordinator.NotifyActivityPresenceChanged(HasActivity);
    }

    private void OnClockTimerTick(object? sender, EventArgs e)
    {
        UpdateClockAndScheduleNextTick();
    }

    private void UpdateClockAndScheduleNextTick()
    {
        var now = DateTime.Now;
        var showSeconds = _settingsService.Current.ShowSecondsInClock;
        var culture = CultureInfo.CurrentCulture;

        CurrentTimeText = showSeconds
            ? now.ToString("T", culture)
            : now.ToString("t", culture);
        CurrentDateText = now.ToString("dddd, MMM d", culture);
        CurrentCompactDateText = now.ToString("ddd d", culture);

        var delay = showSeconds
            ? TimeSpan.FromMilliseconds(Math.Max(150, 1000 - now.Millisecond + 15))
            : TimeSpan.FromMilliseconds(Math.Max(500, ((60 - now.Second) * 1000) - now.Millisecond + 50));

        _clockTimer.Interval = delay;
        if (!_clockTimer.IsEnabled && !_disposed)
        {
            _clockTimer.Start();
        }
    }

    private void OnStateCoordinatorChanged(object? sender, IslandVisualState state)
    {
        RunOnDispatcher(() =>
        {
            VisualState = state;
            IsExpanded = state == IslandVisualState.Expanded;
            IsActivityState = state == IslandVisualState.CompactActivity;

            if (IsExpanded)
            {
                RefreshOverviewBadges();
                _visibleContributor?.OnPanelVisibilityChanged(true);
            }
            else
            {
                _visibleContributor?.OnPanelVisibilityChanged(false);
            }

            UpdateOverviewTimerState();
        });
    }

    private void OnPinCoordinatorChanged(object? sender, bool pinned)
    {
        RunOnDispatcher(() => IsPinned = pinned);
    }

    private void OnActivitiesChanged(object? sender, EventArgs e)
    {
        RunOnDispatcher(RefreshActivity);
    }

    private void OnModulesChanged(object? sender, EventArgs e)
    {
        RunOnDispatcher(RefreshModuleStatusAndTabs);
    }

    private void OnDisplaysChanged(object? sender, EventArgs e)
    {
        RunOnDispatcher(() =>
        {
            RefreshMonitorInfo();
            PlacementInvalidated?.Invoke(this, EventArgs.Empty);
        });
    }

    private void OnSettingsChanged(object? sender, IslandSettings updated)
    {
        RunOnDispatcher(() =>
        {
            ApplySettingsToProperties(updated);
            ApplyConfiguredHotkeys(updated);
            RefreshMonitorInfo();
            RefreshModuleStatusAndTabs();
            UpdateClockAndScheduleNextTick();
            PlacementInvalidated?.Invoke(this, EventArgs.Empty);
        });
    }

    private static void RunOnDispatcher(Action action)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
        {
            action();
            return;
        }

        dispatcher.BeginInvoke(action);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _clockTimer.Stop();
        _clockTimer.Tick -= OnClockTimerTick;
        _overviewRefreshTimer.Stop();

        _stateCoordinator.StateChanged -= OnStateCoordinatorChanged;
        _stateCoordinator.PinChanged -= OnPinCoordinatorChanged;
        _activityCoordinator.ActivitiesChanged -= OnActivitiesChanged;
        _moduleRegistry.ModulesChanged -= OnModulesChanged;
        _displayService.DisplaysChanged -= OnDisplaysChanged;
        _settingsService.SettingsChanged -= OnSettingsChanged;
        _hotkeyService.HotkeyTriggered -= OnHotkeyTriggered;
        if (_climateStateProvider is not null)
        {
            _climateStateProvider.ClimateChanged -= OnClimateChanged;
        }
    }
}
