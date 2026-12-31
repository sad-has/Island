using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Island.Core.Enums;
using Island.Core.Interfaces;
using Island.Core.Services;
using Island.UI.Animations;
using Island.UI.Effects;
using Island.UI.ViewModels;

namespace Island.UI.Views;

/// <summary>
/// Transparent, non-activating, top-centered floating Dynamic Island host window.
/// </summary>
public partial class IslandWindow : Window
{
    private readonly IslandShellViewModel _viewModel;
    private readonly IWindowInteropService _windowInterop;
    private readonly ITrayIconService _trayIconService;
    private readonly DispatcherTimer _hoverExpandTimer;
    private readonly DispatcherTimer _autoCollapseTimer;

    private nint _hwnd;
    private bool _isPointerOverIsland;
    private bool _isTextInputFocused;
    private bool _pressedInsideCollapsed;
    private IslandVisualState _renderedState = IslandVisualState.Collapsed;
    private ContextMenu? _trayContextMenu;
    private MenuItem? _trayToggleExpandItem;
    private MenuItem? _trayPinItem;
    private MenuItem? _trayHoverItem;
    private MenuItem? _traySwitchDisplayItem;
    private bool _allowClose;
    private Storyboard? _particleStoryboard;
    private string _cachedOverlaySeason = string.Empty;
    private int _cachedOverlayWidth;
    private int _cachedOverlayHeight;

    public IslandWindow(
        IslandShellViewModel viewModel,
        IWindowInteropService windowInterop,
        ITrayIconService trayIconService)
    {
        _viewModel = viewModel;
        _windowInterop = windowInterop;
        _trayIconService = trayIconService;

        DataContext = _viewModel;
        InitializeComponent();

        _hoverExpandTimer = new DispatcherTimer(DispatcherPriority.Input);
        _hoverExpandTimer.Tick += OnHoverExpandTimerTick;

        _autoCollapseTimer = new DispatcherTimer(DispatcherPriority.Background);
        _autoCollapseTimer.Tick += OnAutoCollapseTimerTick;

        SourceInitialized += OnSourceInitialized;
        Loaded += OnLoaded;
        Closing += OnWindowClosing;
        Deactivated += OnWindowDeactivated;

        IslandSurface.AddHandler(PreviewMouseLeftButtonDownEvent, new MouseButtonEventHandler(OnSurfacePreviewMouseDown), handledEventsToo: true);
        IslandSurface.AddHandler(Keyboard.LostKeyboardFocusEvent, new KeyboardFocusChangedEventHandler(OnSurfaceLostKeyboardFocus), handledEventsToo: true);
        IslandSurface.AddHandler(Mouse.LostMouseCaptureEvent, new MouseEventHandler(OnSurfaceLostMouseCapture), handledEventsToo: true);

        _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        _viewModel.PlacementInvalidated += OnPlacementInvalidated;
        _viewModel.ExitRequested += OnExitRequested;
    }

    /// <summary>
    /// Allows application shutdown to close the window cleanly.
    /// </summary>
    public void CloseForShutdown()
    {
        _allowClose = true;
        Close();
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        _hwnd = new WindowInteropHelper(this).Handle;
        _windowInterop.ConfigureAsIslandWindow(_hwnd);
        ApplyMonitorPlacement();

        _trayIconService.Initialize(_hwnd);
        _trayIconService.UpdateTooltip("ISLAND — Dynamic Control Center");
        _trayIconService.LeftClicked += OnTrayLeftClicked;
        _trayIconService.RightClicked += OnTrayRightClicked;

        _viewModel.InitializeHotkeys(_hwnd);
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        ApplyStateImmediately(_viewModel.VisualState);
        ApplyMonitorPlacement();
        UpdateSeasonalSurfaceClip();
        EnsureSeasonalOverlayTexture();
    }

    private void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        if (!_allowClose)
        {
            // Keep island alive in tray if Alt+F4 is sent inadvertently.
            e.Cancel = true;
            _viewModel.CollapseCommand.Execute(null);
            return;
        }

        SourceInitialized -= OnSourceInitialized;
        Deactivated -= OnWindowDeactivated;
        StopSeasonalParticles();
        _hoverExpandTimer.Stop();
        _autoCollapseTimer.Stop();
        _hoverExpandTimer.Tick -= OnHoverExpandTimerTick;
        _autoCollapseTimer.Tick -= OnAutoCollapseTimerTick;

        _trayIconService.LeftClicked -= OnTrayLeftClicked;
        _trayIconService.RightClicked -= OnTrayRightClicked;

        _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        _viewModel.PlacementInvalidated -= OnPlacementInvalidated;
        _viewModel.ExitRequested -= OnExitRequested;
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(IslandShellViewModel.VisualState))
        {
            if (_viewModel.VisualState != IslandVisualState.Expanded)
            {
                ReleaseTextInputFocus();
            }

            AnimateToState(_viewModel.VisualState);
            UpdateSeasonalParticles();
            EnsureSeasonalOverlayTexture();
        }
        else if (e.PropertyName is nameof(IslandShellViewModel.SeasonalSeasonKey) or nameof(IslandShellViewModel.HasSeasonalFlavor) or nameof(IslandShellViewModel.IsWinterSnowFlavor))
        {
            UpdateSeasonalParticles();
            EnsureSeasonalOverlayTexture();
        }
        else if (e.PropertyName is nameof(IslandShellViewModel.IsAudioBarsVisible) or nameof(IslandShellViewModel.IsSpotifyLyricsVisible))
        {
            if (_viewModel.VisualState == IslandVisualState.Collapsed)
            {
                AnimateToState(IslandVisualState.Collapsed);
            }
        }
        else if (e.PropertyName == nameof(IslandShellViewModel.CollapsedSpotifyHeadline))
        {
            if (_viewModel.VisualState == IslandVisualState.Collapsed &&
                _viewModel.IsSpotifyLyricsVisible &&
                !string.IsNullOrWhiteSpace(_viewModel.CollapsedSpotifyHeadline))
            {
                AnimateCollapsedLyricTransition();
            }
        }
        else if (e.PropertyName == nameof(IslandShellViewModel.IsPinned))
        {
            if (_viewModel.IsPinned)
            {
                _autoCollapseTimer.Stop();
            }
            else if (_viewModel.IsExpanded && !_isPointerOverIsland)
            {
                ScheduleAutoCollapse();
            }
        }
    }

    private void OnPlacementInvalidated(object? sender, EventArgs e)
    {
        ApplyMonitorPlacement();
        ApplyStateImmediately(_renderedState);
        UpdateSeasonalSurfaceClip();
    }

    private void IslandSurface_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdateSeasonalSurfaceClip();
    }

    private void UpdateSeasonalSurfaceClip()
    {
        var w = IslandSurface.ActualWidth;
        var h = IslandSurface.ActualHeight;
        if (w <= 0 || h <= 0)
        {
            return;
        }

        var cr = IslandSurface.CornerRadius;
        var radius = Math.Max(cr.BottomLeft, cr.TopLeft);
        if (cr.TopLeft <= 0.1 && radius > 0)
        {
            SeasonalEffectsHost.Clip = new CombinedGeometry(
                GeometryCombineMode.Intersect,
                new RectangleGeometry(new Rect(0, 0, w, h)),
                new RectangleGeometry(new Rect(0, -radius, w, h + radius), radius, radius));
        }
        else
        {
            SeasonalEffectsHost.Clip = new RectangleGeometry(new Rect(0, 0, w, h), radius, radius);
        }
    }

    private void UpdateSeasonalParticles()
    {
        if (_viewModel.VisualState != IslandVisualState.Expanded ||
            !_viewModel.HasSeasonalFlavor ||
            _viewModel.Settings.AnimationIntensity == AnimationIntensity.None ||
            _windowInterop.IsSystemReducedMotionEnabled())
        {
            StopSeasonalParticles();
            return;
        }

        StartSeasonalParticles(_viewModel.SeasonalSeasonKey);
    }

    private void EnsureSeasonalOverlayTexture()
    {
        if (!_viewModel.HasSeasonalFlavor || _viewModel.VisualState != IslandVisualState.Expanded)
        {
            return;
        }

        var season = string.IsNullOrWhiteSpace(_viewModel.SeasonalSeasonKey) ? "winter" : _viewModel.SeasonalSeasonKey;
        var targetW = (int)Math.Clamp(Math.Round(_viewModel.ExpandedWidth), 200, 900);
        var targetH = (int)Math.Clamp(Math.Round(_viewModel.ExpandedHeight), 140, 700);
        if (SeasonalOverlayImage.Source is not null &&
            string.Equals(_cachedOverlaySeason, season, StringComparison.OrdinalIgnoreCase) &&
            _cachedOverlayWidth == targetW &&
            _cachedOverlayHeight == targetH)
        {
            return;
        }

        _cachedOverlaySeason = season;
        _cachedOverlayWidth = targetW;
        _cachedOverlayHeight = targetH;
        SeasonalOverlayImage.Source = SeasonalOverlayRenderer.CreateSeasonalOverlay(season, targetW, targetH);
    }

    private void StartSeasonalParticles(string seasonKey)
    {
        StopSeasonalParticles();

        var width = Math.Max(280, _viewModel.ExpandedWidth);
        var height = Math.Max(200, _viewModel.ExpandedHeight);
        var reduced = _viewModel.Settings.AnimationIntensity == AnimationIntensity.Reduced;
        var count = reduced ? 12 : (seasonKey == "winter" ? 26 : 20);

        var sb = new Storyboard { RepeatBehavior = RepeatBehavior.Forever };
        Timeline.SetDesiredFrameRate(sb, 30);

        for (var i = 0; i < count; i++)
        {
            var seedX = Random.Shared.NextDouble() * width;
            var delaySec = Random.Shared.NextDouble() * 4.5;

            UIElement particle;
            double verticalStart;
            double verticalEnd;
            double durationSec;
            double driftAmp;
            var pulseOpacity = false;

            if (seasonKey == "rainy")
            {
                var streakBrush = new SolidColorBrush(Color.FromArgb((byte)(95 + Random.Shared.Next(75)), 125, 211, 252));
                streakBrush.Freeze();
                particle = new System.Windows.Shapes.Rectangle
                {
                    Width = 1.4,
                    Height = 9 + Random.Shared.NextDouble() * 6,
                    RadiusX = 0.7,
                    RadiusY = 0.7,
                    Fill = streakBrush
                };
                verticalStart = -16;
                verticalEnd = height + 16;
                durationSec = 1.0 + Random.Shared.NextDouble() * 0.85;
                driftAmp = 8;
            }
            else if (seasonKey == "summer")
            {
                // Rising warm golden sun-motes & shimmer bokeh floating gently upward
                var isGlowOrb = i % 4 == 0;
                var size = isGlowOrb ? (4.0 + Random.Shared.NextDouble() * 3.5) : (2.0 + Random.Shared.NextDouble() * 2.5);
                var alpha = (byte)(isGlowOrb ? (55 + Random.Shared.Next(55)) : (95 + Random.Shared.Next(95)));
                var fill = new SolidColorBrush(Color.FromArgb(alpha, 253, (byte)(195 + Random.Shared.Next(45)), 82));
                fill.Freeze();
                particle = new System.Windows.Shapes.Ellipse
                {
                    Width = size,
                    Height = size,
                    Fill = fill
                };
                verticalStart = height + 14;
                verticalEnd = -14;
                durationSec = 5.5 + Random.Shared.NextDouble() * 5.0;
                driftAmp = 12 + Random.Shared.NextDouble() * 14;
                pulseOpacity = true;
            }
            else if (seasonKey is "spring" or "autumn")
            {
                var leafW = 4.2 + Random.Shared.NextDouble() * 3.2;
                var leafH = 2.2 + Random.Shared.NextDouble() * 1.6;
                var color = seasonKey == "spring"
                    ? ((i % 3 == 0)
                        ? Color.FromArgb((byte)(90 + Random.Shared.Next(75)), 249, 168, 212)
                        : Color.FromArgb((byte)(80 + Random.Shared.Next(80)), 110, 231, 183))
                    : ((i % 2 == 0)
                        ? Color.FromArgb((byte)(100 + Random.Shared.Next(85)), 234, 88, 12)
                        : Color.FromArgb((byte)(90 + Random.Shared.Next(80)), 245, 158, 11));
                var fill = new SolidColorBrush(color);
                fill.Freeze();
                particle = new System.Windows.Shapes.Ellipse
                {
                    Width = leafW,
                    Height = leafH,
                    Fill = fill
                };
                verticalStart = -14;
                verticalEnd = height + 14;
                durationSec = 5.0 + Random.Shared.NextDouble() * 4.5;
                driftAmp = 16 + Random.Shared.NextDouble() * 18;
            }
            else
            {
                var size = 2.0 + Random.Shared.NextDouble() * 2.8;
                var fill = new SolidColorBrush(Color.FromArgb((byte)(110 + Random.Shared.Next(125)), 235, 245, 255));
                fill.Freeze();
                particle = new System.Windows.Shapes.Ellipse
                {
                    Width = size,
                    Height = size,
                    Fill = fill
                };
                verticalStart = -14;
                verticalEnd = height + 14;
                durationSec = 4.5 + Random.Shared.NextDouble() * 4.5;
                driftAmp = 10 + Random.Shared.NextDouble() * 14;
            }

            var tt = new TranslateTransform(seedX, verticalStart);
            particle.RenderTransform = tt;
            ParticleEffectCanvas.Children.Add(particle);

            var vertAnim = new DoubleAnimation(verticalStart, verticalEnd, TimeSpan.FromSeconds(durationSec))
            {
                BeginTime = TimeSpan.FromSeconds(delaySec),
                RepeatBehavior = RepeatBehavior.Forever
            };
            Storyboard.SetTarget(vertAnim, particle);
            Storyboard.SetTargetProperty(vertAnim, new PropertyPath("(UIElement.RenderTransform).(TranslateTransform.Y)"));
            sb.Children.Add(vertAnim);

            var swayDuration = durationSec * 0.5;
            var swayAnim = new DoubleAnimation(seedX - driftAmp, seedX + driftAmp, TimeSpan.FromSeconds(swayDuration))
            {
                BeginTime = TimeSpan.FromSeconds(delaySec),
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
            };
            Storyboard.SetTarget(swayAnim, particle);
            Storyboard.SetTargetProperty(swayAnim, new PropertyPath("(UIElement.RenderTransform).(TranslateTransform.X)"));
            sb.Children.Add(swayAnim);

            if (pulseOpacity)
            {
                var shimmer = new DoubleAnimation(0.25, 0.95, TimeSpan.FromSeconds(1.6 + Random.Shared.NextDouble() * 1.4))
                {
                    BeginTime = TimeSpan.FromSeconds(delaySec),
                    AutoReverse = true,
                    RepeatBehavior = RepeatBehavior.Forever,
                    EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
                };
                Storyboard.SetTarget(shimmer, particle);
                Storyboard.SetTargetProperty(shimmer, new PropertyPath(OpacityProperty));
                sb.Children.Add(shimmer);
            }
        }

        _particleStoryboard = sb;
        sb.Begin(this, true);
    }

    private void StopSeasonalParticles()
    {
        if (_particleStoryboard is not null)
        {
            _particleStoryboard.Stop(this);
            _particleStoryboard.Remove(this);
            _particleStoryboard = null;
        }

        ParticleEffectCanvas.Children.Clear();
    }

    private void OnExitRequested(object? sender, EventArgs e)
    {
        _allowClose = true;
        Application.Current?.Shutdown();
    }

    private void ApplyMonitorPlacement()
    {
        var monitor = _viewModel.ResolveTargetMonitor();
        var placement = IslandPlacementCalculator.Calculate(monitor, _viewModel.Settings);

        Width = placement.DipWidth;
        Height = placement.DipHeight;

        if (_hwnd != nint.Zero)
        {
            _windowInterop.PositionWindow(_hwnd, placement);
        }
    }

    private void IslandSurface_MouseEnter(object sender, MouseEventArgs e)
    {
        _isPointerOverIsland = true;
        _autoCollapseTimer.Stop();

        if (_viewModel.VisualState == IslandVisualState.Expanded)
        {
            return;
        }

        AnimateHoverScale(1.022);
        IslandSurface.SetResourceReference(Border.BorderBrushProperty, "IslandBorderHoverBrush");

        if (_viewModel.IsHoverExpandEnabled)
        {
            var delayMs = Math.Max(0, _viewModel.Settings.HoverExpandDelayMs);
            if (delayMs == 0)
            {
                _viewModel.ExpandFromHover();
            }
            else
            {
                _hoverExpandTimer.Interval = TimeSpan.FromMilliseconds(delayMs);
                _hoverExpandTimer.Start();
            }
        }
    }

    private void OnSurfacePreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (_hwnd == nint.Zero || e.OriginalSource is not DependencyObject dep)
        {
            return;
        }

        if (FindAncestor<TextBoxBase>(dep) is TextBoxBase)
        {
            _isTextInputFocused = true;
            _autoCollapseTimer.Stop();
            _windowInterop.SetAllowActivation(_hwnd, true);
            _windowInterop.BringToForegroundForMenu(_hwnd);
            Activate();
        }
        else if (_isTextInputFocused)
        {
            ReleaseTextInputFocus();
        }
    }

    private void OnSurfaceLostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (!_isTextInputFocused)
        {
            return;
        }

        if (e.NewFocus is DependencyObject next && FindAncestor<TextBoxBase>(next) is not null)
        {
            return;
        }

        ReleaseTextInputFocus();
    }

    private void OnWindowDeactivated(object? sender, EventArgs e)
    {
        if (_isTextInputFocused)
        {
            ReleaseTextInputFocus();
            if (_viewModel.VisualState == IslandVisualState.Expanded && !_viewModel.IsPinned && !_isPointerOverIsland)
            {
                ScheduleAutoCollapse();
            }
        }
    }

    private void ReleaseTextInputFocus()
    {
        _isTextInputFocused = false;
        Keyboard.ClearFocus();
        if (_hwnd != nint.Zero)
        {
            _windowInterop.SetAllowActivation(_hwnd, false);
        }
    }

    private static T? FindAncestor<T>(DependencyObject current) where T : DependencyObject
    {
        var cursor = current;
        while (cursor is not null)
        {
            if (cursor is T match)
            {
                return match;
            }

            cursor = VisualTreeHelper.GetParent(cursor) ?? LogicalTreeHelper.GetParent(cursor);
        }

        return null;
    }

    private void IslandSurface_MouseLeave(object sender, MouseEventArgs e)
    {
        _isPointerOverIsland = false;
        _pressedInsideCollapsed = false;
        _hoverExpandTimer.Stop();

        AnimateHoverScale(1.0);
        IslandSurface.SetResourceReference(Border.BorderBrushProperty, "IslandBorderBrush");

        if (_viewModel.VisualState == IslandVisualState.Expanded &&
            !_viewModel.IsPinned &&
            !_isTextInputFocused &&
            !IsMouseCapturedWithinWindow())
        {
            ScheduleAutoCollapse();
        }
    }

    private void OnSurfaceLostMouseCapture(object sender, MouseEventArgs e)
    {
        _isPointerOverIsland = IslandSurface.IsMouseOver;
        if (!_isPointerOverIsland &&
            _viewModel.VisualState == IslandVisualState.Expanded &&
            !_viewModel.IsPinned &&
            !_isTextInputFocused &&
            !IsMouseCapturedWithinWindow())
        {
            ScheduleAutoCollapse();
        }
    }

    private bool IsMouseCapturedWithinWindow() =>
        Mouse.Captured is DependencyObject captured && FindAncestor<IslandWindow>(captured) is not null;

    private void IslandSurface_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_viewModel.VisualState != IslandVisualState.Expanded)
        {
            _pressedInsideCollapsed = true;
            e.Handled = true;
        }
    }

    private void IslandSurface_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_pressedInsideCollapsed && _viewModel.VisualState != IslandVisualState.Expanded)
        {
            _pressedInsideCollapsed = false;
            _hoverExpandTimer.Stop();
            _viewModel.ExpandFromClick();
            e.Handled = true;
        }
    }

    private void IslandWindow_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && _viewModel.VisualState == IslandVisualState.Expanded)
        {
            ReleaseTextInputFocus();
            _viewModel.CollapseCommand.Execute(null);
            e.Handled = true;
            return;
        }

        if (_viewModel.VisualState != IslandVisualState.Expanded)
        {
            return;
        }

        if (e.Key == Key.Tab && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            var direction = (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift ? -1 : 1;
            _viewModel.CycleNavigationTab(direction);
            e.Handled = true;
            return;
        }

        if ((Keyboard.Modifiers & ModifierKeys.Alt) == ModifierKeys.Alt)
        {
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key == Key.Left)
            {
                _viewModel.CycleNavigationTab(-1);
                e.Handled = true;
            }
            else if (key == Key.Right)
            {
                _viewModel.CycleNavigationTab(1);
                e.Handled = true;
            }
            else if (key is >= Key.D1 and <= Key.D9)
            {
                _viewModel.SelectTabAtIndex(key - Key.D1);
                e.Handled = true;
            }
        }
    }

    protected override void OnPreviewGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        if (!_isTextInputFocused &&
            e.NewFocus is DependencyObject dep &&
            FindAncestor<TextBoxBase>(dep) is null)
        {
            e.Handled = true;
            return;
        }

        base.OnPreviewGotKeyboardFocus(e);
    }

    private void OnHoverExpandTimerTick(object? sender, EventArgs e)
    {
        _hoverExpandTimer.Stop();
        if (_isPointerOverIsland && _viewModel.VisualState != IslandVisualState.Expanded)
        {
            _viewModel.ExpandFromHover();
        }
    }

    private void OnAutoCollapseTimerTick(object? sender, EventArgs e)
    {
        _autoCollapseTimer.Stop();
        if (!_isPointerOverIsland &&
            !_viewModel.IsPinned &&
            !_isTextInputFocused &&
            !IsMouseCapturedWithinWindow() &&
            _viewModel.VisualState == IslandVisualState.Expanded)
        {
            _viewModel.CollapseFromTimeout();
        }
    }

    private void ScheduleAutoCollapse()
    {
        var delayMs = Math.Max(300, _viewModel.Settings.AutoCollapseDelayMs);
        _autoCollapseTimer.Interval = TimeSpan.FromMilliseconds(delayMs);
        _autoCollapseTimer.Start();
    }

    private void AnimateHoverScale(double targetScale)
    {
        var durationMs = ResolveAnimationDuration(140, 60);
        if (durationMs == 0)
        {
            IslandHoverScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            IslandHoverScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            IslandHoverScale.ScaleX = targetScale;
            IslandHoverScale.ScaleY = targetScale;
            return;
        }

        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var animX = new DoubleAnimation(targetScale, TimeSpan.FromMilliseconds(durationMs)) { EasingFunction = ease };
        var animY = new DoubleAnimation(targetScale, TimeSpan.FromMilliseconds(durationMs)) { EasingFunction = ease };
        IslandHoverScale.BeginAnimation(ScaleTransform.ScaleXProperty, animX, HandoffBehavior.SnapshotAndReplace);
        IslandHoverScale.BeginAnimation(ScaleTransform.ScaleYProperty, animY, HandoffBehavior.SnapshotAndReplace);
    }

    private void ApplyStateImmediately(IslandVisualState state)
    {
        _renderedState = state;
        var (width, height, radius) = GetGeometryForState(state);

        IslandSurface.BeginAnimation(WidthProperty, null);
        IslandSurface.BeginAnimation(HeightProperty, null);
        IslandSurface.BeginAnimation(Border.CornerRadiusProperty, null);

        IslandSurface.Width = width;
        IslandSurface.Height = height;
        IslandSurface.CornerRadius = radius;

        SetActiveLayerImmediate(state);
    }

    private void AnimateToState(IslandVisualState targetState)
    {
        var previousState = _renderedState;
        _renderedState = targetState;
        var isExpanding = targetState == IslandVisualState.Expanded;

        if (isExpanding)
        {
            AnimateHoverScale(1.0);
        }

        var durationMs = ResolveAnimationDuration(isExpanding ? 280 : 220, 110);
        if (durationMs == 0)
        {
            ApplyStateImmediately(targetState);
            return;
        }

        var (targetWidth, targetHeight, targetRadius) = GetGeometryForState(targetState);
        var duration = TimeSpan.FromMilliseconds(durationMs);

        IEasingFunction ease = isExpanding
            ? new QuinticEase { EasingMode = EasingMode.EaseOut }
            : new CubicEase { EasingMode = EasingMode.EaseInOut };

        var widthAnim = new DoubleAnimation(targetWidth, duration) { EasingFunction = ease };
        var heightAnim = new DoubleAnimation(targetHeight, duration) { EasingFunction = ease };
        var radiusAnim = new CornerRadiusAnimation
        {
            To = targetRadius,
            Duration = duration,
            EasingFunction = ease
        };

        IslandSurface.BeginAnimation(WidthProperty, widthAnim, HandoffBehavior.SnapshotAndReplace);
        IslandSurface.BeginAnimation(HeightProperty, heightAnim, HandoffBehavior.SnapshotAndReplace);
        IslandSurface.BeginAnimation(Border.CornerRadiusProperty, radiusAnim, HandoffBehavior.SnapshotAndReplace);

        if (previousState != targetState)
        {
            CrossFadeContentLayers(targetState, durationMs);
        }
    }

    private void AnimateCollapsedLyricTransition()
    {
        var durationMs = ResolveAnimationDuration(160, 80);
        if (durationMs == 0)
        {
            CollapsedLyricTextBlock.BeginAnimation(OpacityProperty, null);
            CollapsedLyricSlideTransform.BeginAnimation(TranslateTransform.YProperty, null);
            CollapsedLyricTextBlock.Opacity = 1.0;
            CollapsedLyricSlideTransform.Y = 0.0;
            return;
        }

        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var dur = TimeSpan.FromMilliseconds(durationMs);
        CollapsedLyricTextBlock.Opacity = 0.35;
        CollapsedLyricSlideTransform.Y = 3.0;
        CollapsedLyricTextBlock.BeginAnimation(OpacityProperty, new DoubleAnimation(0.35, 1.0, dur) { EasingFunction = ease }, HandoffBehavior.SnapshotAndReplace);
        CollapsedLyricSlideTransform.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(3.0, 0.0, dur) { EasingFunction = ease }, HandoffBehavior.SnapshotAndReplace);
    }

    private void CrossFadeContentLayers(IslandVisualState targetState, int totalMs)
    {
        var activeLayer = GetLayerForState(targetState);
        var otherLayers = new[] { CollapsedLayer, ActivityLayer, ExpandedLayer }
            .Where(layer => !ReferenceEquals(layer, activeLayer));

        var fadeOutMs = Math.Max(70, totalMs / 2);
        var fadeInMs = Math.Max(90, (int)(totalMs * 0.65));
        var fadeInDelayMs = targetState == IslandVisualState.Expanded ? Math.Min(65, totalMs / 4) : 35;

        foreach (var layer in otherLayers)
        {
            if (layer.Visibility == Visibility.Visible)
            {
                var hideAnim = new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(fadeOutMs))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                };
                hideAnim.Completed += (_, _) =>
                {
                    if (_renderedState != GetStateForLayer(layer))
                    {
                        layer.Visibility = Visibility.Collapsed;
                    }
                };
                layer.BeginAnimation(OpacityProperty, hideAnim, HandoffBehavior.SnapshotAndReplace);
            }
        }

        activeLayer.Visibility = Visibility.Visible;
        var showAnim = new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(fadeInMs))
        {
            BeginTime = TimeSpan.FromMilliseconds(fadeInDelayMs),
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        activeLayer.BeginAnimation(OpacityProperty, showAnim, HandoffBehavior.SnapshotAndReplace);

        if (targetState == IslandVisualState.Expanded)
        {
            ExpandedSlideTransform.Y = -6;
            var slideAnim = new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(fadeInMs))
            {
                BeginTime = TimeSpan.FromMilliseconds(fadeInDelayMs),
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            ExpandedSlideTransform.BeginAnimation(TranslateTransform.YProperty, slideAnim, HandoffBehavior.SnapshotAndReplace);
        }
    }

    private void SetActiveLayerImmediate(IslandVisualState state)
    {
        var active = GetLayerForState(state);
        foreach (var layer in new[] { CollapsedLayer, ActivityLayer, ExpandedLayer })
        {
            layer.BeginAnimation(OpacityProperty, null);
            var isMatch = ReferenceEquals(layer, active);
            layer.Opacity = isMatch ? 1.0 : 0.0;
            layer.Visibility = isMatch ? Visibility.Visible : Visibility.Collapsed;
        }

        ExpandedSlideTransform.BeginAnimation(TranslateTransform.YProperty, null);
        ExpandedSlideTransform.Y = 0;
    }

    private UIElement GetLayerForState(IslandVisualState state) => state switch
    {
        IslandVisualState.Expanded => ExpandedLayer,
        IslandVisualState.CompactActivity => ActivityLayer,
        _ => CollapsedLayer
    };

    private IslandVisualState GetStateForLayer(UIElement layer)
    {
        if (ReferenceEquals(layer, ExpandedLayer)) return IslandVisualState.Expanded;
        if (ReferenceEquals(layer, ActivityLayer)) return IslandVisualState.CompactActivity;
        return IslandVisualState.Collapsed;
    }

    private (double Width, double Height, CornerRadius Radius) GetGeometryForState(IslandVisualState state)
    {
        var style = _viewModel.IslandStyle;
        var extraNotchWidth = style == IslandStyleMode.AppleNotch ? 28.0 : 0.0;
        var seasonalWidth = _viewModel.HasSeasonalFlavor ? 6.0 : 0.0;
        var audioBarsExtra = _viewModel.IsAudioBarsVisible && !_viewModel.IsSpotifyLyricsVisible ? 26.0 : 0.0;

        double collapsedWidth = _viewModel.IsSpotifyLyricsVisible
            ? Math.Clamp(Math.Max(_viewModel.CollapsedWidth + 230.0, 446.0), 340.0, Math.Max(340.0, _viewModel.ExpandedWidth))
            : _viewModel.CollapsedWidth + seasonalWidth + audioBarsExtra;

        return (style, state) switch
        {
            (IslandStyleMode.AppleNotch, IslandVisualState.Expanded) =>
                (_viewModel.ExpandedWidth, _viewModel.ExpandedHeight, new CornerRadius(0, 0, Math.Clamp(_viewModel.ExpandedCornerRadius, 14, 28), Math.Clamp(_viewModel.ExpandedCornerRadius, 14, 28))),
            (IslandStyleMode.AppleNotch, IslandVisualState.CompactActivity) =>
                (Math.Max(_viewModel.CollapsedWidth + 84, 304), _viewModel.CollapsedHeight, new CornerRadius(0, 0, 16, 16)),
            (IslandStyleMode.AppleNotch, _) =>
                (Math.Min(Math.Max(340.0, _viewModel.ExpandedWidth), collapsedWidth + (_viewModel.IsSpotifyLyricsVisible ? 0.0 : extraNotchWidth)), Math.Max(30, _viewModel.CollapsedHeight - 2), new CornerRadius(0, 0, 15, 15)),

            (IslandStyleMode.ArchitecturalHud, IslandVisualState.Expanded) =>
                (_viewModel.ExpandedWidth, _viewModel.ExpandedHeight, new CornerRadius(Math.Min(12, _viewModel.ExpandedCornerRadius))),
            (IslandStyleMode.ArchitecturalHud, IslandVisualState.CompactActivity) =>
                (Math.Max(_viewModel.CollapsedWidth + 86, 304), _viewModel.CollapsedHeight, new CornerRadius(8)),
            (IslandStyleMode.ArchitecturalHud, _) =>
                (Math.Min(Math.Max(340.0, _viewModel.ExpandedWidth), collapsedWidth + (_viewModel.IsSpotifyLyricsVisible ? 0.0 : 8.0)), Math.Max(30, _viewModel.CollapsedHeight - 2), new CornerRadius(7)),

            (IslandStyleMode.CompactCapsule, IslandVisualState.Expanded) =>
                (_viewModel.ExpandedWidth, _viewModel.ExpandedHeight, new CornerRadius(_viewModel.ExpandedCornerRadius)),
            (IslandStyleMode.CompactCapsule, IslandVisualState.CompactActivity) =>
                (Math.Max(_viewModel.CollapsedWidth + 64, 276), Math.Max(30, _viewModel.CollapsedHeight - 4), new CornerRadius(Math.Max(30, _viewModel.CollapsedHeight - 4) / 2.0)),
            (IslandStyleMode.CompactCapsule, _) =>
                (_viewModel.IsSpotifyLyricsVisible ? collapsedWidth : Math.Max(168, _viewModel.CollapsedWidth - 24 + seasonalWidth + audioBarsExtra), Math.Max(28, _viewModel.CollapsedHeight - (_viewModel.IsSpotifyLyricsVisible ? 4 : 8)), new CornerRadius(Math.Max(28, _viewModel.CollapsedHeight - (_viewModel.IsSpotifyLyricsVisible ? 4 : 8)) / 2.0)),

            (_, IslandVisualState.Expanded) =>
                (_viewModel.ExpandedWidth, _viewModel.ExpandedHeight, new CornerRadius(_viewModel.ExpandedCornerRadius)),
            (_, IslandVisualState.CompactActivity) =>
                (Math.Max(_viewModel.CollapsedWidth + 80, 296), _viewModel.CollapsedHeight + 2, new CornerRadius((_viewModel.CollapsedHeight + 2) / 2.0)),
            _ =>
                (collapsedWidth, _viewModel.CollapsedHeight, new CornerRadius(_viewModel.CollapsedCornerRadius))
        };
    }

    private int ResolveAnimationDuration(int fullMs, int reducedMs)
    {
        var setting = _viewModel.Settings.AnimationIntensity;
        if (setting == AnimationIntensity.None)
        {
            return 0;
        }

        if (setting == AnimationIntensity.Reduced || _windowInterop.IsSystemReducedMotionEnabled())
        {
            return reducedMs;
        }

        return fullMs;
    }

    private void OnTrayLeftClicked(object? sender, EventArgs e)
    {
        Dispatcher.BeginInvoke(() => _viewModel.ToggleExpandCommand.Execute(null));
    }

    private void OnTrayRightClicked(object? sender, EventArgs e)
    {
        Dispatcher.BeginInvoke(ShowTrayContextMenu);
    }

    private void ShowTrayContextMenu()
    {
        if (_trayContextMenu is null)
        {
            _trayContextMenu = BuildTrayContextMenu();
        }

        if (_trayToggleExpandItem is not null)
        {
            _trayToggleExpandItem.Header = _viewModel.IsExpanded ? "Collapse Island" : "Expand Island";
        }

        if (_trayPinItem is not null)
        {
            _trayPinItem.IsChecked = _viewModel.IsPinned;
        }

        if (_trayHoverItem is not null)
        {
            _trayHoverItem.IsChecked = _viewModel.IsHoverExpandEnabled;
        }

        if (_traySwitchDisplayItem is not null)
        {
            _traySwitchDisplayItem.IsEnabled = _viewModel.HasMultipleMonitors;
        }

        _windowInterop.BringToForegroundForMenu(_hwnd);
        _trayContextMenu.Placement = PlacementMode.MousePoint;
        _trayContextMenu.IsOpen = true;
    }

    private ContextMenu BuildTrayContextMenu()
    {
        var menu = new ContextMenu
        {
            Style = (Style)FindResource("IslandContextMenuStyle")
        };

        _trayToggleExpandItem = new MenuItem { Header = "Expand Island" };
        _trayToggleExpandItem.Click += (_, _) => _viewModel.ToggleExpandCommand.Execute(null);

        var studioItem = new MenuItem { Header = "Customization Studio..." };
        studioItem.Click += (_, _) => _viewModel.OpenSettingsCommand.Execute("appearance");

        var onboardingItem = new MenuItem { Header = "Welcome Guide..." };
        onboardingItem.Click += (_, _) => _viewModel.OpenOnboardingCommand.Execute(null);

        _trayPinItem = new MenuItem { Header = "Pin Expanded", IsCheckable = true };
        _trayPinItem.Click += (_, _) => _viewModel.TogglePinCommand.Execute(null);

        _trayHoverItem = new MenuItem { Header = "Expand on Hover", IsCheckable = true };
        _trayHoverItem.Click += (_, _) => _viewModel.ToggleHoverExpandCommand.Execute(null);

        _traySwitchDisplayItem = new MenuItem { Header = "Switch Display" };
        _traySwitchDisplayItem.Click += (_, _) => _viewModel.SwitchDisplayCommand.Execute(null);

        var recenterItem = new MenuItem { Header = "Recenter on Primary" };
        recenterItem.Click += (_, _) => _viewModel.RecenterOnPrimaryCommand.Execute(null);

        var exitItem = new MenuItem { Header = "Exit ISLAND" };
        exitItem.Click += (_, _) => _viewModel.RequestExitCommand.Execute(null);

        menu.Items.Add(_trayToggleExpandItem);
        menu.Items.Add(studioItem);
        menu.Items.Add(onboardingItem);
        menu.Items.Add(new Separator());
        menu.Items.Add(_trayPinItem);
        menu.Items.Add(_trayHoverItem);
        menu.Items.Add(new Separator());
        menu.Items.Add(_traySwitchDisplayItem);
        menu.Items.Add(recenterItem);
        menu.Items.Add(new Separator());
        menu.Items.Add(exitItem);

        menu.Closed += (_, _) => _windowInterop.SetAllowActivation(_hwnd, false);
        return menu;
    }
}
