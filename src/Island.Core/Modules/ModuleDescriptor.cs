namespace Island.Core.Modules;

/// <summary>
/// Static metadata describing a feature module.
/// </summary>
public sealed record ModuleDescriptor(
    string Id,
    string DisplayName,
    string Description,
    string Version,
    int DefaultOrder = 100,
    bool EnabledByDefault = true);
