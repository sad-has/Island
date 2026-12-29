using Microsoft.Extensions.DependencyInjection;

namespace Island.Core.Modules;

/// <summary>
/// Default thread-safe module registry that isolates individual module initialization/shutdown failures.
/// </summary>
public sealed class ModuleRegistry : IModuleRegistry
{
    private readonly List<ModuleRegistrationEntry> _entries = [];
    private readonly Lock _gate = new();

    public IReadOnlyList<ModuleRegistrationEntry> Entries
    {
        get
        {
            lock (_gate)
            {
                return _entries.ToArray();
            }
        }
    }

    public event EventHandler? ModulesChanged;

    public void Register(IIslandModule module)
    {
        ArgumentNullException.ThrowIfNull(module);

        lock (_gate)
        {
            if (_entries.Any(e => string.Equals(e.Descriptor.Id, module.Descriptor.Id, StringComparison.OrdinalIgnoreCase)))
            {
                throw new InvalidOperationException($"A module with id '{module.Descriptor.Id}' is already registered.");
            }

            _entries.Add(new ModuleRegistrationEntry(module));
            _entries.Sort((a, b) => a.Descriptor.DefaultOrder.CompareTo(b.Descriptor.DefaultOrder));
        }

        ModulesChanged?.Invoke(this, EventArgs.Empty);
    }

    public void RegisterServices(IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        foreach (var entry in Entries)
        {
            entry.Module.RegisterServices(services);
        }
    }

    public async Task InitializeEnabledModulesAsync(
        IServiceProvider serviceProvider,
        IReadOnlyCollection<string>? enabledModuleIds,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(serviceProvider);

        var enabledSet = enabledModuleIds is { Count: > 0 }
            ? new HashSet<string>(enabledModuleIds, StringComparer.OrdinalIgnoreCase)
            : null;

        foreach (var entry in Entries)
        {
            var shouldEnable = enabledSet is not null
                ? enabledSet.Contains(entry.Descriptor.Id)
                : entry.Descriptor.EnabledByDefault;

            if (!shouldEnable)
            {
                continue;
            }

            entry.State = ModuleLifecycleState.Initializing;
            entry.LastError = null;
            ModulesChanged?.Invoke(this, EventArgs.Empty);

            try
            {
                await entry.Module.InitializeAsync(serviceProvider, cancellationToken).ConfigureAwait(false);
                entry.State = ModuleLifecycleState.Active;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                entry.State = ModuleLifecycleState.Faulted;
                entry.LastError = ex;
            }

            ModulesChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public async Task ShutdownAllAsync(CancellationToken cancellationToken = default)
    {
        var activeEntries = Entries
            .Where(e => e.State == ModuleLifecycleState.Active)
            .Reverse()
            .ToArray();

        foreach (var entry in activeEntries)
        {
            try
            {
                await entry.Module.ShutdownAsync(cancellationToken).ConfigureAwait(false);
                entry.State = ModuleLifecycleState.Stopped;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                entry.State = ModuleLifecycleState.Faulted;
                entry.LastError = ex;
            }
        }

        ModulesChanged?.Invoke(this, EventArgs.Empty);
    }
}
