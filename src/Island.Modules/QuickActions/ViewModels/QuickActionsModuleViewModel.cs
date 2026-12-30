using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Island.Core.Interfaces;
using Island.Core.Models;
using Island.Modules.QuickActions.Services;

namespace Island.Modules.QuickActions.ViewModels;

public sealed record ShortcutKindOption(QuickActionKind Value, string Label)
{
    public override string ToString() => Label;
}

/// <summary>
/// ViewModel for Volume, Brightness, Screenshot capture, and configurable Quick Action shortcuts.
/// </summary>
public sealed partial class QuickActionsModuleViewModel : ObservableObject
{
    private readonly IAudioControlService _audio;
    private readonly IBrightnessService _brightness;
    private readonly IScreenshotService _screenshot;
    private readonly IShortcutLauncherService _launcher;
    private readonly ISettingsService _settingsService;

    private bool _suppressAudioWrite;
    private bool _suppressBrightnessWrite;

    [ObservableProperty]
    private bool _isAudioSupported;

    [ObservableProperty]
    private int _volumePercent;

    [ObservableProperty]
    private bool _isMuted;

    [ObservableProperty]
    private bool _isBrightnessSupported;

    [ObservableProperty]
    private int _brightnessPercent;

    [ObservableProperty]
    private bool _isAddFormOpen;

    [ObservableProperty]
    private string _newShortcutLabel = string.Empty;

    [ObservableProperty]
    private string _newShortcutTarget = string.Empty;

    [ObservableProperty]
    private QuickActionKind _newShortcutKind = QuickActionKind.Application;

    [ObservableProperty]
    private bool _hasError;

    [ObservableProperty]
    private string _errorMessage = string.Empty;

    public IReadOnlyList<ShortcutKindOption> ShortcutKinds { get; } =
    [
        new(QuickActionKind.Application, "Application"),
        new(QuickActionKind.Folder, "Folder"),
        new(QuickActionKind.WindowsSettings, "Win Settings"),
        new(QuickActionKind.KeyboardShortcut, "Key Shortcut")
    ];

    public ObservableCollection<QuickActionShortcut> Shortcuts { get; } = [];

    public QuickActionsModuleViewModel(
        IAudioControlService audio,
        IBrightnessService brightness,
        IScreenshotService screenshot,
        IShortcutLauncherService launcher,
        ISettingsService settingsService)
    {
        _audio = audio;
        _brightness = brightness;
        _screenshot = screenshot;
        _launcher = launcher;
        _settingsService = settingsService;

        RefreshControls();
        LoadShortcuts();
    }

    public void RefreshControls()
    {
        _suppressAudioWrite = true;
        try
        {
            IsAudioSupported = _audio.IsSupported;
            if (IsAudioSupported)
            {
                VolumePercent = _audio.GetVolumePercent();
                IsMuted = _audio.IsMuted();
            }
        }
        finally
        {
            _suppressAudioWrite = false;
        }

        _suppressBrightnessWrite = true;
        try
        {
            var level = _brightness.GetBrightnessPercent();
            IsBrightnessSupported = level.HasValue;
            BrightnessPercent = level ?? 0;
        }
        finally
        {
            _suppressBrightnessWrite = false;
        }
    }

    partial void OnVolumePercentChanged(int value)
    {
        if (!_suppressAudioWrite && IsAudioSupported)
        {
            _audio.SetVolumePercent(value);
        }
    }

    partial void OnBrightnessPercentChanged(int value)
    {
        if (!_suppressBrightnessWrite && IsBrightnessSupported)
        {
            _brightness.SetBrightnessPercent(value);
        }
    }

    [RelayCommand]
    private void ToggleMute()
    {
        if (!IsAudioSupported)
        {
            return;
        }

        IsMuted = !IsMuted;
        _audio.SetMuted(IsMuted);
    }

    [RelayCommand]
    private async Task CaptureScreenshotAsync()
    {
        HasError = false;
        var saved = await _screenshot.CapturePrimaryMonitorAsync();
        if (saved is null)
        {
            HasError = true;
            ErrorMessage = "Failed to capture screenshot.";
        }
    }

    [RelayCommand]
    private void ExecuteShortcut(QuickActionShortcut? shortcut)
    {
        if (shortcut is null)
        {
            return;
        }

        var (ok, err) = _launcher.Execute(shortcut);
        HasError = !ok;
        ErrorMessage = err ?? string.Empty;
    }

    [RelayCommand]
    private void ToggleAddForm()
    {
        IsAddFormOpen = !IsAddFormOpen;
        HasError = false;
    }

    [RelayCommand]
    private async Task AddShortcutAsync()
    {
        if (string.IsNullOrWhiteSpace(NewShortcutLabel) || string.IsNullOrWhiteSpace(NewShortcutTarget))
        {
            HasError = true;
            ErrorMessage = "Provide both a label and target path / URI / shortcut chord.";
            return;
        }

        var created = new QuickActionShortcut
        {
            Label = NewShortcutLabel.Trim(),
            Kind = NewShortcutKind,
            Target = NewShortcutTarget.Trim()
        };

        var updated = _settingsService.Current.Clone();
        if (updated.QuickShortcuts.Count == 0)
        {
            updated.QuickShortcuts.AddRange(WindowsShortcutLauncherService.CreateDefaults().Select(s => s.Clone()));
        }

        updated.QuickShortcuts.Add(created);
        await _settingsService.SaveAsync(updated);

        NewShortcutLabel = string.Empty;
        NewShortcutTarget = string.Empty;
        IsAddFormOpen = false;
        HasError = false;
        LoadShortcuts();
    }

    [RelayCommand]
    private async Task RemoveShortcutAsync(QuickActionShortcut? shortcut)
    {
        if (shortcut is null)
        {
            return;
        }

        var updated = _settingsService.Current.Clone();
        if (updated.QuickShortcuts.Count == 0)
        {
            updated.QuickShortcuts.AddRange(WindowsShortcutLauncherService.CreateDefaults().Select(s => s.Clone()));
        }

        updated.QuickShortcuts.RemoveAll(s => string.Equals(s.Id, shortcut.Id, StringComparison.Ordinal));
        await _settingsService.SaveAsync(updated);
        LoadShortcuts();
    }

    private void LoadShortcuts()
    {
        Shortcuts.Clear();
        var list = _settingsService.Current.QuickShortcuts.Count > 0
            ? _settingsService.Current.QuickShortcuts
            : WindowsShortcutLauncherService.CreateDefaults();

        foreach (var item in list)
        {
            Shortcuts.Add(item);
        }
    }
}
