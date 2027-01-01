using System.Linq;
using RimWarehub;
using RimWarehub.API;
using RimWorld;
using Verse;

namespace RimWarehubExample
{
    /// <summary>
    /// 分類規則要在 Mod 建構子註冊：櫃子的預設過濾在 Def 載入後就會套用，晚了就來不及。
    /// </summary>
    public class RimWarehubExampleMod : Mod
    {
        public const string MedicineRule = "RimWarehubExample_Medicine";
        public const int ResearchBonus = 4;

        public RimWarehubExampleMod(ModContentPack content) : base(content)
        {
            RimWarehubAPI.RegisterFilterRule(MedicineRule, def => def.IsMedicine);
            RimWarehubAPI.RegisterCapacityModifier(ResearchCapacity);
        }

        /// <summary>完成研究後，每格多 4 個欄位。</summary>
        private static int ResearchCapacity(Building_WarehubStorage storage, int capacityPerCell)
        {
            return RimWarehubExampleDefOf.RimWarehubExample_CabinetExpansion?.IsFinished == true
                ? capacityPerCell + ResearchBonus
                : capacityPerCell;
        }
    }

    /// <summary>用到翻譯或貼圖的登記放在 StaticConstructorOnStartup：這時語言與資源都載入完成了。</summary>
    [StaticConstructorOnStartup]
    public static class RimWarehubExampleStartup
    {
        static RimWarehubExampleStartup()
        {
            RimWarehubAPI.RegisterContentsTab(
                "RimWarehubExample_Shells",
                "RimWarehubExample_TabShells".Translate(),
                thing => thing.def.thingCategories != null && thing.def.IsWithinCategory(ThingCategoryDef.Named("MortarShells")),
                order: 200);
        }
    }

    [DefOf]
    public static class RimWarehubExampleDefOf
    {
        public static ResearchProjectDef RimWarehubExample_CabinetExpansion;

        static RimWarehubExampleDefOf()
        {
            DefOfHelper.EnsureInitializedInCtor(typeof(RimWarehubExampleDefOf));
        }
    }
}
