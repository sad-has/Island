using System.Runtime.InteropServices;
using Island.Core.Interfaces;
using Island.Core.Models;
using Microsoft.Extensions.Logging;

namespace Island.Infrastructure.Audio;

/// <summary>
/// Event-resilient, low-overhead WASAPI endpoint audio meter that monitors system-wide sound output
/// across all desktop applications without requiring administrator privileges.
/// </summary>
public sealed class WasapiAudioMonitorService : IAudioActivityService, IDisposable
{
    private const float ActivePeakThreshold = 0.0005f;
    private static readonly TimeSpan SilenceHoldDuration = TimeSpan.FromMilliseconds(1100);
    private static readonly TimeSpan ActiveSampleInterval = TimeSpan.FromMilliseconds(60);
    private static readonly TimeSpan IdleSampleInterval = TimeSpan.FromMilliseconds(250);

    private readonly ILogger<WasapiAudioMonitorService> _logger;
    private readonly Lock _lifecycleGate = new();

    private CancellationTokenSource? _monitorCts;
    private Task? _monitorTask;
    private volatile bool _deviceDirty = true;
    private bool _disposed;

    public AudioActivitySnapshot CurrentSnapshot { get; private set; } = new(false, 0.0);

    public event EventHandler<AudioActivitySnapshot>? AudioActivityChanged;

    public WasapiAudioMonitorService(ILogger<WasapiAudioMonitorService> logger)
    {
        _logger = logger;
    }

    public void StartMonitoring()
    {
        lock (_lifecycleGate)
        {
            if (_disposed || _monitorCts is not null)
            {
                return;
            }

            _deviceDirty = true;
            _monitorCts = new CancellationTokenSource();
            var ct = _monitorCts.Token;
            _monitorTask = Task.Run(() => MonitorLoopAsync(ct), CancellationToken.None);
        }
    }

    public void StopMonitoring()
    {
        CancellationTokenSource? cts;
        Task? task;

        lock (_lifecycleGate)
        {
            cts = _monitorCts;
            task = _monitorTask;
            _monitorCts = null;
            _monitorTask = null;
        }

        if (cts is not null)
        {
            try
            {
                cts.Cancel();
            }
            catch
            {
                // Ignore cancellation exceptions during teardown.
            }
            cts.Dispose();
        }

        if (task is not null)
        {
            try
            {
                task.Wait(TimeSpan.FromMilliseconds(450));
            }
            catch
            {
                // Ignore timeout/cancellation during teardown.
            }
        }

        PublishSnapshotIfChanged(new AudioActivitySnapshot(false, 0.0));
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        StopMonitoring();
    }

    private async Task MonitorLoopAsync(CancellationToken ct)
    {
        IMMDeviceEnumerator? enumerator = null;
        EndpointNotificationClient? notifyClient = null;
        IMMDevice? device = null;
        IAudioMeterInformation? meter = null;
        IAudioEndpointVolume? endpointVolume = null;

        var lastSignalUtc = DateTimeOffset.MinValue;
        var smoothedLevel = 0.0;
        var lastPublishedPlaying = false;
        var lastPublishedLevel = -1.0;

        try
        {
            enumerator = CreateDeviceEnumerator();
            if (enumerator is null)
            {
                return;
            }

            notifyClient = new EndpointNotificationClient(() => _deviceDirty = true);
            _ = enumerator.RegisterEndpointNotificationCallback(notifyClient);

            while (!ct.IsCancellationRequested)
            {
                if (_deviceDirty || meter is null)
                {
                    _deviceDirty = false;
                    ReleaseCom(ref meter);
                    ReleaseCom(ref endpointVolume);
                    ReleaseCom(ref device);

                    TryBindDefaultRenderEndpoint(enumerator, out device, out meter, out endpointVolume);
                }

                var rawPeak = 0.0f;
                var isMutedOrZero = false;

                if (meter is not null)
                {
                    if (endpointVolume is not null)
                    {
                        if (endpointVolume.GetMute(out var muted) == 0 && muted)
                        {
                            isMutedOrZero = true;
                        }
                        else if (endpointVolume.GetMasterVolumeLevelScalar(out var scalar) == 0 && scalar <= 0.002f)
                        {
                            isMutedOrZero = true;
                        }
                    }

                    if (!isMutedOrZero)
                    {
                        var hr = meter.GetPeakValue(out rawPeak);
                        if (hr != 0)
                        {
                            // Audio endpoint invalidated (headphone unplug, driver reset, etc.); rebind cleanly.
                            _deviceDirty = true;
                            rawPeak = 0.0f;
                        }
                    }
                }

                var now = DateTimeOffset.UtcNow;
                var hasSignal = !isMutedOrZero && rawPeak > ActivePeakThreshold;
                if (hasSignal)
                {
                    lastSignalUtc = now;
                }

                var isPlaying = !isMutedOrZero && (hasSignal || (now - lastSignalUtc) < SilenceHoldDuration);
                var targetLevel = hasSignal
                    ? Math.Clamp(Math.Pow(rawPeak, 0.55), 0.08, 1.0)
                    : (isPlaying ? 0.05 : 0.0);

                if (targetLevel >= smoothedLevel)
                {
                    smoothedLevel = (smoothedLevel * 0.35) + (targetLevel * 0.65);
                }
                else
                {
                    smoothedLevel = (smoothedLevel * 0.72) + (targetLevel * 0.28);
                }

                if (!isPlaying && smoothedLevel < 0.015)
                {
                    smoothedLevel = 0.0;
                }

                if (isPlaying != lastPublishedPlaying ||
                    Math.Abs(smoothedLevel - lastPublishedLevel) >= 0.025 ||
                    (!isPlaying && lastPublishedLevel > 0.0))
                {
                    lastPublishedPlaying = isPlaying;
                    lastPublishedLevel = smoothedLevel;
                    PublishSnapshotIfChanged(new AudioActivitySnapshot(isPlaying, Math.Round(smoothedLevel, 3)));
                }

                await Task.Delay(isPlaying ? ActiveSampleInterval : IdleSampleInterval, ct).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // Normal monitor shutdown.
        }
        catch (Exception ex)
        {
            _logger.LogInformation(ex, "WASAPI audio monitoring unavailable; waveform visualizer remaining idle.");
        }
        finally
        {
            if (enumerator is not null && notifyClient is not null)
            {
                try
                {
                    _ = enumerator.UnregisterEndpointNotificationCallback(notifyClient);
                }
                catch
                {
                    // Ignore cleanup errors.
                }
            }

            ReleaseCom(ref meter);
            ReleaseCom(ref endpointVolume);
            ReleaseCom(ref device);
            ReleaseCom(ref enumerator);
        }
    }

    private void TryBindDefaultRenderEndpoint(
        IMMDeviceEnumerator enumerator,
        out IMMDevice? device,
        out IAudioMeterInformation? meter,
        out IAudioEndpointVolume? endpointVolume)
    {
        device = null;
        meter = null;
        endpointVolume = null;

        try
        {
            var hr = enumerator.GetDefaultAudioEndpoint(0 /* eRender */, 1 /* eMultimedia */, out var pDev);
            device = hr == 0 ? WrapUniqueComInterface<IMMDevice>(pDev) : null;
            if (device is null)
            {
                return;
            }

            var meterIid = typeof(IAudioMeterInformation).GUID;
            if (device.Activate(ref meterIid, 23 /* CLSCTX_ALL */, nint.Zero, out var pMeter) == 0 &&
                WrapUniqueComInterface<IAudioMeterInformation>(pMeter) is { } m)
            {
                meter = m;
            }

            var volIid = typeof(IAudioEndpointVolume).GUID;
            if (device.Activate(ref volIid, 23 /* CLSCTX_ALL */, nint.Zero, out var pVol) == 0 &&
                WrapUniqueComInterface<IAudioEndpointVolume>(pVol) is { } v)
            {
                endpointVolume = v;
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Unable to bind default audio render endpoint for metering.");
            ReleaseCom(ref meter);
            ReleaseCom(ref endpointVolume);
            ReleaseCom(ref device);
        }
    }

    private void PublishSnapshotIfChanged(AudioActivitySnapshot snapshot)
    {
        var previous = CurrentSnapshot;
        if (previous.IsAudioPlaying == snapshot.IsAudioPlaying &&
            Math.Abs(previous.NormalizedPeakLevel - snapshot.NormalizedPeakLevel) < 0.005)
        {
            return;
        }

        CurrentSnapshot = snapshot;
        AudioActivityChanged?.Invoke(this, snapshot);
    }

    private static void ReleaseCom<T>(ref T? comObject) where T : class
    {
        if (comObject is not null)
        {
            if (Marshal.IsComObject(comObject))
            {
                try { Marshal.ReleaseComObject(comObject); } catch { /* Ignore */ }
            }

            comObject = null;
        }
    }

    private sealed class EndpointNotificationClient(Action onDefaultRenderChanged) : IMMNotificationClient
    {
        public int OnDeviceStateChanged(string pwstrDeviceId, int dwNewState) => 0;
        public int OnDeviceAdded(string pwstrDeviceId) => 0;
        public int OnDeviceRemoved(string pwstrDeviceId) => 0;

        public int OnDefaultDeviceChanged(int flow, int role, string? pwstrDefaultDeviceId)
        {
            if (flow == 0 /* eRender */ && role == 1 /* eMultimedia */)
            {
                onDefaultRenderChanged();
            }

            return 0;
        }

        public int OnPropertyValueChanged(string pwstrDeviceId, PropertyKey key) => 0;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PropertyKey
    {
        public Guid FmtId;
        public uint Pid;
    }

    private static IMMDeviceEnumerator? CreateDeviceEnumerator()
    {
        var clsid = new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E");
        var iid = typeof(IMMDeviceEnumerator).GUID;
        if (CoCreateInstance(ref clsid, nint.Zero, 23 /* CLSCTX_ALL */, ref iid, out var pUnk) != 0)
        {
            return null;
        }

        return WrapUniqueComInterface<IMMDeviceEnumerator>(pUnk);
    }

    private static T? WrapUniqueComInterface<T>(nint pUnk) where T : class
    {
        if (pUnk == nint.Zero)
        {
            return null;
        }

        try
        {
            return Marshal.GetUniqueObjectForIUnknown(pUnk) as T;
        }
        finally
        {
            Marshal.Release(pUnk);
        }
    }

    [DllImport("ole32.dll")]
    private static extern int CoCreateInstance(
        ref Guid rclsid,
        nint pUnkOuter,
        uint dwClsContext,
        ref Guid riid,
        out nint ppv);

    [ComImport]
    [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig]
        int EnumAudioEndpoints(int dataFlow, int dwStateMask, out nint ppDevices);

        [PreserveSig]
        int GetDefaultAudioEndpoint(int dataFlow, int role, out nint ppEndpoint);

        [PreserveSig]
        int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string pwstrId, out nint ppDevice);

        [PreserveSig]
        int RegisterEndpointNotificationCallback(IMMNotificationClient pClient);

        [PreserveSig]
        int UnregisterEndpointNotificationCallback(IMMNotificationClient pClient);
    }

    [ComImport]
    [Guid("7991EEC9-7E89-4D85-8390-6C703CEC60C0")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMNotificationClient
    {
        [PreserveSig]
        int OnDeviceStateChanged([MarshalAs(UnmanagedType.LPWStr)] string pwstrDeviceId, int dwNewState);

        [PreserveSig]
        int OnDeviceAdded([MarshalAs(UnmanagedType.LPWStr)] string pwstrDeviceId);

        [PreserveSig]
        int OnDeviceRemoved([MarshalAs(UnmanagedType.LPWStr)] string pwstrDeviceId);

        [PreserveSig]
        int OnDefaultDeviceChanged(int flow, int role, [MarshalAs(UnmanagedType.LPWStr)] string? pwstrDefaultDeviceId);

        [PreserveSig]
        int OnPropertyValueChanged([MarshalAs(UnmanagedType.LPWStr)] string pwstrDeviceId, PropertyKey key);
    }

    [ComImport]
    [Guid("D666063F-1587-4E43-81F1-B948E807363F")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig]
        int Activate(ref Guid iid, int dwClsCtx, nint pActivationParams, out nint ppInterface);

        [PreserveSig]
        int OpenPropertyStore(int stgmAccess, out nint ppProperties);

        [PreserveSig]
        int GetId([MarshalAs(UnmanagedType.LPWStr)] out string ppstrId);

        [PreserveSig]
        int GetState(out int pdwState);
    }

    [ComImport]
    [Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioMeterInformation
    {
        [PreserveSig]
        int GetPeakValue(out float pfPeak);

        [PreserveSig]
        int GetMeteringChannelCount(out uint pnChannelCount);
    }

    [ComImport]
    [Guid("5CDF2C82-841E-4546-9722-0CF74078229A")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioEndpointVolume
    {
        [PreserveSig]
        int RegisterControlChangeNotify(nint pNotify);

        [PreserveSig]
        int UnregisterControlChangeNotify(nint pNotify);

        [PreserveSig]
        int GetChannelCount(out uint pnChannelCount);

        [PreserveSig]
        int SetMasterVolumeLevel(float fLevelDB, ref Guid pguidEventContext);

        [PreserveSig]
        int SetMasterVolumeLevelScalar(float fLevel, ref Guid pguidEventContext);

        [PreserveSig]
        int GetMasterVolumeLevel(out float pfLevelDB);

        [PreserveSig]
        int GetMasterVolumeLevelScalar(out float pfLevel);

        [PreserveSig]
        int SetChannelVolumeLevel(uint nChannel, float fLevelDB, ref Guid pguidEventContext);

        [PreserveSig]
        int SetChannelVolumeLevelScalar(uint nChannel, float fLevel, ref Guid pguidEventContext);

        [PreserveSig]
        int GetChannelVolumeLevel(uint nChannel, out float pfLevelDB);

        [PreserveSig]
        int GetChannelVolumeLevelScalar(uint nChannel, out float pfLevel);

        [PreserveSig]
        int SetMute([MarshalAs(UnmanagedType.Bool)] bool bMute, ref Guid pguidEventContext);

        [PreserveSig]
        int GetMute([MarshalAs(UnmanagedType.Bool)] out bool pbMute);
    }
}
