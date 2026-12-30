namespace Island.Core.Modules;

/// <summary>
/// Tracks registered modules and manages their initialization and shutdown lifecycles.
/// </summary>
public interface IModuleRegistry
{
    IReadOnlyList<ModuleRegistrationEntry> Entries { get; }
    void Register(IIslandModule module);
    void RegisterServices(Microsoft.Extensions.DependencyInjection.IServiceCollection services);
    Task InitializeEnabledModulesAsync(
        IServiceProvider serviceProvider,
        IReadOnlyCollection<string>? enabledModuleIds,
        IReadOnlyCollection<string>? disabledModuleIds = null,
        CancellationToken cancellationToken = default);
    Task SetModuleEnabledAsync(string moduleId, bool enabled, IServiceProvider serviceProvider, CancellationToken cancellationToken = default);
    Task ShutdownAllAsync(CancellationToken cancellationToken = default);
    event EventHandler? ModulesChanged;
}

/// <summary>
/// Runtime status entry for a registered module.
/// </summary>
public sealed class ModuleRegistrationEntry(IIslandModule module)
{
    public IIslandModule Module { get; } = module;
    public ModuleDescriptor Descriptor => Module.Descriptor;
    public ModuleLifecycleState State { get; internal set; } = ModuleLifecycleState.Registered;
    public Exception? LastError { get; internal set; }
}
