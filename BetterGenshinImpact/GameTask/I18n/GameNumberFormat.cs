using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Globalization;

namespace BetterGenshinImpact.GameTask.I18n;

/// <summary>
/// 游戏客户端的数字写法。默认与 .NET 的区域格式一致，只有客户端的实际显示与之不同的语言才需要登记。
/// </summary>
public static class GameNumberFormat
{
    /// <summary>
    /// 游戏语言 → 数字写法
    /// </summary>
    private static readonly FrozenDictionary<string, NumberFormatInfo> Overrides =
        new Dictionary<string, NumberFormatInfo>
        {
            // 客户端用点号作小数点，.NET 的 vi 把点号当作千位分隔符，会把 46.6 读成 466 而不报错
            ["vi"] = NumberFormatInfo.InvariantInfo,
        }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 解析游戏内数字时使用的格式
    /// </summary>
    public static NumberFormatInfo Get(CultureInfo gameCulture)
    {
        return Overrides.TryGetValue(gameCulture.Name, out var format) ? format : gameCulture.NumberFormat;
    }
}
