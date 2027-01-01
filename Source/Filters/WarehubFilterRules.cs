using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace RimWarehub
{
    /// <summary>裝甲櫃的白名單與黑名單（defName 字串，沒有安裝的模組不會報錯）。</summary>
    public class WarehubArmorListDef : Def
    {
        public List<string> whitelist = new List<string>();
        public List<string> blacklist = new List<string>();
    }

    [StaticConstructorOnStartup]
    internal static class WarehubFilterRulesInit
    {
        static WarehubFilterRulesInit()
        {
            WarehubFilterRules.ApplyAll();
        }
    }

    /// <summary>分類規則，以及依規則產生各種櫃子的儲存設定。</summary>
    public static class WarehubFilterRules
    {
        private class Rule
        {
            public Func<ThingDef, bool> match;
            public Func<ThingDef, bool> defaultExclusion;
        }

        private const float ArmorSharpThreshold = 0.5f;

        private static readonly Dictionary<string, Rule> rules = new Dictionary<string, Rule>();
        private static readonly Dictionary<ThingDef, int> baseStackLimits = new Dictionary<ThingDef, int>();
        private static HashSet<string> armorWhitelist = new HashSet<string>();
        private static HashSet<string> armorBlacklist = new HashSet<string>();
        private static int appliedDefCount = -1;

        static WarehubFilterRules()
        {
            Register("General", IsGeneral, null);
            Register("Armory", IsArmory, null);
            Register("Wardrobe", IsWardrobe, null);
            Register("Armor", IsArmor, null);
            Register("Misc", IsMisc, null);
            Register("Fridge", IsFridge, null);
        }

        public static void Register(string name, Func<ThingDef, bool> rule, Func<ThingDef, bool> defaultExclusion)
        {
            if (name.NullOrEmpty() || rule == null)
            {
                Log.Error("[RimWarehub] Filter rule needs a name and a rule.");
                return;
            }
            rules[name] = new Rule { match = rule, defaultExclusion = defaultExclusion };
        }

        public static bool HasRule(string name) => name != null && rules.ContainsKey(name);

        // ───────── 規則 ─────────

        /// <summary>
        /// 分類用的堆疊上限，是第一次分類時記下的值。堆疊模組會在遊戲中依玩家設定修改 stackLimit，分類不跟著變。
        /// </summary>
        public static int BaseStackLimit(ThingDef def)
        {
            return baseStackLimits.TryGetValue(def, out int limit) ? limit : def.stackLimit;
        }

        private static bool Within(ThingDef def, ThingCategoryDef category)
        {
            return category != null && !def.thingCategories.NullOrEmpty() && def.IsWithinCategory(category);
        }

        public static bool IsFridge(ThingDef def)
        {
            if (def.category != ThingCategory.Item)
                return false;
            if (def.IsCorpse)
                return def.ingestible?.sourceDef?.race?.IsFlesh ?? def.HasComp(typeof(CompRottable));
            return def.HasComp(typeof(CompRottable)) || Within(def, ThingCategoryDefOf.Foods);
        }

        /// <summary>原版的 IsWeapon 包含啤酒、木材、象牙（有近戰用法），所以還要看分類或原本的堆疊上限。</summary>
        public static bool IsArmory(ThingDef def)
        {
            return def.category == ThingCategory.Item && def.IsWeapon && !def.IsApparel
                && (Within(def, ThingCategoryDefOf.Weapons) || BaseStackLimit(def) == 1);
        }

        public static bool IsWardrobe(ThingDef def) => def.IsApparel;

        public static bool IsArmor(ThingDef def)
        {
            if (!def.IsApparel || armorBlacklist.Contains(def.defName))
                return false;
            if (armorWhitelist.Contains(def.defName))
                return true;
            if (def.techLevel < TechLevel.Spacer || def.apparel?.layers == null)
                return false;
            if (!def.apparel.layers.Any(l => l == ApparelLayerDefOf.Shell || l == ApparelLayerDefOf.Overhead || l == ApparelLayerDefOf.Middle))
                return false;
            ThingDef stuff = def.MadeFromStuff ? GenStuff.DefaultStuffFor(def) : null;
            return def.GetStatValueAbstract(StatDefOf.ArmorRating_Sharp, stuff) >= ArmorSharpThreshold;
        }

        public static bool IsMisc(ThingDef def)
        {
            if (def.category == ThingCategory.Building)
                return def.Minifiable;
            return Within(def, DefDatabase<ThingCategoryDef>.GetNamedSilentFail("Books")) || Within(def, ThingCategoryDefOf.Chunks);
        }

        public static bool IsGeneral(ThingDef def)
        {
            return def.category == ThingCategory.Item && !IsFridge(def) && !IsArmory(def) && !IsWardrobe(def) && !IsMisc(def);
        }

        // ───────── 產生設定 ─────────

        /// <summary>
        /// 可以放進櫃子的 Def。原版的過濾對打包物品檢查的是裡面的建築，所以可打包的建築也要列入。
        /// </summary>
        public static IEnumerable<ThingDef> StorableDefs()
        {
            return DefDatabase<ThingDef>.AllDefsListForReading.Where(d => d.EverStorable(true));
        }

        public static void ApplyAll()
        {
            List<ThingDef> storable = StorableDefs().ToList();
            foreach (ThingDef def in storable)
            {
                if (!baseStackLimits.ContainsKey(def))
                    baseStackLimits.Add(def, def.stackLimit);
            }
            armorWhitelist = new HashSet<string>(DefDatabase<WarehubArmorListDef>.AllDefs.SelectMany(d => d.whitelist ?? new List<string>()));
            armorBlacklist = new HashSet<string>(DefDatabase<WarehubArmorListDef>.AllDefs.SelectMany(d => d.blacklist ?? new List<string>()));

            var vanilla = new ThingFilter();
            vanilla.SetFromPreset(StorageSettingsPreset.DefaultStockpile);

            foreach (ThingDef cabinet in DefDatabase<ThingDef>.AllDefsListForReading)
            {
                string ruleName = cabinet.GetModExtension<WarehubStorageExtension>()?.filterRule;
                if (ruleName.NullOrEmpty() || cabinet.building == null)
                    continue;
                if (!rules.TryGetValue(ruleName, out Rule rule))
                {
                    Log.Error("[RimWarehub] " + cabinet.defName + " uses unknown filter rule " + ruleName + ".");
                    continue;
                }
                Apply(cabinet, rule, storable, vanilla);
            }
            appliedDefCount = DefDatabase<ThingDef>.DefCount;
        }

        private static void Apply(ThingDef cabinet, Rule rule, List<ThingDef> storable, ThingFilter vanilla)
        {
            var allowed = new HashSet<ThingDef>();
            foreach (ThingDef def in storable)
            {
                try
                {
                    if (rule.match(def))
                        allowed.Add(def);
                }
                catch (Exception e)
                {
                    Log.ErrorOnce("[RimWarehub] Filter rule of " + cabinet.defName + " failed on " + def.defName + ": " + e, Gen.HashCombineInt(cabinet.shortHash, 7391024));
                }
            }

            // 能放什麼：特殊過濾（腐壞、死人衣物等）全部允許，只限制 Def
            var fixedFilter = new ThingFilter();
            foreach (ThingDef def in allowed)
                fixedFilter.SetAllow(def, true);
            fixedFilter.RecalculateDisplayRootCategory();
            cabinet.building.fixedStorageSettings ??= new StorageSettings();
            cabinet.building.fixedStorageSettings.filter = fixedFilter;

            // 預設勾選：和原版儲存區的預設相同，再限制在能放的範圍內
            var defaultFilter = new ThingFilter();
            defaultFilter.CopyAllowancesFrom(vanilla);
            foreach (ThingDef def in vanilla.AllowedThingDefs.ToList())
            {
                if (!allowed.Contains(def) || rule.defaultExclusion != null && rule.defaultExclusion(def))
                    defaultFilter.SetAllow(def, false);
            }
            cabinet.building.defaultStorageSettings ??= new StorageSettings();
            cabinet.building.defaultStorageSettings.filter = defaultFilter;
        }

        /// <summary>有新的 Def（例如 Character Editor 後來加的）就重建。新遊戲與讀檔時呼叫。</summary>
        public static void EnsureCurrent()
        {
            if (appliedDefCount != DefDatabase<ThingDef>.DefCount)
                ApplyAll();
        }
    }
}
