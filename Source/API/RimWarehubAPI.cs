using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimWarehub.API
{
    /// <summary>容量修正器：輸入每格容量，回傳新的每格容量。依註冊順序串接，結果至少 1。</summary>
    public delegate int CapacityModifier(Building_WarehubStorage storage, int capacityPerCell);

    /// <summary>（1.1）網路額外涵蓋的地圖，不需要包含控制器所在的地圖。</summary>
    public delegate IEnumerable<Map> NetworkMapProvider(Building_WarehubController controller);

    /// <summary>（1.2）網路能不能跨地圖做軌道交易。</summary>
    public delegate bool CrossMapTradeCondition(Building_WarehubController controller);

    /// <summary>給其他模組使用的公開介面。主版號變更代表不相容。登記的內容都不存檔，每次啟動遊戲都要登記。</summary>
    public static class RimWarehubAPI
    {
        public static readonly Version Version = new Version(1, 3, 0);

        // ───────── 容量 ─────────

        private static readonly List<CapacityModifier> capacityModifiers = new List<CapacityModifier>();

        /// <summary>儲存櫃的容量可能改變時觸發（UpgradeLevel 改變時自動觸發）。</summary>
        public static event Action<Building_WarehubStorage> CapacityChanged;

        public static void RegisterCapacityModifier(CapacityModifier modifier)
        {
            if (modifier != null && !capacityModifiers.Contains(modifier))
                capacityModifiers.Add(modifier);
        }

        public static void UnregisterCapacityModifier(CapacityModifier modifier)
        {
            capacityModifiers.Remove(modifier);
        }

        public static void Notify_CapacityChanged(Building_WarehubStorage storage)
        {
            WarehubNetworkManager.Instance?.SetSpacesDirty();
            CapacityChanged?.Invoke(storage);
        }

        internal static int ModifyCapacityPerCell(Building_WarehubStorage storage, int capacity)
        {
            for (int i = 0; i < capacityModifiers.Count; i++)
            {
                try
                {
                    capacity = capacityModifiers[i](storage, capacity);
                }
                catch (Exception e)
                {
                    Log.ErrorOnce("[RimWarehub] Capacity modifier failed: " + e, Gen.HashCombineInt(capacityModifiers[i].GetHashCode(), 7391021));
                }
            }
            return Mathf.Max(1, capacity);
        }

        // ───────── 分類規則 ─────────

        /// <summary>
        /// 登記分類規則，XML 用 WarehubStorageExtension.filterRule 指定。要在 Mod 建構子登記；之後才登記的要呼叫 RebuildFilters()。
        /// </summary>
        /// <param name="defaultExclusion">可以放、但預設不勾選的物品。</param>
        public static void RegisterFilterRule(string name, Func<ThingDef, bool> rule, Func<ThingDef, bool> defaultExclusion = null)
        {
            WarehubFilterRules.Register(name, rule, defaultExclusion);
        }

        public static void RebuildFilters()
        {
            WarehubFilterRules.ApplyAll();
        }

        // ───────── 內容視窗分頁 ─────────

        /// <summary>登記內容視窗的自訂分頁，有符合的物品時才顯示。label 要翻譯的話請在 StaticConstructorOnStartup 登記。</summary>
        public static void RegisterContentsTab(string key, string label, Func<Thing, bool> filter, Texture2D icon = null, int order = 100)
        {
            WarehubContentsTabs.Register(key, label, filter, icon, order);
        }

        // ───────── 多地圖網路（1.1） ─────────

        private static readonly List<NetworkMapProvider> mapProviders = new List<NetworkMapProvider>();
        private static readonly Dictionary<Building_WarehubController, List<Map>> extraMapsCache = new Dictionary<Building_WarehubController, List<Map>>();
        private static readonly List<Map> noMaps = new List<Map>();
        private static int extraMapsTick = -1;

        public static void RegisterNetworkMapProvider(NetworkMapProvider provider)
        {
            if (provider == null || mapProviders.Contains(provider))
                return;
            mapProviders.Add(provider);
            ClearMapCache();
        }

        public static void UnregisterNetworkMapProvider(NetworkMapProvider provider)
        {
            mapProviders.Remove(provider);
            ClearMapCache();
        }

        /// <summary>網路涵蓋的地圖，控制器所在地圖在第一個。網路不存在時是空的。</summary>
        public static IEnumerable<Map> NetworkMaps(int networkId)
        {
            return WarehubNetworkManager.Instance?.NetworkMaps(networkId) ?? Enumerable.Empty<Map>();
        }

        public static bool IsNetworkOnline(int networkId)
        {
            return WarehubNetworkManager.Instance?.IsOnline(networkId) ?? false;
        }

        internal static bool HasNetworkMapProviders => mapProviders.Count > 0;

        internal static void ClearMapCache()
        {
            extraMapsCache.Clear();
            extraMapsTick = -1;
            WarehubNetworkManager.Instance?.SetSpacesDirty();
        }

        /// <summary>提供者的結果每個遊戲 tick 只算一次，因為搬運掃描時會被大量呼叫。</summary>
        internal static List<Map> ExtraNetworkMaps(Building_WarehubController controller)
        {
            if (mapProviders.Count == 0 || controller == null)
                return noMaps;
            int now = Find.TickManager?.TicksGame ?? 0;
            if (now != extraMapsTick)
            {
                extraMapsCache.Clear();
                extraMapsTick = now;
            }
            if (extraMapsCache.TryGetValue(controller, out List<Map> cached))
                return cached;
            var result = new List<Map>();
            // 先放進快取：提供者如果反過來查詢同一個網路，不會無限遞迴
            extraMapsCache[controller] = result;
            foreach (NetworkMapProvider provider in mapProviders.ToArray())
            {
                try
                {
                    IEnumerable<Map> maps = provider(controller);
                    if (maps == null)
                        continue;
                    foreach (Map map in maps)
                    {
                        if (map != null && map != controller.Map && !result.Contains(map))
                            result.Add(map);
                    }
                }
                catch (Exception e)
                {
                    Log.ErrorOnce("[RimWarehub] Network map provider failed: " + e, Gen.HashCombineInt(provider.GetHashCode(), 7391022));
                }
            }
            return result;
        }

        // ───────── 跨地圖軌道交易（1.2） ─────────

        private static readonly List<CrossMapTradeCondition> tradeConditions = new List<CrossMapTradeCondition>();

        public static void RegisterCrossMapTradeCondition(CrossMapTradeCondition condition)
        {
            if (condition != null && !tradeConditions.Contains(condition))
                tradeConditions.Add(condition);
        }

        public static void UnregisterCrossMapTradeCondition(CrossMapTradeCondition condition)
        {
            tradeConditions.Remove(condition);
        }

        internal static bool HasCrossMapTradeConditions => tradeConditions.Count > 0;

        /// <summary>任一條件成立而且網路運作中時，信標範圍內有這個網路的任一成員就能交易整個網路，包含其他地圖上的物品。</summary>
        public static bool CanTradeAcrossMaps(Building_WarehubController controller)
        {
            if (controller == null || !controller.IsOnline)
                return false;
            for (int i = 0; i < tradeConditions.Count; i++)
            {
                try
                {
                    if (tradeConditions[i](controller))
                        return true;
                }
                catch (Exception e)
                {
                    Log.ErrorOnce("[RimWarehub] Cross-map trade condition failed: " + e, Gen.HashCombineInt(tradeConditions[i].GetHashCode(), 7391023));
                }
            }
            return false;
        }

        public static bool CanTradeAcrossMaps(int networkId)
        {
            return CanTradeAcrossMaps(WarehubNetworkManager.Instance?.GetNetwork(networkId));
        }

        // ───────── 終端「允許使用」的單位種類（1.3） ─────────

        /// <summary>
        /// 登記單位種類。登記的比內建的先判斷。內建鍵 Colonist、Mechanoid、Animal、Other 不能使用。回傳是否登記成功。
        /// </summary>
        public static bool RegisterTerminalUserCategory(string key, string label, Func<Pawn, bool> match, int order = 100)
        {
            return WarehubTerminalUsers.Register(key, label, match, order);
        }

        public static bool UnregisterTerminalUserCategory(string key)
        {
            return WarehubTerminalUsers.Unregister(key);
        }

        public static string TerminalUserCategoryOf(Pawn pawn)
        {
            return WarehubTerminalUsers.CategoryOf(pawn);
        }

        // ───────── 查詢 ─────────

        /// <summary>物品所在的儲存櫃，不在櫃子裡時是 null。</summary>
        public static Building_WarehubStorage StorageOf(Thing thing)
        {
            return thing != null && thing.Spawned && thing.def.category == ThingCategory.Item
                ? WarehubUtility.WarehubAt(thing.Position, thing.Map)
                : null;
        }

        public static bool IsStored(Thing thing)
        {
            return StorageOf(thing) != null;
        }

        /// <summary>涵蓋這張地圖的網路。</summary>
        public static IEnumerable<Building_WarehubController> NetworksOnMap(Map map)
        {
            return WarehubNetworkUtility.NetworksOnMap(map);
        }

        public static IEnumerable<Thing> NetworkThings(int networkId)
        {
            return WarehubNetworkManager.Instance?.ThingsOf(networkId) ?? Enumerable.Empty<Thing>();
        }

        public static bool IsLoadingCabinet(ThingDef def)
        {
            return def?.GetCompProperties<CompProperties_WarehubLoadingCabinet>() != null;
        }
    }
}
