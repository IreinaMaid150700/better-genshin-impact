using BetterGenshinImpact.Core.Recognition;
using BetterGenshinImpact.Core.Recognition.ONNX;
using System.Collections.Concurrent;
using System.Globalization;
using BetterGenshinImpact.Core.Recognition.OCR.Paddle;

namespace BetterGenshinImpact.UnitTest.CoreTests.RecognitionTests.OCRTests
{
    public class PaddleFixture
    {
        private readonly ConcurrentDictionary<string, PaddleOcrService> _paddleOcrServices = new();

        public PaddleOcrService Get(string cultureInfoName = "zh-Hans", string version = "V5")
        {
            return _paddleOcrServices.GetOrAdd(cultureInfoName + "_" + version, _ =>
            {
                lock (_paddleOcrServices)
                {
                    if (version == "V5")
                    {
                        return new PaddleOcrService(new BgiOnnxSessionFactory(new FakeLogger<BgiOnnxFactory>(),
                                ResolvedInferenceRuntime.Cpu()),
                            SelectModel(PaddleOcrModelConfig.V5Auto, cultureInfoName));
                    }
                    else if (version == "V4")
                    {
                        return new PaddleOcrService(new BgiOnnxSessionFactory(new FakeLogger<BgiOnnxFactory>(),
                                ResolvedInferenceRuntime.Cpu()),
                            SelectModel(PaddleOcrModelConfig.V4Auto, cultureInfoName));
                    }
                    else
                    {
                        throw new NotSupportedException();
                    }
                }
            });
        }

        // 与主程序使用同一套选择规则，有语言专用模型且文件齐全时会用上
        private static PaddleOcrService.PaddleOcrModelType SelectModel(PaddleOcrModelConfig config, string cultureInfoName)
        {
            return PaddleOcrModelSelector.Select(config, new CultureInfo(cultureInfoName),
                model => model.MissingRecognitionFiles().Count == 0);
        }
    }
}
