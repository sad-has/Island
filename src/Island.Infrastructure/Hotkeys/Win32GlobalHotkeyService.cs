using System.Runtime.InteropServices;
using System.Windows.Interop;
using Island.Core.Interfaces;
using Island.Core.Services;
using Island.Infrastructure.Interop;
using Microsoft.Extensions.Logging;

namespace Island.Infrastructure.Hotkeys;

/// <summary>
/// Manages global system hotkeys via Win32 RegisterHotKey without installing low-level keyboard hooks.
/// </summary>
public sealed class Win32GlobalHotkeyService : IGlobalHotkeyService
{
    private const int WmHotkey = 0x0312;
    private const uint ModNoRepeat = 0x4000;
    private const int BaseHotkeyId = 0x4953; // "IS"

    private readonly ILogger<Win32GlobalHotkeyService> _logger;
    private readonly Dictionary<int, string> _idToAction = [];
    private readonly List<HotkeyRegistrationStatus> _registrations = [];
    private readonly Lock _gate = new();

    private HwndSource? _hwndSource;
    private nint _ownerHwnd;
    private bool _disposed;

    public IReadOnlyList<HotkeyRegistrationStatus> Registrations
    {
        get
        {
            lock (_gate)
            {
                return _registrations.ToArray();
            }
        }
    }

    public event EventHandler<string>? HotkeyTriggered;

    public Win32GlobalHotkeyService(ILogger<Win32GlobalHotkeyService> logger)
    {
        _logger = logger;
    }

    public void Initialize(nint ownerHwnd)
    {
        if (ownerHwnd == nint.Zero)
        {
            throw new ArgumentException("Valid owner HWND is required.", nameof(ownerHwnd));
        }

        _ownerHwnd = ownerHwnd;
        _hwndSource = HwndSource.FromHwnd(ownerHwnd);
        _hwndSource?.AddHook(WndProc);
    }

    public IReadOnlyList<HotkeyRegistrationStatus> ApplyHotkeys(IReadOnlyDictionary<string, string> actionToChordMap)
    {
        ArgumentNullException.ThrowIfNull(actionToChordMap);

        lock (_gate)
        {
            UnregisterAll_NoLock();
            _registrations.Clear();

            var nextId = BaseHotkeyId;
            foreach (var (actionId, chord) in actionToChordMap)
            {
                if (string.IsNullOrWhiteSpace(chord))
                {
                    _registrations.Add(new HotkeyRegistrationStatus(actionId, string.Empty, false, "Disabled"));
                    continue;
                }

                if (!HotkeyChordParser.TryParse(chord, out var mods, out var vk, out var parseError))
                {
                    _registrations.Add(new HotkeyRegistrationStatus(actionId, chord, false, parseError));
                    continue;
                }

                if (_ownerHwnd == nint.Zero)
                {
                    _registrations.Add(new HotkeyRegistrationStatus(actionId, chord, false, "Window handle not initialized."));
                    continue;
                }

                var id = nextId++;
                var winMods = (uint)mods | ModNoRepeat;
                if (NativeMethods.RegisterHotKey(_ownerHwnd, id, winMods, vk))
                {
                    _idToAction[id] = actionId;
                    _registrations.Add(new HotkeyRegistrationStatus(actionId, chord, true));
                }
                else
                {
                    var err = Marshal.GetLastWin32Error();
                    var msg = err == 1409
                        ? "Already in use by another application."
                        : $"RegisterHotKey failed (error {err}).";
                    _logger.LogWarning("Could not register hotkey {Chord} for {Action}: {Msg}", chord, actionId, msg);
                    _registrations.Add(new HotkeyRegistrationStatus(actionId, chord, false, msg));
                }
            }

            return _registrations.ToArray();
        }
    }

    private nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (msg == WmHotkey)
        {
            string? actionId = null;
            lock (_gate)
            {
                _idToAction.TryGetValue((int)wParam, out actionId);
            }

            if (actionId is not null)
            {
                handled = true;
                HotkeyTriggered?.Invoke(this, actionId);
            }
        }

        return nint.Zero;
    }

    private void UnregisterAll_NoLock()
    {
        if (_ownerHwnd != nint.Zero)
        {
            foreach (var id in _idToAction.Keys)
            {
                NativeMethods.UnregisterHotKey(_ownerHwnd, id);
            }
        }

        _idToAction.Clear();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        lock (_gate)
        {
            UnregisterAll_NoLock();
        }

        _hwndSource?.RemoveHook(WndProc);
        _hwndSource = null;
    }
}
