# 開發說明

**繁體中文** | [English](DEVELOPMENT_en.md)

## 建置

需要：Windows、RimWorld 1.7、工作坊上的 Harmony、Visual Studio 2022 或它的 Build Tools（只用到 C# 編譯器）。

1. 把專案放在 `RimWorld\Mods\RimWarehub`。腳本用相對路徑引用遊戲的 DLL，資料夾名稱和位置都不能改。
2. 執行 `_build\build.bat`。
3. 看 `_build\build_log.txt` 最後一行是不是 `exit=0`。失敗時舊的 DLL 還在，要以這一行為準。

找不到工具時可以設定環境變數：

| 變數 | 內容 |
| --- | --- |
| `CSC` | `csc.exe` 的路徑 |
| `HARMONY_DLL` | `0Harmony.dll` 的路徑。Harmony 不是從工作坊安裝時需要 |

`_build\refs_1.7.rsp` 是引用的遊戲 DLL 清單，遊戲更新後如果有增減要跟著改。專案裡沒有、也不能放遊戲本身的 DLL。

## 自動測試

```
powershell -NoProfile -ExecutionPolicy Bypass -File _build\tools\run_tests.ps1 -Rounds 2
```

- 在背景啟動遊戲（`-Headless`，不開視窗），跑完自己關閉。遊戲正在執行時不會開始。
- 每輪同時跑三種組合：DLC 加 Harmony（繁體中文）、再加 Pick Up And Haul（英文）、你自己的模組清單。
- 前兩種組合需要 Royalty、Biotech、Odyssey、工作坊的 Pick Up And Haul，以及 `Mods\RimWarehubExample`（從 `Examples` 複製過去並建置）。
- 你的設定只會被複製，不會被修改。`Player.log` 測試前備份、測試後放回。
- 結束碼是失敗的場數，失敗的報告留在 `%TEMP%\rimwarehub_test`。

測試程式編在 DLL 裡，只有設定了環境變數才會動作，一般遊玩不會執行：

| 變數 | 作用 |
| --- | --- |
| `RIMWAREHUB_DEVTEST=<結果檔路徑>` | 開啟測試。其他變數都要搭配這個 |
| `RIMWAREHUB_DEVTEST_BENCH=1` | 只量測效能 |
| `RIMWAREHUB_DEVTEST_DEMO=1` 或 `look` | 擺好展示場景，不跑測試。要開視窗才看得到 |
| `RIMWAREHUB_DEVTEST_LOAD=<存檔名>` | 讀入存檔並列出裡面的倉儲裝置 |

無視窗模式不繪製畫面，介面排版和貼圖要自己開遊戲看。

## 程式結構

| 位置 | 內容 |
| --- | --- |
| `Source/API` | 公開 API |
| `Source/Core` | 進入點 |
| `Source/Storage` | 櫃子、隱藏與保護物品、冰箱 |
| `Source/Filters` | 分類規則 |
| `Source/Network` | 控制器、終端、存入與取出、路程計算、交易、裝卸櫃 |
| `Source/UI` | 內容視窗 |
| `Source/DevTest` | 自動測試、效能量測、展示場景 |
| `1.7/Defs`、`1.7/Patches` | XML |
| `Languages` | 翻譯。英文的 Def 文字直接寫在 Defs |
| `Examples/RimWarehubExample` | 範例附加模組 |
| `_build/tools` | 測試腳本、產生貼圖的腳本 |

貼圖和預覽圖都由 `_build/tools/draw_*.ps1` 產生，要改外觀請改腳本。

## 修改時的原則

- 能用原版機制就用原版機制，小人的選擇交給原版的優先度與尋路。
- 只改變櫃子與網路需要的部分，不改原版物品的規則。
- 公開 API 的成員不移除、不改簽名，要改就升主版號。
- 兩種語言的翻譯鍵要一起新增，測試會檢查。
- 在 `Mod` 建構子裡不要修補其他模組的 `Thing` 子類別，會在背景執行緒載入它們的貼圖。請放在 `[StaticConstructorOnStartup]`。

### 翻譯

複製 `Languages/English`，改成你的語言資料夾名稱；Def 文字參考 `Languages/ChineseTraditional/DefInjected`。歡迎發 Pull Request。
