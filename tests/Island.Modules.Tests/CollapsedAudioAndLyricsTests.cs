using System.IO;
using System.Windows.Threading;
using Island.Core.Enums;
using Island.Core.Interfaces;
using Island.Core.Models;
using Island.Core.Modules;
using Island.Core.Services;
using Island.Infrastructure.Settings;
using Island.Themes;
using Island.UI.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Island.Modules.Tests;

public sealed class CollapsedAudioAndLyricsTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "IslandAudioLyricsTests_" + Guid.NewGuid().ToString("N"));

    [Fact]
    public Task ShellViewModel_UpdatesAudioBarsAndSpotifySyncedLyrics_InCollapsedState() =>
        RunOnStaDispatcherAsync(async () =>
        {
            var services = new ServiceCollection();
            services.AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance);
            services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));

            var registry = new ModuleRegistry();
            services.AddSingleton<IModuleRegistry>(registry);
            services.AddSingleton<IActivityCoordinator, ActivityCoordinator>();
            services.AddSingleton<IIslandStateCoordinator, IslandStateCoordinator>();
            services.AddSingleton<INotificationFeedService, NotificationFeedService>();
            services.AddSingleton<ISettingsService>(sp =>
                new JsonSettingsService(sp.GetRequiredService<ILogger<JsonSettingsService>>(), _tempDir));
            services.AddSingleton<IDisplayService, StubDisplayService>();
            services.AddSingleton<IThemeService, StubThemeService>();
            services.AddSingleton<ICommunityThemeService>(_ => new CommunityThemeService(Path.Combine(_tempDir, "themes")));
            services.AddSingleton<IGlobalHotkeyService, StubHotkeyService>();
            services.AddSingleton<IAppWindowCoordinator, StubWindowCoordinator>();

            var fakeAudio = new FakeAudioActivityService();
            var fakeMedia = new FakeMediaPlaybackService();
            var fakeLyrics = new FakeLyricsService();
            services.AddSingleton<IAudioActivityService>(fakeAudio);
            services.AddSingleton<IMediaPlaybackService>(fakeMedia);
            services.AddSingleton<ILyricsService>(fakeLyrics);
            services.AddSingleton<IslandShellViewModel>();

            await using var provider = services.BuildServiceProvider();
            var settingsService = provider.GetRequiredService<ISettingsService>();
            await settingsService.LoadAsync();

            using var shellVm = provider.GetRequiredService<IslandShellViewModel>();
            Assert.False(shellVm.IsAudioBarsVisible);
            Assert.False(shellVm.IsSpotifyLyricsVisible);

            // 1. Computer audio plays -> vertical bars activate in collapsed state
            fakeAudio.Publish(new AudioActivitySnapshot(true, 0.72));
            await FlushDispatcherAsync();
            Assert.True(shellVm.IsAudioBarsVisible);
            Assert.False(shellVm.IsSpotifyLyricsVisible);

            // 2. Audio stops -> vertical bars turn off cleanly
            fakeAudio.Publish(new AudioActivitySnapshot(false, 0.0));
            await FlushDispatcherAsync();
            Assert.False(shellVm.IsAudioBarsVisible);

            // 3. Spotify starts playing a track -> immediate track label then synced lyric update
            var now = DateTimeOffset.UtcNow;
            fakeLyrics.NextResult = new LyricsTrackData(
                Artist: "Radiohead",
                Title: "Karma Police",
                IsInstrumental: false,
                SyncedLines: LrcLyricsParser.Parse("[00:15.00] Karma police, arrest this man\n[00:19.00] He buzzes like a fridge"));

            fakeAudio.Publish(new AudioActivitySnapshot(true, 0.65));
            fakeMedia.Publish(new MediaPlaybackSnapshot(
                IsActive: true,
                IsPlaying: true,
                IsSpotify: true,
                AppId: "Spotify.exe",
                Title: "Karma Police",
                Artist: "Radiohead",
                Album: "OK Computer",
                Position: TimeSpan.FromSeconds(16),
                Duration: TimeSpan.FromSeconds(261),
                PositionTimestamp: now));

            await Task.Delay(120);
            await FlushDispatcherAsync();

            Assert.True(shellVm.IsSpotifyLyricsVisible);
            Assert.True(shellVm.IsAudioBarsVisible);
            Assert.Equal("Karma police, arrest this man", shellVm.CollapsedSpotifyHeadline);
            Assert.True(shellVm.HasSyncedLyricActive);

            // 4. Advance playback timeline -> updates lyric headline smoothly
            fakeMedia.Publish(new MediaPlaybackSnapshot(
                IsActive: true,
                IsPlaying: true,
                IsSpotify: true,
                AppId: "Spotify.exe",
                Title: "Karma Police",
                Artist: "Radiohead",
                Album: "OK Computer",
                Position: TimeSpan.FromSeconds(20),
                Duration: TimeSpan.FromSeconds(261),
                PositionTimestamp: now));

            await FlushDispatcherAsync();
            Assert.Equal("He buzzes like a fridge", shellVm.CollapsedSpotifyHeadline);

            // 5. Disable Spotify lyrics in settings -> stops media monitoring & hides lyrics pill
            var updated = settingsService.Current.Clone();
            updated.EnableSpotifyLyrics = false;
            await settingsService.SaveAsync(updated);
            await FlushDispatcherAsync();

            Assert.False(shellVm.IsSpotifyLyricsVisible);
            Assert.False(fakeMedia.IsRunning);
        });

    private static async Task FlushDispatcherAsync() =>
        await Dispatcher.CurrentDispatcher.InvokeAsync(static () => { }, DispatcherPriority.Background);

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
                    tcs.SetResult();
                }
                catch (Exception ex)
                {
                    tcs.SetException(ex);
                }
                finally
                {
                    dispatcher.BeginInvokeShutdown(DispatcherPriority.Background);
                }
            }

            dispatcher.BeginInvoke(ExecuteAsync);
            Dispatcher.Run();
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return tcs.Task;
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDir))
            {
                Directory.Delete(_tempDir, recursive: true);
            }
        }
        catch
        {
            // Ignore cleanup failure in temp directory.
        }
    }

    private sealed class FakeAudioActivityService : IAudioActivityService
    {
        public AudioActivitySnapshot CurrentSnapshot { get; private set; } = new(false, 0.0);
        public bool IsMonitoring { get; private set; }
        public event EventHandler<AudioActivitySnapshot>? AudioActivityChanged;

        public void StartMonitoring() => IsMonitoring = true;
        public void StopMonitoring()
        {
            IsMonitoring = false;
            CurrentSnapshot = new(false, 0.0);
        }

        public void Publish(AudioActivitySnapshot snapshot)
        {
            CurrentSnapshot = snapshot;
            AudioActivityChanged?.Invoke(this, snapshot);
        }
    }

    private sealed class FakeMediaPlaybackService : IMediaPlaybackService
    {
        public MediaPlaybackSnapshot CurrentSession { get; private set; } = MediaPlaybackSnapshot.Inactive;
        public bool IsRunning { get; private set; }
        public event EventHandler<MediaPlaybackSnapshot>? PlaybackChanged;

        public Task StartAsync(CancellationToken cancellationToken = default)
        {
            IsRunning = true;
            return Task.CompletedTask;
        }

        public void Stop()
        {
            IsRunning = false;
            CurrentSession = MediaPlaybackSnapshot.Inactive;
            PlaybackChanged?.Invoke(this, CurrentSession);
        }

        public void Publish(MediaPlaybackSnapshot snapshot)
        {
            CurrentSession = snapshot;
            PlaybackChanged?.Invoke(this, snapshot);
        }
    }

    private sealed class FakeLyricsService : ILyricsService
    {
        public LyricsTrackData? NextResult { get; set; }

        public Task<LyricsTrackData?> GetLyricsAsync(string artist, string title, string? album = null, TimeSpan? duration = null, CancellationToken cancellationToken = default) =>
            Task.FromResult(NextResult);
    }

    private sealed class StubDisplayService : IDisplayService
    {
        public event EventHandler? DisplaysChanged { add { } remove { } }
        public IReadOnlyList<DisplayMonitorInfo> GetMonitors() =>
            [new DisplayMonitorInfo("DISPLAY1", "Primary", true, new PixelRect(0, 0, 1920, 1080), new PixelRect(0, 0, 1920, 1040), 96, 96)];

        public DisplayMonitorInfo GetTargetMonitor(string? preferredDeviceName) => GetMonitors()[0];
        public DisplayMonitorInfo? GetNextMonitor(string? currentDeviceName) => null;
        public void Dispose() { }
    }

    private sealed class StubThemeService : IThemeService
    {
        public IslandThemeMode CurrentTheme { get; private set; } = IslandThemeMode.Dark;
        public bool IsDarkSurface => CurrentTheme is IslandThemeMode.Dark or IslandThemeMode.Glassmorphism;
        public string? ActiveClimateLabel { get; private set; }
        public string? ActiveSeasonKey { get; private set; }

        public void ApplyTheme(IslandThemeMode requestedMode, string accentColorHex, double backgroundOpacity, double fontScale = 1.0, double iconSize = 16.0, string? fontFamilyName = null, ThemeDefinition? communityTheme = null)
        {
            CurrentTheme = requestedMode == IslandThemeMode.Light ? IslandThemeMode.Light : IslandThemeMode.Dark;
            ActiveClimateLabel = communityTheme?.ActiveClimateLabel;
            ActiveSeasonKey = communityTheme?.ActiveSeasonKey;
        }

        public bool IsValidHexColor(string? hexColor) => !string.IsNullOrWhiteSpace(hexColor) && hexColor.StartsWith('#');
    }

    private sealed class StubHotkeyService : IGlobalHotkeyService
    {
        public IReadOnlyList<HotkeyRegistrationStatus> Registrations => [];
        public event EventHandler<string>? HotkeyTriggered { add { } remove { } }
        public void Initialize(nint windowHandle) { }
        public IReadOnlyList<HotkeyRegistrationStatus> ApplyHotkeys(IReadOnlyDictionary<string, string> bindings) => [];
        public void Dispose() { }
    }

    private sealed class StubWindowCoordinator : IAppWindowCoordinator
    {
        public void ShowSettings(string? initialSection = null) { }
        public void ShowOnboarding() { }
        public void CloseStudioWindows() { }
    }
}
