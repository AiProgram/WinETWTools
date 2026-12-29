namespace EtwMarker.Core;

/// <summary>
/// 规范化的全局快捷键：至少一个修饰键加一个受支持的主键。
/// 文本形式固定按 Ctrl、Alt、Shift、Win 的顺序输出，解析时大小写和顺序不敏感。
/// </summary>
public readonly record struct Hotkey
{
    public HotkeyModifiers Modifiers { get; init; }

    public int VirtualKey { get; init; }

    public static bool TryParse(string? text, out Hotkey hotkey)
    {
        hotkey = default;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var tokens = text.Trim().Split('+');
        if (tokens.Length < 2 || tokens.Any(string.IsNullOrWhiteSpace))
        {
            return false;
        }

        var modifiers = HotkeyModifiers.None;
        for (var i = 0; i < tokens.Length - 1; i++)
        {
            if (!TryParseModifier(tokens[i].Trim(), out var modifier))
            {
                return false;
            }

            if ((modifiers & modifier) != 0)
            {
                return false;
            }

            modifiers |= modifier;
        }

        if (modifiers == HotkeyModifiers.None ||
            !HotkeyKeyCatalog.TryGetVirtualKey(tokens[^1].Trim(), out var virtualKey))
        {
            return false;
        }

        hotkey = new Hotkey { Modifiers = modifiers, VirtualKey = virtualKey };
        return true;
    }

    public static bool TryFromVirtualKey(
        int virtualKey,
        HotkeyModifiers modifiers,
        out Hotkey hotkey)
    {
        hotkey = default;
        var knownModifiers = modifiers & (HotkeyModifiers.Alt | HotkeyModifiers.Control |
                                         HotkeyModifiers.Shift | HotkeyModifiers.Windows);
        if (knownModifiers == HotkeyModifiers.None ||
            (modifiers & ~knownModifiers) != 0 ||
            !HotkeyKeyCatalog.TryGetCanonicalName(virtualKey, out _))
        {
            return false;
        }

        hotkey = new Hotkey { Modifiers = knownModifiers, VirtualKey = virtualKey };
        return true;
    }

    /// <summary>总是输出不带空格的规范形式，例如 Alt+Ctrl+Z 会变成 Ctrl+Alt+Z。</summary>
    public override string ToString()
    {
        var parts = new List<string>(5);
        if (Modifiers.HasFlag(HotkeyModifiers.Control))
        {
            parts.Add("Ctrl");
        }

        if (Modifiers.HasFlag(HotkeyModifiers.Alt))
        {
            parts.Add("Alt");
        }

        if (Modifiers.HasFlag(HotkeyModifiers.Shift))
        {
            parts.Add("Shift");
        }

        if (Modifiers.HasFlag(HotkeyModifiers.Windows))
        {
            parts.Add("Win");
        }

        if (HotkeyKeyCatalog.TryGetCanonicalName(VirtualKey, out var keyName))
        {
            parts.Add(keyName);
        }

        return string.Join('+', parts);
    }

    private static bool TryParseModifier(string token, out HotkeyModifiers modifier)
    {
        modifier = token.ToUpperInvariant() switch
        {
            "CTRL" or "CONTROL" => HotkeyModifiers.Control,
            "ALT" => HotkeyModifiers.Alt,
            "SHIFT" => HotkeyModifiers.Shift,
            "WIN" or "WINDOWS" => HotkeyModifiers.Windows,
            _ => HotkeyModifiers.None,
        };
        return modifier != HotkeyModifiers.None;
    }
}
