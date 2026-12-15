using BetterGenshinImpact.Service.I18n;
using BetterGenshinImpact.Core.Input;
using BetterGenshinImpact.Core.Config;
using BetterGenshinImpact.Core.Recognition;
using BetterGenshinImpact.Core.Recognition.OCR;
using BetterGenshinImpact.Core.Recognition.ONNX.SVTR;
using BetterGenshinImpact.Core.Script.Dependence.Model.TimerConfig;
using BetterGenshinImpact.GameTask.AutoPick.Assets;
using BetterGenshinImpact.GameTask.I18n;
using BetterGenshinImpact.Helpers;
using BetterGenshinImpact.Service;
using BetterGenshinImpact.View.Windows;
using Microsoft.Extensions.Logging;
using OpenCvSharp;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using BetterGenshinImpact.GameTask.Model.Area;
// Newtonsoft.Json 与 System.Text.Json 都有 JsonSerializer，只引入需要的 JsonConvert
using JsonConvert = Newtonsoft.Json.JsonConvert;

namespace BetterGenshinImpact.GameTask.AutoPick;

public partial class AutoPickTrigger : ITaskTrigger
{
    private readonly ILogger<AutoPickTrigger> _logger = App.GetLogger<AutoPickTrigger>();

    public string Name => "自动拾取";
    public bool IsEnabledByConfig => TaskContext.Instance().Config.AutoPickConfig.Enabled;
    public int Priority => 30;
    public bool IsExclusive => false;

    private AutoPickAssets _autoPickAssets = null!;

    /// <summary>
    /// 黑名单模式的不拾取列表
    /// </summary>
    private HashSet<string> _blackList = [];

    /// <summary>
    /// 黑名单模式的不拾取列表(模糊匹配)
    /// </summary>
    private List<string> _fuzzyBlackList = [];

    /// <summary>
    /// 黑名单模式的拾取列表
    /// </summary>
    private HashSet<string> _whiteList = [];

    /// <summary>
    /// 白名单模式最终需要拾取的列表
    /// </summary>
    private HashSet<string> _whitelistModeFinalPickList = [];

    /// <summary>
    /// 白名单模式的不拾取列表，OCR 原文命中时不做模糊匹配
    /// </summary>
    private HashSet<string> _whitelistModeDoNotPickList = [];

    /// <summary>
    /// 白名单模式的 OCR 单字模糊匹配器，只包含准确名称在最终拾取列表中的规则
    /// </summary>
    private AutoPickFuzzyMatcher _whitelistFuzzyMatcher = AutoPickFuzzyMatcher.Empty;

    /// <summary>
    /// 非简体中文客户端的不拾取模板，由 TextMap 按 <see cref="AutoPickDoNotPickRules"/> 生成
    /// </summary>
    private AutoPickPatternList _doNotPickPatterns = AutoPickPatternList.Empty;

    /// <summary>
    /// 已提示过缺少默认名单的语言，每种语言只提示一次
    /// </summary>
    private readonly HashSet<string> _missingListWarnedLanguages = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 已提示过 Yap 不支持的语言，每种语言只提示一次
    /// </summary>
    private readonly HashSet<string> _yapFallbackWarnedLanguages = new(StringComparer.OrdinalIgnoreCase);

    private RecognitionObject _pickRo = null!;

    /// <summary>
    /// 脚本传入的外部配置，只在本次启用期间有效
    /// </summary>
    private AutoPickExternalConfig? _externalConfig;

    /// <summary>
    /// 名单文件版本号。界面修改名单文件后递增，触发器下一次拾取时重读
    /// </summary>
    private static int _listVersion;

    /// <summary>
    /// 当前名单对应的缓存键，键不变就不重读文件
    /// </summary>
    private (AutoPickMode Mode, bool BlacklistModePickEnabled, bool WhitelistModeDoNotPickEnabled, string Language, int Version)? _loadedListKey;

    /// <summary>
    /// 非简体中文客户端的默认名单目录，子目录为游戏语言，文件由 Build/BetterGenshinImpact.AutoPickListGen 从 TextMap 生成
    /// </summary>
    private const string LanguageListDirectory = @"GameTask\AutoPick\Assets\Pick";

    /// <summary>
    /// 名单文件被界面修改后调用，下一次拾取时重读
    /// </summary>
    public static void ReloadLists()
    {
        Interlocked.Increment(ref _listVersion);
    }

    public void OnEnabled(object? options)
    {
        _externalConfig = options as AutoPickExternalConfig;
        _lastText = string.Empty;
        _prevClickFrameIndex = -1;
    }

    public void OnDisabled()
    {
        _externalConfig = null;
    }

    /// <summary>
    /// 拾取模式、名单开关或名单文件变化时重读名单，否则直接使用缓存
    /// </summary>
    private void EnsureLists(AutoPickConfig config, string language)
    {
        var key = (config.Mode, config.BlacklistModePickEnabled, config.WhitelistModeDoNotPickEnabled, language, Volatile.Read(ref _listVersion));
        if (_loadedListKey == key)
        {
            return;
        }

        // 读取失败时也记下这个键，同一份配置只提示一次
        _loadedListKey = key;
        LoadLists(config, language);
    }

    /// <summary>
    /// 读取名单。所有集合保存的是 <see cref="AutoPickText.ToKey"/> 生成的匹配键：中文即原文，其他语言为归一化后的文字
    /// </summary>
    private void LoadLists(AutoPickConfig config, string language)
    {
        var blackList = new HashSet<string>();
        var fuzzyBlackList = new List<string>();
        var whiteList = new HashSet<string>();
        var whitelistModeFinalPickList = new HashSet<string>();
        var whitelistModeDoNotPickList = new HashSet<string>();
        var whitelistFuzzyMatcher = AutoPickFuzzyMatcher.Empty;
        var doNotPickPatterns = AutoPickPatternList.Empty;
        var isBaseLanguage = string.Equals(language, GameTextService.BaseLanguage, StringComparison.OrdinalIgnoreCase);

        if (!isBaseLanguage)
        {
            doNotPickPatterns = AutoPickPatternList.Create(ReadLanguageJson("default_pick_do_not_pick_patterns.json", language), language);
        }

        if (config.Mode == AutoPickMode.Blacklist)
        {
            blackList = AutoPickText.ToKeySet(isBaseLanguage
                ? ReadJson(@"Assets\Config\Pick\default_pick_black_lists.json")
                : ReadLanguageJson("default_pick_black_lists.json", language), language);
            blackList.UnionWith(AutoPickText.ToKeySet(ReadText(@"User\pick_black_lists.txt"), language));
            fuzzyBlackList = ReadTextList(@"User\pick_fuzzy_black_lists.txt")
                .Select(item => AutoPickText.IsChinese(language) ? item : AutoPickText.ToKey(AutoPickText.Clean(item, language), language))
                .Where(item => item.Length > 0)
                .ToList();

            if (config.BlacklistModePickEnabled)
            {
                whiteList = AutoPickText.ToKeySet(ReadText(@"User\pick_white_lists.txt"), language);
            }
        }
        else
        {
            whitelistModeFinalPickList = AutoPickText.ToKeySet(isBaseLanguage
                ? ReadJson(@"Assets\Config\Pick\default_pick_white_lists.json")
                : ReadLanguageJson("default_pick_white_lists.json", language), language);
            whitelistModeFinalPickList.UnionWith(AutoPickText.ToKeySet(ReadText(@"User\pick_whitelist_mode_pick_lists.txt"), language));
            if (config.WhitelistModeDoNotPickEnabled)
            {
                whitelistModeDoNotPickList = AutoPickText.ToKeySet(ReadText(@"User\pick_whitelist_mode_do_not_pick_lists.txt"), language);
                whitelistModeFinalPickList.ExceptWith(whitelistModeDoNotPickList);
            }

            // 模糊匹配规则是简体中文的易错字规则；必须在最终拾取列表确定后读取，用它过滤规则
            if (isBaseLanguage)
            {
                whitelistFuzzyMatcher = ReadFuzzyRules(@"Assets\Config\Pick\default_pick_fuzzy_white_lists.json", whitelistModeFinalPickList);
            }
        }

        // 使用完整的新集合替换旧集合，防止关闭规则或切换模式后残留旧数据。
        _blackList = blackList;
        _fuzzyBlackList = fuzzyBlackList;
        _whiteList = whiteList;
        _whitelistModeFinalPickList = whitelistModeFinalPickList;
        _whitelistModeDoNotPickList = whitelistModeDoNotPickList;
        _whitelistFuzzyMatcher = whitelistFuzzyMatcher;
        _doNotPickPatterns = doNotPickPatterns;
    }

    /// <summary>
    /// 读取非简体中文客户端的默认名单。文件不存在时只用图标与用户名单工作，并对该语言提示一次
    /// </summary>
    private HashSet<string> ReadLanguageJson(string fileName, string language)
    {
        var path = Path.Combine(LanguageListDirectory, language, fileName);
        if (!File.Exists(Global.Absolute(path)))
        {
            if (_missingListWarnedLanguages.Add(language))
            {
                _logger.LogWarning("自动拾取缺少游戏语言 {Language} 的默认名单，只按图标与用户名单拾取：{Path}", language, path);
            }

            return [];
        }

        return ReadJson(path);
    }

    /// <summary>
    /// 读取白名单模式的模糊匹配规则（内部配置，键为匹配模式，值为准确名称），文件不存在时视为没有规则。
    /// 不合法的规则跳过并记录警告；准确名称不在最终拾取列表中的规则直接丢弃，使不拾取规则同样约束模糊匹配。
    /// </summary>
    /// <param name="jsonFilePath">规则文件的相对路径</param>
    /// <param name="finalPickList">白名单模式最终拾取列表</param>
    private AutoPickFuzzyMatcher ReadFuzzyRules(string jsonFilePath, HashSet<string> finalPickList)
    {
        try
        {
            var json = Global.ReadAllTextIfExist(jsonFilePath);
            if (string.IsNullOrEmpty(json))
            {
                return AutoPickFuzzyMatcher.Empty;
            }

            // 新增的内部配置，按项目约定使用 Newtonsoft.Json
            var ruleMap = JsonConvert.DeserializeObject<Dictionary<string, string?>>(json);
            if (ruleMap is null || ruleMap.Count == 0)
            {
                return AutoPickFuzzyMatcher.Empty;
            }

            var rules = new List<AutoPickFuzzyRule>(ruleMap.Count);
            foreach (var (pattern, text) in ruleMap)
            {
                var error = AutoPickFuzzyMatcher.Validate(pattern, text);
                if (error is not null)
                {
                    _logger.LogWarning("自动拾取模糊匹配规则 {Pattern} 无效：{Reason}", pattern, error);
                    continue;
                }

                if (finalPickList.Contains(text!))
                {
                    rules.Add(new AutoPickFuzzyRule(pattern, text!));
                }
            }

            return rules.Count == 0 ? AutoPickFuzzyMatcher.Empty : new AutoPickFuzzyMatcher(rules);
        }
        catch (Exception e)
        {
            _logger.LogError(e, "读取拾取名单配置失败");
            ShowListReadError();
        }

        return AutoPickFuzzyMatcher.Empty;
    }

    /// <summary>
    /// 名单在截图线程上读取，弹窗投递到 UI 线程，不等待用户确认
    /// </summary>
    private static void ShowListReadError()
    {
        UIDispatcherHelper.BeginInvoke(() => ThemedMessageBox.Error(I18nService.Instance.Translate("读取拾取名单配置失败，请确认修改后的名单内容格式是否正确！")));
    }

    private HashSet<string> ReadJson(string jsonFilePath)
    {
        try
        {
            var json = Global.ReadAllTextIfExist(jsonFilePath);
            if (!string.IsNullOrEmpty(json))
            {
                return JsonSerializer.Deserialize<HashSet<string>>(json, ConfigService.JsonOptions) ?? [];
            }
        }
        catch (Exception e)
        {
            _logger.LogError(e, "读取拾取名单配置失败");
            ShowListReadError();
        }

        return [];
    }

    private HashSet<string> ReadText(string textFilePath)
    {
        try
        {
            var txt = Global.ReadAllTextIfExist(textFilePath);
            if (!string.IsNullOrEmpty(txt))
            {
                // 明确指定使用 char[] 重载版本
                return new HashSet<string>(txt.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries));
            }
        }
        catch (Exception e)
        {
            _logger.LogError(e, "读取拾取名单配置失败");
            ShowListReadError();
        }

        return [];
    }

    private List<string> ReadTextList(string textFilePath)
    {
        try
        {
            var txt = Global.ReadAllTextIfExist(textFilePath);
            if (!string.IsNullOrEmpty(txt))
            {
                // 明确指定使用 char[] 重载版本
                return [..txt.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)];
            }
        }
        catch (Exception e)
        {
            _logger.LogError(e, "读取拾取名单配置失败");
            ShowListReadError();
        }

        return [];
    }


    /// <summary>
    /// 用于日志只输出一次
    /// </summary>
    private string _lastText = string.Empty;

    /// <summary>
    /// 用于日志只输出一次
    /// </summary>
    private int _prevClickFrameIndex = -1;

    //private int _fastModePickCount = 0;

    public void OnCapture(CaptureContent content)
    {
        _autoPickAssets = AutoPickAssets.Get(content.CaptureRectArea, TaskContext.Instance().Config.AutoPickConfig.PickKey);
        _pickRo = _autoPickAssets.PickRo;

        var speedTimer = new SpeedTimer();

        using var foundRectArea = content.CaptureRectArea.Find(_pickRo);

        if (foundRectArea.IsEmpty())
        {
            // 没有识别到F键，先判断是否有滚轮图标信息
            if (HasScrollIcon(content.CaptureRectArea))
            {
                // 滚轮下
                InputHub.Foreground.Mouse.VerticalScroll(2);
                Thread.Sleep(50);
            }

            return;
        }

        speedTimer.Record($"识别到拾取键");

        if (_externalConfig is { ForceInteraction: true })
        {
            LogPick(content, "直接拾取");
            InputHub.Foreground.Keyboard.KeyPress(_autoPickAssets.PickVk);
            return;
        }

        var scale = TaskContext.Instance().SystemInfo.AssetScale;
        var config = TaskContext.Instance().Config.AutoPickConfig;
        var language = GameTextService.CurrentLanguage;
        EnsureLists(config, language);

        // 存在 L 键位是千星奇遇，无需拾取
        using var lKeyRa = content.CaptureRectArea.Find(RecognitionAssets.Get("AutoPick", "L", content.CaptureRectArea));
        if (lKeyRa.IsExist())
        {
            return;
        }

        // 识别到拾取键，开始识别物品图标
        var isExcludeIcon = false;
        var iconRoi = new Rect(
            foundRectArea.X + (int)(config.ItemIconLeftOffset * scale), foundRectArea.Y,
            (int)((config.ItemTextLeftOffset - config.ItemIconLeftOffset) * scale), foundRectArea.Height);
        var chatIconRo = RecognitionAssets.Get("AutoSkip", "ChatIcon", content.CaptureRectArea).Clone();
        chatIconRo.RegionOfInterest = iconRoi;
        using var chatIconRa = content.CaptureRectArea.Find(chatIconRo);
        speedTimer.Record("识别聊天图标");
        if (!chatIconRa.IsEmpty())
        {
            // 物品图标是聊天气泡，一般是NPC对话，文字不在白名单不拾取
            isExcludeIcon = true;
        }
        else
        {
            var settingsIconRo = RecognitionAssets.Get("AutoPick", "SettingsIcon", content.CaptureRectArea).Clone();
            settingsIconRo.RegionOfInterest = iconRoi;
            using var settingsIconRa = content.CaptureRectArea.Find(settingsIconRo);
            speedTimer.Record("识别设置图标");
            if (!settingsIconRa.IsEmpty())
            {
                // 物品图标是设置图标，一般是解谜、活动、电梯等
                isExcludeIcon = true;
            }
        }

        if (config.Mode == AutoPickMode.Whitelist)
        {
            // 白名单模式下，安全图标排除优先于拾取列表。
            if (isExcludeIcon)
            {
                return;
            }
        }
        else if (!config.BlacklistModePickEnabled && isExcludeIcon)
        {
            // 默认不拾取且没有拾取规则直接放弃OCR
            return;
        }

        //if (config.FastModeEnabled && !isExcludeIcon)
        //{
        //    _fastModePickCount++;
        //    if (_fastModePickCount > 2)
        //    {
        //        _fastModePickCount = 0;
        //        LogPick(content, "急速拾取");
        //        InputHub.Foreground.Keyboard.KeyPress(VirtualKeyCode.VK_F);
        //    }
        //    return;
        //}

        // 这类文字识别比较特殊，都是针对某个场景的文字识别，所以暂时未抽象到识别对象中
        // 计算出文字区域
        var textRect = new Rect(foundRectArea.X + (int)(config.ItemTextLeftOffset * scale), foundRectArea.Y,
            (int)((config.ItemTextRightOffset - config.ItemTextLeftOffset) * scale), foundRectArea.Height);
        if (textRect.X + textRect.Width > content.CaptureRectArea.CacheGreyMat.Width
            || textRect.Y + textRect.Height > content.CaptureRectArea.CacheGreyMat.Height)
        {
            Debug.WriteLine("AutoPickTrigger: 文字区域 out of range");
            return;
        }

        using var gradMat = new Mat(content.CaptureRectArea.CacheGreyMat,
            new Rect(textRect.X, textRect.Y, textRect.Width, Math.Min(textRect.Height, 3)));
        using var sobelMat = gradMat.Sobel(MatType.CV_32F, 1, 0);
        var avgGrad = sobelMat.Mean().Val0;
        if (avgGrad < -3)
        {
            Debug.WriteLine($"AutoPickTrigger: 已在拾取中，跳过本次拾取 {avgGrad}");
            return;
        }

        string text;
        if (UseYap(config, language))
        {
            using var textMat = new Mat(content.CaptureRectArea.CacheGreyMat, textRect);
            text = TextInferenceFactory.Pick.Value.Inference(textMat);
        }
        else if (AutoPickTextLines.Find(content.CaptureRectArea.CacheGreyMat, textRect, scale) is { Count: >= 1 } lines
                 && (lines.Count >= 2 || AutoPickTextLines.IsTallerThanOneLine(lines[0], scale)))
        {
            if (lines.Count == 1)
            {
                // 多行文字连在一起（拾取项滚动时的残影），按拾取键高度截取只能读到被切开的文字，
                // 可能误按不拾取的交互项，等下一帧画面稳定后再识别
                Debug.WriteLine("AutoPickTrigger: 多行文字无法分行，跳过本次拾取");
                return;
            }

            // 名称折成两行（拉丁文字的长名称），按拾取键高度截取会切掉文字，逐行识别后拼接
            text = AutoPickTextLines.Ocr(content.CaptureRectArea.SrcMat, lines, OcrFactory.Paddle);
        }
        else
        {
            using var textMat = new Mat(content.CaptureRectArea.SrcMat, textRect);
            var boundingRect = TextRectExtractor.GetTextBoundingRect(textMat);
            // var boundingRect = new Rect(); // 不使用自己写的文字区域提取
            // 如果找到有效区域
            if (boundingRect.X < 20 && boundingRect.Width > 5 && boundingRect.Height > 5)
            {
                // 截取只包含文字的区域
                using var textOnlyMat = new Mat(textMat, new Rect(0, 0,
                    boundingRect.Right + 5 < textMat.Width ? boundingRect.Right + 5 : textMat.Width, textMat.Height));
                text = OcrFactory.Paddle.OcrWithoutDetector(textOnlyMat);

                // if (RuntimeHelper.IsDebug)
                // {
                //     // 如果不等于正确文字，则保存图片
                //     if (text != "烹饪")
                //     {
                //         var path = Global.Absolute("log/pick");
                //         Directory.CreateDirectory(path);
                //         var str = $"{DateTime.Now:yyyyMMddHHmmssfff}";
                //         // textMat.SaveImage(Path.Combine(path, $"pick_ocr_ori_{str}.png"));
                //         // 画上 boundingRect
                //         Cv2.Rectangle(textMat, boundingRect, new Scalar(0, 0, 255), 1);
                //         textMat.SaveImage(Path.Combine(path, $"pick_ocr_rect_{str}.png"));
                //         bin.SaveImage(Path.Combine(path, $"bin_{str}.png"));
                //     }
                // }
            }
            else
            {
                Debug.WriteLine("-- 无法识别到有效文字区域，尝试直接OCR DET");
                text = OcrFactory.Paddle.Ocr(textMat);
            }
        }

        speedTimer.Record("文字识别");
        if (!string.IsNullOrEmpty(text))
        {
            // 处理OCR识别结果，按游戏语言清理无效字符
            text = AutoPickText.Clean(text, language);

            if (AutoPickDoNotPickRules.IsMatch(text) || _doNotPickPatterns.IsMatch(text))
            {
                return;
            }

            // 太短的文字视为识别噪声
            if (AutoPickText.IsTooShort(text, language))
            {
                return;
            }

            // 名单中保存的是匹配键，日志仍输出识别到的原文
            var key = AutoPickText.ToKey(text, language);

            if (config.Mode == AutoPickMode.Whitelist)
            {
                if (_whitelistModeFinalPickList.Contains(key))
                {
                    LogPick(content, text);
                    InputHub.Foreground.Keyboard.KeyPress(_autoPickAssets.PickVk);
                }
                else if (_whitelistFuzzyMatcher.TryMatch(text, out var fuzzyRule)
                         && !_whitelistModeDoNotPickList.Contains(key))
                {
                    // 精确未命中时才尝试模糊匹配；OCR 原文命中不拾取列表时以用户排除为准
                    LogFuzzyPick(content, fuzzyRule, text);
                    InputHub.Foreground.Keyboard.KeyPress(_autoPickAssets.PickVk);
                }

                return;
            }

            if (config.BlacklistModePickEnabled && _whiteList.Contains(key))
            {
                LogPick(content, text);
                InputHub.Foreground.Keyboard.KeyPress(_autoPickAssets.PickVk);
                return;
            }

            speedTimer.Record("白名单判断");

            if (isExcludeIcon)
            {
                //Debug.WriteLine("AutoPickTrigger: 物品图标是聊天气泡，一般是NPC对话，不拾取");
                return;
            }

            if (_blackList.Contains(key))
            {
                return;
            }

            if (_fuzzyBlackList.Count > 0)
            {
                if (_fuzzyBlackList.Any(item => key.Contains(item)))
                {
                    return;
                }
            }

            speedTimer.Record("黑名单判断");

            LogPick(content, text);
            InputHub.Foreground.Keyboard.KeyPress(_autoPickAssets.PickVk);
        }

        speedTimer.DebugPrint();
    }

    /// <summary>
    /// Yap 模型只认识中文，其他游戏语言即使选择了 Yap 也改用 Paddle，并对该语言提示一次
    /// </summary>
    private bool UseYap(AutoPickConfig config, string language)
    {
        if (config.OcrEngine != nameof(PickOcrEngineEnum.Yap))
        {
            return false;
        }

        if (AutoPickText.CanUseYap(language))
        {
            return true;
        }

        if (_yapFallbackWarnedLanguages.Add(language))
        {
            _logger.LogWarning("自动拾取的 Yap 文字识别只支持中文，游戏语言 {Language} 改用 Paddle 识别", language);
        }

        return false;
    }

    public static Rect GetWhiteTextBoundingRect(Mat textMat)
    {
        // 预处理提取纯白色文字
        var processedMat = new Mat();
        // 提取白色文字 (255,255,255)
        Cv2.InRange(textMat, new Scalar(254, 254, 254), new Scalar(255, 255, 255), processedMat);
        // 形态学操作，先腐蚀后膨胀，去除噪点并保持文字完整
        var kernel = Cv2.GetStructuringElement(MorphShapes.Rect, new Size(2, 2));
        Cv2.MorphologyEx(processedMat, processedMat, MorphTypes.Open, kernel, iterations: 1);
        Cv2.Dilate(processedMat, processedMat, kernel, iterations: 1);
        // 寻找非零区域，即文字区域
        Rect boundingRect = Cv2.BoundingRect(processedMat);
        return boundingRect;
    }


    private bool HasScrollIcon(ImageRegion captureRectArea)
    {
        // 固定区域颜色判断
        // (1062,537)  (255,233,44) 黄色
        // (1062,524)  (255,255,255) 白色
        // (1062,583)  (255,255,255) 白色
        var mat = captureRectArea.SrcMat;
        var color1 = mat.At<Vec3b>(537, 1062);
        var color2 = mat.At<Vec3b>(524, 1062);
        var color3 = mat.At<Vec3b>(554, 1062);
        // BGR 的格式
        if (color1.Item2 == 255 && color1.Item1 == 233 && color1.Item0 == 44
            && color2.Item2 == 255 && color2.Item1 == 255 && color2.Item0 == 255
            && color3.Item2 == 255 && color3.Item1 == 255 && color3.Item0 == 255)
        {
            return true;
        }

        return false;
    }


    /// <summary>
    /// 相同文字前后3帧内只输出一次
    /// </summary>
    /// <param name="content"></param>
    /// <param name="text"></param>
    private void LogPick(CaptureContent content, string text)
    {
        if (ShouldLogPick(content, text))
        {
            _logger.LogInformation("交互或拾取：{Text}", text);
        }
    }

    /// <summary>
    /// 模糊匹配拾取的日志，按准确名称去重，去重规则与 <see cref="LogPick"/> 相同。
    /// 准确名称必须是第一个占位符：LogParse 按 交互或拾取："(.+?)" 统计拾取物品。
    /// </summary>
    /// <param name="content">截图内容</param>
    /// <param name="rule">命中的模糊匹配规则</param>
    /// <param name="ocrText">OCR 识别出的文字</param>
    private void LogFuzzyPick(CaptureContent content, AutoPickFuzzyRule rule, string ocrText)
    {
        if (ShouldLogPick(content, rule.Text))
        {
            _logger.LogInformation("交互或拾取：{Text}", rule.Text);
            _logger.LogInformation("模糊匹配成功，OCR 识别为 {OcrText}）",ocrText);
        }
    }

    /// <summary>
    /// 判断本次拾取是否需要输出日志，并记下本次拾取的文字和帧号
    /// </summary>
    /// <param name="content">截图内容</param>
    /// <param name="text">用于去重的文字</param>
    /// <returns>是否需要输出日志</returns>
    private bool ShouldLogPick(CaptureContent content, string text)
    {
        var shouldLog = _lastText != text || (_lastText == text && Math.Abs(content.FrameIndex - _prevClickFrameIndex) >= 5);
        _lastText = text;
        _prevClickFrameIndex = content.FrameIndex;
        return shouldLog;
    }

}
