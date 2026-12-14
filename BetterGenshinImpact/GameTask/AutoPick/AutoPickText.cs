using BetterGenshinImpact.Core.Recognition.OCR;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;

namespace BetterGenshinImpact.GameTask.AutoPick;

/// <summary>
/// 自动拾取的文字处理，按游戏语言区分规则：
/// 中文客户端沿用原有规则；其他语言的文字是拉丁字母，清理时只去掉两端符号，匹配前做归一化以容忍 OCR 的声调、空格错误。
/// </summary>
public static class AutoPickText
{
    /// <summary>
    /// 是否是中文客户端（简体或繁体）
    /// </summary>
    public static bool IsChinese(string language)
    {
        return language.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Yap 模型的字典只有中文字符，其他语言只能用 Paddle
    /// </summary>
    public static bool CanUseYap(string language)
    {
        return IsChinese(language);
    }

    /// <summary>
    /// 清理 OCR 识别出的拾取文字
    /// </summary>
    public static string Clean(string text, string language)
    {
        if (string.IsNullOrEmpty(text))
        {
            return text;
        }

        return IsChinese(language) ? CleanChinese(text) : CleanLatin(text);
    }

    /// <summary>
    /// 名单匹配用的键。中文直接使用原文，其他语言去除空白、附加符号并转为小写
    /// </summary>
    public static string ToKey(string text, string language)
    {
        return IsChinese(language) ? text : OcrTextNormalizer.Normalize(text).ToLowerInvariant();
    }

    /// <summary>
    /// 把名单转换为匹配键集合。其他语言的名单项先按 OCR 文字的方式清理，保证两边规则一致
    /// </summary>
    public static HashSet<string> ToKeySet(IEnumerable<string> names, string language)
    {
        var set = new HashSet<string>();
        var chinese = IsChinese(language);
        foreach (var name in names)
        {
            var key = chinese ? name : ToKey(Clean(name, language), language);
            if (!string.IsNullOrEmpty(key))
            {
                set.Add(key);
            }
        }

        return set;
    }

    /// <summary>
    /// 文字太短，视为识别噪声不拾取。中文单字不拾取（盐、糖除外），其他语言归一化后少于 2 个字符不拾取
    /// </summary>
    public static bool IsTooShort(string text, string language)
    {
        if (IsChinese(language))
        {
            return text.Length <= 1 && text != "盐" && text != "糖";
        }

        return ToKey(text, language).Length < 2;
    }

    /// <summary>
    /// 拉丁文字：合并换行等空白，去掉两端的非字母数字字符
    /// </summary>
    private static string CleanLatin(string text)
    {
        var composed = text.Normalize(NormalizationForm.FormC);
        var start = 0;
        var end = composed.Length - 1;
        while (start <= end && !char.IsLetterOrDigit(composed[start]))
        {
            start++;
        }

        while (end >= start && !char.IsLetterOrDigit(composed[end]))
        {
            end--;
        }

        if (start > end)
        {
            return string.Empty;
        }

        var builder = new StringBuilder(end - start + 1);
        for (var i = start; i <= end; i++)
        {
            var c = composed[i];
            builder.Append(char.IsWhiteSpace(c) ? ' ' : c);
        }

        return builder.ToString();
    }

    /// <summary>
    /// 中文：高性能处理OCR识别的文字结果
    /// 1. 替换【、[ 为「，替换】、] 为」
    /// 2. 清理左边非「字符和中文的字符
    /// 3. 清理右边非」字符和中文的字符
    /// 4. 确保引号配对：有「必有」，有」必有「
    /// </summary>
    private static string CleanChinese(string text)
    {
        // 0. 首先替换相似的括号字符并删除换行符、空格，使用Span<char>进行原地替换以获得最佳性能
        Span<char> chars = text.Length <= 256 ? stackalloc char[text.Length] : new char[text.Length];
        text.AsSpan().CopyTo(chars);

        int writeIndex = 0;
        bool hasChanges = false;

        for (int i = 0; i < chars.Length; i++)
        {
            char c = chars[i];

            // 跳过换行符、回车符、空格、制表符等空白字符
            if (char.IsWhiteSpace(c))
            {
                hasChanges = true;
                continue;
            }

            // 替换括号字符
            if (c == '【' || c == '[')
            {
                chars[writeIndex++] = '「';
                hasChanges = true;
            }
            else if (c == '】' || c == ']')
            {
                chars[writeIndex++] = '」';
                hasChanges = true;
            }
            else
            {
                chars[writeIndex++] = c;
            }
        }

        // 如果有变化，使用处理后的字符；否则使用原字符串的Span
        ReadOnlySpan<char> span = hasChanges ? chars.Slice(0, writeIndex) : text.AsSpan();
        int start = 0;
        int end = span.Length - 1;

        // 1. 从左边开始，删除非「字符和中文的字符
        while (start <= end)
        {
            char c = span[start];
            if (c == '「' || (c >= 0x4E00 && c <= 0x9FFF)) // 「字符或中文字符
                break;
            start++;
        }

        // 2. 从右边开始，删除非」字符和中文的字符
        while (end >= start)
        {
            char c = span[end];
            if (c == '」' || c == '！' || (c >= 0x4E00 && c <= 0x9FFF)) // 」字符或中文字符
                break;
            end--;
        }

        // 如果所有字符都被删除了
        if (start > end)
            return string.Empty;

        // 获取清理后的文字
        var cleanedSpan = span.Slice(start, end - start + 1);

        // 3. 检查并补充引号配对
        bool hasLeftQuote = false;
        bool hasRightQuote = false;

        // 快速扫描是否存在引号
        for (int i = 0; i < cleanedSpan.Length; i++)
        {
            if (cleanedSpan[i] == '「')
                hasLeftQuote = true;
            else if (cleanedSpan[i] == '」')
                hasRightQuote = true;
        }

        // 根据引号配对规则补充
        if (hasLeftQuote && !hasRightQuote)
        {
            // 有「但没有」，在末尾补充」
            Debug.WriteLine("补充缺失的右引号");
            return string.Concat(cleanedSpan, "」");
        }
        else if (hasRightQuote && !hasLeftQuote)
        {
            // 有」但没有「，在开头补充「
            Debug.WriteLine("补充缺失的左引号");
            return string.Concat("「", cleanedSpan);
        }

        return cleanedSpan.ToString();
    }
}
