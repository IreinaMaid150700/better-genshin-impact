using System.Drawing;
using BetterGenshinImpact.GameTask.AutoPick;
using BetterGenshinImpact.UnitTest.CoreTests.RecognitionTests.OCRTests;
using OpenCvSharp;
using OpenCvSharp.Extensions;
using Rect = OpenCvSharp.Rect;

namespace BetterGenshinImpact.UnitTest.GameTaskTests.AutoPickTests;

[Collection("Init Collection")]
public class AutoPickTextLinesTests
{
    private readonly PaddleFixture _paddle;

    public AutoPickTextLinesTests(PaddleFixture paddle)
    {
        _paddle = paddle;
    }

    /// <summary>
    /// 1080p 下拾取键所在行的文字区域：高度与拾取键模板相同（32 像素）
    /// </summary>
    private static readonly Rect TextRect = new(0, 40, 285, 32);

    [Fact]
    /// <summary>
    /// 实机截图（越南语“Hạt Giống Quả Dâu Đỏ”）：两行名称的第一行从文字区域上方 9 像素开始，
    /// 第二行一半落在区域外。应找出两整行，第一行包含上方的声调符号
    /// </summary>
    public void Find_TwoLineName_ShouldReturnBothFullLines()
    {
        using var grey = new Mat(120, 285, MatType.CV_8UC1, Scalar.All(40));
        grey.Rectangle(new Rect(20, 29, 4, 2), Scalar.All(255), -1); // 声调符号，与字母之间有空隙
        grey.Rectangle(new Rect(0, 33, 250, 16), Scalar.All(255), -1); // 第一行字母
        grey.Rectangle(new Rect(30, 49, 4, 6), Scalar.All(255), -1); // 第一行字母下方的点与下伸部分
        grey.Rectangle(new Rect(0, 61, 30, 19), Scalar.All(255), -1); // 第二行“Đỏ”

        var lines = AutoPickTextLines.Find(grey, TextRect, 1);

        Assert.Equal(2, lines.Count);
        Assert.True(lines[0].Top <= 29 && lines[0].Bottom >= 55, $"第一行 {lines[0]}");
        Assert.True(lines[1].Top <= 61 && lines[1].Bottom >= 80, $"第二行 {lines[1]}");
        Assert.True(lines[0].Bottom <= lines[1].Top, "两行不应重叠");
    }

    [Fact]
    /// <summary>
    /// 拾取项淡入时文字还没到最亮（实机：尘歌壶作物“Thời gian cần: 1 giờ / 14 phút”），
    /// 仍应找出两行，不能退回到按拾取键高度截取（会把两行都切成一半）
    /// </summary>
    public void Find_FadingTwoLineName_ShouldStillReturnTwoLines()
    {
        using var grey = new Mat(120, 285, MatType.CV_8UC1, Scalar.All(40));
        grey.Rectangle(new Rect(0, 31, 250, 25), Scalar.All(175), -1);
        grey.Rectangle(new Rect(0, 61, 80, 19), Scalar.All(175), -1);

        var lines = AutoPickTextLines.Find(grey, TextRect, 1);

        Assert.Equal(2, lines.Count);
    }

    [Fact]
    /// <summary>
    /// 两行之间被滚动残影连成一片时只能找到一个高块，应判定为多于一行
    /// </summary>
    public void IsTallerThanOneLine_MergedTwoLines_ShouldBeTrue()
    {
        using var grey = new Mat(120, 285, MatType.CV_8UC1, Scalar.All(40));
        grey.Rectangle(new Rect(0, 31, 250, 49), Scalar.All(255), -1);

        var lines = AutoPickTextLines.Find(grey, TextRect, 1);

        Assert.Single(lines);
        Assert.True(AutoPickTextLines.IsTallerThanOneLine(lines[0], 1));
    }

    [Fact]
    /// <summary>
    /// 普通单行名称（含声调符号与下伸部分）不应被判定为多行
    /// </summary>
    public void IsTallerThanOneLine_SingleLine_ShouldBeFalse()
    {
        using var grey = new Mat(120, 285, MatType.CV_8UC1, Scalar.All(40));
        grey.Rectangle(new Rect(0, 41, 200, 30), Scalar.All(255), -1);

        var lines = AutoPickTextLines.Find(grey, TextRect, 1);

        Assert.Single(lines);
        Assert.False(AutoPickTextLines.IsTallerThanOneLine(lines[0], 1));
    }

    [Fact]
    /// <summary>
    /// 单行名称居中于拾取键，上方的选中框边框只有 1 像素高，不能算作一行
    /// </summary>
    public void Find_SingleLineNameWithBoxBorder_ShouldReturnOneLine()
    {
        using var grey = new Mat(120, 285, MatType.CV_8UC1, Scalar.All(40));
        grey.Rectangle(new Rect(0, 27, 285, 1), Scalar.All(255), -1); // 选中框边框
        grey.Rectangle(new Rect(0, 44, 200, 22), Scalar.All(255), -1); // 文字

        var lines = AutoPickTextLines.Find(grey, TextRect, 1);

        Assert.Single(lines);
    }

    [DedicatedOcrModelTheory("vi")]
    [InlineData("Hạt Giống Quả Dâu", "Đỏ", "Hạt Giống Quả Dâu Đỏ")]
    /// <summary>
    /// 两行名称逐行识别后拼接，结果与名单中的名称匹配
    /// </summary>
    public void Ocr_TwoLineName_ShouldMatchFullName(string line1, string line2, string fullName)
    {
        using var src = DrawTwoLines(line1, line2);
        using var grey = src.CvtColor(ColorConversionCodes.BGR2GRAY);
        var lines = AutoPickTextLines.Find(grey, new Rect(0, 40, src.Width, 32), 1);

        var text = AutoPickTextLines.Ocr(src, lines, _paddle.Get("vi"));

        Assert.True(AutoPickText.ToKey(fullName, "vi") == AutoPickText.ToKey(AutoPickText.Clean(text, "vi"), "vi"),
            $"识别结果 \"{text}\"，文字行 {string.Join(", ", lines)}");
    }

    /// <summary>
    /// 按实机两行名称的位置画白字：第一行顶部在文字区域上方，第二行一半在区域下方
    /// </summary>
    private static Mat DrawTwoLines(string line1, string line2)
    {
        using var bitmap = new Bitmap(420, 120);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.Clear(Color.FromArgb(40, 44, 60));
            // 游戏拾取文字是粗体；细笔画会被 TextRectExtractor 的腐蚀操作抹掉
            using var font = new Font("Arial", 17, FontStyle.Bold);
            g.DrawString(line1, font, Brushes.White, 0, 26);
            g.DrawString(line2, font, Brushes.White, 0, 56);
        }

        using var mat4 = bitmap.ToMat();
        return mat4.CvtColor(ColorConversionCodes.RGBA2BGR);
    }
}
