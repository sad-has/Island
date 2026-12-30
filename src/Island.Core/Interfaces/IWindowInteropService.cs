using Island.Core.Models;

namespace Island.Core.Interfaces;

/// <summary>
/// Abstracts native Win32 window styling, non-activating behavior, Z-order, and physical placement.
/// </summary>
public interface IWindowInteropService
{
    void ConfigureAsIslandWindow(nint hwnd);
    void ConfigureStandardWindowTheme(nint hwnd, bool isDarkTheme);
    void SetAllowActivation(nint hwnd, bool allowActivation);
    void BringToForegroundForMenu(nint hwnd);
    void PositionWindow(nint hwnd, IslandWindowPlacement placement);
    void EnsureTopmost(nint hwnd);
    bool IsSystemReducedMotionEnabled();
}
