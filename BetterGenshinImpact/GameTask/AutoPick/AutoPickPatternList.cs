using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace BetterGenshinImpact.GameTask.AutoPick;

/// <summary>
/// 按游戏语言生成的“不拾取”文字模板（来自 TextMap），对应中文客户端的 <see cref="AutoPickDoNotPickRules"/>。
/// 不含占位符的模板按匹配键精确匹配；含占位符（如 {0}）的模板，要求各段固定文字按顺序出现在 OCR 文字中。
/// </summary>
public sealed partial class AutoPickPatternList
{
    public static readonly AutoPickPatternList Empty = new([], [], "zh-Hans");

    /// <summary>
    /// 含占位符的模板中固定文字的最少字符数（按匹配键计），太短的模板几乎能匹配任意文字，直接丢弃
    /// </summary>
    private const int MinChineseLiteralLength = 2;

    private const int MinLatinLiteralLength = 4;

    private readonly HashSet<string> _exactKeys;
    private readonly List<string[]> _templates;
    private readonly string _language;

    private AutoPickPatternList(HashSet<string> exactKeys, List<string[]> templates, string language)
    {
        _exactKeys = exactKeys;
        _templates = templates;
        _language = language;
    }

    public int Count => _exactKeys.Count + _templates.Count;

    [GeneratedRegex(@"\{[^{}]*\}")]
    private static partial Regex PlaceholderRegex();

    public static AutoPickPatternList Create(IEnumerable<string> templates, string language)
    {
        var exactKeys = new HashSet<string>();
        var segmentTemplates = new List<string[]>();
        var chinese = AutoPickText.IsChinese(language);
        var minLiteralLength = chinese ? MinChineseLiteralLength : MinLatinLiteralLength;

        foreach (var raw in templates)
        {
            // TextMap 中以 # 开头的文字表示带格式的文字，# 本身不会显示
            var template = raw.StartsWith('#') ? raw[1..] : raw;
            if (!PlaceholderRegex().IsMatch(template))
            {
                var key = ToKey(template, language, chinese);
                if (!string.IsNullOrEmpty(key))
                {
                    exactKeys.Add(key);
                }

                continue;
            }

            var segments = new List<string>();
            var literalLength = 0;
            foreach (var part in PlaceholderRegex().Split(template))
            {
                var key = ToKey(part, language, chinese);
                if (key.Length == 0)
                {
                    continue;
                }

                segments.Add(key);
                literalLength += key.Length;
            }

            if (literalLength >= minLiteralLength)
            {
                segmentTemplates.Add(segments.ToArray());
            }
        }

        return new AutoPickPatternList(exactKeys, segmentTemplates, language);
    }

    /// <summary>
    /// 判断已清理的 OCR 文字是否命中任一模板
    /// </summary>
    public bool IsMatch(string cleanedText)
    {
        if (Count == 0)
        {
            return false;
        }

        var key = AutoPickText.ToKey(cleanedText, _language);
        if (_exactKeys.Contains(key))
        {
            return true;
        }

        foreach (var segments in _templates)
        {
            if (ContainsInOrder(key, segments))
            {
                return true;
            }
        }

        return false;
    }

    private static bool ContainsInOrder(string text, string[] segments)
    {
        var index = 0;
        foreach (var segment in segments)
        {
            var found = text.IndexOf(segment, index, StringComparison.Ordinal);
            if (found < 0)
            {
                return false;
            }

            index = found + segment.Length;
        }

        return true;
    }

    /// <summary>
    /// 模板片段与 OCR 文字使用同样的清理规则，避免片段两端的标点（如括号、冒号）在 OCR 文字中已被去掉而匹配失败
    /// </summary>
    private static string ToKey(string text, string language, bool chinese)
    {
        if (chinese)
        {
            return text.Trim();
        }

        return AutoPickText.ToKey(AutoPickText.Clean(text, language), language);
    }
}
