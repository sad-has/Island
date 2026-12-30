namespace Island.Core.Models;

/// <summary>
/// Kinds of configurable quick actions supported by ISLAND.
/// </summary>
public enum QuickActionKind
{
    Application = 0,
    Folder = 1,
    WindowsSettings = 2,
    KeyboardShortcut = 3
}

/// <summary>
/// User-configurable shortcut item in the Quick Actions module.
/// </summary>
public sealed class QuickActionShortcut
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Label { get; set; } = string.Empty;
    public QuickActionKind Kind { get; set; } = QuickActionKind.Application;
    public string Target { get; set; } = string.Empty;
    public string? Arguments { get; set; }

    public QuickActionShortcut Clone() => new()
    {
        Id = Id,
        Label = Label,
        Kind = Kind,
        Target = Target,
        Arguments = Arguments
    };
}
