using BetterGenshinImpact.Core.Recognition.OCR;

namespace BetterGenshinImpact.UnitTest.CoreTests.RecognitionTests.OCRTests;

public class OcrTextMatcherTests
{
    [Theory]
    [InlineData("xxabcdefxx", "abcdef", 0, true)]
    [InlineData("xxabXdefxx", "abcdef", 0, false)]
    [InlineData("xxabXdefxx", "abcdef", 1, true)] // 认错一个字
    [InlineData("xxabbcdefxx", "abcdef", 1, true)] // 多一个字
    [InlineData("xxabdefxx", "abcdef", 1, true)] // 少一个字
    [InlineData("xxaXcdXfxx", "abcdef", 1, false)]
    [InlineData("xxaXcdXfxx", "abcdef", 2, true)]
    [InlineData("bcdef", "abcdef", 1, true)] // 位于开头
    [InlineData("xxabcde", "abcdef", 1, true)] // 位于结尾
    [InlineData("", "abcdef", 1, false)]
    /// <summary>
    /// 文本中任意一段与关键词的差异不超过允许的错字数时视为包含
    /// </summary>
    public void Contains_WithAllowedErrors_ShouldMatchSubstring(string text, string keyword, int maxErrors, bool expected)
    {
        Assert.Equal(expected, OcrTextMatcher.Contains(text, keyword, maxErrors));
    }
}
