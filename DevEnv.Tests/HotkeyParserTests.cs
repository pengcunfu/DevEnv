using DevEnv.Core.Input;

namespace DevEnv.Tests;

/// <summary>组合键文本解析与格式化。</summary>
public sealed class HotkeyParserTests
{
    [Theory]
    [InlineData("Win+Space", HotkeyModifiers.Windows, 0x20)]
    [InlineData("win+space", HotkeyModifiers.Windows, 0x20)]
    [InlineData("Ctrl+Alt+I", HotkeyModifiers.Control | HotkeyModifiers.Alt, 0x49)]
    public void TryParseRecognizesModifiersAndKeys(string text, HotkeyModifiers modifiers, int virtualKey)
    {
        Assert.True(HotkeyParser.TryParse(text, out HotkeyGesture gesture));
        Assert.Equal(modifiers, gesture.Modifiers);
        Assert.Equal(virtualKey, gesture.VirtualKey);
    }

    [Fact]
    public void FormatCanonicalWritesWinPlusSpace()
    {
        Assert.True(HotkeyParser.TryParse("space+win", out HotkeyGesture gesture));
        Assert.Equal("Win+Space", HotkeyParser.FormatCanonical(gesture));
    }
}
