using BetterGenshinImpact.Core.Recognition.OCR;
using OpenCvSharp;
using System;
using System.Collections.Generic;

namespace BetterGenshinImpact.GameTask.AutoPick;

/// <summary>
/// 拾取文字折行时（拉丁文字的长名称，如越南语“Hạt Giống Quả Dâu / Đỏ”），两行文字整体以拾取键为中心，
/// 会超出按拾取键高度截取的文字区域：第一行顶部的声调符号被截掉，第二行只截到一半。
/// 这里把文字区域上下扩展，按亮度水平投影找出各行，再逐行识别后拼接。
/// </summary>
public static class AutoPickTextLines
{
    /// <summary>
    /// 1080p 下文字区域上下各扩展的像素。两行名称的文字在拾取键上方约 9 像素到下方约 8 像素之间，
    /// 相邻拾取项的文字在 30 像素以外
    /// </summary>
    private const int ExtendHeight = 14;

    /// <summary>
    /// 1080p 下一行文字的最小高度，更矮的是选中框边框或噪点
    /// </summary>
    private const int MinLineHeight = 10;

    /// <summary>
    /// 1080p 下声调符号、下加点与字母之间的最大空隙，空隙内的碎片归入相邻文字行
    /// </summary>
    private const int MaxAttachGap = 4;

    /// <summary>
    /// 1080p 下识别时每行上下保留的像素
    /// </summary>
    private const int LinePadding = 2;

    /// <summary>
    /// 1080p 下一行文字（含声调符号、下伸部分与上下留白）的最大高度，更高的是连在一起的多行文字
    /// </summary>
    private const int MaxSingleLineHeight = 40;

    /// <summary>
    /// 文字阈值占区域内最高亮度的比例。拾取项淡入、滚动时文字整体变暗，固定阈值会漏掉文字，
    /// 按比例取阈值可以保持行结构（最亮时为 200）
    /// </summary>
    private const double TextBrightnessRatio = 0.78;

    /// <summary>
    /// 最低文字阈值，区域内最高亮度低于它时视为没有文字
    /// </summary>
    private const double MinTextThreshold = 100;

    /// <summary>
    /// 一行中亮像素超过该比例时是亮背景而不是文字（文字之间有空隙）
    /// </summary>
    private const double MaxInkRatio = 0.95;

    /// <summary>
    /// 在拾取键所在行的文字区域上下扩展后查找文字行，按从上到下返回各行区域（坐标与 <paramref name="grey"/> 相同）
    /// </summary>
    /// <param name="grey">截图灰度图</param>
    /// <param name="textRect">按拾取键高度截取的文字区域</param>
    /// <param name="scale">相对 1080p 的缩放</param>
    public static List<Rect> Find(Mat grey, Rect textRect, double scale)
    {
        var extend = (int)Math.Round(ExtendHeight * scale);
        var left = Math.Max(0, textRect.X);
        var right = Math.Min(grey.Width, textRect.Right);
        var top = Math.Max(0, textRect.Y - extend);
        var bottom = Math.Min(grey.Height, textRect.Bottom + extend);
        if (right <= left || bottom <= top)
        {
            return [];
        }

        var band = new Rect(left, top, right - left, bottom - top);
        var segments = FindSegments(grey, band);
        segments = AttachFragments(segments, Math.Max(1, (int)Math.Round(MaxAttachGap * scale)), MinLineHeight * scale);

        var padding = (int)Math.Round(LinePadding * scale);
        var lines = new List<Rect>();
        foreach (var (start, end) in segments)
        {
            if (end - start < MinLineHeight * scale)
            {
                continue;
            }

            var lineTop = Math.Max(top, top + start - padding);
            var lineBottom = Math.Min(bottom, top + end + padding);
            lines.Add(new Rect(left, lineTop, band.Width, lineBottom - lineTop));
        }

        return lines;
    }

    /// <summary>
    /// 找到的文字行高于一行文字，说明多行文字连在了一起（如滚动残影填满了行间空隙），无法可靠地逐行识别
    /// </summary>
    public static bool IsTallerThanOneLine(Rect line, double scale)
    {
        return line.Height > MaxSingleLineHeight * scale;
    }

    /// <summary>
    /// 逐行识别并用空格拼接
    /// </summary>
    public static string Ocr(Mat src, IReadOnlyList<Rect> lines, IOcrService ocr)
    {
        var parts = new List<string>(lines.Count);
        foreach (var line in lines)
        {
            using var lineMat = new Mat(src, line);
            string part;
            var boundingRect = TextRectExtractor.GetTextBoundingRect(lineMat);
            if (boundingRect.X < 20 && boundingRect.Width > 5 && boundingRect.Height > 5)
            {
                using var textOnlyMat = new Mat(lineMat, new Rect(0, 0,
                    Math.Min(boundingRect.Right + 5, lineMat.Width), lineMat.Height));
                part = ocr.OcrWithoutDetector(textOnlyMat);
            }
            else
            {
                part = ocr.Ocr(lineMat);
            }

            if (!string.IsNullOrWhiteSpace(part))
            {
                parts.Add(part.Trim());
            }
        }

        return string.Join(" ", parts);
    }

    /// <summary>
    /// 水平投影，返回有白色文字的连续行区间 [start, end)，坐标相对于 <paramref name="band"/>
    /// </summary>
    private static List<(int Start, int End)> FindSegments(Mat grey, Rect band)
    {
        var segments = new List<(int Start, int End)>();
        using var roi = new Mat(grey, band);
        roi.MinMaxLoc(out double _, out double maxBrightness);
        if (maxBrightness < MinTextThreshold)
        {
            return segments;
        }

        using var bin = new Mat();
        Cv2.Threshold(roi, bin, Math.Max(MinTextThreshold, maxBrightness * TextBrightnessRatio), 255, ThresholdTypes.Binary);
        using var rowSums = new Mat();
        Cv2.Reduce(bin, rowSums, ReduceDimension.Column, ReduceTypes.Sum, MatType.CV_32SC1.Value);

        var maxInk = band.Width * MaxInkRatio;
        var start = -1;
        for (var y = 0; y < band.Height; y++)
        {
            var ink = rowSums.At<int>(y, 0) / 255;
            var active = ink >= 2 && ink <= maxInk;
            if (active && start < 0)
            {
                start = y;
            }
            else if (!active && start >= 0)
            {
                segments.Add((start, y));
                start = -1;
            }
        }

        if (start >= 0)
        {
            segments.Add((start, band.Height));
        }

        return segments;
    }

    /// <summary>
    /// 把过矮的碎片（声调符号、下加点等）并入空隙不超过 <paramref name="maxGap"/> 的相邻行，优先并入空隙更小的一侧
    /// </summary>
    private static List<(int Start, int End)> AttachFragments(List<(int Start, int End)> segments, int maxGap, double minHeight)
    {
        var merged = true;
        while (merged && segments.Count > 1)
        {
            merged = false;
            for (var i = 0; i < segments.Count; i++)
            {
                var (start, end) = segments[i];
                if (end - start >= minHeight)
                {
                    continue;
                }

                var gapBefore = i > 0 ? start - segments[i - 1].End : int.MaxValue;
                var gapAfter = i < segments.Count - 1 ? segments[i + 1].Start - end : int.MaxValue;
                if (Math.Min(gapBefore, gapAfter) > maxGap)
                {
                    continue;
                }

                if (gapAfter < gapBefore)
                {
                    segments[i + 1] = (start, segments[i + 1].End);
                }
                else
                {
                    segments[i - 1] = (segments[i - 1].Start, end);
                }

                segments.RemoveAt(i);
                merged = true;
                break;
            }
        }

        return segments;
    }
}
