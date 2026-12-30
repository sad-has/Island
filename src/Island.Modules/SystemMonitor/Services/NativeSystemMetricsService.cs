using System.IO;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using Island.Core.Interfaces;
using Island.Core.Models;
using Island.Modules.SystemMonitor.Models;
using LibreHardwareMonitor.Hardware;
using Microsoft.Extensions.Logging;

namespace Island.Modules.SystemMonitor.Services;

/// <summary>
/// Low-overhead native Win32 system monitor with optional non-admin LibreHardwareMonitor GPU/temperature support.
/// </summary>
public sealed class NativeSystemMetricsService : ISystemMetricsService
{
    private readonly ISettingsService _settingsService;
    private readonly ILogger<NativeSystemMetricsService> _logger;
    private readonly Lock _sampleGate = new();

    private ulong _prevIdle;
    private ulong _prevKernel;
    private ulong _prevUser;
    private bool _hasPrevCpu;

    private long _prevRxBytes;
    private long _prevTxBytes;
    private DateTimeOffset _prevNetTime;
    private bool _hasPrevNet;

    private Computer? _hardwareComputer;
    private CancellationTokenSource? _loopCts;
    private Task? _loopTask;
    private bool _highFrequency;
    private bool _disposed;

    public SystemMetricsSnapshot? Latest { get; private set; }

    public event EventHandler<SystemMetricsSnapshot>? MetricsUpdated;

    public NativeSystemMetricsService(ISettingsService settingsService, ILogger<NativeSystemMetricsService> logger)
    {
        _settingsService = settingsService;
        _logger = logger;
        _settingsService.SettingsChanged += OnSettingsChanged;
    }

    public void Start()
    {
        if (_loopTask is not null || _disposed)
        {
            return;
        }

        _loopCts = new CancellationTokenSource();
        var token = _loopCts.Token;

        _loopTask = Task.Run(async () =>
        {
            // Seed baseline deltas first
            _ = await SampleNowAsync(token).ConfigureAwait(false);
            await Task.Delay(500, token).ConfigureAwait(false);
            var first = await SampleNowAsync(token).ConfigureAwait(false);
            MetricsUpdated?.Invoke(this, first);

            while (!token.IsCancellationRequested)
            {
                var baseSeconds = Math.Clamp(_settingsService.Current.SystemMonitorRefreshSeconds, 1, 30);
                var interval = _highFrequency
                    ? TimeSpan.FromSeconds(baseSeconds)
                    : TimeSpan.FromSeconds(Math.Max(baseSeconds * 6, 15));

                try
                {
                    await Task.Delay(interval, token).ConfigureAwait(false);
                    var sample = await SampleNowAsync(token).ConfigureAwait(false);
                    MetricsUpdated?.Invoke(this, sample);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogDebug(ex, "System monitor sampling cycle error.");
                }
            }
        }, token);
    }

    public void SetActivePollingRate(bool highFrequency)
    {
        var changedToActive = !_highFrequency && highFrequency;
        _highFrequency = highFrequency;
        if (changedToActive && !_disposed)
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    var sample = await SampleNowAsync().ConfigureAwait(false);
                    MetricsUpdated?.Invoke(this, sample);
                }
                catch
                {
                    // Ignore transient cancellation on shutdown.
                }
            });
        }
    }

    public void Stop()
    {
        _loopCts?.Cancel();
        _loopCts?.Dispose();
        _loopCts = null;
        _loopTask = null;
        lock (_sampleGate)
        {
            CloseHardwareComputer();
        }
    }

    public Task<SystemMetricsSnapshot> SampleNowAsync(CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            lock (_sampleGate)
            {
                var cpu = SampleCpuPercent();
                var (ramPct, ramUsedGb, ramTotalGb) = SampleMemory();
                var (diskPct, diskSummary) = SampleSystemDisk();
                var battery = SampleBattery();
                var (downKbps, upKbps) = SampleNetworkKbps();
                var (gpuPct, cpuTemp, gpuTemp) = SampleOptionalHardwareSensors();
                var uptime = TimeSpan.FromMilliseconds(Environment.TickCount64);

                var snapshot = new SystemMetricsSnapshot(
                    CpuPercent: cpu,
                    RamPercent: ramPct,
                    RamUsedGb: ramUsedGb,
                    RamTotalGb: ramTotalGb,
                    GpuPercent: gpuPct,
                    CpuTemperatureC: cpuTemp,
                    GpuTemperatureC: gpuTemp,
                    DiskPercent: diskPct,
                    DiskSummary: diskSummary,
                    BatterySummary: battery,
                    NetworkDownKbps: downKbps,
                    NetworkUpKbps: upKbps,
                    Uptime: uptime,
                    CapturedAt: DateTimeOffset.UtcNow);

                Latest = snapshot;
                return snapshot;
            }
        }, cancellationToken);
    }

    private double SampleCpuPercent()
    {
        if (!GetSystemTimes(out var idleFt, out var kernelFt, out var userFt))
        {
            return 0;
        }

        var idle = ToUInt64(idleFt);
        var kernel = ToUInt64(kernelFt);
        var user = ToUInt64(userFt);

        if (!_hasPrevCpu)
        {
            _prevIdle = idle;
            _prevKernel = kernel;
            _prevUser = user;
            _hasPrevCpu = true;
            return 0;
        }

        var idleDelta = idle - _prevIdle;
        var kernelDelta = kernel - _prevKernel;
        var userDelta = user - _prevUser;

        _prevIdle = idle;
        _prevKernel = kernel;
        _prevUser = user;

        var total = kernelDelta + userDelta;
        if (total == 0)
        {
            return 0;
        }

        var busy = total - idleDelta;
        return Math.Round(Math.Clamp(busy * 100.0 / total, 0, 100), 1);
    }

    private static (double Percent, double UsedGb, double TotalGb) SampleMemory()
    {
        var mem = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
        if (!GlobalMemoryStatusEx(ref mem) || mem.ullTotalPhys == 0)
        {
            return (0, 0, 0);
        }

        const double bytesPerGb = 1024.0 * 1024.0 * 1024.0;
        var totalGb = mem.ullTotalPhys / bytesPerGb;
        var usedBytes = mem.ullTotalPhys - mem.ullAvailPhys;
        var usedGb = usedBytes / bytesPerGb;
        var pct = usedBytes * 100.0 / mem.ullTotalPhys;
        return (Math.Round(pct, 1), Math.Round(usedGb, 1), Math.Round(totalGb, 1));
    }

    private static (double Percent, string Summary) SampleSystemDisk()
    {
        try
        {
            var root = Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";
            var drive = new DriveInfo(root);
            if (!drive.IsReady || drive.TotalSize == 0)
            {
                return (0, "Unavailable");
            }

            const double gb = 1024.0 * 1024.0 * 1024.0;
            var totalGb = drive.TotalSize / gb;
            var usedGb = (drive.TotalSize - drive.AvailableFreeSpace) / gb;
            var pct = Math.Round(usedGb * 100.0 / totalGb, 0);
            var letter = drive.Name.TrimEnd('\\');
            return (pct, $"{letter} {pct:F0}% ({usedGb:F0}/{totalGb:F0} GB)");
        }
        catch
        {
            return (0, "Unavailable");
        }
    }

    private static string SampleBattery()
    {
        if (!GetSystemPowerStatus(out var status))
        {
            return "Unavailable";
        }

        if ((status.BatteryFlag & 128) != 0)
        {
            return "AC • No Battery";
        }

        if (status.BatteryLifePercent == 255)
        {
            return "Unavailable";
        }

        var acText = status.ACLineStatus == 1 ? "Charging/AC" : "On Battery";
        if (status.BatteryLifeTime > 0 && status.ACLineStatus == 0)
        {
            var mins = status.BatteryLifeTime / 60;
            var timeLeft = mins >= 60 ? $"{mins / 60}h {mins % 60}m" : $"{mins}m";
            return $"{status.BatteryLifePercent}% • {acText} ({timeLeft})";
        }

        return $"{status.BatteryLifePercent}% • {acText}";
    }

    private (double DownKbps, double UpKbps) SampleNetworkKbps()
    {
        try
        {
            long rx = 0;
            long tx = 0;
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up ||
                    nic.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
                {
                    continue;
                }

                var stats = nic.GetIPStatistics();
                rx += stats.BytesReceived;
                tx += stats.BytesSent;
            }

            var now = DateTimeOffset.UtcNow;
            if (!_hasPrevNet)
            {
                _prevRxBytes = rx;
                _prevTxBytes = tx;
                _prevNetTime = now;
                _hasPrevNet = true;
                return (0, 0);
            }

            var seconds = (now - _prevNetTime).TotalSeconds;
            if (seconds <= 0.05)
            {
                return (0, 0);
            }

            var downKbps = Math.Max(0, (rx - _prevRxBytes) / seconds / 1024.0);
            var upKbps = Math.Max(0, (tx - _prevTxBytes) / seconds / 1024.0);

            _prevRxBytes = rx;
            _prevTxBytes = tx;
            _prevNetTime = now;
            return (Math.Round(downKbps, 1), Math.Round(upKbps, 1));
        }
        catch
        {
            return (0, 0);
        }
    }

    private (double? GpuPercent, double? CpuTempC, double? GpuTempC) SampleOptionalHardwareSensors()
    {
        if (!_settingsService.Current.EnableHardwareSensors)
        {
            CloseHardwareComputer();
            return (null, null, null);
        }

        try
        {
            if (_hardwareComputer is null)
            {
                _hardwareComputer = new Computer
                {
                    IsCpuEnabled = true,
                    IsGpuEnabled = true
                };
                _hardwareComputer.Open();
            }

            double? gpuPercent = null;
            double? cpuTemp = null;
            double? gpuTemp = null;

            foreach (var hw in _hardwareComputer.Hardware)
            {
                hw.Update();

                if (hw.HardwareType == HardwareType.Cpu)
                {
                    var tempSensor = hw.Sensors.FirstOrDefault(s =>
                        s.SensorType == SensorType.Temperature &&
                        s.Value.HasValue &&
                        (s.Name.Contains("Package", StringComparison.OrdinalIgnoreCase) ||
                         s.Name.Contains("Tctl", StringComparison.OrdinalIgnoreCase) ||
                         s.Name.Contains("Core", StringComparison.OrdinalIgnoreCase)));

                    if (tempSensor?.Value is { } tVal && tVal > 0 && tVal < 130)
                    {
                        cpuTemp = Math.Round(tVal, 1);
                    }
                }
                else if (hw.HardwareType is HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel)
                {
                    var loadSensor = hw.Sensors.FirstOrDefault(s =>
                        s.SensorType == SensorType.Load &&
                        s.Value.HasValue &&
                        s.Name.Contains("Core", StringComparison.OrdinalIgnoreCase))
                        ?? hw.Sensors.FirstOrDefault(s => s.SensorType == SensorType.Load && s.Value.HasValue);

                    if (loadSensor?.Value is { } gLoad)
                    {
                        gpuPercent = Math.Round(Math.Clamp(gLoad, 0, 100), 1);
                    }

                    var gpuTempSensor = hw.Sensors.FirstOrDefault(s =>
                        s.SensorType == SensorType.Temperature && s.Value.HasValue);
                    if (gpuTempSensor?.Value is { } gTemp && gTemp > 0 && gTemp < 130)
                    {
                        gpuTemp = Math.Round(gTemp, 1);
                    }
                }
            }

            return (gpuPercent, cpuTemp, gpuTemp);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Optional LibreHardwareMonitor sensor query unavailable without admin rights.");
            return (null, null, null);
        }
    }

    private void CloseHardwareComputer()
    {
        if (_hardwareComputer is not null)
        {
            try { _hardwareComputer.Close(); } catch { /* Ignore close errors */ }
            _hardwareComputer = null;
        }
    }

    private void OnSettingsChanged(object? sender, IslandSettings e)
    {
        if (!e.EnableHardwareSensors)
        {
            lock (_sampleGate)
            {
                CloseHardwareComputer();
            }
        }
    }

    private static ulong ToUInt64(FILETIME ft) => ((ulong)ft.dwHighDateTime << 32) | ft.dwLowDateTime;

    [StructLayout(LayoutKind.Sequential)]
    private struct FILETIME
    {
        public uint dwLowDateTime;
        public uint dwHighDateTime;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MEMORYSTATUSEX
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SYSTEM_POWER_STATUS
    {
        public byte ACLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public int BatteryLifeTime;
        public int BatteryFullLifeTime;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSystemTimes(out FILETIME lpIdleTime, out FILETIME lpKernelTime, out FILETIME lpUserTime);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS lpSystemPowerStatus);

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _settingsService.SettingsChanged -= OnSettingsChanged;
        Stop();
    }
}
