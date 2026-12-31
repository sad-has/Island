using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;

namespace Island.Modules.QuickActions.Services;

/// <summary>
/// Native Windows Core Audio COM interop for master speaker volume and mute control,
/// backed by event-driven <see cref="IAudioEndpointVolumeCallback"/> and <see cref="IMMNotificationClient"/> notifications.
/// </summary>
public sealed class CoreAudioService : IAudioControlService, IDisposable
{
    private const int DataFlowRender = 0;
    private const int RoleConsole = 0;
    private const int RoleMultimedia = 1;
    private const int ClsCtxAll = 23;
    private static readonly Guid ClsidMMDeviceEnumerator = new("BCDE0395-E52F-467C-8E3D-C4579291692E");

    private readonly ILogger<CoreAudioService> _logger;
    private readonly Guid _eventContext = Guid.NewGuid();
    private readonly Lock _lifecycleGate = new();
    private readonly Lock _stateGate = new();
    private readonly object _queueGate = new();
    private readonly Queue<WorkItem> _workQueue = new();

    private AudioEndpointState _currentState = new(false, 0, false);
    private Thread? _workerThread;
    private bool _stopRequested;
    private bool _rebindRequested;
    private bool _disposed;

    public AudioEndpointState CurrentState => GetSnapshot();

    public bool IsSupported => GetSnapshot().IsSupported;

    public event EventHandler<AudioEndpointState>? AudioStateChanged;

    public CoreAudioService(ILogger<CoreAudioService> logger)
    {
        _logger = logger;
    }

    public int GetVolumePercent() => GetSnapshot().VolumePercent;

    public bool IsMuted() => GetSnapshot().IsMuted;

    public void SetVolumePercent(int percent)
    {
        var clamped = Math.Clamp(percent, 0, 100);
        var scalar = clamped / 100f;

        WriteEndpointControl(
            (vol, ref ctx) => vol.SetMasterVolumeLevelScalar(scalar, ref ctx),
            prev => new AudioEndpointState(true, clamped, prev.IsMuted));
    }

    public void SetMuted(bool muted)
    {
        WriteEndpointControl(
            (vol, ref ctx) => vol.SetMute(muted, ref ctx),
            prev => new AudioEndpointState(true, prev.VolumePercent, muted));
    }

    private delegate int EndpointWriteCall(IAudioEndpointVolume volume, ref Guid eventContext);

    private void WriteEndpointControl(EndpointWriteCall writeCall, Func<AudioEndpointState, AudioEndpointState> transform)
    {
        var executedOnWorker = TryInvokeOnWorker(ctx =>
        {
            if (ctx.EndpointVolume is null && !ctx.Rebind())
            {
                return;
            }

            var contextGuid = _eventContext;
            var hr = writeCall(ctx.EndpointVolume!, ref contextGuid);
            if (hr != 0 && ctx.Rebind())
            {
                contextGuid = _eventContext;
                hr = writeCall(ctx.EndpointVolume!, ref contextGuid);
            }

            if (hr == 0)
            {
                MutateState(transform, notifySubscribers: false);
            }
        });

        if (executedOnWorker)
        {
            return;
        }

        TryWithEndpointVolume(vol =>
        {
            var contextGuid = _eventContext;
            if (writeCall(vol, ref contextGuid) == 0)
            {
                MutateState(transform, notifySubscribers: false);
            }

            return true;
        }, out _);
    }

    public void StartMonitoring()
    {
        ManualResetEventSlim? initialBindReady;

        lock (_lifecycleGate)
        {
            if (_disposed || _workerThread is not null)
            {
                return;
            }

            lock (_queueGate)
            {
                DrainPendingWorkItemsAsCompleted();
                _stopRequested = false;
                _rebindRequested = false;
            }

            initialBindReady = new ManualResetEventSlim(false);
            var readySignal = initialBindReady;
            var thread = new Thread(() => WorkerLoop(readySignal))
            {
                IsBackground = true,
                Name = "Island.CoreAudioMonitor"
            };
            thread.SetApartmentState(ApartmentState.MTA);
            _workerThread = thread;
            thread.Start();
        }

        try
        {
            initialBindReady.Wait(TimeSpan.FromMilliseconds(500));
        }
        catch
        {
            // Continue asynchronously if COM initialization takes longer.
        }
        finally
        {
            initialBindReady.Dispose();
        }
    }

    public void StopMonitoring()
    {
        Thread? thread;

        lock (_lifecycleGate)
        {
            thread = _workerThread;
            if (thread is null)
            {
                return;
            }

            lock (_queueGate)
            {
                _stopRequested = true;
                DrainPendingWorkItemsAsCompleted();
                Monitor.PulseAll(_queueGate);
            }

            _workerThread = null;
        }

        try
        {
            thread.Join(TimeSpan.FromMilliseconds(750));
        }
        catch
        {
            // Ignore join interruption during shutdown.
        }
    }

    public void Refresh()
    {
        if (TryInvokeOnWorker(ctx =>
        {
            var state = ctx.ReadOrRebindState();
            UpdateCachedState(state, notifySubscribers: true);
        }))
        {
            return;
        }

        var queried = QueryEndpointStateDirect();
        UpdateCachedState(queried, notifySubscribers: true);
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

    private AudioEndpointState GetSnapshot()
    {
        bool hasWorker;
        lock (_lifecycleGate)
        {
            hasWorker = _workerThread is not null;
        }

        if (hasWorker)
        {
            lock (_stateGate)
            {
                return _currentState;
            }
        }

        var queried = QueryEndpointStateDirect();
        lock (_stateGate)
        {
            _currentState = queried;
        }

        return queried;
    }

    private bool TryInvokeOnWorker(Action<EndpointContext> action)
    {
        var workItem = new WorkItem(action);

        lock (_lifecycleGate)
        {
            if (_workerThread is null || _disposed)
            {
                workItem.Dispose();
                return false;
            }

            lock (_queueGate)
            {
                if (_stopRequested)
                {
                    workItem.Dispose();
                    return false;
                }

                _workQueue.Enqueue(workItem);
                Monitor.PulseAll(_queueGate);
            }
        }

        var completed = workItem.Wait(TimeSpan.FromMilliseconds(1500));
        workItem.ReleaseWaiterReference();
        return completed;
    }

    private void DrainPendingWorkItemsAsCompleted()
    {
        while (_workQueue.Count > 0)
        {
            var item = _workQueue.Dequeue();
            item.CompleteWithoutExecution();
        }
    }

    private void WorkerLoop(ManualResetEventSlim initialBindReady)
    {
        IMMDeviceEnumerator? enumerator = null;
        EndpointNotificationClient? notifyClient = null;
        EndpointContext? context = null;

        try
        {
            enumerator = CreateDeviceEnumerator();
            if (enumerator is null)
            {
                UpdateCachedState(new AudioEndpointState(false, 0, false), notifySubscribers: false);
                return;
            }

            notifyClient = new EndpointNotificationClient(() =>
            {
                lock (_queueGate)
                {
                    _rebindRequested = true;
                    Monitor.PulseAll(_queueGate);
                }
            });
            _ = enumerator.RegisterEndpointNotificationCallback(notifyClient);

            context = new EndpointContext(enumerator, _logger, OnEndpointVolumeNotify);
            var initialState = context.ReadOrRebindState();
            UpdateCachedState(initialState, notifySubscribers: true);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "CoreAudio monitoring initialization unavailable.");
            UpdateCachedState(new AudioEndpointState(false, 0, false), notifySubscribers: false);
        }
        finally
        {
            initialBindReady.Set();
        }

        if (enumerator is null || context is null)
        {
            ReleaseCom(ref enumerator);
            return;
        }

        try
        {
            while (true)
            {
                WorkItem? work = null;
                var shouldRebind = false;

                lock (_queueGate)
                {
                    while (!_stopRequested && _workQueue.Count == 0 && !_rebindRequested)
                    {
                        Monitor.Wait(_queueGate);
                    }

                    if (_stopRequested)
                    {
                        DrainPendingWorkItemsAsCompleted();
                        break;
                    }

                    if (_rebindRequested)
                    {
                        _rebindRequested = false;
                        shouldRebind = true;
                    }
                    else if (_workQueue.Count > 0)
                    {
                        work = _workQueue.Dequeue();
                    }
                }

                if (shouldRebind)
                {
                    context.Rebind();
                    var state = context.ReadState();
                    UpdateCachedState(state, notifySubscribers: true);
                }

                if (work is not null)
                {
                    work.Execute(context, _logger);
                }
            }
        }
        finally
        {
            context.ReleaseEndpoint();

            if (notifyClient is not null)
            {
                try
                {
                    _ = enumerator.UnregisterEndpointNotificationCallback(notifyClient);
                }
                catch
                {
                    // Ignore cleanup errors on teardown.
                }
            }

            ReleaseCom(ref enumerator);
        }
    }

    private void OnEndpointVolumeNotify(AudioVolumeNotificationData data)
    {
        var percent = ToVolumePercent(data.MasterVolume);
        var muted = data.Muted != 0;
        var next = new AudioEndpointState(true, percent, muted);
        var isExternal = data.GuidEventContext != _eventContext;
        UpdateCachedState(next, notifySubscribers: isExternal);
    }

    private void MutateState(Func<AudioEndpointState, AudioEndpointState> transform, bool notifySubscribers)
    {
        AudioEndpointState next;
        bool changed;

        lock (_stateGate)
        {
            var previous = _currentState;
            next = transform(previous);
            _currentState = next;
            changed = previous != next;
        }

        if (notifySubscribers && changed)
        {
            AudioStateChanged?.Invoke(this, next);
        }
    }

    private void UpdateCachedState(AudioEndpointState next, bool notifySubscribers)
    {
        bool changed;
        lock (_stateGate)
        {
            changed = _currentState != next;
            _currentState = next;
        }

        if (notifySubscribers && changed)
        {
            AudioStateChanged?.Invoke(this, next);
        }
    }

    private AudioEndpointState QueryEndpointStateDirect()
    {
        if (TryWithEndpointVolume(static vol =>
        {
            var volHr = vol.GetMasterVolumeLevelScalar(out var scalar);
            var muteHr = vol.GetMute(out var muted);
            var percent = volHr == 0 ? ToVolumePercent(scalar) : 0;
            var isMuted = muteHr == 0 && muted;
            return new AudioEndpointState(true, percent, isMuted);
        }, out var state))
        {
            return state;
        }

        return new AudioEndpointState(false, 0, false);
    }

    private bool TryWithEndpointVolume<T>(Func<IAudioEndpointVolume, T> action, out T result)
    {
        result = default!;
        IMMDeviceEnumerator? enumerator = null;
        IMMDevice? device = null;
        IAudioEndpointVolume? endpointVolume = null;

        try
        {
            enumerator = CreateDeviceEnumerator();
            if (enumerator is null || !TryGetDefaultRenderDevice(enumerator, out device) || device is null)
            {
                return false;
            }

            var iid = typeof(IAudioEndpointVolume).GUID;
            var hr = device.Activate(ref iid, ClsCtxAll, nint.Zero, out var pVol);
            var vol = hr == 0 ? WrapUniqueComInterface<IAudioEndpointVolume>(pVol) : null;
            if (vol is null)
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
            ReleaseCom(ref endpointVolume);
            ReleaseCom(ref device);
            ReleaseCom(ref enumerator);
        }
    }

    private static IMMDeviceEnumerator? CreateDeviceEnumerator()
    {
        var clsid = ClsidMMDeviceEnumerator;
        var iid = typeof(IMMDeviceEnumerator).GUID;
        if (CoCreateInstance(ref clsid, nint.Zero, ClsCtxAll, ref iid, out var pUnk) != 0)
        {
            return null;
        }

        return WrapUniqueComInterface<IMMDeviceEnumerator>(pUnk);
    }

    private static bool TryGetDefaultRenderDevice(IMMDeviceEnumerator enumerator, out IMMDevice? device)
    {
        device = null;
        if (enumerator.GetDefaultAudioEndpoint(DataFlowRender, RoleMultimedia, out var pMult) == 0)
        {
            device = WrapUniqueComInterface<IMMDevice>(pMult);
            if (device is not null)
            {
                return true;
            }
        }

        if (enumerator.GetDefaultAudioEndpoint(DataFlowRender, RoleConsole, out var pConsole) == 0)
        {
            device = WrapUniqueComInterface<IMMDevice>(pConsole);
            return device is not null;
        }

        return false;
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

    private static int ToVolumePercent(float scalar) =>
        (int)Math.Round(Math.Clamp(scalar, 0f, 1f) * 100.0, MidpointRounding.AwayFromZero);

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

    private sealed class WorkItem : IDisposable
    {
        private readonly Action<EndpointContext> _action;
        private readonly ManualResetEventSlim _done = new(false);
        private int _refCount = 2; // 1 for waiter, 1 for worker

        public WorkItem(Action<EndpointContext> action)
        {
            _action = action;
        }

        public void Execute(EndpointContext context, ILogger<CoreAudioService> logger)
        {
            try
            {
                _action(context);
            }
            catch (Exception ex)
            {
                logger.LogDebug(ex, "CoreAudio worker command failed.");
            }
            finally
            {
                CompleteAndReleaseWorker();
            }
        }

        public void CompleteWithoutExecution() => CompleteAndReleaseWorker();

        public bool Wait(TimeSpan timeout)
        {
            try
            {
                return _done.Wait(timeout);
            }
            catch
            {
                return false;
            }
        }

        public void ReleaseWaiterReference()
        {
            if (Interlocked.Decrement(ref _refCount) == 0)
            {
                _done.Dispose();
            }
        }

        public void Dispose() => ReleaseWaiterReference();

        private void CompleteAndReleaseWorker()
        {
            _done.Set();
            if (Interlocked.Decrement(ref _refCount) == 0)
            {
                _done.Dispose();
            }
        }
    }

    private sealed class EndpointContext
    {
        private readonly IMMDeviceEnumerator _enumerator;
        private readonly ILogger<CoreAudioService> _logger;
        private readonly EndpointVolumeCallback _volumeCallback;

        private IMMDevice? _device;
        private IAudioEndpointVolume? _endpointVolume;
        private bool _callbackRegistered;

        public IAudioEndpointVolume? EndpointVolume => _endpointVolume;

        public EndpointContext(
            IMMDeviceEnumerator enumerator,
            ILogger<CoreAudioService> logger,
            Action<AudioVolumeNotificationData> onVolumeNotify)
        {
            _enumerator = enumerator;
            _logger = logger;
            _volumeCallback = new EndpointVolumeCallback(onVolumeNotify);
        }

        public bool Rebind()
        {
            ReleaseEndpoint();

            try
            {
                if (!TryGetDefaultRenderDevice(_enumerator, out _device) || _device is null)
                {
                    return false;
                }

                var iid = typeof(IAudioEndpointVolume).GUID;
                var hr = _device.Activate(ref iid, ClsCtxAll, nint.Zero, out var pVol);
                var vol = hr == 0 ? WrapUniqueComInterface<IAudioEndpointVolume>(pVol) : null;
                if (vol is null)
                {
                    ReleaseEndpoint();
                    return false;
                }

                _endpointVolume = vol;
                _callbackRegistered = _endpointVolume.RegisterControlChangeNotify(_volumeCallback) == 0;
                return true;
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "CoreAudio endpoint rebind failed.");
                ReleaseEndpoint();
                return false;
            }
        }

        public AudioEndpointState ReadOrRebindState()
        {
            if (_endpointVolume is null)
            {
                Rebind();
            }

            if (_endpointVolume is not null && TryReadCurrentState(_endpointVolume, out var state))
            {
                return state;
            }

            if (Rebind() && _endpointVolume is not null && TryReadCurrentState(_endpointVolume, out state))
            {
                return state;
            }

            return new AudioEndpointState(false, 0, false);
        }

        public AudioEndpointState ReadState()
        {
            if (_endpointVolume is not null && TryReadCurrentState(_endpointVolume, out var state))
            {
                return state;
            }

            return new AudioEndpointState(false, 0, false);
        }

        public void ReleaseEndpoint()
        {
            if (_endpointVolume is not null && _callbackRegistered)
            {
                try
                {
                    _ = _endpointVolume.UnregisterControlChangeNotify(_volumeCallback);
                }
                catch
                {
                    // Endpoint may already be invalidated after device removal.
                }

                _callbackRegistered = false;
            }

            ReleaseCom(ref _endpointVolume);
            ReleaseCom(ref _device);
        }

        private static bool TryReadCurrentState(IAudioEndpointVolume vol, out AudioEndpointState state)
        {
            var volHr = vol.GetMasterVolumeLevelScalar(out var scalar);
            var muteHr = vol.GetMute(out var muted);
            if (volHr != 0 || muteHr != 0)
            {
                state = new AudioEndpointState(false, 0, false);
                return false;
            }

            state = new AudioEndpointState(true, ToVolumePercent(scalar), muted);
            return true;
        }
    }

    private sealed class EndpointVolumeCallback(Action<AudioVolumeNotificationData> onNotify) : IAudioEndpointVolumeCallback
    {
        public int OnNotify(nint pNotify)
        {
            if (pNotify != nint.Zero)
            {
                var data = Marshal.PtrToStructure<AudioVolumeNotificationData>(pNotify);
                onNotify(data);
            }

            return 0;
        }
    }

    private sealed class EndpointNotificationClient(Action onEndpointChanged) : IMMNotificationClient
    {
        public int OnDeviceStateChanged(string pwstrDeviceId, int dwNewState)
        {
            onEndpointChanged();
            return 0;
        }

        public int OnDeviceAdded(string pwstrDeviceId) => 0;

        public int OnDeviceRemoved(string pwstrDeviceId) => 0;

        public int OnDefaultDeviceChanged(int flow, int role, string? pwstrDefaultDeviceId)
        {
            if (flow == DataFlowRender && (role == RoleMultimedia || role == RoleConsole))
            {
                onEndpointChanged();
            }

            return 0;
        }

        public int OnPropertyValueChanged(string pwstrDeviceId, PropertyKey key) => 0;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct AudioVolumeNotificationData
    {
        public Guid GuidEventContext;
        public int Muted;
        public float MasterVolume;
        public uint Channels;
        public float FirstChannelVolume;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PropertyKey
    {
        public Guid FmtId;
        public uint Pid;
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
    [Guid("657804FA-D6AD-4496-8A60-352752AF4F89")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioEndpointVolumeCallback
    {
        [PreserveSig]
        int OnNotify(nint pNotify);
    }

    [ComImport]
    [Guid("5CDF2C82-841E-4546-9722-0CF74078229A")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioEndpointVolume
    {
        [PreserveSig]
        int RegisterControlChangeNotify(IAudioEndpointVolumeCallback pNotify);

        [PreserveSig]
        int UnregisterControlChangeNotify(IAudioEndpointVolumeCallback pNotify);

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
