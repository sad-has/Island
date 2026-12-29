namespace Island.Core.Interfaces;

/// <summary>
/// Manages the native Windows notification area (system tray) icon and click events.
/// </summary>
public interface ITrayIconService : IDisposable
{
    void Initialize(nint ownerHwnd);
    void UpdateTooltip(string tooltip);
    event EventHandler? LeftClicked;
    event EventHandler? RightClicked;
}
