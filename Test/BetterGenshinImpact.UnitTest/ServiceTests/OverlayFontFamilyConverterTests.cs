using System.Globalization;
using System.Windows;
using System.Windows.Media;
using BetterGenshinImpact.Core.Config;
using BetterGenshinImpact.View.Converters;

namespace BetterGenshinImpact.UnitTest.ServiceTests;

public class OverlayFontFamilyConverterTests
{
    private static object Convert(object font, object language) =>
        new OverlayFontFamilyConverter().Convert([font, language], typeof(FontFamily), null!, CultureInfo.InvariantCulture);

    private static string Source(object font, string language) => Assert.IsType<FontFamily>(Convert(font, language)).Source;

    /// <summary>
    /// 越南语界面：日志改用 Times New Roman，原来的字体留作后备
    /// </summary>
    [Fact]
    public void Vietnamese_DefaultLogFont_ShouldPreferTimesNewRoman()
    {
        Assert.Equal("Times New Roman, " + MaskWindowConfig.DefaultOverlayMonoFontFamily,
            Source(MaskWindowConfig.DefaultOverlayMonoFontFamily, "vi"));
    }

    /// <summary>
    /// 状态栏的图标来自图标字体，必须留作后备，否则图标会消失
    /// </summary>
    [Fact]
    public void Vietnamese_IconFont_ShouldBeKeptAsFallback()
    {
        Assert.Equal("Times New Roman, /Resources/Fonts/#FgiRegular", Source(new FontFamily("/Resources/Fonts/#FgiRegular"), "vi"));
    }

    /// <summary>
    /// 用户在配置里改过的日志字体优先于语言默认字体
    /// </summary>
    [Fact]
    public void Vietnamese_CustomizedLogFont_ShouldBeKept()
    {
        Assert.Equal("Arial", Source("Arial", "vi"));
    }

    [Theory]
    [InlineData("zh-Hans")]
    [InlineData("zh-Hant")]
    [InlineData("en")]
    [InlineData("ja")]
    public void OtherLanguages_ShouldBeUnchanged(string language)
    {
        var icons = new FontFamily("/Resources/Fonts/#FgiRegular");

        Assert.Same(icons, Convert(icons, language));
        Assert.Equal(MaskWindowConfig.DefaultOverlayMonoFontFamily, Source(MaskWindowConfig.DefaultOverlayMonoFontFamily, language));
    }

    /// <summary>
    /// 窗口加载过程中绑定可能还没有值
    /// </summary>
    [Fact]
    public void UnsetValue_ShouldNotThrow()
    {
        Assert.Same(DependencyProperty.UnsetValue, Convert(DependencyProperty.UnsetValue, "vi"));
    }
}
