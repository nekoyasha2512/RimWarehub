# RimWarehub 公開 API 1.3.0

**繁體中文** | [English](API_en.md)

命名空間 `RimWarehub.API`，類別 `RimWarehubAPI`。完整範例見 [Examples/RimWarehubExample](Examples/RimWarehubExample)。

**相容承諾**：主版號變更代表不相容，次版號只會增加成員。`RimWarehubAPI` 以外的 public 類別也可以用，但不保證跨主版號相容。

## 0. 開始之前

1. 專案引用 `RimWarehub/1.7/Assemblies/RimWarehub.dll`，不要把它複製到你的模組裡。
2. `About.xml` 加上依賴與載入順序：

```xml
<modDependencies>
  <li>
    <packageId>MatchaNeko.RimWarehub</packageId>
    <displayName>RimWarehub</displayName>
    <downloadUrl>https://github.com/nekoyasha2512/RimWarehub</downloadUrl>
  </li>
</modDependencies>
<loadAfter>
  <li>MatchaNeko.RimWarehub</li>
</loadAfter>
```

3. 用到新成員時先檢查版本：

```csharp
if (RimWarehubAPI.Version < new Version(1, 2)) { Log.Error("..."); return; }
```

**登記時機**：登記的內容都不存檔，每次啟動遊戲都要登記。

| 登記 | 時機 |
| --- | --- |
| 分類規則 | `Mod` 建構子。櫃子的過濾在 Def 載入後就會產生，晚了就要呼叫 `RebuildFilters()` |
| 用到翻譯或貼圖的（內容分頁、單位種類） | `[StaticConstructorOnStartup]` |
| 其他 | 兩者都可以 |

## 1. 只用 XML

- 新櫃型：繼承 `RimWarehub_CabinetBase`、`RimWarehub_GeneralCabinetBase` 或 `RimWarehub_ItemCabinetBase`，每格容量用 `building.maxItemsInCell`。
- 新裝卸櫃：繼承 `RimWarehub_LoadingCabinetBase`，用 `RimWarehub.WarehubLoadingCabinetExtension` 的 `stacksPerCell` 設定容量。
- 換掉基底的設定時一定要寫 `<modExtensions Inherit="False">`，否則會有兩個擴充，只讀到第一個。
- 裝甲名單：新增 `RimWarehub.WarehubArmorListDef`，`whitelist` 與 `blacklist` 填 defName。沒有安裝的模組不會報錯。
- 覆蓋升級：新建築的 `replaceTags` 加上舊建築的 defName，網路與設定會自動交接。

```xml
<ThingDef ParentName="RimWarehub_CabinetBase">
  <defName>MyMod_MedicineCabinet</defName>
  <label>medicine cabinet</label>
  <!-- graphicData、costList 等省略 -->
  <modExtensions Inherit="False">
    <li Class="RimWarehub.WarehubStorageExtension">
      <filterRule>MyMod_Medicine</filterRule>
    </li>
  </modExtensions>
</ThingDef>

<RimWarehub.WarehubArmorListDef>
  <defName>MyMod_ArmorList</defName>
  <whitelist>
    <li>MyMod_PowerArmor</li>
  </whitelist>
</RimWarehub.WarehubArmorListDef>
```

`RimWarehub.WarehubStorageExtension` 欄位：

| 欄位 | 預設 | 說明 |
| --- | --- | --- |
| `capacityMode` | `Stacks` | `Stacks` 或 `Items`。只影響說明，計數方式相同，每疊算 1 |
| `hideStoredItems` | true | 隱藏櫃內物品 |
| `protectStoredItems` | true | 櫃內物品不受損 |
| `filterRule` | 空白 | 分類規則：`General`、`Armory`、`Wardrobe`、`Armor`、`Misc`、`Fridge`，或自己登記的名稱。空白就用 XML 裡的儲存設定 |
| `coolTemperature` | 沒有 | 填了就是冰箱。建築有調溫元件時以元件的設定為準 |
| `maxCorpseMassPerCell` | 0 | 每格屍體重量上限（kg），0 是不限制 |

## 2. 分類規則

```csharp
RimWarehubAPI.RegisterFilterRule("MyMod_Medicine", def => def.IsMedicine, def => /* 可以放但預設不勾 */ false);
```

| 成員 | 說明 |
| --- | --- |
| `void RegisterFilterRule(string name, Func<ThingDef, bool> rule, Func<ThingDef, bool> defaultExclusion = null)` | 名稱相同時取代舊的，所以請加上自己的前綴 |
| `void RebuildFilters()` | 重新產生所有櫃子的過濾 |

## 3. 容量

```csharp
RimWarehubAPI.RegisterCapacityModifier((storage, perCell) => perCell + 4);
```

| 成員 | 說明 |
| --- | --- |
| `delegate int CapacityModifier(Building_WarehubStorage storage, int capacityPerCell)` | 依登記順序串接，結果至少 1 |
| `void RegisterCapacityModifier(CapacityModifier modifier)`、`UnregisterCapacityModifier` | 要取消登記時請保留同一個委派 |
| `event Action<Building_WarehubStorage> CapacityChanged` | 容量可能改變時觸發。參數可能是 `null`，代表不特定的櫃子 |
| `void Notify_CapacityChanged(Building_WarehubStorage storage)` | 通知容量改變 |

修正器會被大量呼叫，請保持簡單。網路會記住哪些櫃子已經全滿，搬運時跳過。容量變大時請呼叫 `Notify_CapacityChanged`，新的空位才會馬上生效；沒有呼叫的話最多晚 120 tick。

`Building_WarehubStorage.UpgradeLevel` 是留給升級系統的整數，會存檔，改變時自動通知。本體自己不使用它。

## 4. 內容視窗

```csharp
RimWarehubAPI.RegisterContentsTab("MyMod_Tab", "MyMod_Tab".Translate(), thing => thing.def.IsMedicine, icon, order: 100);
```

`void RegisterContentsTab(string key, string label, Func<Thing, bool> filter, Texture2D icon = null, int order = 100)`。有符合的物品時才顯示；鍵相同時取代舊的，`All` 保留。

也可以用自己的來源開啟同一個視窗：`new Dialog_WarehubContents(IWarehubItemSource source, IWarehubTakeHandler take = null)`。

```csharp
public interface IWarehubItemSource
{
    string Label { get; }
    IEnumerable<Thing> Things { get; }
    (int used, int total) Capacity { get; }
    bool Valid { get; }            // false 時視窗會關閉
}

public interface IWarehubTakeHandler   // 沒有提供就沒有取出選項
{
    string TitleSuffix { get; }
    bool CanTake(out string reason);
    int Take(WarehubEntryKey key, int count, bool forbid);   // 回傳實際取出的數量
}
```

`WarehubEntryKey` 是同一種物品的分組鍵（Def、材料、品質），用 `WarehubEntryKey.Of(thing)` 取得。

## 5. 新網路裝置、控制器與多地圖網路（1.1）

- **新裝置**：實作 `IWarehubNetworkMember`（只有 `int NetworkId { get; set; }`，要自己存檔）。按鈕用 `WarehubNetworkUtility.LinkCommand(this)`，資訊欄用 `MemberInspectLine(this)`，連線用 `DrawLinkLine(this)`。
- **控制器**：繼承 `Building_WarehubController`，覆寫 `IsOnline`。離線網路沒有成員與物品。`bool AdoptNetwork(int id, string name)` 在生成前接手沒有控制器的網路。
- **終端**：繼承 `Building_WarehubTerminal`，可覆寫：

| 成員 | 用途 |
| --- | --- |
| `string UnusableReason()` | 不能使用的原因，可以使用時是 `null` |
| `bool HaulDestinationEnabled` | 小人能不能搬東西過來 |
| `bool Accepts(Thing t)` | 收不收這個物品。搬運掃描時會大量呼叫 |
| `int DepositToNetwork(Thing t)`（protected） | 實際存入，回傳存進去的數量 |
| `bool CanExtract`、`int Extract(WarehubEntryKey key, int count, bool forbid, List<Thing> placed = null)` | 取出 |
| `void OpenUI()` | 「使用終端」按鈕 |
| `bool AllowsUser(Pawn pawn)` | 這個單位能不能用 |

- **額外涵蓋的地圖**：

| 成員 | 說明 |
| --- | --- |
| `delegate IEnumerable<Map> NetworkMapProvider(Building_WarehubController controller)` | 不需要包含控制器所在的地圖 |
| `void RegisterNetworkMapProvider(NetworkMapProvider provider)`、`UnregisterNetworkMapProvider` | 結果每個 tick 快取一次 |
| `IEnumerable<Map> NetworkMaps(int networkId)` | 控制器所在地圖在第一個，網路不存在時是空的 |
| `bool IsNetworkOnline(int networkId)` | 網路存在而且運作中 |

## 6. 存入、取出與跨地圖交易（1.2）

| 成員 | 說明 |
| --- | --- |
| `int WarehubDeposit.Deposit(int networkId, Thing thing, Map sourceMap, IntVec3 sourcePos)` | 物品可以在地圖上、容器裡或還沒放到任何地方。回傳存進去的數量，放不下的留在原處。旅隊傳 `null` 地圖 |
| `bool WarehubDeposit.CanDeposit(int networkId, Thing thing, Map sourceMap = null, IntVec3 sourcePos = default)` | 至少能放一部分嗎 |
| `int WarehubNetworkUtility.Extract(int networkId, WarehubEntryKey key, int count, Map map, IntVec3 dropCell, bool forbid, List<Thing> placed = null)` | 取出放到地上 |
| `int WarehubNetworkUtility.ExtractTo(int networkId, WarehubEntryKey key, int count, ThingOwner destination, Map preferMap = null)` | 取出直接放進容器，不檢查重量 |
| `delegate bool CrossMapTradeCondition(Building_WarehubController controller)` | 網路能不能跨地圖交易 |
| `void RegisterCrossMapTradeCondition(CrossMapTradeCondition condition)`、`UnregisterCrossMapTradeCondition` | 任一條件成立時，信標範圍內有網路的任一成員就能交易整個網路，包含其他地圖上的物品 |
| `bool CanTradeAcrossMaps(int networkId)`、`CanTradeAcrossMaps(Building_WarehubController controller)` | 查詢。網路離線時是 false |

```csharp
// 從網路拿 20 個鋼鐵放進小人的背包
var key = new WarehubEntryKey(ThingDefOf.Steel);
int taken = WarehubNetworkUtility.ExtractTo(networkId, key, 20, pawn.inventory.innerContainer, pawn.Map);
```

要攔截工作台取材料時，在 `JobDriver_DoBill.TryMakePreToilReservations` 用 `Priority.High` 的 prefix 先處理並替換 `targetQueueB`、`countQueue`。本體只處理裡面還在網路櫃子內的材料。

## 7. 終端「允許使用」的單位種類（1.3）

```csharp
RimWarehubAPI.RegisterTerminalUserCategory("MyMod_Drone", "MyMod_Drone".Translate(), pawn => pawn.def.defName == "MyMod_Drone", order: 100);
```

| 成員 | 說明 |
| --- | --- |
| `bool RegisterTerminalUserCategory(string key, string label, Func<Pawn, bool> match, int order = 100)` | 登記的比內建的先判斷。內建鍵 `Colonist`、`Mechanoid`、`Animal`、`Other` 不能使用。回傳是否成功 |
| `bool UnregisterTerminalUserCategory(string key)` | 取消登記 |
| `string TerminalUserCategoryOf(Pawn pawn)` | 這個單位算哪一種 |

終端會把不允許的鍵存進存檔，所以鍵發布後不要改名。

## 8. 查詢

| 成員 | 說明 |
| --- | --- |
| `Version Version` | API 版本 |
| `Building_WarehubStorage StorageOf(Thing thing)` | 物品所在的櫃子，不在櫃子裡時是 `null` |
| `bool IsStored(Thing thing)` | 是不是在櫃子裡 |
| `IEnumerable<Building_WarehubController> NetworksOnMap(Map map)` | 涵蓋這張地圖的網路，包含離線的 |
| `IEnumerable<Thing> NetworkThings(int networkId)` | 網路裡的全部物品，離線時是空的 |
| `bool IsLoadingCabinet(ThingDef def)` | 是不是裝卸櫃 |

網路編號用 `controller.NetworkId` 取得。

## 9. 錯誤處理與存檔

- 你登記的委派丟出例外時，本體會記一次錯誤（`[RimWarehub]` 開頭）並略過，不會中斷遊戲。
- 繼承本體的類別時，存檔鍵請用自己的前綴。本體用的鍵以 `rimwarehub` 開頭，另外還有終端的 `settings`、`innerContainer`。

## 版本

| 版本 | 新增 |
| --- | --- |
| 1.3 | 終端單位種類 |
| 1.2 | 跨地圖交易、`ExtractTo`、從容器存入、覆蓋替換 |
| 1.1 | 多地圖網路、控制器與終端子類別 |
| 1.0 | 分類規則、容量、內容分頁、查詢 |
