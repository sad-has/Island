using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Threading;
using Island.Core.Interfaces;
using Island.Core.Services;
using Island.Infrastructure.Audio;
using Island.Infrastructure.Settings;
using Island.Modules.QuickActions;
using Island.Modules.QuickActions.Services;
using Island.Modules.QuickActions.ViewModels;
using Island.Modules.QuickActions.Views;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Island.Modules.Tests;

public sealed class QuickActionsVolumeTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "IslandVolTests_" + Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task ViewModel_SyncsExternalVolumeMuteAndDeviceAvailability_WithoutWriteEcho()
    {
        using var settingsService = new JsonSettingsService(NullLogger<JsonSettingsService>.Instance, _tempDir);
        await settingsService.LoadAsync();

        var audio = new FakeAudioControlService(new AudioEndpointState(true, 45, false));
        using var vm = CreateViewModel(audio, settingsService);

        Assert.True(vm.IsAudioSupported);
        Assert.Equal(45, vm.VolumePercent);
        Assert.False(vm.IsMuted);
        Assert.Empty(audio.SetVolumeCalls);
        Assert.Empty(audio.SetMuteCalls);

        // External Windows volume/mute change (e.g., keyboard media keys)
        audio.PublishExternalState(new AudioEndpointState(true, 82, true));
        Assert.Equal(82, vm.VolumePercent);
        Assert.True(vm.IsMuted);
        Assert.Empty(audio.SetVolumeCalls);
        Assert.Empty(audio.SetMuteCalls);

        // External disconnect then reconnect with new endpoint volume
        audio.PublishExternalState(new AudioEndpointState(false, 0, false));
        Assert.False(vm.IsAudioSupported);
        Assert.Equal(0, vm.VolumePercent);

        audio.PublishExternalState(new AudioEndpointState(true, 30, false));
        Assert.True(vm.IsAudioSupported);
        Assert.Equal(30, vm.VolumePercent);
        Assert.False(vm.IsMuted);
        Assert.Empty(audio.SetVolumeCalls);
        Assert.Empty(audio.SetMuteCalls);
    }

    [Fact]
    public async Task ViewModel_UnmutesOnUserVolumeRaise_AndTogglesMuteFromLiveState()
    {
        using var settingsService = new JsonSettingsService(NullLogger<JsonSettingsService>.Instance, _tempDir);
        await settingsService.LoadAsync();

        var audio = new FakeAudioControlService(new AudioEndpointState(true, 40, true));
        using var vm = CreateViewModel(audio, settingsService);

        Assert.True(vm.IsMuted);

        // Raising volume while muted should unmute first and apply volume
        vm.VolumePercent = 65;
        Assert.False(vm.IsMuted);
        Assert.Equal([false], audio.SetMuteCalls);
        Assert.Equal([65], audio.SetVolumeCalls);

        // Toggling mute via command updates service cleanly
        vm.ToggleMuteCommand.Execute(null);
        Assert.True(vm.IsMuted);
        Assert.Equal([false, true], audio.SetMuteCalls);

        // StepVolume clamps and unmutes when stepping up from muted
        vm.StepVolume(10);
        Assert.False(vm.IsMuted);
        Assert.Equal(75, vm.VolumePercent);
        Assert.Equal([false, true, false], audio.SetMuteCalls);
        Assert.Equal([65, 75], audio.SetVolumeCalls);

        vm.StepVolume(50);
        Assert.Equal(100, vm.VolumePercent);

        vm.StepVolume(-150);
        Assert.Equal(0, vm.VolumePercent);
    }

    [Fact]
    public async Task ViewModel_UnsubscribesOnDispose()
    {
        using var settingsService = new JsonSettingsService(NullLogger<JsonSettingsService>.Instance, _tempDir);
        await settingsService.LoadAsync();

        var audio = new FakeAudioControlService(new AudioEndpointState(true, 25, false));
        var vm = CreateViewModel(audio, settingsService);
        vm.Dispose();

        audio.PublishExternalState(new AudioEndpointState(true, 90, true));
        Assert.Equal(25, vm.VolumePercent);
        Assert.False(vm.IsMuted);
    }

    [Fact]
    public async Task QuickActionsModule_ManagesMonitoringBadgeAndVisibilityRefresh()
    {
        using var settingsService = new JsonSettingsService(NullLogger<JsonSettingsService>.Instance, _tempDir);
        await settingsService.LoadAsync();

        var audio = new FakeAudioControlService(new AudioEndpointState(true, 55, false));
        var module = new QuickActionsModule();

        var services = new ServiceCollection();
        services.AddSingleton<IAudioControlService>(audio);
        services.AddSingleton<IBrightnessService>(new StubBrightnessService());
        services.AddSingleton<IScreenshotService>(new StubScreenshotService());
        services.AddSingleton<IShortcutLauncherService>(new StubShortcutLauncherService());
        services.AddSingleton<ISettingsService>(settingsService);
        services.AddTransient<QuickActionsModuleViewModel>();

        await using var provider = services.BuildServiceProvider();

        await module.InitializeAsync(provider);
        Assert.Equal(1, audio.StartCount);
        Assert.Equal("Vol 55%", module.GetOverviewBadge());

        var vm = (QuickActionsModuleViewModel)module.CreatePanelViewModel(provider);
        Assert.Equal(55, vm.VolumePercent);
        Assert.Equal(1, audio.RefreshCount);

        // Simulate state drift before panel becomes visible
        audio.SetBackingStateWithoutNotify(new AudioEndpointState(true, 70, true));
        Assert.Equal("Muted", module.GetOverviewBadge());

        module.OnPanelVisibilityChanged(true);
        Assert.Equal(2, audio.RefreshCount);
        Assert.Equal(70, vm.VolumePercent);
        Assert.True(vm.IsMuted);

        await module.ShutdownAsync();
        Assert.Equal(1, audio.StopCount);

        await module.InitializeAsync(provider);
        Assert.Equal(2, audio.StartCount);
        vm.Dispose();
    }

    [Fact]
    public void CoreAudioService_MonitoringLifecycleAndDispose_IsSafe()
    {
        using var service = new CoreAudioService(NullLogger<CoreAudioService>.Instance);
        service.StartMonitoring();
        service.Refresh();
        _ = service.IsSupported;
        _ = service.GetVolumePercent();
        _ = service.IsMuted();
        service.StopMonitoring();
        service.StartMonitoring();
        service.StopMonitoring();
    }

    [Fact]
    public void CoreAudioService_And_WasapiAudioMonitorService_CoexistWithoutComRcwCollision()
    {
        using var direct = new CoreAudioService(NullLogger<CoreAudioService>.Instance);
        var expectedSupported = direct.IsSupported;

        using var wasapi = new WasapiAudioMonitorService(NullLogger<WasapiAudioMonitorService>.Instance);
        wasapi.StartMonitoring();
        Thread.Sleep(150);

        using var core = new CoreAudioService(NullLogger<CoreAudioService>.Instance);
        core.StartMonitoring();

        Assert.Equal(expectedSupported, core.IsSupported);
        if (expectedSupported)
        {
            Assert.InRange(core.GetVolumePercent(), 0, 100);
        }

        // Stopping Wasapi must not separate or break CoreAudioService's isolated COM RCWs.
        wasapi.StopMonitoring();
        core.Refresh();
        Assert.Equal(expectedSupported, core.IsSupported);
    }

    [Fact]
    public Task QuickActionsView_VolumeSliderHitTestingAndMuteBinding_WorkAcrossFullTrackHeight() =>
        RunOnStaDispatcherAsync(async () =>
        {
            if (!UriParser.IsKnownScheme("pack"))
            {
                _ = System.IO.Packaging.PackUriHelper.UriSchemePack;
            }

            using var settingsService = new JsonSettingsService(NullLogger<JsonSettingsService>.Instance, _tempDir);
            await settingsService.LoadAsync();

            var audio = new FakeAudioControlService(new AudioEndpointState(true, 40, false));
            using var vm = CreateViewModel(audio, settingsService);

            var view = new QuickActionsModuleView { DataContext = vm };
            var win = new Window
            {
                Width = 480,
                Height = 300,
                Left = -10000,
                Top = -10000,
                ShowInTaskbar = false,
                WindowStyle = WindowStyle.None,
                Content = view
            };

            win.Resources.MergedDictionaries.Add(new ResourceDictionary
            {
                Source = new Uri("pack://application:,,,/Island.Themes;component/Tokens/DesignTokens.xaml", UriKind.Absolute)
            });
            win.Resources.MergedDictionaries.Add(new ResourceDictionary
            {
                Source = new Uri("pack://application:,,,/Island.Themes;component/Themes/DarkTheme.xaml", UriKind.Absolute)
            });
            win.Resources.MergedDictionaries.Add(new ResourceDictionary
            {
                Source = new Uri("pack://application:,,,/Island.UI;component/Styles/IslandControls.xaml", UriKind.Absolute)
            });

            win.Show();
            win.UpdateLayout();

            try
            {
                var slider = FindVisualChild<Slider>(view, s => s.Name == "VolumeSlider");
                Assert.NotNull(slider);
                Assert.True(slider.IsEnabled);
                Assert.Equal(1.0, slider.SmallChange);
                Assert.Equal(5.0, slider.LargeChange);
                Assert.Equal(1.0, slider.TickFrequency);
                Assert.True(slider.IsSnapToTickEnabled);

                foreach (var y in new[] { 2.0, 7.0, 12.0, 17.0, 22.0 })
                {
                    var hit = VisualTreeHelper.HitTest(slider, new Point(slider.ActualWidth * 0.8, y));
                    Assert.NotNull(hit?.VisualHit);
                }

                // Verify clicking track at 80% does not double-count offset to 100%
                var track = slider.Template?.FindName("PART_Track", slider) as Track;
                Assert.NotNull(track);
                var downMethod = typeof(QuickActionsModuleView).GetMethod(
                    "SetSliderValueFromPoint",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
                Assert.NotNull(downMethod);
                downMethod!.Invoke(null, [slider, track!, new Point(track!.ActualWidth * 0.78, 4.0)]);
                Assert.InRange(vm.VolumePercent, 75, 83);
                vm.VolumePercent = 40;
                audio.SetVolumeCalls.Clear();

                var muteToggle = FindVisualChild<ToggleButton>(view, t => true);
                Assert.NotNull(muteToggle);
                Assert.True(BindingOperations.IsDataBound(muteToggle, ToggleButton.IsCheckedProperty));
                muteToggle.IsChecked = true;
                Assert.True(vm.IsMuted);
                Assert.Equal([true], audio.SetMuteCalls);

                var wheelUp = new System.Windows.Input.MouseWheelEventArgs(
                    System.Windows.Input.Mouse.PrimaryDevice,
                    Environment.TickCount,
                    120)
                {
                    RoutedEvent = UIElement.PreviewMouseWheelEvent
                };
                slider.RaiseEvent(wheelUp);
                Assert.Equal(42, vm.VolumePercent);
                Assert.False(vm.IsMuted);
                Assert.Equal([true, false], audio.SetMuteCalls);
                Assert.Equal([42], audio.SetVolumeCalls);

                audio.PublishExternalState(new AudioEndpointState(false, 0, false));
                Assert.False(slider.IsEnabled);
                Assert.False(muteToggle.IsEnabled);
            }
            finally
            {
                win.Close();
            }
        });

    private static QuickActionsModuleViewModel CreateViewModel(IAudioControlService audio, ISettingsService settingsService) =>
        new(
            audio,
            new StubBrightnessService(),
            new StubScreenshotService(),
            new StubShortcutLauncherService(),
            settingsService);

    private static T? FindVisualChild<T>(DependencyObject parent, Func<T, bool> predicate) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T match && predicate(match))
            {
                return match;
            }

            var nested = FindVisualChild(child, predicate);
            if (nested is not null)
            {
                return nested;
            }
        }

        return null;
    }

    private static Task RunOnStaDispatcherAsync(Func<Task> action)
    {
        var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            var dispatcher = Dispatcher.CurrentDispatcher;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));

            async Task ExecuteAsync()
            {
                try
                {
                    await action();
                    tcs.TrySetResult();
                }
                catch (Exception ex)
                {
                    tcs.TrySetException(ex);
                }
                finally
                {
                    dispatcher.BeginInvokeShutdown(DispatcherPriority.Background);
                }
            }

            _ = ExecuteAsync();
            Dispatcher.Run();
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        return tcs.Task;
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            try { Directory.Delete(_tempDir, recursive: true); } catch { /* Best-effort cleanup */ }
        }
    }

    private sealed class FakeAudioControlService(AudioEndpointState initialState) : IAudioControlService
    {
        private AudioEndpointState _state = initialState;

        public List<int> SetVolumeCalls { get; } = [];
        public List<bool> SetMuteCalls { get; } = [];
        public int StartCount { get; private set; }
        public int StopCount { get; private set; }
        public int RefreshCount { get; private set; }

        public bool IsSupported => _state.IsSupported;
        public AudioEndpointState CurrentState => _state;

        public event EventHandler<AudioEndpointState>? AudioStateChanged;

        public int GetVolumePercent() => _state.VolumePercent;
        public bool IsMuted() => _state.IsMuted;

        public void SetVolumePercent(int percent)
        {
            var clamped = Math.Clamp(percent, 0, 100);
            SetVolumeCalls.Add(clamped);
            _state = _state with { VolumePercent = clamped };
        }

        public void SetMuted(bool muted)
        {
            SetMuteCalls.Add(muted);
            _state = _state with { IsMuted = muted };
        }

        public void StartMonitoring() => StartCount++;
        public void StopMonitoring() => StopCount++;

        public void Refresh()
        {
            RefreshCount++;
        }

        public void SetBackingStateWithoutNotify(AudioEndpointState next) => _state = next;

        public void PublishExternalState(AudioEndpointState next)
        {
            _state = next;
            AudioStateChanged?.Invoke(this, next);
        }
    }

    private sealed class StubBrightnessService : IBrightnessService
    {
        public bool IsSupported => false;
        public int? GetBrightnessPercent() => null;
        public bool SetBrightnessPercent(int percent) => false;
    }

    private sealed class StubScreenshotService : IScreenshotService
    {
        public Task<string?> CapturePrimaryMonitorAsync() => Task.FromResult<string?>(null);
    }

    private sealed class StubShortcutLauncherService : IShortcutLauncherService
    {
        public (bool Success, string? ErrorMessage) Execute(Island.Core.Models.QuickActionShortcut shortcut) => (true, null);
    }
}
