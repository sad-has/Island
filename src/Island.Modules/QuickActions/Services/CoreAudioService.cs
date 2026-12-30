using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;

namespace Island.Modules.QuickActions.Services;

/// <summary>
/// Native Windows Core Audio COM interop for master speaker volume and mute control.
/// </summary>
public sealed class CoreAudioService : IAudioControlService
{
    private readonly ILogger<CoreAudioService> _logger;

    public bool IsSupported
    {
        get
        {
            try
            {
                return TryWithEndpointVolume(static _ => true, out var ok) && ok;
            }
            catch
            {
                return false;
            }
        }
    }

    public CoreAudioService(ILogger<CoreAudioService> logger)
    {
        _logger = logger;
    }

    public int GetVolumePercent()
    {
        if (TryWithEndpointVolume(vol =>
        {
            var hr = vol.GetMasterVolumeLevelScalar(out var scalar);
            return hr == 0 ? (int)Math.Round(Math.Clamp(scalar, 0f, 1f) * 100f) : 0;
        }, out var result))
        {
            return result;
        }

        return 0;
    }

    public bool IsMuted()
    {
        if (TryWithEndpointVolume(vol =>
        {
            var hr = vol.GetMute(out var muted);
            return hr == 0 && muted;
        }, out var result))
        {
            return result;
        }

        return false;
    }

    public void SetVolumePercent(int percent)
    {
        var scalar = Math.Clamp(percent, 0, 100) / 100f;
        TryWithEndpointVolume(vol =>
        {
            var ctx = Guid.Empty;
            vol.SetMasterVolumeLevelScalar(scalar, ref ctx);
            return true;
        }, out _);
    }

    public void SetMuted(bool muted)
    {
        TryWithEndpointVolume(vol =>
        {
            var ctx = Guid.Empty;
            vol.SetMute(muted, ref ctx);
            return true;
        }, out _);
    }

    private bool TryWithEndpointVolume<T>(Func<IAudioEndpointVolume, T> action, out T result)
    {
        result = default!;
        IMMDeviceEnumerator? enumerator = null;
        IMMDevice? device = null;
        IAudioEndpointVolume? endpointVolume = null;

        try
        {
            enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();
            var hr = enumerator.GetDefaultAudioEndpoint(0 /* eRender */, 1 /* eMultimedia */, out device);
            if (hr != 0 || device is null)
            {
                return false;
            }

            var iid = typeof(IAudioEndpointVolume).GUID;
            hr = device.Activate(ref iid, 23 /* CLSCTX_ALL */, nint.Zero, out var activated);
            if (hr != 0 || activated is not IAudioEndpointVolume vol)
            {
                return false;
            }

            endpointVolume = vol;
            result = action(endpointVolume);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "CoreAudio endpoint operation unavailable.");
            return false;
        }
        finally
        {
            if (endpointVolume is not null && Marshal.IsComObject(endpointVolume))
            {
                Marshal.ReleaseComObject(endpointVolume);
            }

            if (device is not null && Marshal.IsComObject(device))
            {
                Marshal.ReleaseComObject(device);
            }

            if (enumerator is not null && Marshal.IsComObject(enumerator))
            {
                Marshal.ReleaseComObject(enumerator);
            }
        }
    }

    [ComImport]
    [Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class MMDeviceEnumeratorComObject;

    [ComImport]
    [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig]
        int EnumAudioEndpoints(int dataFlow, int dwStateMask, out nint ppDevices);

        [PreserveSig]
        int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice ppEndpoint);

        [PreserveSig]
        int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string pwstrId, out IMMDevice ppDevice);

        [PreserveSig]
        int RegisterEndpointNotificationCallback(nint pClient);

        [PreserveSig]
        int UnregisterEndpointNotificationCallback(nint pClient);
    }

    [ComImport]
    [Guid("D666063F-1587-4E43-81F1-B948E807363F")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig]
        int Activate(ref Guid iid, int dwClsCtx, nint pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);

        [PreserveSig]
        int OpenPropertyStore(int stgmAccess, out nint ppProperties);

        [PreserveSig]
        int GetId([MarshalAs(UnmanagedType.LPWStr)] out string ppstrId);

        [PreserveSig]
        int GetState(out int pdwState);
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
