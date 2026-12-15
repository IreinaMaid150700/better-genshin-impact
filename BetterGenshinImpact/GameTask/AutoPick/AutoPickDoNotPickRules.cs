namespace BetterGenshinImpact.GameTask.AutoPick;

/// <summary>
/// 中文客户端的特殊不拾取规则：动态文字、部落声望、聚所等无法用名单完整列出的交互项。
/// 其他语言的对应文字由 Build/BetterGenshinImpact.AutoPickListGen 用本规则扫描 TextMap 生成，
/// 生成器以链接方式编译本文件，因此这里不能引用本项目的其他类型。
/// </summary>
public static class AutoPickDoNotPickRules
{
    public static bool IsMatch(string text)
    {
        // 唯一一个动态拾取项（尘歌壶作物的剩余生长时间），特殊处理，不拾取
        if (text.Contains("长时间"))
        {
            return true;
        }

        // 纳塔部落中文名特殊处理，不拾取
        if (text.Contains("我在") && (text.Contains("声望") || text.Contains("回声") || text.Contains("悬木人") ||
                                    text.Contains("流泉")))
        {
            return true;
        }

        // 挪德卡莱聚所中文名特殊处理，不拾取
        if (text.Contains("聚所"))
        {
            return true;
        }

        if (text.Contains("霜月") && text.Contains("坊"))
        {
            return true;
        }

        if (text.Contains("叮铃") || text.Contains("眶螂") || (text.Contains("蛋卷") && text.Contains("坊")))
        {
            return true;
        }

        if (text.Contains("西风成垒") || text.Contains("望崖营壁") || text.Contains("魔女的花园"))
        {
            return true;
        }

        if (text.Contains("月谕圣牌"))
        {
            return true;
        }

        return false;
    }
}
