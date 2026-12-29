namespace EtwMarker.Core;

/// <summary>与 Win32 RegisterHotKey 的 fsModifiers 数值一致。</summary>
[Flags]
public enum HotkeyModifiers : uint
{
    None = 0x0000,
    Alt = 0x0001,
    Control = 0x0002,
    Shift = 0x0004,
    Windows = 0x0008,
}
