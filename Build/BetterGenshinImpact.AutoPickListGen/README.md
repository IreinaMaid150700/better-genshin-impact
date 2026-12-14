# BetterGenshinImpact.AutoPickListGen

把简体中文的自动拾取名单翻译为其他游戏语言（`zh-Hant`、`en`、`fr`、`it`、`vi`）的名单，结果写入
`BetterGenshinImpact/GameTask/AutoPick/Assets/Pick/{语言}/`。游戏更新后重新运行一次即可。

## 原理

同一个文本 ID 在各语言的 TextMap 中对应同一句话：简体中文原文 → TextMap ID → 目标语言文字。

| 输出文件 | 来源 |
|---|---|
| `default_pick_white_lists.json` | 简体中文白名单的译文（同一句中文有多种译法时全部保留） |
| `default_pick_black_lists.json` | 简体中文黑名单的译文 |
| `default_pick_do_not_pick_patterns.json` | 命中 `AutoPickDoNotPickRules` 的简体中文文本（≤ 40 字）的译文，以及黑名单中带占位符的译文；`{0}` 等占位符在运行时视为任意文字 |
| `SOURCE.txt` | TextMap 来源与提交，复制自 TextMap 目录的上一级 |

- TextMap 中找不到的中文名单项（多为 OCR 错字或新版本才加入的物品）会跳过并在控制台列出。
- 一句译文同时来自白名单与“只在黑名单中”的中文时，无法区分，从白名单中移除并在控制台列出。
- `AutoPickDoNotPickRules.cs`、`AutoPickText.cs`、`OcrTextNormalizer.cs` 以链接方式与主程序共用，保证生成时与运行时的匹配规则一致。

## 用法

1. 从 [DimbreathBot/AnimeGameData](https://github.com/DimbreathBot/AnimeGameData) 下载 `TextMap/` 下的
   `TextMap{CHS,CHT,EN,FR,IT,VI}.json` 与 `TextMap_Medium{CHS,CHT,EN,FR,IT,VI}.json`，放在同一个目录（不要放进仓库）。
   可在其上一级目录放一个 `SOURCE.txt` 记录来源提交。
2. 运行（第二个参数是 BetterGI.Assets.Other 中的简体中文名单目录）：

```powershell
dotnet run --project Build/BetterGenshinImpact.AutoPickListGen -c Release -- `
  E:\genshin-textmap\TextMap `
  $env:USERPROFILE\.nuget\packages\bettergi.assets.other\1.0.32\contentFiles\any\any\Assets\Config\Pick `
  BetterGenshinImpact\GameTask\AutoPick\Assets\Pick
```
