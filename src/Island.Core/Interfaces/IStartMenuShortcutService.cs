namespace Island.Core.Interfaces;

/// <summary>
/// Manages ISLAND's user-scoped Windows Start Menu shortcut.
/// </summary>
public interface IStartMenuShortcutService
{
    string ShortcutPath { get; }
    bool IsEnabled { get; }
    (bool Success, string? ErrorMessage) SetEnabled(bool enabled);
}
