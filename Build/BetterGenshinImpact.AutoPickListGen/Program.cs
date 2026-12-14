using System.Text;
using System.Text.RegularExpressions;
using BetterGenshinImpact.GameTask.AutoPick;
using Newtonsoft.Json;

namespace BetterGenshinImpact.AutoPickListGen;

/// <summary>
/// 根据游戏 TextMap，把简体中文的自动拾取名单翻译为其他游戏语言的名单。
/// 同一个文本 ID 在各语言 TextMap 中对应同一句话，因此按“简体中文原文 → ID → 目标语言文字”查找。
/// </summary>
internal static partial class Program
{
    /// <summary>
    /// 需要生成名单的游戏语言及其 TextMap 文件后缀。简体中文名单在 BetterGI.Assets.Other 中维护
    /// </summary>
    private static readonly (string Language, string Suffix)[] Languages =
    [
        ("zh-Hant", "CHT"),
        ("en", "EN"),
        ("fr", "FR"),
        ("it", "IT"),
        ("vi", "VI"),
    ];

    private static readonly string[] TextMapPrefixes = ["TextMap", "TextMap_Medium"];

    /// <summary>
    /// 拾取键旁的文字都很短，超过该长度的句子（对话、说明）不可能出现在拾取列表中
    /// </summary>
    private const int MaxPromptLength = 40;

    private const string WhiteListFile = "default_pick_white_lists.json";
    private const string BlackListFile = "default_pick_black_lists.json";
    private const string DoNotPickPatternsFile = "default_pick_do_not_pick_patterns.json";

    [GeneratedRegex(@"<[^>]*>")]
    private static partial Regex MarkupRegex();

    [GeneratedRegex(@"\{[^{}]*\}")]
    private static partial Regex PlaceholderRegex();

    [GeneratedRegex(@"[\u4E00-\u9FFF]")]
    private static partial Regex CjkRegex();

    public static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        if (args.Length != 3)
        {
            Console.Error.WriteLine("用法：AutoPickListGen <TextMap 目录> <简体中文名单目录> <输出目录>");
            Console.Error.WriteLine("示例：AutoPickListGen E:\\genshin-textmap\\TextMap BetterGenshinImpact\\bin\\x64\\Debug\\net8.0-windows10.0.22621.0\\Assets\\Config\\Pick BetterGenshinImpact\\GameTask\\AutoPick\\Assets\\Pick");
            return 2;
        }

        var textMapDirectory = args[0];
        var chineseListDirectory = args[1];
        var outputDirectory = args[2];

        var whiteList = ReadList(Path.Combine(chineseListDirectory, WhiteListFile));
        var blackList = ReadList(Path.Combine(chineseListDirectory, BlackListFile));

        Console.WriteLine("读取简体中文 TextMap ...");
        var idsByText = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var doNotPickIds = new List<string>();
        foreach (var (id, raw) in ReadTextMap(textMapDirectory, "CHS"))
        {
            var text = StripMarkup(raw);
            if (text.Length == 0)
            {
                continue;
            }

            if (!idsByText.TryGetValue(text, out var ids))
            {
                ids = [];
                idsByText[text] = ids;
            }

            ids.Add(id);

            if (text.Length <= MaxPromptLength && AutoPickDoNotPickRules.IsMatch(text))
            {
                doNotPickIds.Add(id);
            }
        }

        var missingWhite = whiteList.Where(item => !idsByText.ContainsKey(item)).ToList();
        var missingBlack = blackList.Where(item => !idsByText.ContainsKey(item)).ToList();
        Console.WriteLine($"白名单 {whiteList.Count} 项，TextMap 中找不到 {missingWhite.Count} 项：{string.Join("、", missingWhite)}");
        Console.WriteLine($"黑名单 {blackList.Count} 项，TextMap 中找不到 {missingBlack.Count} 项（多为 OCR 错字）：{string.Join("、", missingBlack.Take(30))}{(missingBlack.Count > 30 ? " ..." : "")}");
        Console.WriteLine($"不拾取规则命中简体中文文本 {doNotPickIds.Count} 条");

        foreach (var (language, suffix) in Languages)
        {
            Console.WriteLine();
            Console.WriteLine($"== {language} ({suffix})");
            var textMap = ReadTextMap(textMapDirectory, suffix).ToDictionary(pair => pair.Id, pair => pair.Text, StringComparer.Ordinal);

            var white = Translate(whiteList, idsByText, textMap, language, out var whiteTemplates);
            var black = Translate(blackList, idsByText, textMap, language, out var blackTemplates);

            // 不拾取模板：不拾取规则命中的文本，加上黑名单中翻译后带占位符的文本
            var patterns = new SortedSet<string>(blackTemplates, StringComparer.Ordinal);
            foreach (var id in doNotPickIds)
            {
                if (TryGetTranslation(textMap, id, language, out var translated))
                {
                    patterns.Add(translated);
                }
            }

            // 一句目标语言文字可能同时来自白名单与黑名单中不同的中文（如“调查”和“检查”都译为 Kiểm tra），
            // 无法区分时宁可不拾取，从白名单中移除。
            // 简体中文名单本身就有同时出现在两份名单中的项（如“螃蟹”），白名单模式下照常拾取，不算冲突
            // 比较时保留两端引号：黑名单里带引号的同名物件（如 "Cúc Cánh Quạt"）是另一种交互，不应让普通采集物失效
            var blackOnly = Translate(blackList.Except(whiteList), idsByText, textMap, language, out _);
            var blackKeys = blackOnly.Select(item => AutoPickText.ToKey(item, language)).ToHashSet();
            var conflicts = white.Where(item => blackKeys.Contains(AutoPickText.ToKey(item, language))).ToList();
            white.ExceptWith(conflicts);

            var languageDirectory = Path.Combine(outputDirectory, language);
            Directory.CreateDirectory(languageDirectory);
            WriteList(Path.Combine(languageDirectory, WhiteListFile), white);
            WriteList(Path.Combine(languageDirectory, BlackListFile), black);
            WriteList(Path.Combine(languageDirectory, DoNotPickPatternsFile), patterns);

            Console.WriteLine($"白名单 {white.Count} 项（含多种译法），丢弃带占位符的 {whiteTemplates.Count} 项，与黑名单冲突移除 {conflicts.Count} 项：{string.Join("、", conflicts.Take(20))}{(conflicts.Count > 20 ? " ..." : "")}");
            Console.WriteLine($"黑名单 {black.Count} 项，不拾取模板 {patterns.Count} 项");
        }

        var sourceFile = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(textMapDirectory))!, "SOURCE.txt");
        if (File.Exists(sourceFile))
        {
            File.Copy(sourceFile, Path.Combine(outputDirectory, "SOURCE.txt"), true);
        }

        return 0;
    }

    /// <summary>
    /// 把中文名单翻译为目标语言。同一句中文可能对应多个 ID 与多种译法，全部保留；带占位符的译文单独返回
    /// </summary>
    private static SortedSet<string> Translate(IEnumerable<string> items, Dictionary<string, List<string>> idsByText,
        Dictionary<string, string> textMap, string language, out List<string> templates)
    {
        var result = new SortedSet<string>(StringComparer.Ordinal);
        templates = [];
        foreach (var item in items)
        {
            if (!idsByText.TryGetValue(item, out var ids))
            {
                continue;
            }

            foreach (var id in ids)
            {
                if (!TryGetTranslation(textMap, id, language, out var translated))
                {
                    continue;
                }

                if (PlaceholderRegex().IsMatch(translated))
                {
                    templates.Add(translated);
                }
                else
                {
                    result.Add(translated);
                }
            }
        }

        return result;
    }

    private static bool TryGetTranslation(Dictionary<string, string> textMap, string id, string language, out string translated)
    {
        translated = textMap.TryGetValue(id, out var raw) ? StripMarkup(raw) : string.Empty;
        if (translated.Length == 0 || translated.Length > MaxPromptLength * 4)
        {
            return false;
        }

        // 非中文语言的译文中出现汉字，说明该文本没有翻译
        return AutoPickText.IsChinese(language) || !CjkRegex().IsMatch(translated);
    }

    /// <summary>
    /// 去掉富文本标签和表示格式化文字的 # 前缀，换行替换为空格
    /// </summary>
    private static string StripMarkup(string raw)
    {
        var text = MarkupRegex().Replace(raw, string.Empty).Replace("\\n", " ").Trim();
        return text.StartsWith('#') ? text[1..].Trim() : text;
    }

    /// <summary>
    /// 逐条读取 TextMap，避免一次性反序列化几十 MB 的 JSON
    /// </summary>
    private static IEnumerable<(string Id, string Text)> ReadTextMap(string directory, string suffix)
    {
        foreach (var prefix in TextMapPrefixes)
        {
            var path = Path.Combine(directory, $"{prefix}{suffix}.json");
            if (!File.Exists(path))
            {
                throw new FileNotFoundException("找不到 TextMap 文件", path);
            }

            using var reader = new JsonTextReader(new StreamReader(path, Encoding.UTF8));
            while (reader.Read())
            {
                if (reader.TokenType != JsonToken.PropertyName)
                {
                    continue;
                }

                var id = (string)reader.Value!;
                var text = reader.ReadAsString();
                if (text != null)
                {
                    yield return (id, text);
                }
            }
        }
    }

    private static List<string> ReadList(string path)
    {
        return JsonConvert.DeserializeObject<List<string>>(File.ReadAllText(path, Encoding.UTF8))
               ?? throw new InvalidDataException($"名单格式错误：{path}");
    }

    private static void WriteList(string path, IEnumerable<string> items)
    {
        var json = JsonConvert.SerializeObject(items, Formatting.Indented);
        File.WriteAllText(path, json + Environment.NewLine, new UTF8Encoding(false));
    }
}
