# RimWarehub public API 1.3.0

[繁體中文](API.md) | **English**

Namespace `RimWarehub.API`, class `RimWarehubAPI`. For a complete example see [Examples/RimWarehubExample](Examples/RimWarehubExample).

**Compatibility**: a new major version means breaking changes, a minor version only adds members. Public classes outside `RimWarehubAPI` can be used too, but are not guaranteed across major versions.

## 0. Before you start

1. Reference `RimWarehub/1.7/Assemblies/RimWarehub.dll`. Do not ship a copy of it in your mod.
2. Add the dependency and load order to `About.xml`:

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

3. Check the version before using newer members:

```csharp
if (RimWarehubAPI.Version < new Version(1, 2)) { Log.Error("..."); return; }
```

**When to register**: registrations are not saved. Register on every game start.

| Registration | When |
| --- | --- |
| Filter rules | In the `Mod` constructor. Cabinet filters are built right after Defs load; if you register later, call `RebuildFilters()` |
| Anything with translated text or textures (contents tabs, user categories) | `[StaticConstructorOnStartup]` |
| Everything else | Either |

## 1. XML only

- New cabinet: inherit `RimWarehub_CabinetBase`, `RimWarehub_GeneralCabinetBase` or `RimWarehub_ItemCabinetBase`. Capacity per tile is `building.maxItemsInCell`.
- New loading cabinet: inherit `RimWarehub_LoadingCabinetBase` and set `stacksPerCell` in `RimWarehub.WarehubLoadingCabinetExtension`.
- When you replace the settings of a base, always write `<modExtensions Inherit="False">`. Otherwise there are two extensions and only the first is read.
- Armor lists: add a `RimWarehub.WarehubArmorListDef` with defNames in `whitelist` and `blacklist`. Names from mods that are not installed cause no errors.
- Upgrade in place: add the old building's defName to the new building's `replaceTags`. The network link and settings are handed over.

```xml
<ThingDef ParentName="RimWarehub_CabinetBase">
  <defName>MyMod_MedicineCabinet</defName>
  <label>medicine cabinet</label>
  <!-- graphicData, costList and so on omitted -->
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

Fields of `RimWarehub.WarehubStorageExtension`:

| Field | Default | Meaning |
| --- | --- | --- |
| `capacityMode` | `Stacks` | `Stacks` or `Items`. Descriptive only; both count one per stack |
| `hideStoredItems` | true | Hide stored items |
| `protectStoredItems` | true | Stored items take no damage |
| `filterRule` | empty | Filter rule: `General`, `Armory`, `Wardrobe`, `Armor`, `Misc`, `Fridge` or one you registered. Empty keeps the storage settings from XML |
| `coolTemperature` | none | Setting it makes the cabinet a fridge. A temperature control comp on the building takes precedence |
| `maxCorpseMassPerCell` | 0 | Corpse mass limit per tile in kg, 0 for no limit |

## 2. Filter rules

```csharp
RimWarehubAPI.RegisterFilterRule("MyMod_Medicine", def => def.IsMedicine, def => /* storable but off by default */ false);
```

| Member | Notes |
| --- | --- |
| `void RegisterFilterRule(string name, Func<ThingDef, bool> rule, Func<ThingDef, bool> defaultExclusion = null)` | Replaces a rule with the same name, so use your own prefix |
| `void RebuildFilters()` | Rebuilds the filters of every cabinet |

## 3. Capacity

```csharp
RimWarehubAPI.RegisterCapacityModifier((storage, perCell) => perCell + 4);
```

| Member | Notes |
| --- | --- |
| `delegate int CapacityModifier(Building_WarehubStorage storage, int capacityPerCell)` | Chained in registration order, result is at least 1 |
| `void RegisterCapacityModifier(CapacityModifier modifier)`, `UnregisterCapacityModifier` | Keep the same delegate if you want to unregister it |
| `event Action<Building_WarehubStorage> CapacityChanged` | Raised when capacity may have changed. The argument can be `null`, meaning no particular cabinet |
| `void Notify_CapacityChanged(Building_WarehubStorage storage)` | Announces a change |

Modifiers are called very often, so keep them cheap. Networks remember which cabinets are completely full and skip them when hauling. Call `Notify_CapacityChanged` after raising capacity so the new space is used at once; otherwise it can take up to 120 ticks.

`Building_WarehubStorage.UpgradeLevel` is an integer reserved for upgrade systems. It is saved and sends the notification when it changes. RimWarehub itself does not use it.

## 4. Contents window

```csharp
RimWarehubAPI.RegisterContentsTab("MyMod_Tab", "MyMod_Tab".Translate(), thing => thing.def.IsMedicine, icon, order: 100);
```

`void RegisterContentsTab(string key, string label, Func<Thing, bool> filter, Texture2D icon = null, int order = 100)`. The tab only shows when something matches. A tab with the same key is replaced, and `All` is reserved.

You can also open the same window with your own source: `new Dialog_WarehubContents(IWarehubItemSource source, IWarehubTakeHandler take = null)`.

```csharp
public interface IWarehubItemSource
{
    string Label { get; }
    IEnumerable<Thing> Things { get; }
    (int used, int total) Capacity { get; }
    bool Valid { get; }            // the window closes when this is false
}

public interface IWarehubTakeHandler   // without one there is no option to take items
{
    string TitleSuffix { get; }
    bool CanTake(out string reason);
    int Take(WarehubEntryKey key, int count, bool forbid);   // returns the count actually taken
}
```

`WarehubEntryKey` groups identical items by Def, stuff and quality. Get one with `WarehubEntryKey.Of(thing)`.

## 5. New devices, controllers and multi-map networks (1.1)

- **Device**: implement `IWarehubNetworkMember` (just `int NetworkId { get; set; }`, which you save yourself). Use `WarehubNetworkUtility.LinkCommand(this)` for the button, `MemberInspectLine(this)` for the inspect text and `DrawLinkLine(this)` for the line.
- **Controller**: inherit `Building_WarehubController` and override `IsOnline`. An offline network has no members or items. `bool AdoptNetwork(int id, string name)` takes over a network without a controller before spawning.
- **Terminal**: inherit `Building_WarehubTerminal`. Overridable members:

| Member | Purpose |
| --- | --- |
| `string UnusableReason()` | Why it cannot be used, `null` when it can |
| `bool HaulDestinationEnabled` | Whether pawns may haul to it |
| `bool Accepts(Thing t)` | Whether it takes this item. Called very often while scanning for hauling |
| `int DepositToNetwork(Thing t)` (protected) | Does the deposit, returns the stored count |
| `bool CanExtract`, `int Extract(WarehubEntryKey key, int count, bool forbid, List<Thing> placed = null)` | Taking items out |
| `void OpenUI()` | The "Use terminal" button |
| `bool AllowsUser(Pawn pawn)` | Whether this pawn may use it |

- **Extra maps**:

| Member | Notes |
| --- | --- |
| `delegate IEnumerable<Map> NetworkMapProvider(Building_WarehubController controller)` | No need to include the controller's own map |
| `void RegisterNetworkMapProvider(NetworkMapProvider provider)`, `UnregisterNetworkMapProvider` | Results are cached once per tick |
| `IEnumerable<Map> NetworkMaps(int networkId)` | The controller's map comes first. Empty if there is no such network |
| `bool IsNetworkOnline(int networkId)` | The network exists and is online |

## 6. Deposit, extract and cross-map trade (1.2)

| Member | Notes |
| --- | --- |
| `int WarehubDeposit.Deposit(int networkId, Thing thing, Map sourceMap, IntVec3 sourcePos)` | The thing may be on a map, in a container or not placed yet. Returns the stored count; the rest stays where it was. Pass a `null` map for caravans |
| `bool WarehubDeposit.CanDeposit(int networkId, Thing thing, Map sourceMap = null, IntVec3 sourcePos = default)` | Whether at least part of it fits |
| `int WarehubNetworkUtility.Extract(int networkId, WarehubEntryKey key, int count, Map map, IntVec3 dropCell, bool forbid, List<Thing> placed = null)` | Takes items out onto the ground |
| `int WarehubNetworkUtility.ExtractTo(int networkId, WarehubEntryKey key, int count, ThingOwner destination, Map preferMap = null)` | Takes items straight into a container. Mass is not checked |
| `delegate bool CrossMapTradeCondition(Building_WarehubController controller)` | Whether the network may trade across maps |
| `void RegisterCrossMapTradeCondition(CrossMapTradeCondition condition)`, `UnregisterCrossMapTradeCondition` | When any condition is true, a beacon with any member of the network in range can trade the whole network, including items on other maps |
| `bool CanTradeAcrossMaps(int networkId)`, `CanTradeAcrossMaps(Building_WarehubController controller)` | Query. False while the network is offline |

```csharp
// Move 20 steel from the network into a pawn's inventory
var key = new WarehubEntryKey(ThingDefOf.Steel);
int taken = WarehubNetworkUtility.ExtractTo(networkId, key, 20, pawn.inventory.innerContainer, pawn.Map);
```

To intercept bill ingredients, use a `Priority.High` prefix on `JobDriver_DoBill.TryMakePreToilReservations` and replace `targetQueueB` and `countQueue`. RimWarehub only handles ingredients that are still in network cabinets.

## 7. Terminal user categories (1.3)

```csharp
RimWarehubAPI.RegisterTerminalUserCategory("MyMod_Drone", "MyMod_Drone".Translate(), pawn => pawn.def.defName == "MyMod_Drone", order: 100);
```

| Member | Notes |
| --- | --- |
| `bool RegisterTerminalUserCategory(string key, string label, Func<Pawn, bool> match, int order = 100)` | Registered categories are checked before the built-in ones. The keys `Colonist`, `Mechanoid`, `Animal` and `Other` are reserved. Returns whether it succeeded |
| `bool UnregisterTerminalUserCategory(string key)` | Removes a category |
| `string TerminalUserCategoryOf(Pawn pawn)` | The category of a pawn |

Terminals save the keys that are not allowed, so do not rename a key after release.

## 8. Queries

| Member | Notes |
| --- | --- |
| `Version Version` | API version |
| `Building_WarehubStorage StorageOf(Thing thing)` | The cabinet holding the item, or `null` |
| `bool IsStored(Thing thing)` | Whether it is in a cabinet |
| `IEnumerable<Building_WarehubController> NetworksOnMap(Map map)` | Networks that cover this map, including offline ones |
| `IEnumerable<Thing> NetworkThings(int networkId)` | Everything in the network. Empty while offline |
| `bool IsLoadingCabinet(ThingDef def)` | Whether it is a loading cabinet |

Get a network id from `controller.NetworkId`.

## 9. Errors and saved data

- If a delegate you registered throws, RimWarehub logs the error once (starting with `[RimWarehub]`), skips it and keeps the game running.
- When you inherit its classes, prefix your own save keys. RimWarehub's keys start with `rimwarehub`, plus `settings` and `innerContainer` on terminals.

## Versions

| Version | Added |
| --- | --- |
| 1.3 | Terminal user categories |
| 1.2 | Cross-map trade, `ExtractTo`, deposits from containers, replacement in place |
| 1.1 | Multi-map networks, controller and terminal subclasses |
| 1.0 | Filter rules, capacity, contents tabs, queries |
