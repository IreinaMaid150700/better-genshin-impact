using BetterGenshinImpact.Core.Recognition.OCR;
using BetterGenshinImpact.GameTask.I18n;
using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Linq;

namespace BetterGenshinImpact.GameTask.AutoSkip;

/// <summary>
/// 对话选项关键词
///
/// 关键词以简体中文书写（来自 Assets\Config\Skip 下的配置文件或代码），创建时按游戏语言补充对应的译文。
/// 没有登记译文的关键词原样参与匹配，因此用户也可以直接写其他语言的关键词
/// </summary>
internal sealed class DialogueOptionKeywords
{
    /// <summary>
    /// 中文关键词到游戏文本 key 的映射。支持更多关键词时在此登记，并在各语言的游戏文本表中补充译文
    /// </summary>
    private static readonly FrozenDictionary<string, string> KeywordGameTextKeys = new Dictionary<string, string>
    {
        ["每日"] = GameTextKeys.Guild.Daily,
        ["每日委托"] = GameTextKeys.Guild.Daily,
        ["探索"] = GameTextKeys.Guild.Expedition,
        ["探索派遣"] = GameTextKeys.Guild.Expedition,
    }.ToFrozenDictionary();

    public static DialogueOptionKeywords Empty { get; } = new([], GameTextService.Instance, GameTextService.BaseLanguage);

    /// <summary>
    /// 关键词每多少个拉丁字母允许一个错字
    /// </summary>
    private const int LatinLettersPerAllowedError = 6;

    private readonly (string Text, int MaxErrors)[] _normalizedKeywords;

    /// <param name="keywords">简体中文关键词</param>
    /// <param name="gameText">游戏文本服务</param>
    /// <param name="language">游戏语言</param>
    public DialogueOptionKeywords(IEnumerable<string?> keywords, GameTextService gameText, string language)
    {
        _normalizedKeywords = keywords
            .OfType<string>()
            .SelectMany(keyword => Localize(keyword, gameText, language))
            .Select(OcrTextNormalizer.Normalize)
            .Where(keyword => keyword.Length > 0) // 空关键词会匹配任意文本
            .Distinct()
            .Select(keyword => (keyword, GetMaxErrors(keyword)))
            .ToArray();
    }

    /// <summary>
    /// 选项文本是否包含任意一个关键词
    /// </summary>
    public bool IsMatch(string? optionText)
    {
        if (string.IsNullOrEmpty(optionText) || _normalizedKeywords.Length == 0)
        {
            return false;
        }

        var normalizedText = OcrTextNormalizer.Normalize(optionText);
        return _normalizedKeywords.Any(keyword => OcrTextMatcher.Contains(normalizedText, keyword.Text, keyword.MaxErrors));
    }

    /// <summary>
    /// 关键词允许的错字数。拉丁字母的长关键词容易被 OCR 认错个别字母，按长度放宽；
    /// 短单词差一个字母、汉字差一个字往往就是另一个词，不容忍错字
    /// </summary>
    private static int GetMaxErrors(string normalizedKeyword)
    {
        return normalizedKeyword.All(c => c <= 'ɏ') // ɏ (U+024F) 是拉丁字母扩展-B 区的最后一个字母
            ? normalizedKeyword.Length / LatinLettersPerAllowedError
            : 0;
    }

    private static IEnumerable<string> Localize(string keyword, GameTextService gameText, string language)
    {
        yield return keyword;

        // 缺少译文时 Get 会回退到简体中文的值，这里不需要，因此使用 TryGet。
        // 译文是关键词的一部分时（如中文客户端的“每日”与关键词“每日委托”）比关键词更宽泛，会误匹配其他选项，不使用
        if (KeywordGameTextKeys.TryGetValue(keyword, out var key)
            && gameText.TryGet(key, language, out var localizedKeyword)
            && !keyword.Contains(localizedKeyword, StringComparison.Ordinal))
        {
            yield return localizedKeyword;
        }
    }
}
