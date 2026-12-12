using System.Globalization;
using BetterGenshinImpact.Core.Recognition;
using BetterGenshinImpact.Core.Recognition.OCR.Paddle;

namespace BetterGenshinImpact.UnitTest.CoreTests.RecognitionTests.OCRTests
{
    /// <summary>
    /// 需要语言专用 OCR 模型的测试。这类模型不随仓库分发，本机没有模型文件时自动跳过
    /// </summary>
    public sealed class DedicatedOcrModelTheoryAttribute : TheoryAttribute
    {
        public DedicatedOcrModelTheoryAttribute(string language)
        {
            var missing = PaddleOcrModelSelector
                .Select(PaddleOcrModelConfig.V5Auto, new CultureInfo(language), _ => true)
                .MissingRecognitionFiles();
            if (missing.Count > 0)
            {
                Skip = $"缺少 OCR 模型文件：{string.Join("、", missing)}";
            }
        }
    }
}
