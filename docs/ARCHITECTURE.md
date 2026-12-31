# ISLAND Architecture

**ISLAND** (*A smarter space on your desktop*) is structured as a modular, layered .NET 10 WPF desktop application built around strict separation of concerns, dependency injection, event-driven OS integrations, and zero UI-to-Win32 coupling.

## Solution & Dependency Graph

```text
Island.App (Composition Root, Startup, Lifetime, Tray Wiring)
 ├── Island.UI (WPF Island Window, Views, ViewModels, Animations, Converters)
 │    ├── Island.Core
 │    └── Island.Themes (Design Tokens, ResourceDictionaries, Theme Engine)
 ├── Island.Infrastructure (Win32 Window Interop, Display/DPI, Settings Store, Tray)
 │    └── Island.Core
 └── Island.Modules.* (Feature Modules — Phase 3+)
      └── Island.Core
```

### Layer Responsibilities

1. **`Island.Core`** (`net10.0`, zero OS/UI dependencies)
   - Domain models (`IslandVisualState`, `IslandSettings`, `DisplayMonitorInfo`, `IslandActivityItem`, `ModuleDescriptor`, `AudioActivitySnapshot`, `MediaPlaybackSnapshot`, `LyricsTrackData`).
   - Service interfaces (`ISettingsService`, `IDisplayService`, `IWindowInteropService`, `ITrayIconService`, `IIslandStateCoordinator`, `IActivityCoordinator`, `IAudioActivityService`, `IMediaPlaybackService`, `ILyricsService`).
   - Module lifecycle contracts (`IIslandModule`, `IModuleRegistry`, `ModuleLifecycleState`).
   - Pure state transition, LRC lyric timeline parser (`LrcLyricsParser`), and layout positioning calculators that can be unit-tested without a UI thread.

2. **`Island.Infrastructure`** (`net10.0-windows10.0.19041.0`)
   - Native Win32/COM/WinRT implementations isolated behind `Island.Core` interfaces:
     - `Win32DisplayService`: Multi-monitor enumeration via `EnumDisplayMonitors`, `GetMonitorInfo`, and per-monitor DPI via `GetDpiForMonitor` (`SHCore.dll`).
     - `Win32WindowInteropService`: `WS_EX_NOACTIVATE`, `WS_EX_TOOLWINDOW`, `WM_MOUSEACTIVATE` (`MA_NOACTIVATE`), `HWND_TOPMOST` placement, and Windows 11 DWM integration with graceful Windows 10 fallbacks.
     - `WasapiAudioMonitorService`: Low-overhead Core Audio `IAudioMeterInformation` & `IMMNotificationClient` monitor detecting real system-wide audio output with adaptive idle (`250ms`) / active (`60ms`) cadence.
     - `WindowsMediaPlaybackService`: Event-driven `GlobalSystemMediaTransportControlsSessionManager` listener prioritizing Spotify playback state and timeline offsets.
     - `LrclibLyricsService`: Free, keyless `lrclib.net` synchronized LRC lyrics client with title normalization, in-memory cache, and offline resilience.
     - `Win32GlobalHotkeyService`: Native `RegisterHotKey` / `UnregisterHotKey` and `WM_HOTKEY` hook handling validated by `HotkeyChordParser`.
     - `RegistryStartupService`: User-scoped `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` launch registration requiring zero admin privileges.
     - `StartMenuShortcutService`: Native Shell COM (`IShellLinkW` / `IPersistFile`) per-user Start Menu `Programs\ISLAND.lnk` registration requiring zero admin privileges.
     - `GitHubReleaseUpdateService`: On-demand GitHub Releases checker and SHA-256 verified self-updater with Zip-Slip guards and safe process-exit handoff.
     - `JsonSettingsService`: Atomic local JSON persistence under `%LocalAppData%\ISLAND\settings.json` with safe fallback and defaults reset.
     - `Win32TrayIconService`: Lightweight native `Shell_NotifyIconW` system tray icon with no WinForms dependency.

3. **`Island.Themes`** (`net10.0-windows`, `UseWPF=true`)
   - Centralized design tokens (`Colors`, `Brushes`, `Typography`, `Radii`, `Spacing`, `IslandIconSize`, plus `IslandCardBorderThickness`, `IslandCardInnerBevelThickness`, and `IslandThemeStyleKind`).
   - Built-in theme dictionaries covering **Dark Graphite** (`Themes/DarkTheme.xaml`), **Light Matte** (`Themes/LightTheme.xaml`), **Glassmorphism** (`Themes/GlassmorphismTheme.xaml`), **Neumorphism** (`Themes/NeumorphismTheme.xaml`), and **Claymorphism** (`Themes/ClaymorphismTheme.xaml`), plus **Follow Windows** auto-detection.
   - `ThemeService` and `CommunityThemeService` supporting `%LocalAppData%\ISLAND\Themes\*.json` community `ThemeDefinition` packs, isolated dynamic override dictionaries, proportional gradient opacity scaling, custom typography families, font scaling, and icon sizes.

4. **`Island.UI`** (`net10.0-windows`, `UseWPF=true`)
   - `IslandWindow`: Transparent, non-activating, top-centered floating host window using a static outer surface bounds envelope so expansion/collapse animations run purely inside WPF's visual tree without per-frame Win32 `SetWindowPos` jitter.
   - `SettingsWindow` & `OnboardingWindow`: Dedicated Customization Studio (Appearance, Layout & Display, Behavior, Modules, About & Credits) and 3-step first-launch welcome flow with native Win32 dark/light titlebar theming driven by `IThemeService.IsDarkSurface`.
   - Reusable Controls (`WidgetCard` with style-triggered bevel highlights and opt-in depth effects, `EmptyStateView`, `ErrorStateView`) and shared design system styles in `Styles/IslandControls.xaml`.
   - `IslandShellViewModel`, `SettingsViewModel`, `OnboardingViewModel`: `CommunityToolkit.Mvvm` ViewModels with debounced settings persistence, minute-aligned clock updates, and strict OS/window separation via `IAppWindowCoordinator`.

5. **`Island.App`** (`net10.0-windows`, `UseWPF=true`)
   - Single-instance mutex guard, `AppWindowCoordinator` secondary window management, unhandled exception recovery, `Microsoft.Extensions.DependencyInjection` container wiring, and graceful shutdown disposal.

6. **`src/Island.Modules/`** (Phase 3+)
   - Independent pluggable modules (`Clipboard`, `Weather`, `SystemMonitor`, `QuickActions`, `Notifications`) implementing `IIslandModule` and `IModulePanelContributor`, registering their own services, ViewModels, and `DataTemplate` ResourceDictionaries via `IModuleRegistry`.

   - `Island.Core.Tests`, `Island.Infrastructure.Tests`, and `Island.Modules.Tests` cover domain invariants, LRC parsing, placement clamping, persistence, Win32 services, mocked LRCLIB caching, GitHub Releases updater verification, Start Menu shortcut registration, theme surface/dictionary & JSON pack validation, STA module stop/restart integration, collapsed visualizer/lyrics binding, and bounded resource disposal (`69` automated xUnit tests).

## Key Architectural Decisions

### Reversible Module Lifecycles vs. DI Container Ownership
Modules can be disabled and re-enabled at runtime inside Customization Studio without restarting ISLAND. Accordingly, `ShutdownAsync` detaches event listeners and stops background loops via `Stop()` / `StopListening()` while preserving DI-owned singleton lifetimes (`HttpClient`, `SemaphoreSlim`, locks) until final `ServiceProvider.DisposeAsync()` on application exit.

### Non-Stealing Focus (`WS_EX_NOACTIVATE` + `WM_MOUSEACTIVATE`)
Expanding or clicking buttons on the Dynamic Island must never pull keyboard focus away from the user's active game, IDE, or browser unless the user explicitly interacts with a text-entry control. `IslandWindow` sets `ShowActivated="False"` and applies `WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW`, returning `MA_NOACTIVATE` on `WM_MOUSEACTIVATE` by default.

### Animation Without `SetWindowPos` Jitter
Animating an `HWND`'s Win32 bounds per frame causes flicker and heavy DWM recomposition on modest hardware. Instead, `IslandWindow` sizes its transparent layered host bounds to the current maximum expanded envelope plus shadow margin whenever layout settings or monitors change, while animating the inner `Border` width, height, corner radius, and opacity smoothly in WPF. Alpha-0 areas outside the rendered pill pass mouse input through to desktop windows underneath.

### Per-Monitor DPI & Multi-Display Correctness
`App.manifest` declares `PerMonitorV2` DPI awareness. Monitor bounds and work areas are resolved in physical pixels and divided by each monitor's exact effective DPI (`dpi / 96.0`) rather than relying on the primary screen or stale visual transforms.
