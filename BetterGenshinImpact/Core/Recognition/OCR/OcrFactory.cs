using System;
using System.Globalization;
using System.Threading.Tasks;
using BetterGenshinImpact.Core.Config;
using BetterGenshinImpact.Core.Recognition.OCR.Paddle;
using BetterGenshinImpact.Core.Recognition.ONNX;
using BetterGenshinImpact.GameTask;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace BetterGenshinImpact.Core.Recognition.OCR;

public class OcrFactory : IDisposable
{
    // public static IOcrService Media = Create(OcrEngineTypes.Media);


    public static IOcrService Paddle => App.ServiceProvider.GetRequiredService<OcrFactory>().PaddleOcr;
    public IOcrService PaddleOcr
    {
        get
        {
            lock (_serviceLock)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                return _paddleOcrService ??= Create(OcrEngineTypes.Paddle);
            }
        }
    }
    private readonly object _serviceLock = new();
    private bool _disposed;
    private PaddleOcrService.PaddleOcrModelType? _activeModelType;
    public PaddleOcrService.PaddleOcrModelType ActiveModelType
    {
        get { lock (_serviceLock) return _activeModelType ?? ResolveModelType(); }
    }

    private IOcrService? _paddleOcrService;
    private readonly ILogger<BgiOnnxFactory> _logger;
    private readonly OtherConfig.Ocr _config;

    /// <summary>
    ///  OCR 工厂,不可以直接实例化,请使用 App.ServiceProvider获取实例
    /// </summary>
    /// <param name="logger"></param>
    public OcrFactory(ILogger<BgiOnnxFactory> logger)
    {
        _logger = logger;
        _config = GetConfig();
    }

    /// <summary>
    /// 创建
    /// </summary>
    private IOcrService Create(OcrEngineTypes type)
    {
        var result = type switch
        {
            OcrEngineTypes.Paddle => CreatePaddleOcrInstance(),
            _ => throw new ArgumentOutOfRangeException(Enum.GetName(type), type, "不支持的 OCR 引擎类型")
        };
        _logger.LogDebug("创建了类型为 {Type} 的 OCR服务", Enum.GetName(type));
        return result;
    }

    /// <summary>
    /// 获取 OCR 配置
    /// 为了单元测试
    /// </summary>
    /// <returns></returns>
    private OtherConfig.Ocr GetConfig()
    {
        try
        {
            // 直接使用配置
            return TaskContext.Instance().Config.OtherConfig.OcrConfig;
        }
        catch (Exception e)
        {
            // 如果配置获取失败，使用默认配置
            _logger.LogWarning(e, "获取 OCR 配置失败，使用默认配置");
            return new OtherConfig.Ocr();
        }
    }

    /// <summary>
    /// 若果配置中没有设置文化信息，则使用默认的文化信息
    /// 为了单元测试
    /// </summary>
    /// <returns></returns>
    private CultureInfo GetCultureInfo()
    {
        try
        {
            return new CultureInfo(TaskContext.Instance().Config.OtherConfig.GameCultureInfoName);
        }
        catch (Exception e)
        {
            var result = new CultureInfo(new OtherConfig().GameCultureInfoName);
            _logger.LogInformation("获取游戏文化信息失败，使用默认文化信息: {CultureInfo}", result.Name);
            return result;
        }
    }

    private PaddleOcrService CreatePaddleOcrInstance()
    {
        _activeModelType = ResolveModelType();
        LogModelChoice(_activeModelType);
        return new PaddleOcrService(App.ServiceProvider.GetRequiredService<BgiOnnxFactory>(), _activeModelType);
    }

    private PaddleOcrService.PaddleOcrModelType ResolveModelType()
    {
        return PaddleOcrModelSelector.Select(_config.PaddleOcrModelConfig, GetCultureInfo(),
            model => model.MissingRecognitionFiles().Count == 0);
    }

    /// <summary>
    /// 只在创建 OCR 服务时调用，避免每次读取 <see cref="ActiveModelType"/> 都写日志
    /// </summary>
    private void LogModelChoice(PaddleOcrService.PaddleOcrModelType selected)
    {
        _logger.LogDebug("OCR 使用模型 {Detection} 和 {Recognition}",
            selected.DetectionModel.Name, selected.RecognitionModel.Name);

        // 假设文件齐全时会选中的模型，与实际选中的不同说明它缺文件
        var preferred = PaddleOcrModelSelector.Select(_config.PaddleOcrModelConfig, GetCultureInfo(), _ => true);
        if (preferred != selected)
        {
            _logger.LogWarning("OCR 模型 {Preferred} 缺少文件，已改用 {Selected}。请放入以下文件后重启软件：{Files}",
                preferred.RecognitionModel.Name, selected.RecognitionModel.Name,
                string.Join("、", preferred.MissingRecognitionFiles()));
        }
    }

    public Task Unload()
    {
        lock (_serviceLock)
        {
            if (_paddleOcrService is IDisposable disposable) disposable.Dispose();
            _paddleOcrService = null;
            _activeModelType = null;
        }
        return Task.CompletedTask;
    }

    public void Dispose()
    {
        lock (_serviceLock)
        {
            if (_disposed) return;
            _disposed = true;
            Unload().GetAwaiter().GetResult();
        }
        GC.SuppressFinalize(this);
    }

    ~OcrFactory()
    {
        Dispose();
    }
}