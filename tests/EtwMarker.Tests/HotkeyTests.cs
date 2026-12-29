using EtwMarker.Core;

namespace EtwMarker.Tests;

internal sealed class HotkeyTests
{
    [Test]
    public void TryParse_DefaultHotkeys_ProducesExpectedVirtualKeys()
    {
        Assert.True(Hotkey.TryParse("Ctrl+Alt+1", out var numberOne));
        Assert.Equal(HotkeyModifiers.Control | HotkeyModifiers.Alt, numberOne.Modifiers);
        Assert.Equal(0x31, numberOne.VirtualKey);
        Assert.Equal("Ctrl+Alt+1", numberOne.ToString());

        for (var i = 1; i <= 4; i++)
        {
            var text = $"Ctrl+Alt+{i}";
            Assert.True(Hotkey.TryParse(text, out var hotkey), text);
            Assert.Equal(text, hotkey.ToString());
        }
    }

    [Test]
    public void ModifierValues_MatchWin32RegisterHotKeyFlags()
    {
        Assert.Equal(0u, (uint)HotkeyModifiers.None);
        Assert.Equal(0x0001u, (uint)HotkeyModifiers.Alt);
        Assert.Equal(0x0002u, (uint)HotkeyModifiers.Control);
        Assert.Equal(0x0004u, (uint)HotkeyModifiers.Shift);
        Assert.Equal(0x0008u, (uint)HotkeyModifiers.Windows);
        Assert.Equal(0x4000u, GlobalHotkeyRegistrar.NoRepeat);
    }

    [Test]
    public void TryParse_IsCaseInsensitiveAndAcceptsWhitespaceAndAliases()
    {
        var cases = new (string Text, string Canonical)[]
        {
            ("ctrl+alt+1", "Ctrl+Alt+1"),
            ("  ALT + CTRL + z  ", "Ctrl+Alt+Z"),
            ("control + alt + a", "Ctrl+Alt+A"),
            ("windows+shift+pagedown", "Shift+Win+PageDown"),
            ("Win+Alt+d", "Alt+Win+D"),
            ("Shift+F12", "Shift+F12"),
            ("Alt+Space", "Alt+Space"),
            ("Ctrl+Num5", "Ctrl+Num5"),
            ("Ctrl+Numpad5", "Ctrl+Num5"),
            ("Alt+Left", "Alt+Left"),
            ("Alt+ArrowRight", "Alt+Right"),
            ("Ctrl+PgUp", "Ctrl+PageUp"),
            ("Ctrl+PgDn", "Ctrl+PageDown"),
            ("Ctrl+Ins", "Ctrl+Insert"),
            ("Ctrl+Del", "Ctrl+Delete"),
            ("Alt+Escape", "Alt+Esc"),
            ("Ctrl+Return", "Ctrl+Enter"),
            ("Alt+PrtSc", "Alt+PrintScreen"),
            ("Ctrl+Spacebar", "Ctrl+Space"),
        };

        foreach (var (text, canonical) in cases)
        {
            Assert.True(Hotkey.TryParse(text, out var hotkey), $"应能解析：{text}");
            Assert.Equal(canonical, hotkey.ToString(), text);
        }
    }

    [Test]
    public void ToString_AlwaysUsesFixedModifierOrderAndCanonicalKeyNames()
    {
        Assert.True(Hotkey.TryParse("Win+Shift+Alt+Ctrl+F9", out var allModifiers));
        Assert.Equal("Ctrl+Alt+Shift+Win+F9", allModifiers.ToString());

        Assert.True(Hotkey.TryParse("Shift+Win+B", out var twoModifiers));
        Assert.Equal("Shift+Win+B", twoModifiers.ToString());

        Assert.True(Hotkey.TryParse("Ctrl+Numpad0", out var numpad));
        Assert.Equal("Ctrl+Num0", numpad.ToString());
    }

    [Test]
    public void TryParse_RejectsMalformedOrUnsafeCombinations()
    {
        var invalid = new[]
        {
            null, "", "   ", "Ctrl", "Ctrl+Alt", "Alt+Shift", "Win",
            "F12", "A", "1", "Space",
            "Ctrl+Alt+", "+Ctrl+Alt+A", "Ctrl++A", "Ctrl+Alt++", "Ctrl + + A",
            "Ctrl+Ctrl+A", "Alt+Alt+F1", "Ctrl+Alt+1+2", "Ctrl+Alt+Foo", "Ctrl+Alt+OemPlus",
            "Ctrl+Alt+回车", "Ctrll+Alt+A", "Super+Alt+A", "Ctrl+Alt+Ctrl",
        };

        foreach (var text in invalid)
        {
            Assert.False(Hotkey.TryParse(text, out var hotkey), $"不应解析：{text ?? "<null>"}");
            Assert.Equal(default, hotkey, $"失败时不应输出部分结果：{text ?? "<null>"}");
        }
    }

    [Test]
    public void TryParse_SupportsEveryFunctionKeyAndLetterAndDigit()
    {
        for (var i = 1; i <= 24; i++)
        {
            Assert.True(Hotkey.TryParse($"Ctrl+F{i}", out var hotkey), $"F{i}");
            Assert.Equal(0x6F + i, hotkey.VirtualKey);
            Assert.Equal($"Ctrl+F{i}", hotkey.ToString());
        }

        for (var letter = 'A'; letter <= 'Z'; letter++)
        {
            Assert.True(Hotkey.TryParse($"Alt+{letter}", out var hotkey), letter.ToString());
            Assert.Equal((int)letter, hotkey.VirtualKey);
        }

        for (var digit = '0'; digit <= '9'; digit++)
        {
            Assert.True(Hotkey.TryParse($"Win+{digit}", out var hotkey), digit.ToString());
            Assert.Equal((int)digit, hotkey.VirtualKey);
        }
    }

    [Test]
    public void TryFromVirtualKey_RoundTripsSupportedKeys()
    {
        var cases = new (string Text, int VirtualKey)[]
        {
            ("Ctrl+Alt+1", 0x31),
            ("Ctrl+Alt+Shift+Z", 0x5A),
            ("Shift+F8", 0x77),
            ("Alt+Num9", 0x69),
            ("Ctrl+PageDown", 0x22),
            ("Win+Space", 0x20),
            ("Ctrl+Alt+Delete", 0x2E),
        };

        foreach (var (text, virtualKey) in cases)
        {
            Assert.True(Hotkey.TryParse(text, out var expected), text);
            Assert.True(Hotkey.TryFromVirtualKey(virtualKey, expected.Modifiers, out var actual), text);
            Assert.Equal(expected, actual);
            Assert.Equal(text, actual.ToString());
        }
    }

    [Test]
    public void TryFromVirtualKey_RejectsMissingModifiersUnknownKeysAndUnknownFlags()
    {
        Assert.False(Hotkey.TryFromVirtualKey(0x41, HotkeyModifiers.None, out _));
        Assert.False(Hotkey.TryFromVirtualKey(0x41, (HotkeyModifiers)NoRepeatFlag, out _));
        Assert.False(Hotkey.TryFromVirtualKey(0x41, HotkeyModifiers.Control | (HotkeyModifiers)NoRepeatFlag, out _));
        Assert.False(Hotkey.TryFromVirtualKey(0x10, HotkeyModifiers.Control, out _), "SHIFT 等纯修饰键不能作为主键");
        Assert.False(Hotkey.TryFromVirtualKey(0xFF, HotkeyModifiers.Control, out _));
        Assert.False(Hotkey.TryFromVirtualKey(0, HotkeyModifiers.Control, out _));

        Assert.False(Hotkey.TryFromVirtualKey(0xBB, HotkeyModifiers.Control, out _), "未收录的 OEM 标点键应被拒绝");
    }

    [Test]
    public void Hotkey_ValueEquality_DistinguishesModifiersAndKeys()
    {
        Assert.True(Hotkey.TryParse("Ctrl+Alt+1", out var first));
        Assert.True(Hotkey.TryParse("Alt+Ctrl+1", out var second));
        Assert.True(Hotkey.TryParse("Ctrl+Alt+2", out var otherKey));
        Assert.True(Hotkey.TryParse("Ctrl+Shift+1", out var otherModifiers));

        Assert.Equal(first, second);
        Assert.Equal(first.GetHashCode(), second.GetHashCode());
        Assert.NotEqual(first, otherKey);
        Assert.NotEqual(first, otherModifiers);
        Assert.Equal(3, new[] { first, second, otherKey, otherModifiers }.Distinct().Count());
    }

    private const uint NoRepeatFlag = 0x4000;
}
