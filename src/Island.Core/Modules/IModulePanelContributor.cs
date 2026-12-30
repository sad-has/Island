using Island.Core.Models;

namespace Island.Core.Modules;

/// <summary>
/// Implemented by modules that contribute an interactive navigation tab and panel ViewModel inside the expanded Island.
/// </summary>
public interface IModulePanelContributor
{
    ModuleNavigationTab NavigationTab { get; }

    object CreatePanelViewModel(IServiceProvider serviceProvider);

    /// <summary>
    /// Optional pack/resource dictionary URI registering DataTemplates for this module's ViewModel.
    /// </summary>
    Uri? ResourceDictionaryUri => null;

    /// <summary>
    /// Optional concise summary badge shown in the Overview tab when this module is active.
    /// </summary>
    string? GetOverviewBadge() => null;

    /// <summary>
    /// Notifies the module when its panel becomes active or hidden so polling intervals can throttle cleanly.
    /// </summary>
    void OnPanelVisibilityChanged(bool isVisible) { }
}
