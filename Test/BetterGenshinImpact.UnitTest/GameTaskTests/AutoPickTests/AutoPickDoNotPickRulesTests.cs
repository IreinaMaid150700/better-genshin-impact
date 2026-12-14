using BetterGenshinImpact.GameTask.AutoPick;

namespace BetterGenshinImpact.UnitTest.GameTaskTests.AutoPickTests;

public class AutoPickDoNotPickRulesTests
{
    [Theory]
    [InlineData("尚需生长时间：12小时", true)]
    [InlineData("我在「悬木人」的声望", true)]
    [InlineData("霜月之坊", true)]
    [InlineData("蛋卷工坊", true)]
    [InlineData("魔女的花园", true)]
    [InlineData("月谕圣牌", true)]
    [InlineData("苹果", false)]
    [InlineData("我在这里", false)]
    /// <summary>
    /// 中文客户端的特殊不拾取规则，从触发器中抽出后行为不变
    /// </summary>
    public void IsMatch_ShouldKeepOriginalChineseRules(string text, bool expected)
    {
        Assert.Equal(expected, AutoPickDoNotPickRules.IsMatch(text));
    }
}
