using System.Runtime.InteropServices;
using Island.Core.Interfaces;
using Island.Core.Models;
using Island.Infrastructure.Interop;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;

namespace Island.Infrastructure.Display;

/// <summary>
/// Win32 implementation of <see cref="IDisplayService"/> using EnumDisplayMonitors and SHCore per-monitor DPI.
/// </summary>
public sealed class Win32DisplayService : IDisplayService
{
    private readonly ILogger<Win32DisplayService> _logger;
    private bool _disposed;

    public event EventHandler? DisplaysChanged;

    public Win32DisplayService(ILogger<Win32DisplayService> logger)
    {
        _logger = logger;
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
    }

    public IReadOnlyList<DisplayMonitorInfo> GetMonitors()
    {
        var monitors = new List<DisplayMonitorInfo>();
        var index = 0;

        bool Callback(nint hMonitor, nint hdcMonitor, ref NativeMethods.RECT lprcMonitor, nint dwData)
        {
            var info = new NativeMethods.MONITORINFOEXW
            {
                cbSize = (uint)Marshal.SizeOf<NativeMethods.MONITORINFOEXW>()
            };

            if (!NativeMethods.GetMonitorInfoW(hMonitor, ref info))
            {
                return true;
            }

            index++;
            var isPrimary = (info.dwFlags & NativeMethods.MONITORINFOF_PRIMARY) != 0;
            var (dpiX, dpiY) = QueryEffectiveDpi(hMonitor);

            var bounds = ToPixelRect(info.rcMonitor);
            var workArea = ToPixelRect(info.rcWork);
            var deviceName = string.IsNullOrWhiteSpace(info.szDevice) ? $"DISPLAY{index}" : info.szDevice;
            var friendlyName = isPrimary ? $"Display {index} (Primary)" : $"Display {index}";

            monitors.Add(new DisplayMonitorInfo(
                DeviceName: deviceName,
                FriendlyName: friendlyName,
                IsPrimary: isPrimary,
                Bounds: bounds,
                WorkArea: workArea,
                DpiX: dpiX,
                DpiY: dpiY));

            return true;
        }

        if (!NativeMethods.EnumDisplayMonitors(nint.Zero, nint.Zero, Callback, nint.Zero))
        {
            _logger.LogWarning("EnumDisplayMonitors failed with error {ErrorCode}.", Marshal.GetLastWin32Error());
        }

        // Order primary first for predictable index 0 fallback.
        return monitors
            .OrderByDescending(m => m.IsPrimary)
            .ThenBy(m => m.Bounds.Left)
            .ToArray();
    }

    public DisplayMonitorInfo GetTargetMonitor(string? preferredDeviceName)
    {
        var monitors = GetMonitors();
        if (monitors.Count == 0)
        {
            return new DisplayMonitorInfo(
                "PRIMARY",
                "Primary Display",
                true,
                new PixelRect(0, 0, 1920, 1080),
                new PixelRect(0, 0, 1920, 1040),
                96,
                96);
        }

        if (!string.IsNullOrWhiteSpace(preferredDeviceName))
        {
            var matched = monitors.FirstOrDefault(m =>
                string.Equals(m.DeviceName, preferredDeviceName, StringComparison.OrdinalIgnoreCase));
            if (matched is not null)
            {
                return matched;
            }
        }

        return monitors.FirstOrDefault(m => m.IsPrimary) ?? monitors[0];
    }

    public DisplayMonitorInfo? GetNextMonitor(string? currentDeviceName)
    {
        var monitors = GetMonitors();
        if (monitors.Count <= 1)
        {
            return null;
        }

        var currentIndex = -1;
        if (!string.IsNullOrWhiteSpace(currentDeviceName))
        {
            for (var i = 0; i < monitors.Count; i++)
            {
                if (string.Equals(monitors[i].DeviceName, currentDeviceName, StringComparison.OrdinalIgnoreCase))
                {
                    currentIndex = i;
                    break;
                }
            }
        }

        if (currentIndex < 0)
        {
            currentIndex = 0;
        }

        var nextIndex = (currentIndex + 1) % monitors.Count;
        return monitors[nextIndex];
    }

    private (double DpiX, double DpiY) QueryEffectiveDpi(nint hMonitor)
    {
        try
        {
            var hr = NativeMethods.GetDpiForMonitor(hMonitor, NativeMethods.MDT_EFFECTIVE_DPI, out var dpiX, out var dpiY);
            if (hr == 0 && dpiX > 0 && dpiY > 0)
            {
                return (dpiX, dpiY);
            }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            _logger.LogDebug(ex, "SHCore GetDpiForMonitor unavailable; falling back to 96 DPI.");
        }

        return (96.0, 96.0);
    }

    private static PixelRect ToPixelRect(NativeMethods.RECT r) =>
        new(r.Left, r.Top, Math.Max(0, r.Right - r.Left), Math.Max(0, r.Bottom - r.Top));

    private void OnDisplaySettingsChanged(object? sender, EventArgs e)
    {
        DisplaysChanged?.Invoke(this, EventArgs.Empty);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        _disposed = true;
    }
}
