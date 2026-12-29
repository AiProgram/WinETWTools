using EtwMarker.Core;

namespace EtwMarker.Tests;

/// <summary>
/// 这些用例调用真实 user32 RegisterHotKey（注册到当前测试线程，不依赖 WPF）。
/// 使用不常见的修饰键组合，避免干扰桌面；若进程没有交互式窗口站则无法执行。
/// </summary>
internal sealed class GlobalHotkeyRegistrarTests
{
    [Test]
    public void RegisterHotkey_IsExclusiveUntilUnregistered()
    {
        Assert.True(Hotkey.TryParse("Ctrl+Alt+Shift+F11", out var hotkey));
        const int firstId = 0x6A31;
        const int secondId = 0x6A32;
        var firstRegistered = false;
        var secondRegistered = false;
        try
        {
            firstRegistered = GlobalHotkeyRegistrar.TryRegister(IntPtr.Zero, firstId, hotkey, out var firstError);
            Assert.True(firstRegistered, $"测试热键应能注册，Win32 错误码：{firstError} {GlobalHotkeyRegistrar.DescribeWin32Error(firstError)}");

            var duplicate = GlobalHotkeyRegistrar.TryRegister(IntPtr.Zero, secondId, hotkey, out var duplicateError);
            Assert.False(duplicate, "同一组合键在注销前不能被第二个 ID 重复注册");
            Assert.Equal(1409, duplicateError, "Win32 ERROR_HOTKEY_ALREADY_REGISTERED");
            Assert.Contains("占用", GlobalHotkeyRegistrar.DescribeWin32Error(duplicateError));

            Assert.True(GlobalHotkeyRegistrar.Unregister(IntPtr.Zero, firstId));
            firstRegistered = false;

            secondRegistered = GlobalHotkeyRegistrar.TryRegister(IntPtr.Zero, secondId, hotkey, out var afterUnregisterError);
            Assert.True(secondRegistered, $"注销后同一热键应可被重新注册，错误码：{afterUnregisterError}");
        }
        finally
        {
            if (firstRegistered)
            {
                GlobalHotkeyRegistrar.Unregister(IntPtr.Zero, firstId);
            }

            if (secondRegistered)
            {
                GlobalHotkeyRegistrar.Unregister(IntPtr.Zero, secondId);
            }
        }
    }

    [Test]
    public void TryRegister_RejectsIdsOutsideApplicationRange()
    {
        Assert.True(Hotkey.TryParse("Ctrl+Alt+Shift+F10", out var hotkey));

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            GlobalHotkeyRegistrar.TryRegister(IntPtr.Zero, 0, hotkey, out _));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            GlobalHotkeyRegistrar.TryRegister(IntPtr.Zero, 0xC000, hotkey, out _));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            GlobalHotkeyRegistrar.TryRegister(IntPtr.Zero, -1, hotkey, out _));
    }

    [Test]
    public void TryRegister_RejectsIncompleteHotkey()
    {
        var noModifier = new Hotkey { Modifiers = HotkeyModifiers.None, VirtualKey = 0x41 };
        var noKey = new Hotkey { Modifiers = HotkeyModifiers.Control, VirtualKey = 0 };
        var unknownFlag = new Hotkey { Modifiers = (HotkeyModifiers)0x4000 | HotkeyModifiers.Control, VirtualKey = 0x41 };

        Assert.Throws<ArgumentException>(() => GlobalHotkeyRegistrar.TryRegister(IntPtr.Zero, 0x6A40, noModifier, out _));
        Assert.Throws<ArgumentException>(() => GlobalHotkeyRegistrar.TryRegister(IntPtr.Zero, 0x6A41, noKey, out _));
        Assert.Throws<ArgumentException>(() => GlobalHotkeyRegistrar.TryRegister(IntPtr.Zero, 0x6A42, unknownFlag, out _));
    }

    [Test]
    public void Unregister_UnknownId_ReturnsFalseWithoutThrowing()
    {
        Assert.False(GlobalHotkeyRegistrar.Unregister(IntPtr.Zero, 0x6A7F));
    }

    [Test]
    public void DescribeWin32Error_IsReadable()
    {
        Assert.Contains("占用", GlobalHotkeyRegistrar.DescribeWin32Error(1409));
        Assert.Contains("未知错误", GlobalHotkeyRegistrar.DescribeWin32Error(0));
        Assert.NotEqual("", GlobalHotkeyRegistrar.DescribeWin32Error(5));
    }
}
