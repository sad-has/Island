namespace Island.Core.Models;

/// <summary>
/// Represents a navigation tab inside the expanded Dynamic Island panel.
/// </summary>
public sealed record ModuleNavigationTab(
    string Id,
    string Label,
    string IconGeometry,
    int Order = 0,
    bool IsModuleBacked = false);
