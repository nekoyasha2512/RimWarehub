using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWarehub.API;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace RimWarehub.DevTest
{
    public partial class RimWarehubDevTest
    {
        private static readonly string[] CabinetKinds =
        {
            "GeneralCabinet", "GeneralCabinetLarge", "ArmoryCabinet", "WardrobeCabinet", "ArmorCabinet", "MiscCabinet", "FridgeCabinet"
        };

        private static void TestStatic()
        {
            Section("載入");
            foreach (Type type in typeof(RimWarehubMod).Assembly.GetTypes())
            {
                if (type.GetCustomAttribute<HarmonyPatch>() == null)
                    continue;
                HarmonyMethod target = HarmonyMethod.Merge(HarmonyMethodExtensions.GetFromType(type));
                if (target.declaringType == null || target.methodName == null)
                    continue;
                bool applied = Harmony.GetAllPatchedMethods().Any(m => m.DeclaringType == target.declaringType
                    && Harmony.GetPatchInfo(m) is Patches p && p.Prefixes.Concat(p.Postfixes).Concat(p.Transpilers).Any(x => x.PatchMethod.DeclaringType == type));
                Check("補丁 " + type.Name, applied);
            }
            foreach (FieldInfo field in typeof(WarehubTextures).GetFields(BindingFlags.Public | BindingFlags.Static))
                Check("貼圖 " + field.Name, field.GetValue(null) is Texture2D t && t != null && t != BaseContent.BadTex);
            foreach (ThingDef def in DefDatabase<ThingDef>.AllDefs.Where(d => d.defName.StartsWith("RimWarehub")).ToList())
            {
                if (def.IsBlueprint || def.IsFrame)
                    continue;
                bool textures = def.graphic is Graphic_Multi && new[] { Rot4.North, Rot4.East, Rot4.South, Rot4.West }.All(r => def.graphic.MatAt(r)?.mainTexture is Texture x && x != BaseContent.BadTex);
                Check("三方向貼圖 " + def.defName, textures);
                Check("有建造圖示 " + def.defName, def.uiIcon != null && def.uiIcon != BaseContent.BadTex);
            }
            // 有靜態貼圖欄位的類別一定要標記 StaticConstructorOnStartup，否則會在背景執行緒載入
            foreach (Type type in typeof(RimWarehubMod).Assembly.GetTypes())
            {
                bool assets = type.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                    .Any(f => typeof(Texture).IsAssignableFrom(f.FieldType) || typeof(Material).IsAssignableFrom(f.FieldType));
                if (assets)
                    Check("主執行緒載入 " + type.Name, type.GetCustomAttribute<StaticConstructorOnStartup>() != null);
            }
            foreach (string kind in new[] { "GeneralCabinet", "GeneralCabinetLarge", "ArmoryCabinet", "WardrobeCabinet", "ArmorCabinet", "MiscCabinet", "LoadingCabinet", "FridgeCabinet", "Controller", "Terminal" })
            {
                string expected = kind == "FridgeCabinet" ? "AirConditioning" : kind == "Controller" || kind == "Terminal" ? "Smithing" : "ComplexFurniture";
                Eq("研究 " + kind, Def("RimWarehub_" + kind).researchPrerequisites.Select(r => r.defName).ToCommaList(), expected);
            }
            foreach (ThingDef def in DefDatabase<ThingDef>.AllDefs.Where(d => d.defName.StartsWith("RimWarehub_") && d.designationCategory?.defName == "RimWarehub" && d.MadeFromStuff).ToList())
                Check("不被建材染色 " + def.defName, DefDatabase<ThingDef>.AllDefs.Where(d => d.IsStuff).All(d => def.GetColorForStuff(d) == Color.white));
            Check("建造分類有 10 種建築", DefDatabase<ThingDef>.AllDefs.Count(d => d.defName.StartsWith("RimWarehub_") && d.designationCategory?.defName == "RimWarehub") == 10);
        }

        private static ThingFilter Fixed(string kind) => Def("RimWarehub_" + kind).building.fixedStorageSettings.filter;

        private static ThingFilter Default(string kind) => Def("RimWarehub_" + kind).building.defaultStorageSettings.filter;

        private static void TestFilters()
        {
            Section("分類");
            void Goes(string def, string kind, bool byDefault = true)
            {
                ThingDef d = Def(def);
                string all = string.Join(",", CabinetKinds.Where(k => Fixed(k).Allows(d)));
                Check(def + " 進 " + kind, Fixed(kind).Allows(d) && Default(kind).Allows(d) == byDefault, all + " default=" + Default(kind).Allows(d));
            }
            void Not(string def, string kind) => Check(def + " 不進 " + kind, !Fixed(kind).Allows(Def(def)));

            foreach (string def in new[] { "Steel", "WoodLog", "Beer", "ElephantTusk", "MedicineIndustrial", "ComponentIndustrial", "Silver", "Cloth", "Shell_HighExplosive", "BionicArm" })
                Goes(def, "GeneralCabinet");
            Goes("Gun_AssaultRifle", "ArmoryCabinet");
            Goes("MeleeWeapon_LongSword", "ArmoryCabinet");
            Goes("Apparel_Parka", "WardrobeCabinet");
            Goes("Apparel_PowerArmor", "ArmorCabinet");
            Goes("Apparel_PowerArmorHelmet", "ArmorCabinet");
            Goes("MealSimple", "FridgeCabinet");
            Goes("MealSurvivalPack", "FridgeCabinet");
            Goes("RawPotatoes", "FridgeCabinet");
            Goes("Meat_Human", "FridgeCabinet");
            Goes("Bed", "MiscCabinet");
            Goes("ChunkGranite", "MiscCabinet", false);
            Not("Gun_AssaultRifle", "GeneralCabinet");
            Not("Apparel_Parka", "GeneralCabinet");
            Not("Apparel_Parka", "ArmorCabinet");
            Not("MealSimple", "GeneralCabinet");
            Not("Steel", "FridgeCabinet");
            Not("Steel", "ArmoryCabinet");
            Not("Bed", "GeneralCabinet");
            foreach (ThingDef def in DefDatabase<ThingDef>.AllDefs.Where(d => d.IsCorpse && d.defName == "Corpse_Muffalo"))
            {
                Check("屍體能放冰箱", Fixed("FridgeCabinet").Allows(def));
                Check("屍體預設不勾", !Default("FridgeCabinet").Allows(def));
            }
            Eq("一般櫃優先度", Def("RimWarehub_GeneralCabinet").building.defaultStorageSettings.Priority, StoragePriority.Preferred);
            Eq("裝甲櫃優先度", Def("RimWarehub_ArmorCabinet").building.defaultStorageSettings.Priority, StoragePriority.Important);
            Eq("雜物櫃優先度", Def("RimWarehub_MiscCabinet").building.defaultStorageSettings.Priority, StoragePriority.Normal);
            List<ThingDef> homeless = WarehubFilterRules.StorableDefs().Where(d => (d.category == ThingCategory.Item || d.category == ThingCategory.Building) && !CabinetKinds.Any(k => Fixed(k).Allows(d))).ToList();
            Check("每種可儲存的物品都有櫃子可以放", homeless.Count == 0, homeless.Take(15).Select(d => d.defName).ToCommaList());
        }

        private static void TestCapacityAndHiding()
        {
            Section("容量與隱藏");
            ClearArena();
            Building_WarehubStorage cabinet = Cabinet("GeneralCabinet", At(5, 5));
            Eq("每格 8 疊", cabinet.TotalCapacity, 8);
            for (int i = 0; i < 8; i++)
            {
                Thing steel = Make(ThingDefOf.Steel, ThingDefOf.Steel.stackLimit);
                Check("第 " + (i + 1) + " 疊可以放", StoreUtility.IsGoodStoreCell(cabinet.Position, Map, steel, null, Faction.OfPlayer)
                    && GenPlace.TryPlaceThing(steel, cabinet.Position, Map, ThingPlaceMode.Direct));
            }
            Eq("已用 8", cabinet.StoredCount, 8);
            Check("第 9 疊放不下", !StoreUtility.IsGoodStoreCell(cabinet.Position, Map, Make(ThingDefOf.Steel, 75), null, Faction.OfPlayer));
            Thing held = cabinet.StoredThings.First();
            Check("物品隱藏", WarehubUtility.IsHiddenInWarehub(held));
            Check("點地圖選不到", !ThingSelectionUtility.SelectableByMapClick(held));
            int hp = held.HitPoints;
            held.TakeDamage(new DamageInfo(DamageDefOf.Bomb, 50));
            Check("櫃內物品不受損", !held.Destroyed && held.HitPoints == hp);
            string text = cabinet.GetInspectString();
            Check("資訊欄用量", text.Contains("RimWarehub_CapacityUsed".Translate(8, 8)), text);
            Check("資訊欄沒有空行", !text.Contains("\n\n") && !text.EndsWith("\n"), text);
            Check("資訊欄沒有物品清單", !text.Contains(held.LabelCap), text);
            string select = "CommandSelectStoredThing".Translate(held);
            Check("沒有原版選取按鈕", cabinet.GetGizmos().OfType<Command>().All(c => c.defaultLabel != select));
            Check("有查看內容與連結按鈕", cabinet.GetGizmos().OfType<Command>().Count(c => c.defaultLabel == "RimWarehub_OpenContents".Translate() || c.defaultLabel == "RimWarehub_LinkNetwork".Translate()) == 2);
            Map.resourceCounter.UpdateResourceCounts();
            Check("計入資源", Map.resourceCounter.GetCount(ThingDefOf.Steel) >= 600, Map.resourceCounter.GetCount(ThingDefOf.Steel));

            cabinet.Destroy(DestroyMode.Deconstruct);
            Check("拆除後物品重新顯示", !held.Destroyed && held.Spawned && !WarehubUtility.IsHiddenInWarehub(held) && ThingSelectionUtility.SelectableByMapClick(held));

            Thing loose = Put(ThingDefOf.WoodLog, 10, At(12, 5));
            hp = loose.HitPoints;
            loose.TakeDamage(new DamageInfo(DamageDefOf.Bomb, 5));
            Check("櫃外物品照常受損", loose.Destroyed || loose.HitPoints < hp);

            Building_WarehubStorage large = Cabinet("GeneralCabinetLarge", At(8, 12), Rot4.East);
            Eq("大型櫃 16 疊", large.TotalCapacity, 16);
            Eq("朝東佔上下兩格", large.OccupiedRect().Height, 2);
            Eq("單件櫃 20", Cabinet("ArmoryCabinet", At(14, 12)).TotalCapacity, 20);
        }

        private static void TestFridge()
        {
            Section("冰箱");
            ClearArena();
            Building_WarehubStorage fridge = Cabinet("FridgeCabinet", At(5, 5));
            var power = fridge.GetComp<CompPowerTrader>();
            var temp = fridge.GetComp<CompWarehubFridgeTemp>();
            Eq("耗電 120", power.Props.PowerConsumption, 120f);
            Thing meal = Put(Def("MealSimple"), 5, fridge.Position);
            power.PowerOn = false;
            Check("沒電時是室溫", Mathf.Abs(meal.AmbientTemperature - fridge.Position.GetTemperature(Map)) < 0.01f, meal.AmbientTemperature);
            Check("資訊欄沒有電力", fridge.GetInspectString().Contains("RimWarehub_FridgeNoPower".Translate()), fridge.GetInspectString());
            power.PowerOn = true;
            // 冰箱只會降溫不會加熱：室外比目標還冷時就是室溫
            float room = fridge.Position.GetTemperature(Map);
            Eq("有電時 -2", meal.AmbientTemperature, Mathf.Min(-2f, room));
            Check("資訊欄冷藏中", fridge.GetInspectString().Contains("RimWarehub_FridgeCooling".Translate((-2f).ToStringTemperature("F0"))), fridge.GetInspectString());
            Check("櫃子本身是室溫", Mathf.Abs(fridge.AmbientTemperature - fridge.Position.GetTemperature(Map)) < 0.01f);
            temp.TargetTemperature = -15f;
            Eq("可以調整溫度", meal.AmbientTemperature, Mathf.Min(-15f, room));
            temp.ResetTemperature();
            Eq("重置回 -2", temp.TargetTemperature, -2f);

            fridge.GetStoreSettings().filter.SetAllow(ThingCategoryDefOf.Corpses, true);
            Eq("屍體上限 500", fridge.MaxCorpseMass, 500f);
            int stored = 0;
            for (int i = 0; i < 6; i++)
            {
                Pawn animal = PawnGenerator.GeneratePawn(PawnKindDef.Named("Muffalo"));
                animal.Kill(null);
                Corpse corpse = animal.Corpse ?? animal.MakeCorpse(null, null);
                if (corpse.Spawned)
                    corpse.DeSpawn();
                if (!StoreUtility.IsGoodStoreCell(fridge.Position, Map, corpse, null, Faction.OfPlayer))
                    break;
                GenPlace.TryPlaceThing(corpse, fridge.Position, Map, ThingPlaceMode.Direct);
                stored++;
            }
            Check("屍體重量有上限", stored > 0 && stored < 6 && fridge.StoredCorpseMass <= 500f, stored + " / " + fridge.StoredCorpseMass);
            Check("仍可放食物", StoreUtility.IsGoodStoreCell(fridge.Position, Map, Make(Def("RawPotatoes"), 10), null, Faction.OfPlayer));
        }

        private static void TestNetwork()
        {
            Section("網路");
            ClearArena();
            var a = Build<Building_WarehubController>("RimWarehub_Controller", At(5, 5));
            var b = Build<Building_WarehubController>("RimWarehub_Controller", At(9, 5));
            Building_WarehubStorage one = Cabinet("GeneralCabinet", At(5, 9));
            Building_WarehubStorage two = Cabinet("GeneralCabinet", At(7, 9));
            WarehubNetworkManager manager = WarehubNetworkManager.Instance;
            Check("編號不同", a.NetworkId > 0 && a.NetworkId != b.NetworkId);
            Check("一開始未連結", one.GetInspectString().Contains("RimWarehub_NotLinked".Translate()));
            two.NetworkId = b.NetworkId;
            Eq("連結全部只連未連結的", a.LinkAllUnlinkedOnMap(), 1);
            Check("不搶其他網路的成員", one.NetworkId == a.NetworkId && two.NetworkId == b.NetworkId);
            a.RenamableLabel = "測試倉庫";
            Check("成員顯示新名稱", one.GetInspectString().Contains("測試倉庫"));
            Check("控制器資訊欄", a.GetInspectString().Contains("RimWarehub_NetworkUsage".Translate(0, 8)), a.GetInspectString());
            Eq("連結選單", WarehubNetworkUtility.LinkOptions(new List<IWarehubNetworkMember> { one }).Count, 3);

            // 整理
            two.NetworkId = a.NetworkId;
            for (int i = 0; i < 3; i++)
            {
                Put(ThingDefOf.Steel, 20, one.Position);
                GenSpawn.Spawn(Make(ThingDefOf.WoodLog, 75), two.Position, Map);
            }
            foreach (Thing t in one.StoredThings.Where(t => t.def == ThingDefOf.Steel).ToList())
                t.Destroy();
            Thing s1 = GenSpawn.Spawn(Make(ThingDefOf.Steel, 40), one.Position, Map, WipeMode.Vanish);
            Thing s2 = GenSpawn.Spawn(Make(ThingDefOf.Steel, 50), two.Position, Map, WipeMode.Vanish);
            int total = manager.ThingsOf(a.NetworkId).Where(t => t.def == ThingDefOf.Steel).Sum(t => t.stackCount);
            (int merges, int freed) = a.OrganizeNetwork();
            Check("合併一次、沒有空出", merges == 1 && freed == 0, merges + "/" + freed);
            Eq("整理後總數不變", manager.ThingsOf(a.NetworkId).Where(t => t.def == ThingDefOf.Steel).Sum(t => t.stackCount), total);
            Check("一疊補滿", s1.stackCount == 75 || s2.stackCount == 75);
            a.OrganizeNetwork();
            Eq("再整理一次沒有變化", a.OrganizeNetwork().merges, 0);

            int id = a.NetworkId;
            a.Destroy(DestroyMode.Deconstruct);
            Check("拆掉控制器後未連結", one.GetInspectString().Contains("RimWarehub_NotLinked".Translate()) && one.StoredCount > 0);
            Eq("沒有控制器的網路沒有物品", manager.ThingsOf(id).Count(), 0);
        }

        /// <summary>測試用：可以切換離線的控制器。</summary>
        public class TestController : Building_WarehubController
        {
            public bool online = true;
            public override bool IsOnline => online;
        }

        private static ThingDef CloneDef(string defName, Type thingClass)
        {
            var clone = (ThingDef)typeof(object).GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(Def(defName), null);
            clone.thingClass = thingClass;
            clone.defName = defName + "_DevTest";
            return clone;
        }

        private static void TestOffline()
        {
            Section("離線網路");
            ClearArena();
            var c = (TestController)Build(CloneDef("RimWarehub_Controller", typeof(TestController)), At(5, 5));
            Building_WarehubStorage cabinet = Cabinet("GeneralCabinet", At(5, 9));
            Build(ThingDefOf.Wall, At(9, 10));
            var terminal = Build<Building_WarehubTerminal>("RimWarehub_Terminal", At(9, 9), Rot4.North);
            c.LinkAllUnlinkedOnMap();
            Put(ThingDefOf.Steel, 10, cabinet.Position);
            Check("上線時可用", terminal.HaulDestinationEnabled && terminal.UnusableReason() == null && RimWarehubAPI.IsNetworkOnline(c.NetworkId));
            c.online = false;
            Check("離線時終端停用", !terminal.HaulDestinationEnabled && terminal.UnusableReason() != null && !terminal.CanExtract);
            Eq("離線時沒有網路物品", RimWarehubAPI.NetworkThings(c.NetworkId).Count(), 0);
            Check("顯示離線", cabinet.GetInspectString().Contains("RimWarehub_NetworkOffline".Translate(c.NetworkName)));
            Eq("離線時不搶成員", Build<Building_WarehubController>("RimWarehub_Controller", At(12, 5)).LinkAllUnlinkedOnMap(), 0);
            Eq("離線時取不出", terminal.Extract(new WarehubEntryKey(ThingDefOf.Steel), 5, false), 0);
            c.online = true;
            Eq("恢復上線", RimWarehubAPI.NetworkThings(c.NetworkId).Count(), 1);
            c.Destroy();
        }

        private static void TestDepositExtract()
        {
            Section("存入與取出");
            ClearArena();
            var c = Build<Building_WarehubController>("RimWarehub_Controller", At(5, 5));
            Building_WarehubStorage near = Cabinet("GeneralCabinet", At(5, 9));
            Building_WarehubStorage far = Cabinet("GeneralCabinet", At(20, 9));
            c.LinkAllUnlinkedOnMap();
            int id = c.NetworkId;
            Thing ground = Put(ThingDefOf.Steel, 50, At(7, 9));
            ground.SetForbidden(true, false);
            Eq("存入地上的物品", WarehubDeposit.Deposit(id, ground, Map, ground.Position), 50);
            Eq("放到近的櫃子", Held(near, ThingDefOf.Steel), 50);
            Check("存入後解除禁止", near.StoredThings.All(t => !t.IsForbidden(Faction.OfPlayer)));
            Eq("先補未滿的堆疊", WarehubDeposit.Deposit(id, Put(ThingDefOf.Steel, 40, At(19, 9)), Map, At(19, 9)), 40);
            Check("補滿後剩下的放近的", near.StoredThings.Any(t => t.stackCount == 75) && Held(far, ThingDefOf.Steel) == 15, Held(far, ThingDefOf.Steel));

            Pawn pawn = Colonist();
            var bag = new ThingOwner<Thing>(null, false);
            Thing inBag = Make(ThingDefOf.WoodLog, 60);
            bag.TryAdd(inBag, false);
            Eq("從容器存入", WarehubDeposit.Deposit(id, inBag, null, IntVec3.Invalid), 60);
            Eq("容器清空", bag.TotalStackCount, 0);
            Eq("不收的物品留在原處", WarehubDeposit.Deposit(id, Put(Def("Gun_AssaultRifle"), 1, At(9, 12)), Map, At(9, 12)), 0);

            Eq("取出到容器", WarehubNetworkUtility.ExtractTo(id, new WarehubEntryKey(ThingDefOf.WoodLog), 25, bag, Map), 25);
            Eq("容器內 25", bag.TotalStackCountOfDef(ThingDefOf.WoodLog), 25);
            Eq("網路剩 35", RimWarehubAPI.NetworkThings(id).Where(t => t.def == ThingDefOf.WoodLog).Sum(t => t.stackCount), 35);
            var small = new ThingOwner<Thing>(null, true);
            Eq("容器滿了就停止", WarehubNetworkUtility.ExtractTo(id, new WarehubEntryKey(ThingDefOf.Steel), 90, small, Map), 75);
            Eq("沒放進去的留在網路", RimWarehubAPI.NetworkThings(id).Where(t => t.def == ThingDefOf.Steel).Sum(t => t.stackCount), 15);

            var placed = new List<Thing>();
            Eq("取出到地上", WarehubNetworkUtility.Extract(id, new WarehubEntryKey(ThingDefOf.WoodLog), 30, Map, At(14, 14), true, placed), 30);
            Check("取出的設為禁止", placed.Count > 0 && placed.All(t => t.IsForbidden(Faction.OfPlayer)));
            Check("不會放到櫃子上", placed.All(t => WarehubUtility.WarehubAt(t.Position, Map) == null));
            Eq("要求超過存量", WarehubNetworkUtility.Extract(id, new WarehubEntryKey(ThingDefOf.WoodLog), 999, Map, At(14, 20), false), 5);

            // 放滿之後：放不下的留在原處
            foreach (Building_WarehubStorage s in new[] { near, far })
            {
                while (s.StoredCount < 8)
                    GenPlace.TryPlaceThing(Make(ThingDefOf.Plasteel, 75), s.Position, Map, ThingPlaceMode.Direct);
            }
            Thing extra = Put(ThingDefOf.Plasteel, 75, At(24, 14));
            Check("放滿時不能存", !WarehubDeposit.CanDeposit(id, extra, Map, extra.Position));
            Check("放滿時存入 0 且留在原處", WarehubDeposit.Deposit(id, extra, Map, extra.Position) == 0 && extra.Spawned && extra.Position == At(24, 14));
        }
    }
}
