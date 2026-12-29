namespace Island.Core.Modules;

/// <summary>
/// Lifecycle state of an ISLAND feature module.
/// </summary>
public enum ModuleLifecycleState
{
    Registered = 0,
    Initializing = 1,
    Active = 2,
    Stopped = 3,
    Faulted = 4
}
