using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Island.Core.Models;
using Microsoft.Extensions.Logging;

namespace Island.Modules.QuickActions.Services;

public interface IShortcutLauncherService
{
    (bool Success, string? ErrorMessage) Execute(QuickActionShortcut shortcut);
}

/// <summary>
/// Launches real applications, folders, Windows Settings URIs, and Win32 SendInput keyboard shortcuts.
/// </summary>
public sealed class WindowsShortcutLauncherService : IShortcutLauncherService
{
    private const uint InputKeyboard = 1;
    private const uint KeyeventfKeyup = 0x0002;

    private readonly ILogger<WindowsShortcutLauncherService> _logger;

    public WindowsShortcutLauncherService(ILogger<WindowsShortcutLauncherService> logger)
    {
        _logger = logger;
    }

    public (bool Success, string? ErrorMessage) Execute(QuickActionShortcut shortcut)
    {
        ArgumentNullException.ThrowIfNull(shortcut);
        if (string.IsNullOrWhiteSpace(shortcut.Target))
        {
            return (false, "Shortcut target cannot be empty.");
        }

        try
        {
            switch (shortcut.Kind)
            {
                case QuickActionKind.KeyboardShortcut:
                    return SendShortcutChord(shortcut.Target);

                case QuickActionKind.Folder:
                    var resolvedDir = ExpandPathTokens(shortcut.Target);
                    if (!Directory.Exists(resolvedDir))
                    {
                        return (false, $"Folder not found: {resolvedDir}");
                    }

                    Process.Start(new ProcessStartInfo("explorer.exe", $"\"{resolvedDir}\"") { UseShellExecute = true });
                    return (true, null);

                case QuickActionKind.WindowsSettings:
                    var uri = shortcut.Target.StartsWith("ms-settings:", StringComparison.OrdinalIgnoreCase)
                        ? shortcut.Target
                        : $"ms-settings:{shortcut.Target}";
                    Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true });
                    return (true, null);

                default:
                    var target = ExpandPathTokens(shortcut.Target);
                    Process.Start(new ProcessStartInfo(target)
                    {
                        Arguments = shortcut.Arguments ?? string.Empty,
                        UseShellExecute = true
                    });
                    return (true, null);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Shortcut execution failed for {Label} ({Target}).", shortcut.Label, shortcut.Target);
            return (false, ex.Message);
        }
    }

    public static IReadOnlyList<QuickActionShortcut> CreateDefaults() =>
    [
        new() { Id = "sys-settings", Label = "Settings", Kind = QuickActionKind.WindowsSettings, Target = "ms-settings:" },
        new() { Id = "sys-sound", Label = "Sound", Kind = QuickActionKind.WindowsSettings, Target = "ms-settings:sound" },
        new() { Id = "sys-display", Label = "Display", Kind = QuickActionKind.WindowsSettings, Target = "ms-settings:display" },
        new() { Id = "folder-docs", Label = "Documents", Kind = QuickActionKind.Folder, Target = "%DOCUMENTS%" },
        new() { Id = "folder-dl", Label = "Downloads", Kind = QuickActionKind.Folder, Target = "%DOWNLOADS%" },
        new() { Id = "key-taskmgr", Label = "Task Manager", Kind = QuickActionKind.KeyboardShortcut, Target = "Ctrl+Shift+Esc" },
        new() { Id = "app-notepad", Label = "Notepad", Kind = QuickActionKind.Application, Target = "notepad.exe" }
    ];

    private static string ExpandPathTokens(string raw)
    {
        var expanded = raw
            .Replace("%DOCUMENTS%", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), StringComparison.OrdinalIgnoreCase)
            .Replace("%DESKTOP%", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), StringComparison.OrdinalIgnoreCase)
            .Replace("%DOWNLOADS%", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"), StringComparison.OrdinalIgnoreCase);

        return Environment.ExpandEnvironmentVariables(expanded);
    }

    private static (bool Success, string? ErrorMessage) SendShortcutChord(string chord)
    {
        var parts = chord.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var keys = new List<ushort>();

        foreach (var part in parts)
        {
            if (!TryMapKey(part, out var vk))
            {
                return (false, $"Unsupported key token '{part}'.");
            }

            keys.Add(vk);
        }

        if (keys.Count == 0)
        {
            return (false, "Empty shortcut chord.");
        }

        var inputs = new INPUT[keys.Count * 2];
        for (var i = 0; i < keys.Count; i++)
        {
            inputs[i] = CreateKeyInput(keys[i], keyUp: false);
        }

        for (var i = 0; i < keys.Count; i++)
        {
            inputs[keys.Count + i] = CreateKeyInput(keys[keys.Count - 1 - i], keyUp: true);
        }

        var sent = SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());
        return sent > 0 ? (true, null) : (false, "SendInput did not dispatch keys.");
    }

    private static bool TryMapKey(string token, out ushort vk)
    {
        vk = token.ToUpperInvariant() switch
        {
            "CTRL" or "CONTROL" => 0x11,
            "SHIFT" => 0x10,
            "ALT" => 0x12,
            "WIN" or "LWIN" => 0x5B,
            "ESC" or "ESCAPE" => 0x1B,
            "TAB" => 0x09,
            "SPACE" => 0x20,
            "ENTER" or "RETURN" => 0x0D,
            "PRTSCN" or "PRINTSCREEN" => 0x2C,
            "DEL" or "DELETE" => 0x2E,
            _ => 0
        };

        if (vk != 0)
        {
            return true;
        }

        if (token.Length == 1 && char.IsLetterOrDigit(token[0]))
        {
            vk = char.ToUpperInvariant(token[0]);
            return true;
        }

        if (token.StartsWith("F", StringComparison.OrdinalIgnoreCase) &&
            int.TryParse(token[1..], out var fn) &&
            fn is >= 1 and <= 24)
        {
            vk = (ushort)(0x6F + fn);
            return true;
        }

        return false;
    }

    private static INPUT CreateKeyInput(ushort vk, bool keyUp) => new()
    {
        type = InputKeyboard,
        u = new INPUTUNION
        {
            ki = new KEYBDINPUT
            {
                wVk = vk,
                dwFlags = keyUp ? KeyeventfKeyup : 0
            }
        }
    };

    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT
    {
        public uint type;
        public INPUTUNION u;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct INPUTUNION
    {
        [FieldOffset(0)] public MOUSEINPUT mi;
        [FieldOffset(0)] public KEYBDINPUT ki;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT
    {
        public int dx;
        public int dy;
        public uint mouseData;
        public uint dwFlags;
        public uint time;
        public nint dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT
    {
        public ushort wVk;
        public ushort wScan;
        public uint dwFlags;
        public uint time;
        public nint dwExtraInfo;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint nInputs, [MarshalAs(UnmanagedType.LPArray), In] INPUT[] pInputs, int cbSize);
}
