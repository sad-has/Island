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
    private readonly IAppWindowCoordinator _windowCoordinator;
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger<IslandShellViewModel> _logger;
    private readonly DispatcherTimer _clockTimer;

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
    private double _collapsedWidth = 216;

    [ObservableProperty]
    private double _collapsedHeight = 36;

    [ObservableProperty]
    private double _expandedWidth = 448;

    [ObservableProperty]
    private double _expandedHeight = 268;

    [ObservableProperty]
    private double _expandedCornerRadius = 24;

    public ObservableCollection<ModuleCardItem> Modules { get; } = [];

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
        _windowCoordinator = windowCoordinator;
        _serviceProvider = serviceProvider;
        _logger = logger;

        _clockTimer = new DispatcherTimer(DispatcherPriority.Background);
        _clockTimer.Tick += OnClockTimerTick;

        _stateCoordinator.StateChanged += OnStateCoordinatorChanged;
        _stateCoordinator.PinChanged += OnPinCoordinatorChanged;
        _activityCoordinator.ActivitiesChanged += OnActivitiesChanged;
        _moduleRegistry.ModulesChanged += OnModulesChanged;
        _displayService.DisplaysChanged += OnDisplaysChanged;
        _settingsService.SettingsChanged += OnSettingsChanged;

        ApplySettingsToProperties(_settingsService.Current);
        RefreshMonitorInfo();
        RefreshModuleStatus();
        RefreshActivity();
        UpdateClockAndScheduleNextTick();
    }

    public DisplayMonitorInfo ResolveTargetMonitor() =>
        _displayService.GetTargetMonitor(_settingsService.Current.TargetMonitorDeviceName);

    public void ExpandFromHover() => _stateCoordinator.Expand(causedByHover: true);

    public void ExpandFromClick() => _stateCoordinator.Expand(causedByHover: false);

    public void CollapseFromTimeout() => _stateCoordinator.Collapse(force: false);

    [RelayCommand]
    private void SelectTab(string? tabId)
    {
        var normalized = string.IsNullOrWhiteSpace(tabId) ? "overview" : tabId;
        SelectedTabId = normalized;
        IsOverviewTabSelected = string.Equals(normalized, "overview", StringComparison.OrdinalIgnoreCase);
        IsModulesTabSelected = string.Equals(normalized, "modules", StringComparison.OrdinalIgnoreCase);
    }

    partial void OnIsOverviewTabSelectedChanged(bool value)
    {
        if (value && SelectedTabId != "overview")
        {
            SelectTab("overview");
        }
    }

    partial void OnIsModulesTabSelectedChanged(bool value)
    {
        if (value && SelectedTabId != "modules")
        {
            SelectTab("modules");
        }
    }

    public void CycleNavigationTab(int direction)
    {
        var next = IsOverviewTabSelected ? "modules" : "overview";
        SelectTab(next);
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
        RefreshModuleStatus();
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

        _themeService.ApplyTheme(settings.Theme, settings.AccentColorHex, settings.BackgroundOpacity, settings.FontScale);
        IsDarkTheme = _themeService.CurrentTheme == IslandThemeMode.Dark;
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

    private void RefreshModuleStatus()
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

        if (entries.Count == 0)
        {
            ModuleStatusText = "No feature modules enabled yet";
            return;
        }

        var activeCount = entries.Count(e => e.State == ModuleLifecycleState.Active);
        ModuleStatusText = $"{activeCount} of {entries.Count} modules active";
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
        RunOnDispatcher(RefreshModuleStatus);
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
            RefreshMonitorInfo();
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

        _stateCoordinator.StateChanged -= OnStateCoordinatorChanged;
        _stateCoordinator.PinChanged -= OnPinCoordinatorChanged;
        _activityCoordinator.ActivitiesChanged -= OnActivitiesChanged;
        _moduleRegistry.ModulesChanged -= OnModulesChanged;
        _displayService.DisplaysChanged -= OnDisplaysChanged;
        _settingsService.SettingsChanged -= OnSettingsChanged;
    }
}
