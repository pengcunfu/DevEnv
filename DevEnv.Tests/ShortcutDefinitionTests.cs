using DevEnv.Core.SigXor.Toolkit;

namespace DevEnv.Tests;

/// <summary>语音键与低级键盘钩子的虚拟键码归一化。</summary>
public sealed class ShortcutDefinitionTests
{
    [Theory]
    [InlineData(0x12, false, 0xA4)]
    [InlineData(0x12, true, 0xA5)]
    [InlineData(0x11, true, 0xA3)]
    [InlineData(0x11, false, 0xA2)]
    [InlineData(0x10, true, 0xA1)]
    [InlineData(0x10, false, 0xA0)]
    [InlineData(0xA4, true, 0xA4)]
    [InlineData(0xA5, false, 0xA5)]
    [InlineData(0x41, true, 0x41)]
    public void NormalizeModifierKeyMapsGenericModifiersToSide(
        int virtualKey, bool extended, int expected)
    {
        Assert.Equal(expected, ShortcutDefinition.NormalizeModifierKey(virtualKey, extended));
    }

    [Theory]
    [InlineData("right-alt", 0xA5)]
    [InlineData(null, 0xA5)]
    [InlineData("", 0xA5)]
    [InlineData("left-alt", 0xA4)]
    [InlineData("right-ctrl", 0xA3)]
    [InlineData("left-ctrl", 0xA2)]
    [InlineData("caps-lock", 0x14)]
    public void ToVoiceVirtualKeyMatchesSetting(string? shortcut, int expected)
    {
        Assert.Equal(expected, ShortcutDefinition.ToVoiceVirtualKey(shortcut));
    }
}
