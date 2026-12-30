namespace Island.Core.Interfaces;

/// <summary>
/// Manages launching ISLAND automatically when the current Windows user signs in.
/// </summary>
public interface IStartupService
{
    bool IsEnabled { get; }
    (bool Success, string? ErrorMessage) SetEnabled(bool enabled);
}
