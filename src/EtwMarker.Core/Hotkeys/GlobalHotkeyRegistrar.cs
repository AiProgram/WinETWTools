using System.ComponentModel;
using System.Runtime.InteropServices;

namespace EtwMarker.Core;

/// <summary>
/// Win32 全局热键的薄封装。注册到主窗口句柄后，即使焦点在其他程序上也会收到 WM_HOTKEY。
/// </summary>
public static class GlobalHotkeyRegistrar
{
    public const uint NoRepeat = 0x4000;

    // 应用私有的热键 ID 必须位于 0x0001..0xBFFF，避免与共享 DLL 的 ID 冲突。
    public const int MinHotkeyId = 0x0001;
    public const int MaxHotkeyId = 0xBFFF;

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    /// <summary>
    /// 尝试注册。失败时返回 false 并给出 Win32 错误码（例如 1409 表示组合已被占用）。
    /// MOD_NOREPEAT 由这里统一添加，按住快捷键时不会连续触发。
    /// </summary>
    public static bool TryRegister(IntPtr windowHandle, int id, Hotkey hotkey, out int errorCode)
    {
        if (id is < MinHotkeyId or > MaxHotkeyId)
        {
            throw new ArgumentOutOfRangeException(nameof(id), "热键 ID 必须在 0x0001 到 0xBFFF 之间。");
        }

        var supportedModifiers = HotkeyModifiers.Alt | HotkeyModifiers.Control |
                                 HotkeyModifiers.Shift | HotkeyModifiers.Windows;
        if ((hotkey.Modifiers & supportedModifiers) == HotkeyModifiers.None ||
            (hotkey.Modifiers & ~supportedModifiers) != 0 ||
            !HotkeyKeyCatalog.TryGetCanonicalName(hotkey.VirtualKey, out _))
        {
            throw new ArgumentException("快捷键必须包含受支持的修饰键和主键。", nameof(hotkey));
        }

        var fsModifiers = (uint)(hotkey.Modifiers & supportedModifiers) | NoRepeat;
        if (RegisterHotKey(windowHandle, id, fsModifiers, (uint)hotkey.VirtualKey))
        {
            errorCode = 0;
            return true;
        }

        errorCode = Marshal.GetLastWin32Error();
        return false;
    }

    /// <summary>注销热键；已失效或从未注册的 ID 不会抛异常。</summary>
    public static bool Unregister(IntPtr windowHandle, int id) =>
        UnregisterHotKey(windowHandle, id);

    public static string DescribeWin32Error(int errorCode) =>
        errorCode == 1409
            ? "快捷键已被其他程序占用。"
            : errorCode != 0
                ? new Win32Exception(errorCode).Message
                : "未知错误。";
}
