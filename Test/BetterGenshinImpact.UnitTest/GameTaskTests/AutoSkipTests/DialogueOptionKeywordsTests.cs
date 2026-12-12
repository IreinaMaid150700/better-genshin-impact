using BetterGenshinImpact.GameTask.AutoSkip;
using BetterGenshinImpact.GameTask.I18n;

namespace BetterGenshinImpact.UnitTest.GameTaskTests.AutoSkipTests;

public sealed class DialogueOptionKeywordsTests : IDisposable
{
    /// <summary>
    /// default_pause_options.json 中凯瑟琳对话的关键词
    /// </summary>
    private static readonly string[] KatherynePauseKeywords = ["每日委托", "探索派遣"];

    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"bgi-game-text-{Guid.NewGuid():N}");
    private readonly GameTextService _gameText;

    public DialogueOptionKeywordsTests()
    {
        Directory.CreateDirectory(_directory);
        WriteTable("zh-Hans", """{ "Guild.Daily": "每日", "Guild.Expedition": "探索" }""");
        WriteTable("vi", """{ "Guild.Daily": "Ủy Thác Mỗi Ngày", "Guild.Expedition": "Phái Đi Thám Hiểm" }""");
        WriteTable("it", "{ }");
        _gameText = new GameTextService(_directory);
    }

    public void Dispose()
    {
        Directory.Delete(_directory, true);
    }

    private void WriteTable(string language, string json)
    {
        File.WriteAllText(Path.Combine(_directory, $"{language}.json"), json);
    }

    public static TheoryData<string> NonChineseLanguages()
    {
        var data = new TheoryData<string>();
        foreach (var language in GameTextService.SupportedLanguages.Where(l => !l.StartsWith("zh")))
        {
            data.Add(language);
        }

        return data;
    }

    [Theory]
    [InlineData("Nhận thưởng \"Ủy Thác Mỗi Ngày\"")]
    [InlineData("Nhận thưởng \"ỦyThác Mỗi Ngày")]
    [InlineData("Nhận thường \"Ủy Thác Mỗi Ngày")]
    [InlineData("Nhan thuong \"Uy Thac Moi Ngay\"")]
    [InlineData("Phái Đi Thám Hiểm")]
    [InlineData("PháiDi ThámHiêm")]
    [InlineData("Thưởang \"UyyThác Mỗi Ngày")]
    [InlineData("Nhn thưng \"y Thác MiNgày\"")]
    /// <summary>
    /// 中文关键词应能匹配其他游戏语言的选项，并容忍 OCR 丢失空格、声调或认错个别字母（多条来自真实日志）
    /// </summary>
    public void IsMatch_LocalizedOption_ShouldMatchChineseKeyword(string ocrText)
    {
        var sut = new DialogueOptionKeywords(KatherynePauseKeywords, _gameText, "vi");

        Assert.True(sut.IsMatch(ocrText));
    }

    [Theory]
    [InlineData("Nhận thưởng \"Hạng MạoHiểm")]
    [InlineData("Xem thông tin Hành Trình Hào Đấu")]
    [InlineData("Xin chào, Katheryne.")]
    [InlineData("Về Snezhnaya...")]
    [InlineData("Tạm biệt.")]
    [InlineData("")]
    [InlineData(null)]
    /// <summary>
    /// 同一菜单中的其他选项不应匹配
    /// </summary>
    public void IsMatch_OtherOption_ShouldNotMatch(string? ocrText)
    {
        var sut = new DialogueOptionKeywords(KatherynePauseKeywords, _gameText, "vi");

        Assert.False(sut.IsMatch(ocrText));
    }

    [Theory]
    [InlineData("领取「每日委托」奖励", true)]
    [InlineData("探索派遣", true)]
    [InlineData("每日挑战", false)]
    [InlineData("一起去探索吧", false)]
    /// <summary>
    /// 简体中文下译文（每日）比关键词（每日委托）更宽泛，不应放宽原有匹配
    /// </summary>
    public void IsMatch_BaseLanguage_ShouldKeepOriginalKeywordOnly(string ocrText, bool expected)
    {
        var sut = new DialogueOptionKeywords(KatherynePauseKeywords, _gameText, GameTextService.BaseLanguage);

        Assert.Equal(expected, sut.IsMatch(ocrText));
    }

    [Theory]
    [InlineData("探索派遣", true)]
    [InlineData("一起去探索吧", false)]
    /// <summary>
    /// 目标语言没有译文时只按原关键词匹配，不使用基准语言的值
    /// </summary>
    public void IsMatch_MissingTranslation_ShouldNotFallBackToBaseLanguage(string ocrText, bool expected)
    {
        var sut = new DialogueOptionKeywords(KatherynePauseKeywords, _gameText, "it");

        Assert.Equal(expected, sut.IsMatch(ocrText));
    }

    [Fact]
    /// <summary>
    /// 没有登记译文的关键词（包括用户自己添加的）应原样参与匹配
    /// </summary>
    public void IsMatch_UnregisteredKeyword_ShouldMatchAsWritten()
    {
        var sut = new DialogueOptionKeywords(["Cửa Hàng"], _gameText, "vi");

        Assert.True(sut.IsMatch("Mở CửaHàng"));
    }

    [Theory]
    [InlineData("我需要一些钓鱼用品", "我需要一些钓鱼用具")]
    [InlineData("Daily", "Dairy")]
    /// <summary>
    /// 汉字每个字的信息量大，短单词差一个字母就是另一个词，这两类关键词不容忍错字
    /// </summary>
    public void IsMatch_ChineseOrShortKeyword_ShouldRequireExactText(string keyword, string ocrText)
    {
        var sut = new DialogueOptionKeywords([keyword], _gameText, "vi");

        Assert.False(sut.IsMatch(ocrText));
        Assert.True(sut.IsMatch(keyword));
    }

    [Fact]
    /// <summary>
    /// 空白关键词应忽略，否则会匹配任意选项
    /// </summary>
    public void IsMatch_BlankKeyword_ShouldBeIgnored()
    {
        var sut = new DialogueOptionKeywords(["", " ", null], _gameText, "vi");

        Assert.False(sut.IsMatch("Tạm biệt."));
    }

    [Theory]
    [MemberData(nameof(NonChineseLanguages))]
    /// <summary>
    /// 每种已支持的非中文游戏语言都应能识别凯瑟琳的每日委托与探索派遣选项。新增游戏语言时自动纳入检查
    /// </summary>
    public void IsMatch_EverySupportedLanguage_ShouldMatchKatheryneOptions(string language)
    {
        var gameText = new GameTextService(Path.Combine(AppContext.BaseDirectory, "GameTask", "I18n"));

        Assert.True(gameText.TryGet(GameTextKeys.Guild.Daily, language, out var daily));
        Assert.True(gameText.TryGet(GameTextKeys.Guild.Expedition, language, out var expedition));
        Assert.True(new DialogueOptionKeywords(["每日委托"], gameText, language).IsMatch($"xx {daily} xx"));
        Assert.True(new DialogueOptionKeywords(["探索派遣"], gameText, language).IsMatch($"xx {expedition} xx"));
    }
}
