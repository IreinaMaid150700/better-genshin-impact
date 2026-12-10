using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Globalization;
using System.IO.Packaging;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using BetterGenshinImpact.Core.Config;

namespace BetterGenshinImpact.View.Converters;

/// <summary>
/// 遮罩文字的字体随界面语言切换：默认字体缺字的语言换用指定字体，默认字体留作后备（图标等）。
/// values[0]：默认字体，<see cref="FontFamily"/> 或字体名；values[1]：界面语言。
/// </summary>
public sealed class OverlayFontFamilyConverter : IMultiValueConverter
{
    /// <summary>
    /// 界面语言 → 字体。新增语言只需在此添加一行。
    /// </summary>
    private static readonly FrozenDictionary<string, string> LanguageFonts =
        new Dictionary<string, string>
        {
            // 图标字体没有越南语的带声调字母，逐字回退后一个词里混着两种字体
            ["vi"] = "Times New Roman",
        }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 程序内嵌字体（/Resources/Fonts/...）的根路径
    /// </summary>
    private static readonly Uri PackRoot = new($"{PackUriHelper.UriSchemePack}://application:,,,/");

    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        var (family, source) = values[0] switch
        {
            FontFamily f => (f, f.Source),
            string s => (new FontFamily(PackRoot, s), s),
            _ => (null, null),
        };
        if (family == null)
        {
            return DependencyProperty.UnsetValue;
        }

        // 以字体名传入的是用户可在配置文件中修改的字体，改过就以用户的为准
        var customized = values[0] is string && source != MaskWindowConfig.DefaultOverlayMonoFontFamily;
        return !customized && values[1] is string language && LanguageFonts.TryGetValue(language, out var font)
            ? new FontFamily(PackRoot, $"{font}, {source}")
            : family;
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}
