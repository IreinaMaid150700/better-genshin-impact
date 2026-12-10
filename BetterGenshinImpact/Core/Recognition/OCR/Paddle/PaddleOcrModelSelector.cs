using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Globalization;
using PaddleOcrModelType = BetterGenshinImpact.Core.Recognition.OCR.Paddle.PaddleOcrService.PaddleOcrModelType;

namespace BetterGenshinImpact.Core.Recognition.OCR.Paddle;

/// <summary>
/// 根据模型配置与游戏语言决定使用哪个 PaddleOCR 模型。
/// 不读取配置、不访问文件、不写日志，由调用方提供。
/// </summary>
public static class PaddleOcrModelSelector
{
    /// <param name="Config">在设置中直接选择该模型时对应的配置值</param>
    /// <param name="Model">专用模型</param>
    private sealed record DedicatedModel(PaddleOcrModelConfig Config, PaddleOcrModelType Model);

    /// <summary>
    /// 游戏语言 → 该语言的专用模型。新增语言只需在此添加一行。
    /// </summary>
    private static readonly FrozenDictionary<string, DedicatedModel> DedicatedModels =
        new Dictionary<string, DedicatedModel>
        {
            ["vi"] = new(PaddleOcrModelConfig.V6Vietnamese, PaddleOcrModelType.V6Vietnamese),
        }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    /// <param name="config">用户选择的模型配置</param>
    /// <param name="gameCulture">游戏语言</param>
    /// <param name="isAvailable">专用模型的文件是否齐全。内置模型随程序发布，不会用它来判断</param>
    public static PaddleOcrModelType Select(
        PaddleOcrModelConfig config, CultureInfo gameCulture, Func<PaddleOcrModelType, bool> isAvailable)
    {
        foreach (var (language, dedicated) in DedicatedModels)
        {
            if (dedicated.Config == config)
            {
                return isAvailable(dedicated.Model) ? dedicated.Model : SelectBuiltInV5(new CultureInfo(language));
            }
        }

        switch (config)
        {
            case PaddleOcrModelConfig.V4Auto:
            case PaddleOcrModelConfig.V5Auto:
                if (FindDedicatedModel(gameCulture) is { } model && isAvailable(model))
                {
                    return model;
                }

                return config == PaddleOcrModelConfig.V4Auto
                    ? PaddleOcrModelType.FromCultureInfoV4(gameCulture) ?? PaddleOcrModelType.V4
                    : SelectBuiltInV5(gameCulture);
            case PaddleOcrModelConfig.V5:
                return PaddleOcrModelType.V5;
            case PaddleOcrModelConfig.V6:
                return PaddleOcrModelType.V6;
            case PaddleOcrModelConfig.V4:
                return PaddleOcrModelType.V4;
            case PaddleOcrModelConfig.V4En:
                return PaddleOcrModelType.V4En;
            case PaddleOcrModelConfig.V5Korean:
                return PaddleOcrModelType.V5Korean;
            case PaddleOcrModelConfig.V5Latin:
                return PaddleOcrModelType.V5Latin;
            case PaddleOcrModelConfig.V5Eslav:
                return PaddleOcrModelType.V5Eslav;
            default:
                throw new ArgumentOutOfRangeException(nameof(config), config, "不支持的 Paddle OCR 模型配置");
        }
    }

    /// <summary>
    /// 该游戏语言是否有专用模型（不关心文件是否存在）
    /// </summary>
    public static bool HasDedicatedModel(CultureInfo gameCulture)
    {
        return FindDedicatedModel(gameCulture) != null;
    }

    private static PaddleOcrModelType? FindDedicatedModel(CultureInfo gameCulture)
    {
        // 逐级回退到父语言：vi-VN → vi
        for (var culture = gameCulture; culture.Name.Length > 0; culture = culture.Parent)
        {
            if (DedicatedModels.TryGetValue(culture.Name, out var dedicated))
            {
                return dedicated.Model;
            }
        }

        return null;
    }

    private static PaddleOcrModelType SelectBuiltInV5(CultureInfo culture)
    {
        return PaddleOcrModelType.FromCultureInfo(culture) ?? PaddleOcrModelType.V5;
    }
}
