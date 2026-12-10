using BetterGenshinImpact.Core.Recognition.OCR;

namespace BetterGenshinImpact.UnitTest.CoreTests.RecognitionTests.OCRTests;

public class OcrTextNormalizerTests
{
    [Theory]
    [InlineData("Nhận thưởng \"Ủy Thác Mỗi Ngày\"", "Nhanthuong\"UyThacMoiNgay\"")]
    [InlineData("Phái Đi Thám Hiểm", "PhaiDiThamHiem")]
    [InlineData("đi", "di")]
    [InlineData("Expédition", "Expedition")]
    [InlineData("领取「每日委托」 奖励", "领取「每日委托」奖励")]
    [InlineData("한국어", "한국어")]
    [InlineData(" \t\r\n", "")]
    /// <summary>
    /// 归一化应去除空白与附加符号，不改变其他文字
    /// </summary>
    public void Normalize_VariousScripts_ShouldStripWhiteSpaceAndDiacritics(string text, string expected)
    {
        Assert.Equal(expected, OcrTextNormalizer.Normalize(text));
    }

    [Fact]
    /// <summary>
    /// 同一文字的组合形式与分解形式归一化后应一致
    /// </summary>
    public void Normalize_ComposedAndDecomposed_ShouldBeEqual()
    {
        const string text = "Ủy Thác Mỗi Ngày";

        Assert.Equal(
            OcrTextNormalizer.Normalize(text.Normalize(System.Text.NormalizationForm.FormC)),
            OcrTextNormalizer.Normalize(text.Normalize(System.Text.NormalizationForm.FormD)));
    }
}
