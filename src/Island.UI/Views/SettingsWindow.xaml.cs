using System.Windows;
using System.Windows.Interop;
using Island.Core.Interfaces;
using Island.UI.ViewModels;

namespace Island.UI.Views;

/// <summary>
/// Dedicated Customization Studio window for theme, layout, behavior, modules, and about views.
/// </summary>
public partial class SettingsWindow : Window
{
    private readonly SettingsViewModel _viewModel;
    private readonly IWindowInteropService _windowInterop;
    private nint _hwnd;

    public SettingsWindow(SettingsViewModel viewModel, IWindowInteropService windowInterop)
    {
        _viewModel = viewModel;
        _windowInterop = windowInterop;

        DataContext = _viewModel;
        InitializeComponent();

        SourceInitialized += OnSourceInitialized;
        Closed += OnWindowClosed;
        _viewModel.ThemeResolvedChanged += OnThemeResolvedChanged;
    }

    public void NavigateToSection(string? section)
    {
        if (!string.IsNullOrWhiteSpace(section))
        {
            _viewModel.SelectSectionCommand.Execute(section);
        }
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        _hwnd = new WindowInteropHelper(this).Handle;
        _windowInterop.ConfigureStandardWindowTheme(_hwnd, _viewModel.IsDarkResolved);
    }

    private void OnThemeResolvedChanged(object? sender, bool isDark)
    {
        if (_hwnd != nint.Zero)
        {
            _windowInterop.ConfigureStandardWindowTheme(_hwnd, isDark);
        }
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void OnWindowClosed(object? sender, EventArgs e)
    {
        _viewModel.ThemeResolvedChanged -= OnThemeResolvedChanged;
        _viewModel.Dispose();
    }
}
