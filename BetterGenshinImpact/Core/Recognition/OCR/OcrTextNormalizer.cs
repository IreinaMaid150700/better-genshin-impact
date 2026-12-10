using System.Globalization;
using System.Text;

namespace BetterGenshinImpact.Core.Recognition.OCR;

/// <summary>
/// 匹配 OCR 文本前的归一化
///
/// 带声调、重音的文字经 OCR 后常会丢失空格或认错附加符号（如 Ủy Thác 识别为 ỦyThác，thưởng 识别为 thường），
/// 匹配前对 OCR 文本与目标文本做相同的归一化即可容忍这类错误
/// </summary>
public static class OcrTextNormalizer
{
    /// <summary>
    /// 去除空白与附加符号。日文假名的浊点、半浊点同属附加符号，也会被去除
    /// </summary>
    public static string Normalize(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var c in text.Normalize(NormalizationForm.FormD))
        {
            if (char.IsWhiteSpace(c) || CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            // đ 没有对应的 Unicode 分解形式，需要手动折叠
            builder.Append(c switch
            {
                'đ' => 'd',
                'Đ' => 'D',
                _ => c
            });
        }

        // 重新组合，避免韩文等音节文字停留在分解形式而匹配到半个音节
        return builder.ToString().Normalize(NormalizationForm.FormC);
    }
}
