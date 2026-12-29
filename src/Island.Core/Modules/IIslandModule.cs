using Microsoft.Extensions.DependencyInjection;

namespace Island.Core.Modules;

/// <summary>
/// Contract implemented by independent ISLAND modules to register services and manage lifecycle.
/// </summary>
public interface IIslandModule
{
    ModuleDescriptor Descriptor { get; }

    void RegisterServices(IServiceCollection services);

    Task InitializeAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken = default);

    Task ShutdownAsync(CancellationToken cancellationToken = default);
}
