# RimWarehub Example

RimWarehub 的範例附加模組，給模組作者參考。一般遊玩不需要啟用。

An example add-on for RimWarehub, for mod authors. Not needed for normal play.

| 示範 / Shows | 位置 / Where |
| --- | --- |
| 自訂分類規則與使用它的藥品櫃 / A custom filter rule and a medicine cabinet that uses it | `Source/RimWarehubExample.cs`, `1.7/Defs/RimWarehubExample.xml` |
| 容量修正器：完成研究後每格多 4 疊 / A capacity modifier: 4 more stacks per tile after research | `ResearchCapacity` |
| 內容視窗分頁：砲彈 / A contents window tab for shells | `RimWarehubExampleStartup` |
| 只用 XML 的大型裝卸櫃（2×1，每格 10 疊）/ An XML-only large loading cabinet (2x1, 10 stacks per tile) | `1.7/Defs/RimWarehubExample.xml` |

分類規則要在 `Mod` 建構子登記；用到翻譯或貼圖的登記放在 `[StaticConstructorOnStartup]`。

Register filter rules in the `Mod` constructor. Put registrations that use translations or textures in `[StaticConstructorOnStartup]`.

## 建置 / Building

1. 把這個資料夾複製到 `RimWorld\Mods\RimWarehubExample`，旁邊要有 `RimWorld\Mods\RimWarehub`。
   Copy this folder to `RimWorld\Mods\RimWarehubExample`, next to `RimWorld\Mods\RimWarehub`.
2. 執行 `_build\build.bat`。 / Run `_build\build.bat`.

API: [繁體中文](https://github.com/nekoyasha2512/RimWarehub/blob/main/API.md) | [English](https://github.com/nekoyasha2512/RimWarehub/blob/main/API_en.md)
