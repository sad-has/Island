namespace Island.Core.Services;

/// <summary>
/// Parses human-readable shortcut chords (e.g. "Ctrl+Alt+Space") into Win32 modifiers and virtual keys.
/// </summary>
public static class HotkeyChordParser
{
    [Flags]
    public enum KeyModifiers : uint
    {
        None = 0,
        Alt = 0x0001,
        Control = 0x0002,
        Shift = 0x0004,
        Win = 0x0008
    }

    public static bool TryParse(string? chord, out KeyModifiers modifiers, out uint virtualKey, out string? error)
    {
        modifiers = KeyModifiers.None;
        virtualKey = 0;
        error = null;

        if (string.IsNullOrWhiteSpace(chord))
        {
            error = "Shortcut chord is empty.";
            return false;
        }

        var parts = chord.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0)
        {
            error = "Shortcut chord is invalid.";
            return false;
        }

        foreach (var part in parts)
        {
            switch (part.ToUpperInvariant())
            {
                case "CTRL":
                case "CONTROL":
                    modifiers |= KeyModifiers.Control;
                    break;
                case "ALT":
                    modifiers |= KeyModifiers.Alt;
                    break;
                case "SHIFT":
                    modifiers |= KeyModifiers.Shift;
                    break;
                case "WIN":
                case "WINDOWS":
                    modifiers |= KeyModifiers.Win;
                    break;
                default:
                    if (virtualKey != 0)
                    {
                        error = $"Multiple primary keys specified ('{part}').";
                        return false;
                    }

                    if (!TryParseVirtualKey(part, out virtualKey))
                    {
                        error = $"Unknown key token '{part}'.";
                        return false;
                    }
                    break;
            }
        }

        if (virtualKey == 0)
        {
            error = "Shortcut must include a non-modifier key (e.g. Space, V, F9).";
            return false;
        }

        if (modifiers == KeyModifiers.None)
        {
            error = "Global shortcut must include at least one modifier (Ctrl, Alt, Shift, or Win).";
            return false;
        }

        return true;
    }

    private static bool TryParseVirtualKey(string token, out uint vk)
    {
        vk = token.ToUpperInvariant() switch
        {
            "SPACE" => 0x20,
            "TAB" => 0x09,
            "ENTER" or "RETURN" => 0x0D,
            "ESC" or "ESCAPE" => 0x1B,
            "BACK" or "BACKSPACE" => 0x08,
            "INS" or "INSERT" => 0x2D,
            "DEL" or "DELETE" => 0x2E,
            "HOME" => 0x24,
            "END" => 0x23,
            "PGUP" or "PAGEUP" => 0x21,
            "PGDN" or "PAGEDOWN" => 0x22,
            "UP" => 0x26,
            "DOWN" => 0x28,
            "LEFT" => 0x25,
            "RIGHT" => 0x27,
            "OEMTILDE" or "`" or "~" => 0xC0,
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
            vk = (uint)(0x6F + fn);
            return true;
        }

        return false;
    }
}
