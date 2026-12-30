using System.Windows;
using Island.Core.Interfaces;
using Island.UI.Views;
using Microsoft.Extensions.DependencyInjection;

namespace Island.App.Services;

/// <summary>
/// Manages single-instance secondary windows (Customization Studio and First-Launch Onboarding).
/// </summary>
public sealed class AppWindowCoordinator : IAppWindowCoordinator
{
    private readonly IServiceProvider _serviceProvider;
    private SettingsWindow? _settingsWindow;
    private OnboardingWindow? _onboardingWindow;

    public AppWindowCoordinator(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
    }

    public void ShowSettings(string? initialSection = null)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null)
        {
            return;
        }

        dispatcher.Invoke(() =>
        {
            if (_settingsWindow is not null)
            {
                _settingsWindow.NavigateToSection(initialSection);
                if (_settingsWindow.WindowState == WindowState.Minimized)
                {
                    _settingsWindow.WindowState = WindowState.Normal;
                }

                _settingsWindow.Activate();
                return;
            }

            _settingsWindow = _serviceProvider.GetRequiredService<SettingsWindow>();
            _settingsWindow.NavigateToSection(initialSection);
            _settingsWindow.Closed += (_, _) => _settingsWindow = null;
            _settingsWindow.Show();
            _settingsWindow.Activate();
        });
    }

    public void ShowOnboarding()
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null)
        {
            return;
        }

        dispatcher.Invoke(() =>
        {
            if (_onboardingWindow is not null)
            {
                _onboardingWindow.Activate();
                return;
            }

            _onboardingWindow = _serviceProvider.GetRequiredService<OnboardingWindow>();
            _onboardingWindow.Closed += (_, _) => _onboardingWindow = null;
            _onboardingWindow.Show();
            _onboardingWindow.Activate();
        });
    }
}
