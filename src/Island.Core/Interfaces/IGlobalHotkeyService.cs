namespace Island.Core.Interfaces;

public sealed record HotkeyRegistrationStatus(
    string ActionId,
    string Chord,
    bool IsRegistered,
    string? ErrorMessage = null);

/// <summary>
/// Registers and dispatches global system keyboard shortcuts using Win32 RegisterHotKey.
/// </summary>
public interface IGlobalHotkeyService : IDisposable
{
    IReadOnlyList<HotkeyRegistrationStatus> Registrations { get; }
    void Initialize(nint ownerHwnd);
    IReadOnlyList<HotkeyRegistrationStatus> ApplyHotkeys(IReadOnlyDictionary<string, string> actionToChordMap);
    event EventHandler<string>? HotkeyTriggered;
}
