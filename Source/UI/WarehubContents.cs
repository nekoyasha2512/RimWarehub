using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimWarehub
{
    /// <summary>內容視窗的物品來源。附加模組可以自訂來源。</summary>
    public interface IWarehubItemSource
    {
        string Label { get; }
        IEnumerable<Thing> Things { get; }
        (int used, int total) Capacity { get; }
        /// <summary>來源還在不在，不在時視窗會關閉。</summary>
        bool Valid { get; }
    }

    /// <summary>從內容視窗取出物品的方式。沒有這個就沒有取出選項。</summary>
    public interface IWarehubTakeHandler
    {
        string TitleSuffix { get; }
        bool CanTake(out string reason);
        /// <summary>回傳實際取出的數量。</summary>
        int Take(WarehubEntryKey key, int count, bool forbid);
    }

    /// <summary>同一種物品的分組鍵：Def、材料、品質（沒有品質 = -1）。</summary>
    public readonly struct WarehubEntryKey : IEquatable<WarehubEntryKey>
    {
        public readonly ThingDef def;
        public readonly ThingDef stuff;
        public readonly int quality;

        public WarehubEntryKey(ThingDef def, ThingDef stuff = null, int quality = -1)
        {
            this.def = def;
            this.stuff = stuff;
            this.quality = quality;
        }

        /// <summary>打包物品用裡面的建築分組。</summary>
        public static WarehubEntryKey Of(Thing thing)
        {
            Thing inner = thing.GetInnerIfMinified();
            return new WarehubEntryKey(inner.def, inner.Stuff, inner.TryGetQuality(out QualityCategory quality) ? (int)quality : -1);
        }

        public bool Matches(Thing thing) => thing != null && Equals(Of(thing));

        public bool Equals(WarehubEntryKey other) => def == other.def && stuff == other.stuff && quality == other.quality;

        public override bool Equals(object obj) => obj is WarehubEntryKey other && Equals(other);

        public override int GetHashCode() => Gen.HashCombineInt(Gen.HashCombineInt(def?.shortHash ?? 0, stuff?.shortHash ?? 0), quality);
    }

    public class WarehubEntry
    {
        public WarehubEntryKey key;
        public readonly List<Thing> things = new List<Thing>();
        public int count;
        public float totalValue;
        public string label;

        public Thing First => things[0];

        public IEnumerable<Building_WarehubStorage> Storages
            => things.Where(t => !t.Destroyed && t.Spawned).Select(t => WarehubUtility.WarehubAt(t.Position, t.Map)).Where(s => s != null).Distinct();
    }

    public class WarehubTab
    {
        public string key;
        public string label;
        public Func<Thing, bool> filter;
        public Texture2D icon;
        public int order;
    }

    /// <summary>內容視窗的分頁：內建的「全部」加上 API 登記的分頁。</summary>
    public static class WarehubContentsTabs
    {
        public const string AllKey = "All";

        private static readonly List<WarehubTab> custom = new List<WarehubTab>();

        public static IEnumerable<WarehubTab> All
        {
            get
            {
                yield return new WarehubTab { key = AllKey, label = "RimWarehub_TabAll".Translate(), filter = _ => true, order = int.MinValue };
                foreach (WarehubTab tab in custom)
                    yield return tab;
            }
        }

        public static IReadOnlyList<WarehubTab> Custom => custom;

        public static void Register(string key, string label, Func<Thing, bool> filter, Texture2D icon, int order)
        {
            if (key.NullOrEmpty() || key == AllKey || filter == null)
            {
                Log.Error("[RimWarehub] Contents tab needs a unique key and a filter.");
                return;
            }
            custom.RemoveAll(t => t.key == key);
            custom.Add(new WarehubTab { key = key, label = label ?? key, filter = filter, icon = icon, order = order });
            custom.SortBy(t => t.order);
        }

        internal static bool Matches(WarehubTab tab, Thing thing)
        {
            try
            {
                return tab.filter(thing);
            }
            catch (Exception e)
            {
                Log.ErrorOnce("[RimWarehub] Contents tab " + tab.key + " failed: " + e, Gen.HashCombineInt(tab.key.GetHashCode(), 7391026));
                return false;
            }
        }
    }

    // ───────── 來源 ─────────

    public class StorageItemSource : IWarehubItemSource
    {
        private readonly Building_WarehubStorage storage;

        public StorageItemSource(Building_WarehubStorage storage)
        {
            this.storage = storage;
        }

        public string Label => storage.LabelCap;
        public IEnumerable<Thing> Things => storage.StoredThings;
        public (int used, int total) Capacity => (storage.StoredCount, storage.TotalCapacity);
        public bool Valid => storage.Spawned;
    }

    public class NetworkItemSource : IWarehubItemSource
    {
        private readonly int networkId;

        public NetworkItemSource(int networkId)
        {
            this.networkId = networkId;
        }

        public int NetworkId => networkId;

        private WarehubNetworkManager Manager => WarehubNetworkManager.Instance;

        public string Label => Manager.GetNetwork(networkId)?.NetworkName ?? "";
        public IEnumerable<Thing> Things => Manager.ThingsOf(networkId);

        public (int used, int total) Capacity
        {
            get
            {
                int used = 0;
                int total = 0;
                foreach (Building_WarehubStorage storage in Manager.StoragesOf(networkId))
                {
                    used += storage.StoredCount;
                    total += storage.TotalCapacity;
                }
                return (used, total);
            }
        }

        public bool Valid => Manager.GetNetwork(networkId) != null;
    }

    /// <summary>裝卸櫃的內容，同時負責取出：物品放到櫃子旁邊。</summary>
    public class LoadingCabinetItemSource : IWarehubItemSource, IWarehubTakeHandler
    {
        private readonly CompWarehubLoadingCabinet cabinet;

        public LoadingCabinetItemSource(CompWarehubLoadingCabinet cabinet)
        {
            this.cabinet = cabinet;
        }

        public string Label => cabinet.parent.LabelCap;
        public IEnumerable<Thing> Things => cabinet.Transporter.innerContainer;
        public (int used, int total) Capacity => (cabinet.Used, cabinet.Capacity);
        public bool Valid => cabinet.parent.Spawned;
        public string TitleSuffix => null;

        public bool CanTake(out string reason)
        {
            reason = null;
            return Valid;
        }

        public int Take(WarehubEntryKey key, int count, bool forbid)
        {
            if (!Valid)
                return 0;
            int taken = 0;
            Map map = cabinet.parent.Map;
            ThingOwner container = cabinet.Transporter.innerContainer;
            foreach (Thing thing in container.Where(key.Matches).ToList())
            {
                if (taken >= count)
                    break;
                int wanted = Mathf.Min(count - taken, thing.stackCount);
                var placed = new List<Thing>();
                bool dropped = container.TryDrop(thing, cabinet.parent.InteractionCell, map, ThingPlaceMode.Near, wanted, out Thing _,
                    (Thing t, int _) => placed.Add(t),
                    c => WarehubUtility.WarehubAt(c, map) == null);
                foreach (Thing t in placed.Where(t => !t.Destroyed))
                    t.SetForbidden(forbid, false);
                if (!dropped)
                    break;
                taken += wanted;
            }
            return taken;
        }
    }

    // ───────── 模型 ─────────

    public enum WarehubSortMode
    {
        Name,
        Count,
        Value,
        Category
    }

    public class WarehubCategoryRow
    {
        public ThingCategoryDef category;
        public int depth;
        public int count;
        public bool hasChildren;
    }

    /// <summary>內容視窗的資料：分組、搜尋、分類與排序。和畫面分開，方便測試。</summary>
    public class WarehubContentsModel
    {
        private readonly IWarehubItemSource source;
        private List<WarehubEntry> all = new List<WarehubEntry>();

        public string search = "";
        public ThingCategoryDef category;
        public string tab = WarehubContentsTabs.AllKey;
        public WarehubSortMode sort = WarehubSortMode.Category;
        public bool descending;

        public readonly List<WarehubEntry> entries = new List<WarehubEntry>();
        /// <summary>各分類有幾種物品（不是件數）。</summary>
        public readonly Dictionary<ThingCategoryDef, int> categoryCounts = new Dictionary<ThingCategoryDef, int>();
        public readonly Dictionary<string, int> tabCounts = new Dictionary<string, int>();
        public readonly List<WarehubCategoryRow> categoryRows = new List<WarehubCategoryRow>();
        public readonly HashSet<ThingCategoryDef> expanded = new HashSet<ThingCategoryDef>();

        public WarehubContentsModel(IWarehubItemSource source)
        {
            this.source = source;
            Refresh();
        }

        public int TotalKinds => all.Count;
        public int TotalCount => all.Sum(e => e.count);

        public static ThingCategoryDef CategoryDefOf(Thing thing)
        {
            ThingDef def = thing.GetInnerIfMinified().def;
            return def.thingCategories.NullOrEmpty() ? null : def.thingCategories[0];
        }

        /// <summary>重新讀取物品。</summary>
        public void Refresh()
        {
            var groups = new Dictionary<WarehubEntryKey, WarehubEntry>();
            foreach (Thing thing in source.Things)
            {
                WarehubEntryKey key = WarehubEntryKey.Of(thing);
                if (!groups.TryGetValue(key, out WarehubEntry entry))
                    groups.Add(key, entry = new WarehubEntry { key = key });
                entry.things.Add(thing);
                entry.count += thing.stackCount;
                entry.totalValue += thing.MarketValue * thing.stackCount;
            }
            foreach (WarehubEntry entry in groups.Values)
                entry.label = entry.First.LabelCapNoCount;
            all = groups.Values.ToList();

            categoryCounts.Clear();
            tabCounts.Clear();
            foreach (WarehubEntry entry in all)
            {
                for (ThingCategoryDef c = CategoryDefOf(entry.First); c != null; c = c.parent)
                {
                    categoryCounts.TryGetValue(c, out int n);
                    categoryCounts[c] = n + 1;
                }
            }
            foreach (WarehubTab t in WarehubContentsTabs.All)
                tabCounts[t.key] = t.key == WarehubContentsTabs.AllKey ? all.Count : all.Count(e => WarehubContentsTabs.Matches(t, e.First));

            // 選取的分類或分頁沒有物品了就回到「全部」
            if (category != null && !categoryCounts.ContainsKey(category))
                category = null;
            if (!tabCounts.TryGetValue(tab, out int inTab) || inTab == 0)
                tab = WarehubContentsTabs.AllKey;

            RebuildRows();
            ApplyFilter();
        }

        public void SelectCategory(ThingCategoryDef def)
        {
            category = def;
            tab = WarehubContentsTabs.AllKey;
            ApplyFilter();
        }

        public void SelectTab(string key)
        {
            tab = key;
            category = null;
            ApplyFilter();
        }

        public void ToggleExpanded(ThingCategoryDef def)
        {
            if (!expanded.Remove(def))
                expanded.Add(def);
            RebuildRows();
        }

        private void RebuildRows()
        {
            categoryRows.Clear();
            AddRows(ThingCategoryDefOf.Root, 0);
        }

        private void AddRows(ThingCategoryDef parent, int depth)
        {
            foreach (ThingCategoryDef child in parent.childCategories)
            {
                if (!categoryCounts.TryGetValue(child, out int count))
                    continue;
                bool hasChildren = child.childCategories.Any(c => categoryCounts.ContainsKey(c));
                categoryRows.Add(new WarehubCategoryRow { category = child, depth = depth, count = count, hasChildren = hasChildren });
                if (hasChildren && expanded.Contains(child))
                    AddRows(child, depth + 1);
            }
        }

        /// <summary>依搜尋、分類、分頁與排序更新 entries。</summary>
        public void ApplyFilter()
        {
            WarehubTab current = WarehubContentsTabs.All.FirstOrDefault(t => t.key == tab);
            IEnumerable<WarehubEntry> result = all.Where(e =>
                (search.NullOrEmpty() || e.label.IndexOf(search.Trim(), StringComparison.CurrentCultureIgnoreCase) >= 0)
                && (category == null || InCategory(CategoryDefOf(e.First), category))
                && (current == null || current.key == WarehubContentsTabs.AllKey || WarehubContentsTabs.Matches(current, e.First)));

            IOrderedEnumerable<WarehubEntry> ordered;
            switch (sort)
            {
                case WarehubSortMode.Count:
                    ordered = Order(result, e => e.count);
                    break;
                case WarehubSortMode.Value:
                    ordered = Order(result, e => e.totalValue);
                    break;
                case WarehubSortMode.Category:
                    ordered = Order(result, e => CategoryIndex(CategoryDefOf(e.First)));
                    break;
                default:
                    ordered = descending
                        ? result.OrderByDescending(e => e.label, StringComparer.CurrentCulture)
                        : result.OrderBy(e => e.label, StringComparer.CurrentCulture);
                    break;
            }
            List<WarehubEntry> list = ordered.ThenBy(e => e.label, StringComparer.CurrentCulture).ThenByDescending(e => e.key.quality).ToList();
            entries.Clear();
            entries.AddRange(list);
        }

        private IOrderedEnumerable<WarehubEntry> Order<T>(IEnumerable<WarehubEntry> source, Func<WarehubEntry, T> by)
        {
            return descending ? source.OrderByDescending(by) : source.OrderBy(by);
        }

        private static bool InCategory(ThingCategoryDef def, ThingCategoryDef parent)
        {
            for (; def != null; def = def.parent)
            {
                if (def == parent)
                    return true;
            }
            return false;
        }

        private static Dictionary<ThingCategoryDef, int> categoryIndex;

        /// <summary>原版分類樹由上到下的順序。</summary>
        private static int CategoryIndex(ThingCategoryDef def)
        {
            if (def == null)
                return int.MaxValue;
            if (categoryIndex == null)
            {
                categoryIndex = new Dictionary<ThingCategoryDef, int>();
                foreach (ThingCategoryDef c in ThingCategoryDefOf.Root.ThisAndChildCategoryDefs)
                    categoryIndex.TryAdd(c, categoryIndex.Count);
            }
            return categoryIndex.TryGetValue(def, out int index) ? index : int.MaxValue;
        }
    }
}
