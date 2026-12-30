using System.Windows.Interop;
using Island.Core.Interfaces;
using Island.Core.Models;
using Island.Infrastructure.Interop;
using Microsoft.Extensions.Logging;

namespace Island.Infrastructure.Windowing;

/// <summary>
/// Applies Win32 tool-window, non-activating, topmost, and physical-pixel positioning behavior.
/// </summary>
public sealed class Win32WindowInteropService : IWindowInteropService, IDisposable
{
    private readonly ILogger<Win32WindowInteropService> _logger;
    private HwndSource? _hwndSource;
    private bool _allowActivation;

    public Win32WindowInteropService(ILogger<Win32WindowInteropService> logger)
    {
        _logger = logger;
    }

    public void ConfigureAsIslandWindow(nint hwnd)
    {
        if (hwnd == nint.Zero)
        {
            return;
        }

        var exStyle = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE);
        exStyle |= NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE;
        exStyle &= ~NativeMethods.WS_EX_APPWINDOW;
        NativeMethods.SetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE, exStyle);

        var excludeFromPeek = 1;
        _ = NativeMethods.DwmSetWindowAttribute(
            hwnd,
            NativeMethods.DWMWA_EXCLUDED_FROM_PEEK,
            ref excludeFromPeek,
            sizeof(int));

        _hwndSource = HwndSource.FromHwnd(hwnd);
        _hwndSource?.AddHook(WndProc);

        EnsureTopmost(hwnd);
    }

    public void ConfigureStandardWindowTheme(nint hwnd, bool isDarkTheme)
    {
        if (hwnd == nint.Zero)
        {
            return;
        }

        var useDark = isDarkTheme ? 1 : 0;
        var hr = NativeMethods.DwmSetWindowAttribute(
            hwnd,
            NativeMethods.DWMWA_USE_IMMUTABLE_DARK_MODE,
            ref useDark,
            sizeof(int));

        if (hr != 0)
        {
            _ = NativeMethods.DwmSetWindowAttribute(
                hwnd,
                NativeMethods.DWMWA_USE_IMMUTABLE_DARK_MODE_BEFORE_20H1,
                ref useDark,
                sizeof(int));
        }
    }

    public void SetAllowActivation(nint hwnd, bool allowActivation)
    {
        _allowActivation = allowActivation;
        if (hwnd == nint.Zero)
        {
            return;
        }

        var exStyle = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE);
        if (allowActivation)
        {
            exStyle &= ~NativeMethods.WS_EX_NOACTIVATE;
        }
        else
        {
            exStyle |= NativeMethods.WS_EX_NOACTIVATE;
        }

        NativeMethods.SetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE, exStyle);
    }

    public void BringToForegroundForMenu(nint hwnd)
    {
        if (hwnd == nint.Zero)
        {
            return;
        }

        NativeMethods.SetForegroundWindow(hwnd);
    }

    public void PositionWindow(nint hwnd, IslandWindowPlacement placement)
    {
        if (hwnd == nint.Zero)
        {
            return;
        }

        var ok = NativeMethods.SetWindowPos(
            hwnd,
            NativeMethods.HWND_TOPMOST,
            placement.PhysicalX,
            placement.PhysicalY,
            placement.PhysicalWidth,
            placement.PhysicalHeight,
            NativeMethods.SWP_NOACTIVATE);

        if (!ok)
        {
            _logger.LogDebug("SetWindowPos returned false while positioning island window.");
        }
    }

    public void EnsureTopmost(nint hwnd)
    {
        if (hwnd == nint.Zero)
        {
            return;
        }

        NativeMethods.SetWindowPos(
            hwnd,
            NativeMethods.HWND_TOPMOST,
            0,
            0,
            0,
            0,
            NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
    }

    public bool IsSystemReducedMotionEnabled()
    {
        if (NativeMethods.SystemParametersInfoW(NativeMethods.SPI_GETCLIENTAREAANIMATION, 0, out var animationsEnabled, 0))
        {
            return !animationsEnabled;
        }

        return false;
    }

    private nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (msg == NativeMethods.WM_MOUSEACTIVATE && !_allowActivation)
        {
            handled = true;
            return NativeMethods.MA_NOACTIVATE;
        }

        return nint.Zero;
    }

    public void Dispose()
    {
        _hwndSource?.RemoveHook(WndProc);
        _hwndSource = null;
    }
}
