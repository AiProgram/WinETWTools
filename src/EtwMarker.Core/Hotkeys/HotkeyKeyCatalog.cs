namespace EtwMarker.Core;

/// <summary>
/// 受支持的虚拟键及其规范名称。只列常用、可稳定显示的键，避免把无法命名的 OEM 键写进配置。
/// </summary>
internal static class HotkeyKeyCatalog
{
    private static readonly Dictionary<string, int> NameToVirtualKey =
        new(StringComparer.OrdinalIgnoreCase);

    private static readonly Dictionary<int, string> VirtualKeyToName = [];

    static HotkeyKeyCatalog()
    {
        for (var i = 0; i < 26; i++)
        {
            Add(0x41 + i, ((char)('A' + i)).ToString());
        }

        for (var i = 0; i < 10; i++)
        {
            Add(0x30 + i, i.ToString());
        }

        for (var i = 1; i <= 24; i++)
        {
            Add(0x6F + i, $"F{i}");
        }

        for (var i = 0; i < 10; i++)
        {
            Add(0x60 + i, $"Num{i}", $"Numpad{i}");
        }

        Add(0x26, "Up", "ArrowUp");
        Add(0x28, "Down", "ArrowDown");
        Add(0x25, "Left", "ArrowLeft");
        Add(0x27, "Right", "ArrowRight");
        Add(0x24, "Home");
        Add(0x23, "End");
        Add(0x2D, "Insert", "Ins");
        Add(0x2E, "Delete", "Del");
        Add(0x21, "PageUp", "PgUp");
        Add(0x22, "PageDown", "PgDn");
        Add(0x20, "Space", "Spacebar");
        Add(0x0D, "Enter", "Return");
        Add(0x09, "Tab");
        Add(0x08, "Backspace");
        Add(0x1B, "Esc", "Escape");
        Add(0x13, "Pause");
        Add(0x2C, "PrintScreen", "PrtSc");
    }

    private static void Add(int virtualKey, string canonicalName, params string[] aliases)
    {
        VirtualKeyToName[virtualKey] = canonicalName;
        NameToVirtualKey[canonicalName] = virtualKey;
        foreach (var alias in aliases)
        {
            NameToVirtualKey[alias] = virtualKey;
        }
    }

    public static bool TryGetVirtualKey(string name, out int virtualKey) =>
        NameToVirtualKey.TryGetValue(name, out virtualKey);

    public static bool TryGetCanonicalName(int virtualKey, out string name) =>
        VirtualKeyToName.TryGetValue(virtualKey, out name!);
}
