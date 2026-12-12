using System.Globalization;
using BetterGenshinImpact.Core.Recognition;
using BetterGenshinImpact.Core.Recognition.OCR.Paddle;
using BetterGenshinImpact.Core.Recognition.ONNX;
using ModelType = BetterGenshinImpact.Core.Recognition.OCR.Paddle.PaddleOcrService.PaddleOcrModelType;

namespace BetterGenshinImpact.UnitTest.CoreTests.RecognitionTests.OCRTests
{
    public class PaddleOcrModelSelectorTests
    {
        private const string Vietnamese = "PpOcrRecV6Vietnamese";

        private static string SelectRecognition(PaddleOcrModelConfig config, string language, bool modelAvailable)
        {
            return PaddleOcrModelSelector.Select(config, new CultureInfo(language), _ => modelAvailable).RecognitionModel.Name;
        }

        /// <summary>
        /// 自动模式：语言有专用模型且文件齐全时使用专用模型
        /// </summary>
        [Theory]
        [InlineData(PaddleOcrModelConfig.V4Auto, "vi")]
        [InlineData(PaddleOcrModelConfig.V5Auto, "vi")]
        [InlineData(PaddleOcrModelConfig.V4Auto, "vi-VN")]
        public void Select_AutoWithDedicatedModel_ShouldUseDedicatedModel(PaddleOcrModelConfig config, string language)
        {
            var model = PaddleOcrModelSelector.Select(config, new CultureInfo(language), _ => true);

            Assert.Equal(Vietnamese, model.RecognitionModel.Name);
            Assert.Equal("PpOcrDetV5", model.DetectionModel.Name);
        }

        /// <summary>
        /// 自动模式：专用模型缺文件时与没有专用模型时一样
        /// </summary>
        [Theory]
        [InlineData(PaddleOcrModelConfig.V4Auto)]
        [InlineData(PaddleOcrModelConfig.V5Auto)]
        public void Select_AutoWithMissingDedicatedModel_ShouldFallBack(PaddleOcrModelConfig config)
        {
            Assert.Equal("PpOcrRecV5Latin", SelectRecognition(config, "vi", false));
        }

        /// <summary>
        /// 直接选择专用模型：与游戏语言无关，缺文件时回退到该语言的内置模型
        /// </summary>
        [Theory]
        [InlineData("vi", true, Vietnamese)]
        [InlineData("vi", false, "PpOcrRecV5Latin")]
        [InlineData("zh-Hans", true, Vietnamese)]
        [InlineData("zh-Hans", false, "PpOcrRecV5Latin")]
        public void Select_ExplicitDedicatedModel_ShouldIgnoreGameLanguage(string language, bool available, string expected)
        {
            Assert.Equal(expected, SelectRecognition(PaddleOcrModelConfig.V6Vietnamese, language, available));
        }

        /// <summary>
        /// 明确选择了其他模型时，不受语言专用模型影响
        /// </summary>
        [Theory]
        [InlineData(PaddleOcrModelConfig.V4, "PpOcrDetV4", "PpOcrRecV4")]
        [InlineData(PaddleOcrModelConfig.V4En, "PpOcrDetV4", "PpOcrRecV4En")]
        [InlineData(PaddleOcrModelConfig.V5, "PpOcrDetV5", "PpOcrRecV5")]
        [InlineData(PaddleOcrModelConfig.V5Latin, "PpOcrDetV5", "PpOcrRecV5Latin")]
        [InlineData(PaddleOcrModelConfig.V5Eslav, "PpOcrDetV5", "PpOcrRecV5Eslav")]
        [InlineData(PaddleOcrModelConfig.V5Korean, "PpOcrDetV5", "PpOcrRecV5Korean")]
        [InlineData(PaddleOcrModelConfig.V6, "PpOcrDetV6", "PpOcrRecV6")]
        public void Select_ExplicitModel_ShouldBeKept(PaddleOcrModelConfig config, string detection, string recognition)
        {
            foreach (var language in new[] { "vi", "zh-Hans", "en" })
            {
                foreach (var available in new[] { true, false })
                {
                    var model = PaddleOcrModelSelector.Select(config, new CultureInfo(language), _ => available);

                    Assert.Equal(detection, model.DetectionModel.Name);
                    Assert.Equal(recognition, model.RecognitionModel.Name);
                }
            }
        }

        /// <summary>
        /// 没有专用模型的语言，自动模式的结果必须与引入专用模型之前一致
        /// </summary>
        [Theory]
        [InlineData("zh-Hans", "PpOcrRecV4", "PpOcrRecV5")]
        [InlineData("zh-Hant", "PpOcrRecV5", "PpOcrRecV5")]
        [InlineData("en", "PpOcrRecV4En", "PpOcrRecV5")]
        [InlineData("fr", "PpOcrRecV5Latin", "PpOcrRecV5Latin")]
        [InlineData("it", "PpOcrRecV5Latin", "PpOcrRecV5Latin")]
        [InlineData("ko", "PpOcrRecV5Korean", "PpOcrRecV5Korean")]
        [InlineData("ru", "PpOcrRecV5Eslav", "PpOcrRecV5Eslav")]
        [InlineData("ja", "PpOcrRecV4", "PpOcrRecV5")]
        public void Select_AutoWithoutDedicatedModel_ShouldBeUnchanged(string language, string v4Auto, string v5Auto)
        {
            foreach (var available in new[] { true, false })
            {
                Assert.Equal(v4Auto, SelectRecognition(PaddleOcrModelConfig.V4Auto, language, available));
                Assert.Equal(v5Auto, SelectRecognition(PaddleOcrModelConfig.V5Auto, language, available));
            }
        }

        [Theory]
        [InlineData("vi", true)]
        [InlineData("zh-Hans", false)]
        [InlineData("zh-Hant", false)]
        [InlineData("en", false)]
        [InlineData("fr", false)]
        [InlineData("it", false)]
        public void HasDedicatedModel_ShouldOnlyBeTrueForListedLanguages(string language, bool expected)
        {
            Assert.Equal(expected, PaddleOcrModelSelector.HasDedicatedModel(new CultureInfo(language)));
        }

        /// <summary>
        /// 配置以数字形式保存，取值不能与上游将来新增的值冲突
        /// </summary>
        [Fact]
        public void VietnameseConfigValue_ShouldStayOutOfUpstreamRange()
        {
            Assert.Equal(100, (int)PaddleOcrModelConfig.V6Vietnamese);
        }

        [Theory]
        [InlineData(new string[] { }, new[] { "slim.onnx", "inference.yml" })]
        [InlineData(new[] { "slim.onnx" }, new[] { "inference.yml" })]
        [InlineData(new[] { "inference.yml" }, new[] { "slim.onnx" })]
        [InlineData(new[] { "slim.onnx", "inference.yml" }, new string[] { })]
        public void MissingRecognitionFiles_ShouldListAbsentFiles(string[] existing, string[] expectedMissing)
        {
            var directory = Directory.CreateTempSubdirectory("bgi-ocr-model-");
            try
            {
                foreach (var name in existing)
                {
                    File.WriteAllText(Path.Combine(directory.FullName, name), "");
                }

                var recognitionModel = new BgiOnnxModel("Test", Path.Combine(directory.FullName, "slim.onnx"), directory.FullName);
                var modelType = ModelType.V5Latin with { RecognitionModel = recognitionModel };

                Assert.Equal(expectedMissing.Select(name => Path.Combine(directory.FullName, name)), modelType.MissingRecognitionFiles());
            }
            finally
            {
                directory.Delete(true);
            }
        }
    }
}
