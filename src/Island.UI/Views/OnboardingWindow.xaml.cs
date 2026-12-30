using System.ComponentModel;
using System.Windows;
using System.Windows.Interop;
using Island.Core.Enums;
using Island.Core.Interfaces;
using Island.UI.ViewModels;

namespace Island.UI.Views;

/// <summary>
/// First-launch welcome and quick personalization dialog.
/// </summary>
public partial class OnboardingWindow : Window
{
    private readonly OnboardingViewModel _viewModel;
    private readonly IWindowInteropService _windowInterop;
    private readonly IThemeService _themeService;
    private nint _hwnd;
    private bool _completedHandled;

    public OnboardingWindow(
        OnboardingViewModel viewModel,
        IWindowInteropService windowInterop,
        IThemeService themeService)
    {
        _viewModel = viewModel;
        _windowInterop = windowInterop;
        _themeService = themeService;

        DataContext = _viewModel;
        InitializeComponent();

        SourceInitialized += OnSourceInitialized;
        Closing += OnWindowClosing;
        _viewModel.CompletedOrSkipped += OnCompletedOrSkipped;
        _viewModel.ThemeResolvedChanged += OnThemeResolvedChanged;
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        _hwnd = new WindowInteropHelper(this).Handle;
        _windowInterop.ConfigureStandardWindowTheme(_hwnd, _themeService.CurrentTheme == IslandThemeMode.Dark);
    }

    private void OnThemeResolvedChanged(object? sender, bool isDark)
    {
        if (_hwnd != nint.Zero)
        {
            _windowInterop.ConfigureStandardWindowTheme(_hwnd, isDark);
        }
    }

    private void OnCompletedOrSkipped(object? sender, EventArgs e)
    {
        _completedHandled = true;
        Close();
    }

    private async void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        _viewModel.CompletedOrSkipped -= OnCompletedOrSkipped;
        _viewModel.ThemeResolvedChanged -= OnThemeResolvedChanged;

        if (!_completedHandled)
        {
            _completedHandled = true;
            await _viewModel.MarkCompletedAsync();
        }
    }
}
