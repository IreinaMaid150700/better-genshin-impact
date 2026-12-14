using BetterGenshinImpact.GameTask.AutoPick;

namespace BetterGenshinImpact.UnitTest.GameTaskTests.AutoPickTests;

public class AutoPickPatternListTests
{
    [Fact]
    /// <summary>
    /// 带占位符的模板（如尘歌壶作物的剩余生长时间）应匹配任意填充内容
    /// </summary>
    public void IsMatch_TemplateWithPlaceholders_ShouldMatchAnyFilling()
    {
        var list = AutoPickPatternList.Create(["{0} (Thời gian sinh trưởng cần: {1})"], "vi");
        var ocrText = AutoPickText.Clean("Hoa Ngọt (Thời gian sinh trưởng cần: 12 giờ 30 phút)", "vi");

        Assert.True(list.IsMatch(ocrText));
        Assert.False(list.IsMatch(AutoPickText.Clean("Hoa Ngọt", "vi")));
    }

    [Fact]
    public void IsMatch_TemplateWithoutPlaceholder_ShouldMatchExactly()
    {
        var list = AutoPickPatternList.Create(["Thời gian cần"], "vi");

        Assert.True(list.IsMatch("Thời gian cần"));
        Assert.True(list.IsMatch("Thoi gian can"));
        Assert.False(list.IsMatch("Thời gian cần thêm"));
    }

    [Fact]
    /// <summary>
    /// 只有占位符、几乎没有固定文字的模板会匹配所有文字，必须丢弃
    /// </summary>
    public void Create_TemplateWithTooLittleLiteralText_ShouldBeIgnored()
    {
        var list = AutoPickPatternList.Create(["{0}", "{0}: {1}", "#{NICKNAME}"], "vi");

        Assert.False(list.IsMatch("Mật Ong"));
        Assert.Equal(0, list.Count);
    }

    [Fact]
    public void IsMatch_Chinese_ShouldUseRawText()
    {
        var list = AutoPickPatternList.Create(["{0}（尚需生长时间：{1}）"], "zh-Hant");

        Assert.True(list.IsMatch("甜甜花（尚需生长时间：12小时30分）"));
        Assert.False(list.IsMatch("甜甜花"));
    }
}
