using BetterGenshinImpact.GameTask.AutoPick;

namespace BetterGenshinImpact.UnitTest.GameTaskTests.AutoPickTests;

public class AutoPickTextTests
{
    [Theory]
    [InlineData("【原萃树脂】", "「原萃树脂」")]
    [InlineData(" ·苹果1", "苹果")]
    [InlineData("「金蕨」的种子", "「金蕨」的种子")]
    [InlineData("「金蕨", "「金蕨」")]
    [InlineData("金蕨」", "「金蕨」")]
    [InlineData("调查！", "调查！")]
    [InlineData("abc", "")]
    /// <summary>
    /// 中文客户端保持原有的清理规则
    /// </summary>
    public void Clean_Chinese_ShouldKeepOriginalRules(string ocrText, string expected)
    {
        Assert.Equal(expected, AutoPickText.Clean(ocrText, "zh-Hans"));
        Assert.Equal(expected, AutoPickText.Clean(ocrText, "zh-Hant"));
    }

    [Theory]
    [InlineData("• Mật Ong ›", "Mật Ong")]
    [InlineData("Mật Ong", "Mật Ong")]
    [InlineData("  \"Hoa Ngọt\"  ", "Hoa Ngọt")]
    [InlineData("› Sweet Flower", "Sweet Flower")]
    [InlineData("··", "")]
    /// <summary>
    /// 拉丁文字客户端只去掉两端的非字母数字字符，不能把文字当成非中文全部删掉
    /// </summary>
    public void Clean_Latin_ShouldTrimOnlyNonLetterEdges(string ocrText, string expected)
    {
        Assert.Equal(expected, AutoPickText.Clean(ocrText, "vi"));
    }

    [Theory]
    [InlineData("Mật Ong", "MậtOng")]
    [InlineData("Mật Ong", "Mât Ong")]
    [InlineData("Mật Ong", "mật ong")]
    [InlineData("Đóa Hoa Băng Vụ", "Doa Hoa Bang Vu")]
    /// <summary>
    /// OCR 丢空格、认错声调或大小写时，匹配键应一致
    /// </summary>
    public void ToKey_Latin_ShouldTolerateOcrDiacriticAndSpaceErrors(string name, string ocrText)
    {
        Assert.Equal(AutoPickText.ToKey(name, "vi"), AutoPickText.ToKey(ocrText, "vi"));
    }

    [Fact]
    public void ToKey_Chinese_ShouldBeUnchanged()
    {
        Assert.Equal("「金蕨」的种子", AutoPickText.ToKey("「金蕨」的种子", "zh-Hans"));
    }

    [Theory]
    [InlineData("盐", "zh-Hans", false)]
    [InlineData("糖", "zh-Hans", false)]
    [InlineData("苹", "zh-Hans", true)]
    [InlineData("苹果", "zh-Hans", false)]
    [InlineData("", "vi", true)]
    [InlineData("M", "vi", true)]
    [InlineData("Mật Ong", "vi", false)]
    public void IsTooShort_ShouldFollowLanguageRules(string text, string language, bool expected)
    {
        Assert.Equal(expected, AutoPickText.IsTooShort(text, language));
    }

    [Theory]
    [InlineData("zh-Hans", true)]
    [InlineData("zh-Hant", true)]
    [InlineData("vi", false)]
    [InlineData("en", false)]
    /// <summary>
    /// Yap 模型的字典只有中文字符
    /// </summary>
    public void CanUseYap_ShouldOnlyAllowChinese(string language, bool expected)
    {
        Assert.Equal(expected, AutoPickText.CanUseYap(language));
    }

    [Fact]
    public void ToKeySet_ShouldMatchCleanedOcrText()
    {
        var set = AutoPickText.ToKeySet(["Mật Ong", "Hoa Ngọt"], "vi");
        Assert.Contains(AutoPickText.ToKey(AutoPickText.Clean("• Mât Ong", "vi"), "vi"), set);
        Assert.DoesNotContain(AutoPickText.ToKey("Muối", "vi"), set);
    }
}
