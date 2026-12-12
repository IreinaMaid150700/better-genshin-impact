using System;

namespace BetterGenshinImpact.Core.Recognition.OCR;

/// <summary>
/// 容忍 OCR 错字的文本匹配
/// </summary>
public static class OcrTextMatcher
{
    /// <summary>
    /// 文本中是否有一段与关键词的编辑距离不超过 <paramref name="maxErrors"/>（认错、多出、缺少一个字各算一个错字）
    /// </summary>
    public static bool Contains(string text, string keyword, int maxErrors)
    {
        if (text.Contains(keyword, StringComparison.Ordinal))
        {
            return true;
        }

        if (maxErrors <= 0)
        {
            return false;
        }

        // distances[i]：关键词的前 i 个字，与以当前字结尾的任意一段文本的最小编辑距离。
        // distances[0] 始终为 0，表示这段文本可以从任意位置开始
        var distances = new int[keyword.Length + 1];
        for (var i = 0; i < distances.Length; i++)
        {
            distances[i] = i;
        }

        foreach (var c in text)
        {
            var diagonal = distances[0];
            for (var i = 1; i < distances.Length; i++)
            {
                var substitution = diagonal + (keyword[i - 1] == c ? 0 : 1);
                diagonal = distances[i];
                distances[i] = Math.Min(substitution, Math.Min(distances[i], distances[i - 1]) + 1);
            }

            if (distances[^1] <= maxErrors)
            {
                return true;
            }
        }

        return false;
    }
}
