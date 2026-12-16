using DevEnv.Core.Input;

namespace DevEnv.Tests;

/// <summary>全局热键校验：Win+Space 等组合应能通过，重复绑定应报错。</summary>
public sealed class HotkeyValidatorTests
{
    [Fact]
    public void WinPlusSpaceIsValid()
    {
        Assert.True(HotkeyParser.TryParse("Win+Space", out HotkeyGesture gesture));
        Assert.True(HotkeyValidator.Validate(gesture).IsValid);
    }

    [Fact]
    public void DuplicateBindingsAreReported()
    {
        var errors = HotkeyValidator.ValidateBindings(
        [
            ("显示主窗口", "Ctrl+Alt+D"),
            ("AI 助手", "Win+Space"),
            ("熔岩翻译", "Alt+Space"),
            ("熔岩剪贴板", "Win+Space"),
        ]);

        Assert.Single(errors);
        Assert.Equal("熔岩剪贴板", errors[0].Id);
    }
}
