# Module Development Guide

ISLAND uses a decoupled module contract (`IIslandModule` + optional `IModulePanelContributor`) so new desktop widgets and integrations can be developed, tested, enabled/disabled at runtime, and ordered independently without modifying shell code.

## Core Contracts

### 1. `IIslandModule` (`Island.Core.Modules`)

Every feature module implements `IIslandModule`:

- `ModuleDescriptor Descriptor`: Stable lowercase ID (e.g., `"pomodoro"`), display name, short description, version string, default tab order integer, and `EnabledByDefault`.
- `void RegisterServices(IServiceCollection services)`: Registers module-scoped or singleton services, ViewModels, and `IModulePanelContributor` (if UI is provided).
- `Task InitializeAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken = default)`: Starts listeners/timers cleanly when enabled.
- `Task ShutdownAsync(CancellationToken cancellationToken = default)`: Stops listeners/timers **without** destroying DI-owned singletons (so the user can re-enable the module at runtime in Customization Studio without restarting the app).

### 2. `IModulePanelContributor` (`Island.Core.Modules`)

Modules that expose an interactive tab and Overview status chip inside `IslandWindow` also implement `IModulePanelContributor`:

- `ModuleNavigationTab NavigationTab`: Tab `Id` (matching `Descriptor.Id`), short `Label`, minimal SVG `IconGeometry`, sort `Order`, and `IsModuleBacked = true`.
- `Uri? ResourceDictionaryUri`: Pack URI to a WPF `ResourceDictionary` mapping your ViewModel type to its XAML `UserControl` (`<DataTemplate DataType="{x:Type vm:MyModuleViewModel}">`).
- `object CreatePanelViewModel(IServiceProvider serviceProvider)`: Resolves the panel's ViewModel when the shell builds module tabs.
- `string? GetOverviewBadge()`: Optional short status string shown on the Overview dashboard (e.g., `"24:59 Focus"`). Return `null` to omit.
- `void OnPanelVisibilityChanged(bool isVisible)`: Pause expensive visual refreshes when your tab or the Island is hidden.

## Step-by-Step: Adding a Module

1. **Create Class Library Project** under `src/Island.Modules/<ModuleName>/`:
   - Set `<TargetFramework>net10.0-windows</TargetFramework>` (or `net10.0-windows10.0.19041.0` if WinRT APIs are needed) and `<UseWPF>true</UseWPF>`.
   - Reference `..\..\Island.Core\Island.Core.csproj` and optionally `..\..\Island.UI\Island.UI.csproj` (to reuse `WidgetCard`, `EmptyStateView`, `ErrorStateView`, and converters).
2. **Add DataTemplate Mapping** (`Views/<ModuleName>Templates.xaml`):
   ```xml
   <ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                       xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                       xmlns:vm="clr-namespace:Island.Modules.Example.ViewModels"
                       xmlns:views="clr-namespace:Island.Modules.Example.Views">
     <DataTemplate DataType="{x:Type vm:ExampleModuleViewModel}">
       <views:ExampleModuleView />
     </DataTemplate>
   </ResourceDictionary>
   ```
3. **Use Focus/Activity & Notification Services Safely**:
   - Inject `IActivityCoordinator` to surface compact top-pill Focus/Activity indicators without taking over the screen.
   - Inject `INotificationFeedService` to post deduplicated user notifications respecting configured durations.
   - Inject `ISettingsService` to read user preferences and follow theme/density tokens (`{DynamicResource IslandCardBrush}`, etc.).
   - Marshal any background thread events onto `Application.Current?.Dispatcher` before touching WPF-bound `ObservableCollection`s.
4. **Register in Composition Root** (`src/Island.App/App.xaml.cs` and `Island.App.csproj`):
   Add a `<ProjectReference>` in `Island.App.csproj` and register an instance on `ModuleRegistry` inside `ConfigureServices`:
   ```csharp
   moduleRegistry.Register(new ExampleModule());
   ```
5. **Write Tests**:
   Add unit tests for your service logic and stop/restart lifecycle tests under `tests/Island.Modules.Tests/`.
