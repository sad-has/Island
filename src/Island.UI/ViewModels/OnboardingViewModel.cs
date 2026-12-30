using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Island.Core.Enums;
using Island.Core.Interfaces;
using Island.Core.Models;
using Microsoft.Extensions.Logging;

namespace Island.UI.ViewModels;

/// <summary>
/// ViewModel driving the 3-step first-launch welcome and quick personalization flow.
/// </summary>
public sealed partial class OnboardingViewModel : ObservableObject
{
    private readonly ISettingsService _settingsService;
    private readonly IThemeService _themeService;
    private readonly IIslandStateCoordinator _stateCoordinator;
    private readonly IAppWindowCoordinator _windowCoordinator;
    private readonly ILogger<OnboardingViewModel> _logger;

    [ObservableProperty]
    private int _stepIndex;

    [ObservableProperty]
    private bool _isStep0 = true;

    [ObservableProperty]
    private bool _isStep1;

    [ObservableProperty]
    private bool _isStep2;

    [ObservableProperty]
    private IslandThemeMode _selectedTheme = IslandThemeMode.Dark;

    [ObservableProperty]
    private string _selectedAccentHex = "#5B8DEF";

    [ObservableProperty]
    private bool _expandOnHover = true;

    public IReadOnlyList<AccentPreset> AccentPresets => ThemePresets.Accents;

    public event EventHandler? CompletedOrSkipped;
    public event EventHandler<bool>? ThemeResolvedChanged;

    public OnboardingViewModel(
        ISettingsService settingsService,
        IThemeService themeService,
        IIslandStateCoordinator stateCoordinator,
        IAppWindowCoordinator windowCoordinator,
        ILogger<OnboardingViewModel> logger)
    {
        _settingsService = settingsService;
        _themeService = themeService;
        _stateCoordinator = stateCoordinator;
        _windowCoordinator = windowCoordinator;
        _logger = logger;

        var current = _settingsService.Current;
        _selectedTheme = current.Theme;
        _selectedAccentHex = current.AccentColorHex;
        _expandOnHover = current.ExpandOnHover;
    }

    partial void OnStepIndexChanged(int value)
    {
        IsStep0 = value == 0;
        IsStep1 = value == 1;
        IsStep2 = value == 2;
    }

    [RelayCommand]
    private void NextStep()
    {
        if (StepIndex < 2)
        {
            StepIndex++;
        }
    }

    [RelayCommand]
    private void PreviousStep()
    {
        if (StepIndex > 0)
        {
            StepIndex--;
        }
    }

    [RelayCommand]
    private async Task SelectThemeAsync(IslandThemeMode theme)
    {
        SelectedTheme = theme;
        await SaveQuickPreferenceAsync();
    }

    [RelayCommand]
    private async Task SelectAccentAsync(string? hex)
    {
        if (string.IsNullOrWhiteSpace(hex) || !_themeService.IsValidHexColor(hex))
        {
            return;
        }

        SelectedAccentHex = hex;
        await SaveQuickPreferenceAsync();
    }

    partial void OnExpandOnHoverChanged(bool value)
    {
        _ = SaveQuickPreferenceAsync();
    }

    [RelayCommand]
    private async Task CompleteAndFinishAsync()
    {
        await MarkCompletedAsync();
        CompletedOrSkipped?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private async Task CompleteAndOpenStudioAsync()
    {
        await MarkCompletedAsync();
        CompletedOrSkipped?.Invoke(this, EventArgs.Empty);
        _windowCoordinator.ShowSettings("appearance");
    }

    [RelayCommand]
    private void PreviewIsland()
    {
        _stateCoordinator.ToggleExpanded();
    }

    public async Task MarkCompletedAsync()
    {
        try
        {
            var updated = _settingsService.Current.Clone();
            updated.Theme = SelectedTheme;
            updated.AccentColorHex = SelectedAccentHex;
            updated.ExpandOnHover = ExpandOnHover;
            updated.HasCompletedOnboarding = true;
            await _settingsService.SaveAsync(updated);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Unable to save onboarding completion state.");
        }
    }

    private async Task SaveQuickPreferenceAsync()
    {
        try
        {
            var updated = _settingsService.Current.Clone();
            updated.Theme = SelectedTheme;
            updated.AccentColorHex = SelectedAccentHex;
            updated.ExpandOnHover = ExpandOnHover;
            await _settingsService.SaveAsync(updated);
            ThemeResolvedChanged?.Invoke(this, _themeService.CurrentTheme == IslandThemeMode.Dark);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Unable to apply onboarding preference.");
        }
    }
}
