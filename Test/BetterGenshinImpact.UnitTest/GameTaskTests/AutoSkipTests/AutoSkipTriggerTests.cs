using BetterGenshinImpact.GameTask.AutoSkip;
using BetterGenshinImpact.GameTask.Model.Area;

namespace BetterGenshinImpact.UnitTest.GameTaskTests.AutoSkipTests;

public class AutoSkipTriggerTests
{
    private static Region Option(int x, int y, string text)
    {
        return new Region(x, y, 200, 30) { Text = text };
    }

    [Fact]
    /// <summary>
    /// OCR 有时会把一个选项拆成左右两段，应按从左到右拼接同一行的文本
    /// </summary>
    public void GetRowText_OptionSplitIntoTwoRegions_ShouldJoinSameRow()
    {
        var right = Option(350, 98, "\"Ủy Thác Mỗi Ngày\"");
        var left = Option(212, 102, "Nhận thưởng");
        var nextRow = Option(212, 176, "Phái Đi Thám Hiểm");
        Region[] options = [right, left, nextRow];

        Assert.Equal("Nhận thưởng\"Ủy Thác Mỗi Ngày\"", AutoSkipTrigger.GetRowText(options, left));
        Assert.Equal("Nhận thưởng\"Ủy Thác Mỗi Ngày\"", AutoSkipTrigger.GetRowText(options, right));
        Assert.Equal("Phái Đi Thám Hiểm", AutoSkipTrigger.GetRowText(options, nextRow));
    }
}
