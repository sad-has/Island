using System.Collections.ObjectModel;
using System.Windows;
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
public sealed partial class QuickActionsModuleViewModel : ObservableObject, IDisposable
{
    private readonly IAudioControlService _audio;
    private readonly IBrightnessService _brightness;
    private readonly IScreenshotService _screenshot;
    private readonly IShortcutLauncherService _launcher;
    private readonly ISettingsService _settingsService;

    private bool _suppressAudioWrite;
    private bool _suppressBrightnessWrite;
    private bool _disposed;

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

        _audio.AudioStateChanged += OnAudioStateChanged;
        RefreshControls();
        LoadShortcuts();
    }

    public void RefreshControls()
    {
        _audio.Refresh();
        ApplyAudioState(_audio.CurrentState);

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

    public void StepVolume(int delta)
    {
        if (!IsAudioSupported || delta == 0)
        {
            return;
        }

        VolumePercent = Math.Clamp(VolumePercent + delta, 0, 100);
    }

    partial void OnVolumePercentChanged(int value)
    {
        if (_suppressAudioWrite || !IsAudioSupported)
        {
            return;
        }

        var clamped = Math.Clamp(value, 0, 100);
        if (clamped != value)
        {
            VolumePercent = clamped;
            return;
        }

        if (IsMuted && clamped > 0)
        {
            IsMuted = false;
        }

        _audio.SetVolumePercent(clamped);
    }

    partial void OnIsMutedChanged(bool value)
    {
        if (!_suppressAudioWrite && IsAudioSupported)
        {
            _audio.SetMuted(value);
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
    }

    private void OnAudioStateChanged(object? sender, AudioEndpointState state)
    {
        if (_disposed)
        {
            return;
        }

        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
        {
            ApplyAudioState(state);
            return;
        }

        dispatcher.BeginInvoke(() =>
        {
            if (!_disposed)
            {
                ApplyAudioState(state);
            }
        });
    }

    private void ApplyAudioState(AudioEndpointState state)
    {
        _suppressAudioWrite = true;
        try
        {
            IsAudioSupported = state.IsSupported;
            VolumePercent = Math.Clamp(state.VolumePercent, 0, 100);
            IsMuted = state.IsMuted;
        }
        finally
        {
            _suppressAudioWrite = false;
        }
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

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _audio.AudioStateChanged -= OnAudioStateChanged;
    }
}
