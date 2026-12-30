namespace Island.Core.Interfaces;

/// <summary>
/// Coordinates opening secondary application windows without coupling ViewModels to concrete Window types.
/// </summary>
public interface IAppWindowCoordinator
{
    void ShowSettings(string? initialSection = null);
    void ShowOnboarding();
}
