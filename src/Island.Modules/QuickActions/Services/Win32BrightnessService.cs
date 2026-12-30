using System.Management;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;

namespace Island.Modules.QuickActions.Services;

/// <summary>
/// Controls display brightness using WMI for internal panels and dxva2 DDC/CI for compatible external monitors.
/// Honestly reports unsupported hardware rather than faking a slider.
/// </summary>
public sealed class Win32BrightnessService : IBrightnessService
{
    private readonly ILogger<Win32BrightnessService> _logger;

    public bool IsSupported => GetBrightnessPercent().HasValue;

    public Win32BrightnessService(ILogger<Win32BrightnessService> logger)
    {
        _logger = logger;
    }

    public int? GetBrightnessPercent()
    {
        if (TryGetWmiBrightness(out var wmiVal))
        {
            return wmiVal;
        }

        if (TryGetDdcBrightness(out var ddcVal))
        {
            return ddcVal;
        }

        return null;
    }

    public bool SetBrightnessPercent(int percent)
    {
        var clamped = Math.Clamp(percent, 0, 100);
        if (TrySetWmiBrightness((byte)clamped))
        {
            return true;
        }

        return TrySetDdcBrightness((uint)clamped);
    }

    private bool TryGetWmiBrightness(out int level)
    {
        level = 0;
        try
        {
            using var searcher = new ManagementObjectSearcher(new ManagementScope(@"\\.\root\WMI"), new SelectQuery("WmiMonitorBrightness"));
            using var results = searcher.Get();
            foreach (ManagementObject obj in results)
            {
                if (obj["CurrentBrightness"] is byte current)
                {
                    level = current;
                    return true;
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "WMI brightness unavailable on this display.");
        }

        return false;
    }

    private bool TrySetWmiBrightness(byte level)
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(new ManagementScope(@"\\.\root\WMI"), new SelectQuery("WmiMonitorBrightnessMethods"));
            using var results = searcher.Get();
            foreach (ManagementObject obj in results)
            {
                obj.InvokeMethod("WmiSetBrightness", [1u, level]);
                return true;
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "WMI SetBrightness unavailable.");
        }

        return false;
    }

    private bool TryGetDdcBrightness(out int percent)
    {
        percent = 0;
        try
        {
            var hMon = MonitorFromPoint(new POINT { X = 1, Y = 1 }, 1 /* MONITOR_DEFAULTTOPRIMARY */);
            if (hMon == nint.Zero || !GetNumberOfPhysicalMonitorsFromHMONITOR(hMon, out var count) || count == 0)
            {
                return false;
            }

            var monitors = new PHYSICAL_MONITOR[count];
            if (!GetPhysicalMonitorsFromHMONITOR(hMon, count, monitors))
            {
                return false;
            }

            try
            {
                if (GetMonitorBrightness(monitors[0].hPhysicalMonitor, out var min, out var cur, out var max) && max > min)
                {
                    percent = (int)Math.Round((cur - min) * 100.0 / (max - min));
                    return true;
                }
            }
            finally
            {
                DestroyPhysicalMonitors(count, monitors);
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "DDC/CI brightness unavailable.");
        }

        return false;
    }

    private bool TrySetDdcBrightness(uint percent)
    {
        try
        {
            var hMon = MonitorFromPoint(new POINT { X = 1, Y = 1 }, 1);
            if (hMon == nint.Zero || !GetNumberOfPhysicalMonitorsFromHMONITOR(hMon, out var count) || count == 0)
            {
                return false;
            }

            var monitors = new PHYSICAL_MONITOR[count];
            if (!GetPhysicalMonitorsFromHMONITOR(hMon, count, monitors))
            {
                return false;
            }

            try
            {
                if (GetMonitorBrightness(monitors[0].hPhysicalMonitor, out var min, out _, out var max) && max >= min)
                {
                    var target = min + (uint)Math.Round(percent / 100.0 * (max - min));
                    return SetMonitorBrightness(monitors[0].hPhysicalMonitor, target);
                }
            }
            finally
            {
                DestroyPhysicalMonitors(count, monitors);
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "DDC/CI SetMonitorBrightness unavailable.");
        }

        return false;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X, Y; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct PHYSICAL_MONITOR
    {
        public nint hPhysicalMonitor;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string szPhysicalMonitorDescription;
    }

    [DllImport("user32.dll")]
    private static extern nint MonitorFromPoint(POINT pt, uint dwFlags);

    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(nint hMonitor, out uint pdwNumberOfPhysicalMonitors);

    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetPhysicalMonitorsFromHMONITOR(nint hMonitor, uint dwPhysicalMonitorArraySize, [Out] PHYSICAL_MONITOR[] pPhysicalMonitorArray);

    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyPhysicalMonitors(uint dwPhysicalMonitorArraySize, PHYSICAL_MONITOR[] pPhysicalMonitorArray);

    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorBrightness(nint hMonitor, out uint pdwMinimumBrightness, out uint pdwCurrentBrightness, out uint pdwMaximumBrightness);

    [DllImport("dxva2.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetMonitorBrightness(nint hMonitor, uint dwNewBrightness);
}
