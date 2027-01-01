using System;
using System.Collections.Generic;
using System.Linq;
using RimWarehub.API;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.AI;

namespace RimWarehub.DevTest
{
    public partial class RimWarehubDevTest
    {
        private static bool FindStorage(Thing t, Pawn pawn, out IntVec3 cell, out IHaulDestination dest)
        {
            return StoreUtility.TryFindBestBetterStorageFor(t, pawn, Map, StoragePriority.Unstored, Faction.OfPlayer, out cell, out dest);
        }

        /// <summary>不靠空位紀錄，逐座檢查所有櫃子的答案。</summary>
        private static bool CanDepositExact(int id, Thing thing) => WarehubNetworkManager.Instance.StoragesOf(id).Any(s => WarehubDeposit.HasRoomFor(s, thing));

        /// <summary>隨機放入、取走、改設定、改連結，每一步都比對空位紀錄和逐座檢查的答案。</summary>
        private static void TestSpaceIndex()
        {
            Section("空位紀錄");
            ClearArena();
            var control = Build<Building_WarehubController>("RimWarehub_Controller", At(3, 3));
            var cabinets = new List<Building_WarehubStorage>();
            for (int i = 0; i < 6; i++)
                cabinets.Add(Cabinet(i == 5 ? "GeneralCabinetLarge" : "GeneralCabinet", At(4 + i * 3, 8)));
            control.LinkAllUnlinkedOnMap();
            int id = control.NetworkId;
            WarehubSpaceIndex space = WarehubNetworkManager.Instance.SpaceOf(id);
            ThingDef[] defs = { ThingDefOf.Steel, ThingDefOf.WoodLog, ThingDefOf.Plasteel, ThingDefOf.Cloth };
            List<Thing> probes = defs.Select(d => Make(d, 5)).ToList();
            var random = new System.Random(20270101);
            int wrong = 0, yes = 0, no = 0;
            string first = null;
            for (int step = 0; step < 1500; step++)
            {
                Building_WarehubStorage cabinet = cabinets[random.Next(cabinets.Count)];
                Thing held = cabinet.StoredThings.OrderBy(t => random.Next()).FirstOrDefault();
                int action = random.Next(100);
                string what;
                if (action < 72)
                {
                    what = "放入";
                    ThingDef def = defs[random.Next(defs.Length)];
                    WarehubDeposit.Deposit(id, Make(def, random.Next(4) == 0 ? random.Next(1, 76) : 75), Map, control.Position);
                }
                else if (action < 86)
                {
                    what = "整疊移除";
                    held?.Destroy();
                }
                else if (action < 90)
                {
                    what = "拿走一部分";
                    if (held != null && held.stackCount > 1)
                        held.SplitOff(1).Destroy();
                    // 原版不會通知這件事，等到定期重新整理才看得到；期間只能少報，不能多報
                    foreach (Thing probe in probes)
                    {
                        if (WarehubDeposit.CanDeposit(id, probe) && !CanDepositExact(id, probe))
                        {
                            wrong++;
                            first ??= step + " " + what + " 多報 " + probe.def;
                        }
                    }
                    Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + WarehubSpaceIndex.RefreshTicks);
                }
                else if (action < 95)
                {
                    what = "改連結";
                    cabinet.NetworkId = cabinet.NetworkId == id ? 0 : id;
                }
                else
                {
                    what = "改設定";
                    ThingDef def = defs[random.Next(defs.Length)];
                    ThingFilter filter = cabinet.GetStoreSettings().filter;
                    filter.SetAllow(def, !filter.Allows(def));
                    // 同一個 tick 內沿用先前的答案
                    Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + 1);
                }
                foreach (Thing probe in probes)
                {
                    bool exact = CanDepositExact(id, probe);
                    if (exact)
                        yes++;
                    else
                        no++;
                    // 問兩次：第二次用的是記下來的答案
                    if (WarehubDeposit.CanDeposit(id, probe) != exact || WarehubDeposit.CanDeposit(id, probe) != exact)
                    {
                        wrong++;
                        first ??= step + " " + what + " " + probe.def + " 應該是 " + exact;
                    }
                }
            }
            report.AppendLine("  比對 " + (yes + no) + " 次：可以放 " + yes + "，不能放 " + no);
            Check("和逐座檢查的答案一樣", wrong == 0, wrong + " 次不同，第一次：" + first);
            Check("兩種答案都有測到", yes > 300 && no > 300, yes + " / " + no);

            // 全滿時不再逐座檢查
            foreach (Building_WarehubStorage cabinet in cabinets)
            {
                cabinet.NetworkId = id;
                foreach (Thing thing in cabinet.StoredThings.ToList())
                    thing.Destroy();
                foreach (ThingDef def in defs)
                    cabinet.GetStoreSettings().filter.SetAllow(def, true);
                for (int i = 0; i < cabinet.TotalCapacity; i++)
                    GenSpawn.Spawn(Make(ThingDefOf.Plasteel, 75), cabinet.AllSlotCellsList()[i % cabinet.CellCount], Map);
            }
            Check("全滿時不能放", !WarehubDeposit.CanDeposit(id, probes[0]));
            Eq("全滿時沒有要檢查的櫃子", space.OpenCount, 0);
            cabinets[2].StoredThings.First().Destroy();
            Check("空出一格馬上知道", WarehubDeposit.CanDeposit(id, probes[0]));
            Eq("只檢查那一座", space.OpenCount, 1);
            control.Destroy();
            Check("沒有控制器時不能放", !WarehubDeposit.CanDeposit(id, probes[0]));
        }

        private static void TestTerminal()
        {
            Section("牆掛終端");
            ClearArena();
            var c = Build<Building_WarehubController>("RimWarehub_Controller", At(35, 35));
            ThingDef def = Def("RimWarehub_Terminal");
            Check("沒有牆不能放", !GenConstruct.CanPlaceBlueprintAt(def, At(5, 10), Rot4.North, Map).Accepted);
            Build(ThingDefOf.Wall, At(5, 11));
            Check("有牆可以放", GenConstruct.CanPlaceBlueprintAt(def, At(5, 10), Rot4.North, Map).Accepted, GenConstruct.CanPlaceBlueprintAt(def, At(5, 10), Rot4.North, Map).Reason);
            var terminal = Build<Building_WarehubTerminal>("RimWarehub_Terminal", At(5, 10), Rot4.North);
            Check("掛在北牆時用 _south 貼圖", terminal.Graphic.MatAt(Rot4.North).mainTexture.name.EndsWith("Terminal_south"), terminal.Graphic.MatAt(Rot4.North).mainTexture.name);
            Building_WarehubStorage cabinet = Cabinet("GeneralCabinet", At(35, 10));
            Thing steel = Put(ThingDefOf.Steel, 60, At(8, 9));
            Pawn pawn = Colonist();
            Teleport(pawn, At(7, 9));
            Check("未連結時不收", !terminal.HaulDestinationEnabled && !terminal.Accepts(steel) && terminal.UnusableReason() != null);
            Check("未連結時按鈕停用", terminal.GetGizmos().OfType<Command>().First(g => g.defaultLabel == "RimWarehub_OpenTerminal".Translate()).Disabled);
            c.LinkAllUnlinkedOnMap();
            Check("連結後可收", terminal.HaulDestinationEnabled && terminal.Accepts(steel));
            Check("不收放不下的種類", !terminal.Accepts(Put(Def("Gun_AssaultRifle"), 1, At(9, 7))));

            Check("同優先度選較近的終端", FindStorage(steel, pawn, out IntVec3 cell, out IHaulDestination dest) && dest == terminal && !cell.IsValid, dest);
            Thing nearCabinet = Put(ThingDefOf.WoodLog, 20, At(33, 10));
            Check("靠近櫃子時選櫃子", FindStorage(nearCabinet, pawn, out cell, out dest) && dest == cabinet, dest);
            Job held = JobMaker.MakeJob(JobDefOf.Wait, terminal);
            pawn.Reserve(terminal, held);
            Check("自己已預約終端時仍會選終端", FindStorage(steel, pawn, out cell, out dest) && dest == terminal, dest);
            Map.reservationManager.ReleaseAllClaimedBy(pawn);
            terminal.GetStoreSettings().Priority = StoragePriority.Normal;
            Check("優先度較低時選櫃子", FindStorage(steel, pawn, out cell, out dest) && dest == cabinet, dest);
            terminal.GetStoreSettings().Priority = StoragePriority.Critical;
            Check("優先度較高時選終端", FindStorage(nearCabinet, pawn, out cell, out dest) && dest == terminal, dest);
            terminal.GetStoreSettings().Priority = StoragePriority.Preferred;
            terminal.GetStoreSettings().filter.SetAllow(ThingDefOf.Steel, false);
            Check("終端設定不收時選櫃子", FindStorage(steel, pawn, out cell, out dest) && dest == cabinet, dest);
            terminal.GetStoreSettings().filter.SetAllow(ThingDefOf.Steel, true);

            // 分配
            ThingOwner inner = terminal.GetDirectlyHeldThings();
            steel.DeSpawn();
            inner.TryAdd(steel);
            Ticks(2);
            Eq("終端清空", inner.TotalStackCount, 0);
            Eq("分配到櫃子", Held(cabinet, ThingDefOf.Steel), 60);
            Pawn reserver = Colonist();
            Job reserve = JobMaker.MakeJob(JobDefOf.Wait);
            // 有時候剛好已經有別的小人預約了，一樣算數
            bool reserved = Map.reservationManager.Reserve(reserver, reserve, cabinet.Position, errorOnFailed: false);
            Check("櫃子有人預約", Map.reservationManager.IsReservedByAnyoneOf(cabinet.Position, Faction.OfPlayer));
            Thing extra = Put(ThingDefOf.Steel, 5, At(12, 9));
            Eq("有人預約櫃子時終端照樣能存", WarehubDeposit.Deposit(terminal.NetworkId, extra, Map, terminal.Position), 5);
            if (reserved)
                Map.reservationManager.Release(cabinet.Position, reserver, reserve);
            WarehubDeposit.Deposit(terminal.NetworkId, Make(ThingDefOf.Steel, 1), Map, terminal.Position);
            cabinet.StoredThings.First(t => t.def == ThingDefOf.Steel).SplitOff(6).Destroy();
            Eq("測試後恢復原狀", Held(cabinet, ThingDefOf.Steel), 60);
            while (cabinet.StoredCount < 8)
                GenPlace.TryPlaceThing(Make(ThingDefOf.Plasteel, 75), cabinet.Position, Map, ThingPlaceMode.Direct);
            Thing left = Make(ThingDefOf.Steel, 40);
            inner.TryAdd(left);
            Ticks(2);
            Check("只收一部分時剩下放回地上", inner.TotalStackCount == 0 && Held(cabinet, ThingDefOf.Steel) == 75 && CountOnMap(ThingDefOf.Steel) == 100, Held(cabinet, ThingDefOf.Steel) + " / " + CountOnMap(ThingDefOf.Steel));

            Eq("玩家取出", terminal.Extract(new WarehubEntryKey(ThingDefOf.Plasteel), 100, true), 100);
            Check("出現在終端附近", Map.listerThings.ThingsOfDef(ThingDefOf.Plasteel).Any(t => t.Position.DistanceTo(terminal.Position) < 5f && t.IsForbidden(Faction.OfPlayer)));
            string text = terminal.GetInspectString();
            Check("資訊欄沒有空行", !text.Contains("\n\n") && !text.EndsWith("\n"), text);

            // 多人預約
            Pawn second = Colonist(1);
            Teleport(second, At(9, 9));
            Job j1 = JobMaker.MakeJob(JobDefOf.Wait, terminal);
            Job j2 = JobMaker.MakeJob(JobDefOf.Wait, terminal);
            Check("兩位小人同時預約終端", pawn.Reserve(terminal, j1) && second.CanReserve(terminal) && second.Reserve(terminal, j2));
            Map.reservationManager.ReleaseAllClaimedBy(pawn);
            Map.reservationManager.ReleaseAllClaimedBy(second);
            Thing plain = Put(ThingDefOf.Gold, 5, At(12, 9));
            Check("一般物品照原版只能一人", pawn.Reserve(plain, j1) && !second.CanReserve(plain));
            Map.reservationManager.ReleaseAllClaimedBy(pawn);

            // 拆除
            terminal.Destroy(DestroyMode.Deconstruct);
            Eq("拆除後從清單移除", Building_WarehubTerminal.SpawnedOn(Map).Count, 0);
        }

        private static void TestUsers()
        {
            Section("允許使用");
            ClearArena();
            var c = Build<Building_WarehubController>("RimWarehub_Controller", At(35, 35));
            Build(ThingDefOf.Wall, At(5, 11));
            Build(ThingDefOf.Wall, At(8, 11));
            var terminal = Build<Building_WarehubTerminal>("RimWarehub_Terminal", At(5, 10), Rot4.North);
            var other = Build<Building_WarehubTerminal>("RimWarehub_Terminal", At(8, 10), Rot4.North);
            Building_WarehubStorage cabinet = Cabinet("GeneralCabinet", At(35, 10));
            c.LinkAllUnlinkedOnMap();
            Pawn pawn = Colonist();
            Teleport(pawn, At(7, 9));
            Pawn mech = PawnGenerator.GeneratePawn(PawnKindDef.Named("Mech_Lifter"), Faction.OfPlayer);
            GenSpawn.Spawn(mech, At(10, 9), Map);
            Pawn dog = PawnGenerator.GeneratePawn(PawnKindDef.Named("Husky"), Faction.OfPlayer);
            GenSpawn.Spawn(dog, At(11, 9), Map);
            Eq("殖民者", RimWarehubAPI.TerminalUserCategoryOf(pawn), WarehubTerminalUsers.Colonist);
            Eq("機械體", RimWarehubAPI.TerminalUserCategoryOf(mech), WarehubTerminalUsers.Mechanoid);
            Eq("動物", RimWarehubAPI.TerminalUserCategoryOf(dog), WarehubTerminalUsers.Animal);
            Check("預設全部允許", terminal.AllowsUser(pawn) && terminal.AllowsUser(mech) && terminal.AllowsUser(dog));

            terminal.SetAllowed(WarehubTerminalUsers.Mechanoid, false);
            Check("只禁止機械體", !terminal.AllowsUser(mech) && terminal.AllowsUser(pawn) && terminal.PawnUseEnabled);
            Check("機械體不能預約", !mech.CanReserve(terminal) && pawn.CanReserve(terminal));
            Check("別座終端不受影響", mech.CanReserve(other));
            other.Destroy();
            Thing steel = Put(ThingDefOf.Steel, 20, At(8, 9));
            FindStorage(steel, mech, out _, out IHaulDestination dest);
            Check("機械體改去櫃子", dest == cabinet, dest);
            FindStorage(steel, pawn, out _, out dest);
            Check("殖民者仍用終端", dest == terminal, dest);
            Check("資訊欄列出允許的種類", !terminal.GetInspectString().Contains("RimWarehub_UserMechanoid".Translate()) && terminal.GetInspectString().Contains("RimWarehub_UserColonist".Translate()), terminal.GetInspectString());

            var command = new Command_TerminalUsers(terminal);
            List<FloatMenuOption> options = command.Options();
            Eq("選單三項", options.Count, 3);
            Check("標記正確", options.Count(o => o.Label.StartsWith("✔")) == 2 && options.Count(o => o.Label.StartsWith("✘")) == 1);
            options.First(o => o.Label.StartsWith("✘")).action();
            Check("點選後切換", terminal.AllowsUser(mech));
            terminal.PawnUseEnabled = false;
            Check("全部禁止", !terminal.PawnUseEnabled && !terminal.HaulDestinationEnabled && terminal.GetInspectString().Contains("RimWarehub_TerminalUsersNone".Translate()));
            Check("全部禁止仍可由玩家取出", terminal.CanExtract);
            Check("被禁止時不能預約", !pawn.CanReserve(terminal));
            Map.designationManager.AddDesignation(new Designation(terminal, DesignationDefOf.Deconstruct));
            Check("指定拆除後可以預約", pawn.CanReserve(terminal));
            Map.designationManager.RemoveAllDesignationsOn(terminal);
            terminal.PawnUseEnabled = true;

            Check("登記新種類", RimWarehubAPI.RegisterTerminalUserCategory("DevTest", "測試", p => p == dog));
            Check("登記的優先判斷", RimWarehubAPI.TerminalUserCategoryOf(dog) == "DevTest");
            terminal.SetAllowed("DevTest", false);
            Check("可以個別禁止", !terminal.AllowsUser(dog) && command.Options().Count == 4);
            Check("取消登記", RimWarehubAPI.UnregisterTerminalUserCategory("DevTest") && terminal.AllowsUser(dog));
            terminal.SetAllowed("DevTest", true);
            mech.Destroy();
            dog.Destroy();
        }

        private static void TestReplacement()
        {
            Section("覆蓋替換");
            ClearArena();
            var c = Build<Building_WarehubController>("RimWarehub_Controller", At(35, 35));
            c.RenamableLabel = "替換測試";
            int id = c.NetworkId;
            Building_WarehubStorage cabinet = Cabinet("GeneralCabinet", At(5, 5));
            cabinet.NetworkId = id;
            cabinet.GetStoreSettings().Priority = StoragePriority.Low;
            ThingDef def = cabinet.def;
            Check("可以用不同材料覆蓋", GenConstruct.CanPlaceBlueprintAt(def, cabinet.Position, Rot4.South, Map, false, null, null, ThingDefOf.WoodLog).Accepted,
                GenConstruct.CanPlaceBlueprintAt(def, cabinet.Position, Rot4.South, Map, false, null, null, ThingDefOf.WoodLog).Reason);

            cabinet.Destroy(DestroyMode.Deconstruct);
            WarehubReplacement.Tick(Find.TickManager.TicksGame + 1);
            Eq("一般拆除不留紀錄", WarehubReplacement.PendingCount, 0);

            cabinet = Cabinet("GeneralCabinet", At(5, 5));
            cabinet.NetworkId = id;
            cabinet.GetStoreSettings().Priority = StoragePriority.Low;
            GenConstruct.PlaceBlueprintForBuild(def, cabinet.Position, Map, Rot4.South, Faction.OfPlayer, ThingDefOf.WoodLog);
            cabinet.Destroy(DestroyMode.Deconstruct);
            WarehubReplacement.Tick(Find.TickManager.TicksGame + 1);
            Eq("替換時保留紀錄", WarehubReplacement.PendingCount, 1);
            foreach (Blueprint blueprint in Map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint).OfType<Blueprint>().ToList())
                blueprint.Destroy();
            var next = (Building_WarehubStorage)Build(def, At(5, 5), Rot4.South, ThingDefOf.WoodLog);
            Check("新櫃子接手網路與設定", next.NetworkId == id && next.GetStoreSettings().Priority == StoragePriority.Low, next.NetworkId + " " + next.GetStoreSettings().Priority);
            Eq("紀錄用掉", WarehubReplacement.PendingCount, 0);

            ThingDef other = CloneDef("RimWarehub_Controller", typeof(TestController));
            GenConstruct.PlaceBlueprintForBuild(c.def, c.Position, Map, Rot4.East, Faction.OfPlayer, null);
            c.Destroy(DestroyMode.Deconstruct);
            foreach (Blueprint blueprint in Map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint).OfType<Blueprint>().ToList())
                blueprint.Destroy();
            var upgraded = (Building_WarehubController)Build(other, At(35, 35));
            Check("新控制器接手編號與名稱", upgraded.NetworkId == id && upgraded.NetworkName == "替換測試", upgraded.NetworkId + " " + upgraded.NetworkName);
            Check("成員仍在同一網路", next.GetInspectString().Contains("替換測試"));
            var adopt = (Building_WarehubController)ThingMaker.MakeThing(c.def);
            Check("不能接手有控制器的網路", !adopt.AdoptNetwork(id, "x"));
            Check("不能接手沒發過的編號", !adopt.AdoptNetwork(WarehubNetworkManager.Instance.PeekNextNetworkId, "x"));
            upgraded.Destroy();
            Check("可以接手沒有控制器的網路", adopt.AdoptNetwork(id, "接手") && adopt.NetworkId == id);
            WarehubReplacement.Tick(Find.TickManager.TicksGame + 1);
        }

        private static void TestTrade()
        {
            Section("軌道交易");
            ClearArena();
            var beacon = Build<Building_OrbitalTradeBeacon>("OrbitalTradeBeacon", At(10, 10));
            beacon.GetComp<CompPowerTrader>().PowerOn = true;
            var c = Build<Building_WarehubController>("RimWarehub_Controller", At(12, 10));
            Building_WarehubStorage near = Cabinet("GeneralCabinet", At(10, 13));
            Building_WarehubStorage far = Cabinet("GeneralCabinet", At(35, 35));
            c.LinkAllUnlinkedOnMap();
            Put(ThingDefOf.Gold, 20, near.Position);
            Thing farGold = Put(ThingDefOf.Gold, 30, far.Position);
            Put(ThingDefOf.Silver, 50, near.Position);
            Put(ThingDefOf.Silver, 400, far.Position);
            var ship = new TradeShip(DefDatabase<TraderKindDef>.GetNamed("Orbital_BulkGoods"));
            Map.passingShipManager.AddShip(ship);
            Pawn negotiator = Colonist();
            TradeSession.SetupWith(ship, negotiator, false);
            Check("信標資訊欄列出網路", beacon.GetInspectString().Contains(c.NetworkName), beacon.GetInspectString());
            List<Thing> all = TradeUtility.AllLaunchableThingsForTrade(Map, ship).ToList();
            Check("遠處櫃子的物品可以交易", all.Contains(farGold));
            Eq("沒有重複", all.Count, all.Distinct().Count());
            TradeUtility.LaunchThingsOfType(ThingDefOf.Silver, 300, Map, ship);
            Eq("付款從網路補足", CountOnMap(ThingDefOf.Silver), 150);
            c.Destroy();
            Check("沒有控制器時照原版", !TradeUtility.AllLaunchableThingsForTrade(Map, ship).Contains(farGold));
            var outside = Build<Building_WarehubController>("RimWarehub_Controller", At(38, 5));
            outside.LinkAllUnlinkedOnMap();
            Check("控制器在範圍外不能交易", !TradeUtility.AllLaunchableThingsForTrade(Map, ship).Contains(farGold) && !beacon.GetInspectString().Contains(outside.NetworkName));
            TradeSession.Close();
            Map.passingShipManager.RemoveShip(ship);
        }

        private static void TestContents()
        {
            Section("內容模型");
            ClearArena();
            Building_WarehubStorage cabinet = Cabinet("GeneralCabinet", At(5, 5));
            Put(ThingDefOf.Steel, 75, cabinet.Position);
            GenPlace.TryPlaceThing(Make(ThingDefOf.Steel, 25), cabinet.Position, Map, ThingPlaceMode.Direct);
            Put(ThingDefOf.Gold, 10, cabinet.Position);
            Put(ThingDefOf.MedicineIndustrial, 4, cabinet.Position);
            var model = new WarehubContentsModel(new StorageItemSource(cabinet));
            Eq("三種", model.TotalKinds, 3);
            Eq("共 114 件", model.TotalCount, 114);
            model.search = ThingDefOf.Gold.label;
            model.ApplyFilter();
            Check("搜尋", model.entries.Count == 1 && model.entries[0].key.def == ThingDefOf.Gold);
            model.search = "";
            model.sort = WarehubSortMode.Count;
            model.descending = true;
            model.ApplyFilter();
            Eq("依數量遞減", model.entries[0].key.def, ThingDefOf.Steel);
            model.descending = false;
            model.ApplyFilter();
            Eq("依數量遞增", model.entries[0].key.def, ThingDefOf.MedicineIndustrial);
            model.SelectCategory(WarehubContentsModel.CategoryDefOf(cabinet.StoredThings.First(t => t.def == ThingDefOf.MedicineIndustrial)));
            Eq("分類", model.entries.Count, 1);
            Check("分類列只列有物品的", model.categoryRows.Count > 0 && model.categoryRows.All(r => r.count > 0));
            cabinet.StoredThings.First(t => t.def == ThingDefOf.MedicineIndustrial).Destroy();
            model.Refresh();
            Check("分類空了回到全部", model.category == null && model.entries.Count == 2);
            Thing good = Make(Def("Gun_AssaultRifle"));
            good.TryGetComp<CompQuality>().SetQuality(QualityCategory.Good, null);
            Thing poor = Make(Def("Gun_AssaultRifle"));
            poor.TryGetComp<CompQuality>().SetQuality(QualityCategory.Poor, null);
            Check("不同品質分開", !WarehubEntryKey.Of(good).Equals(WarehubEntryKey.Of(poor)) && WarehubEntryKey.Of(good).Matches(good));
            Thing bed = Make(ThingDefOf.Bed).MakeMinified();
            Eq("打包家具用裡面的建築分組", WarehubEntryKey.Of(bed).def, ThingDefOf.Bed);
        }

        private static void TestApi()
        {
            Section("公開 API");
            ClearArena();
            Eq("版本", RimWarehubAPI.Version, new Version(1, 3, 0));
            Building_WarehubStorage cabinet = Cabinet("GeneralCabinet", At(5, 5));
            Thing steel = Put(ThingDefOf.Steel, 10, cabinet.Position);
            Check("IsStored / StorageOf", RimWarehubAPI.IsStored(steel) && RimWarehubAPI.StorageOf(steel) == cabinet);
            Check("IsLoadingCabinet", RimWarehubAPI.IsLoadingCabinet(Def("RimWarehub_LoadingCabinet")) && !RimWarehubAPI.IsLoadingCabinet(cabinet.def));
            API.CapacityModifier twice = (s, n) => s == cabinet ? n * 2 : n;
            Building_WarehubStorage notified = null;
            Action<Building_WarehubStorage> handler = s => notified = s;
            RimWarehubAPI.CapacityChanged += handler;
            RimWarehubAPI.RegisterCapacityModifier(twice);
            Eq("容量修正器", cabinet.TotalCapacity, 16);
            RimWarehubAPI.Notify_CapacityChanged(cabinet);
            Check("容量變更通知", notified == cabinet);
            RimWarehubAPI.UnregisterCapacityModifier(twice);
            RimWarehubAPI.CapacityChanged -= handler;
            Eq("取消修正器", cabinet.TotalCapacity, 8);
        }

        // ───────── 視窗 ─────────

        /// <summary>計算實際畫了幾次。</summary>
        private class CountingContents : Dialog_WarehubContents
        {
            public int draws;

            public CountingContents(IWarehubItemSource source, IWarehubTakeHandler take = null) : base(source, take)
            {
                onlyOneOfTypeAllowed = false;
            }

            public override void DoWindowContents(Rect inRect)
            {
                draws++;
                base.DoWindowContents(inRect);
            }
        }

        private static CountingContents networkWindow;
        private static CountingContents loadingWindow;
        private static int logBefore;

        private static void OpenWindows()
        {
            Section("視窗");
            logBefore = logLines.Count;
            Dialog_WarehubContents.GridView = false;
            networkWindow = new CountingContents(new NetworkItemSource(controller.NetworkId), wallTerminal);
            Find.WindowStack.Add(networkWindow);
            var source = new LoadingCabinetItemSource(loading.GetComp<CompWarehubLoadingCabinet>());
            loadingWindow = new CountingContents(source, source);
            Find.WindowStack.Add(loadingWindow);
            WarehubEntry entry = networkWindow.Model.entries[0];
            Check("取出選單", networkWindow.MenuOptions(entry).Count >= 4, networkWindow.MenuOptions(entry).Count);
            Eq("從櫃子查看只有資訊", new Dialog_WarehubContents(new StorageItemSource(farCabinet)).MenuOptions(entry).Count, 1);
            Find.Selector.ClearSelection();
            Find.Selector.Select(wallTerminal);
        }

        private static void CheckWindows()
        {
            report.AppendLine("  視窗繪製次數：" + networkWindow.draws + " / " + loadingWindow.draws + "（0 表示無視窗模式不繪製介面）");
            if (networkWindow.draws == 0)
                DrawDirectly();
            CollectLog();
            Eq("開視窗期間沒有新的錯誤", logLines.Count, logBefore);
            Dialog_WarehubContents.GridView = true;
            Building_WarehubStorage home = networkWindow.Model.entries[0].Storages.First();
            networkWindow.SelectStorages(networkWindow.Model.entries[0]);
            Check("選取所在的櫃子", !Find.WindowStack.IsOpen(networkWindow) && Find.Selector.IsSelected(home));
            loadingWindow.Close(false);
        }

        /// <summary>無視窗模式不會繪製介面，直接呼叫繪製程式，至少確認每條路徑都不會出錯。看不到實際畫面。</summary>
        private static void DrawDirectly()
        {
            void Draw(string name, Action draw)
            {
                Event before = Event.current;
                try
                {
                    foreach (EventType type in new[] { EventType.Layout, EventType.Repaint })
                    {
                        Event.current = new Event { type = type };
                        draw();
                    }
                    Check("繪製 " + name, true);
                }
                catch (Exception e)
                {
                    Check("繪製 " + name, false, e.ToString());
                }
                finally
                {
                    Event.current = before;
                }
            }
            var rect = new Rect(0f, 0f, 904f, 644f);
            Draw("網路視窗（清單）", () => networkWindow.DoWindowContents(rect));
            Dialog_WarehubContents.GridView = true;
            Draw("網路視窗（方格）", () => networkWindow.DoWindowContents(rect));
            Draw("裝卸櫃內容", () => loadingWindow.DoWindowContents(rect));
            networkWindow.Model.search = "zzz";
            networkWindow.Model.ApplyFilter();
            Draw("沒有結果", () => networkWindow.DoWindowContents(rect));
            networkWindow.Model.search = "";
            networkWindow.Model.ApplyFilter();
            Find.WindowStack.Add(new Dialog_LoadTransporters(Map, new List<CompTransporter> { loading.GetComp<CompTransporter>() }));
            var load = Find.WindowStack.WindowOfType<Dialog_WarehubLoad>();
            Check("再次裝載時列出已裝的物品", load != null && load.Selected == 1, load?.Selected);
            Draw("裝載視窗", () => load.DoWindowContents(new Rect(0f, 0f, 1024f, 768f)));
            load?.Close(false);
            Check("多選的連結按鈕只執行一次", !WarehubNetworkUtility.LinkCommand(farCabinet).InheritInteractionsFrom(WarehubNetworkUtility.LinkCommand(wallTerminal)));
        }

        // ───────── 存讀檔 ─────────

        private static int savedNetwork;
        private static int savedLoading;
        private static int savedSteel;

        private static int savedWorker;

        private static void SetupSave()
        {
            controller.RenamableLabel = "存檔測試";
            savedNetwork = controller.NetworkId;
            wallTerminal.SetAllowed(WarehubTerminalUsers.Animal, false);
            wallTerminal.GetStoreSettings().Priority = StoragePriority.Important;
            farCabinet.GetStoreSettings().Priority = StoragePriority.Critical;
            savedLoading = loading.GetComp<CompTransporter>().innerContainer.TotalStackCount;
            savedSteel = Held(farCabinet, ThingDefOf.Steel);
            Cabinet("FridgeCabinet", At(20, 25)).GetComp<CompWarehubFridgeTemp>().TargetTemperature = -7f;
            Building_WarehubStorage replaced = Cabinet("GeneralCabinet", At(24, 25));
            replaced.NetworkId = savedNetwork;
            replaced.GetStoreSettings().Priority = StoragePriority.Low;
            GenConstruct.PlaceBlueprintForBuild(replaced.def, replaced.Position, Map, Rot4.South, Faction.OfPlayer, ThingDefOf.WoodLog).SetForbidden(true, false);
            replaced.Destroy(DestroyMode.Deconstruct);
            // 存檔時小人正走向終端。地上的東西先禁止，不然原版可能讓小人順路搬東西
            // 先讓所有人放下手上的東西，不然會在禁止之後才掉到地上
            foreach (Pawn pawn in Map.mapPawns.FreeColonistsSpawned.ToList())
                pawn.jobs.StopAll();
            foreach (Thing loose in Map.listerThings.ThingsInGroup(ThingRequestGroup.HaulableEver).Where(t => !WarehubUtility.IsHiddenInWarehub(t)).ToList())
                loose.SetForbidden(true, false);
            AllowWork(worker);
            // Pick Up And Haul 會把還沒放完的東西留在背包，並排隊要先去放
            worker.jobs.ClearQueuedJobs();
            foreach (Thing carried in worker.inventory.innerContainer.Where(t => t.def == ThingDefOf.Plasteel).ToList())
                carried.Destroy();
            Teleport(worker, At(9, 9));
            Job eat = JobMaker.MakeJob(JobDefOf.Ingest, InNetwork("MealFine"));
            eat.count = 1;
            worker.jobs.StartJob(eat, JobCondition.InterruptForced);
            savedWorker = worker.thingIDNumber;
            Check("存檔前正要去終端", worker.CurJobDef == WarehubJobDefOf.RimWarehub_FetchFromTerminal, worker.CurJob);
        }

        private static void VerifyLoaded()
        {
            Section("存讀檔");
            controller = At(30, 30).GetFirstThing<Building_WarehubController>(Map);
            wallTerminal = At(5, 10).GetFirstThing<Building_WarehubTerminal>(Map);
            farCabinet = At(38, 10).GetFirstThing<Building_WarehubStorage>(Map);
            loading = (Building)At(20, 14).GetFirstThing(Map, Def("RimWarehub_LoadingCabinet"));
            Check("建築都在", controller != null && wallTerminal != null && farCabinet != null && loading != null);
            Check("網路編號與名稱", controller.NetworkId == savedNetwork && controller.NetworkName == "存檔測試");
            Check("成員連結", wallTerminal.Network == controller && farCabinet.NetworkId == savedNetwork);
            Check("終端設定", wallTerminal.GetStoreSettings().Priority == StoragePriority.Important && !wallTerminal.AllowsCategory(WarehubTerminalUsers.Animal) && wallTerminal.AllowsCategory(WarehubTerminalUsers.Colonist));
            Eq("櫃子優先度", farCabinet.GetStoreSettings().Priority, StoragePriority.Critical);
            Eq("櫃內物品", Held(farCabinet, ThingDefOf.Steel), savedSteel);
            Check("櫃內物品仍隱藏", farCabinet.StoredThings.Any() && farCabinet.StoredThings.All(WarehubUtility.IsHiddenInWarehub));
            Eq("裝卸櫃內容", loading.GetComp<CompTransporter>().innerContainer.TotalStackCount, savedLoading);
            Eq("冰箱溫度", At(20, 25).GetFirstThing<Building_WarehubStorage>(Map).CoolTarget, -7f);
            Eq("終端登記一座", Building_WarehubTerminal.SpawnedOn(Map).Count, 1);
            Check("新編號不重複", WarehubNetworkManager.Instance.PeekNextNetworkId > savedNetwork);
            worker = Map.mapPawns.FreeColonistsSpawned.First(p => p.thingIDNumber == savedWorker);
            Check("讀檔後繼續去終端", worker.CurJobDef == WarehubJobDefOf.RimWarehub_FetchFromTerminal, worker.CurJob);
            // 其他小人也可能同時去終端拿東西，所以只看這位
            int fetchedAfterLoad = WarehubJobFetch.fetched;
            for (int i = 0; i < 900 && worker.CurJobDef == WarehubJobDefOf.RimWarehub_FetchFromTerminal; i++)
                Ticks(1);
            // 原版在兩個工作之間會站著一下
            string trail = worker.CurJob + "，佇列 " + worker.jobs.jobQueue.Select(q => q.job.ToString()).ToCommaList();
            for (int i = 0; i < 30 && worker.CurJobDef != JobDefOf.Ingest; i++)
            {
                Ticks(1);
                trail += "\n    " + i + " " + worker.CurJob;
            }
            Check("讀檔後取出並接著吃", WarehubJobFetch.fetched > fetchedAfterLoad && worker.CurJobDef == JobDefOf.Ingest, trail);
            Eq("替換紀錄保留", WarehubReplacement.PendingCount, 1);
            foreach (Blueprint blueprint in Map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint).OfType<Blueprint>().ToList())
                blueprint.Destroy();
            Building_WarehubStorage next = Cabinet("GeneralCabinet", At(24, 25));
            Check("讀檔後替換仍能交接", next.NetworkId == savedNetwork && next.GetStoreSettings().Priority == StoragePriority.Low);
            Ticks(5);
        }

        // ───────── 範例模組 ─────────

        private static void TestExample()
        {
            Section("範例模組");
            if (!ModsConfig.IsActive("MatchaNeko.RimWarehubExample"))
            {
                report.AppendLine("  （沒有啟用，略過）");
                return;
            }
            Building_WarehubStorage medicine = Build<Building_WarehubStorage>("RimWarehubExample_MedicineCabinet", At(10, 30));
            Check("藥品櫃只收藥", medicine.Accepts(Make(ThingDefOf.MedicineIndustrial)) && !medicine.Accepts(Make(ThingDefOf.Steel)));
            Check("砲彈分頁", WarehubContentsTabs.Custom.Any(t => t.key == "RimWarehubExample_Shells" && t.filter(Make(Def("Shell_HighExplosive"))) && !t.filter(Make(ThingDefOf.Steel))));
            var large = Build<Building>("RimWarehubExample_LargeLoadingCabinet", At(14, 30));
            Eq("大型裝卸櫃 20 疊", large.GetComp<CompWarehubLoadingCabinet>().Capacity, 20);
            Eq("研究前 8", medicine.MaxItemsInCell, 8);
            Find.ResearchManager.FinishProject(DefDatabase<ResearchProjectDef>.GetNamed("RimWarehubExample_CabinetExpansion"));
            Eq("研究後 12", medicine.MaxItemsInCell, 12);
        }

        // ───────── 第二張地圖 ─────────

        private static void TestSecondMap()
        {
            Section("多張地圖");
            Map home = Map;
            TileFinder.TryFindNewSiteTile(out PlanetTile tile);
            var parent = (MapParent)WorldObjectMaker.MakeWorldObject(WorldObjectDefOf.Settlement);
            parent.Tile = tile;
            parent.SetFaction(Faction.OfPlayer);
            Find.WorldObjects.Add(parent);
            CollectLog();
            int before = logLines.Count;
            Map second = MapGenerator.GenerateMap(new IntVec3(75, 1, 75), parent, MapGeneratorDefOf.Base_Player);
            // 小地圖放不下遺跡或蒸氣孔時，原版的地圖產生器會自己報錯，和這裡的測試無關
            CollectLog();
            for (int i = before; i < logLines.Count; i++)
                report.AppendLine("  （產生第二張地圖時的原版訊息）" + logLines[i].Split('\n')[0]);
            logLines.RemoveRange(before, logLines.Count - before);
            // 有些遺跡建築不能拆，場地要避開
            IntVec3 center = CellRect.WholeMap(second).ContractedBy(6).Cells.OrderBy(c => c.DistanceToSquared(second.Center))
                .First(c => CellRect.CenteredOn(c, 3).Cells.All(x => x.GetThingList(second).All(t => t.def.destroyable)));
            foreach (IntVec3 cell in CellRect.CenteredOn(center, 3))
            {
                foreach (Thing thing in cell.GetThingList(second).ToList())
                {
                    if (!thing.Destroyed)
                        thing.Destroy();
                }
                second.roofGrid.SetRoof(cell, null);
                second.terrainGrid.SetTerrain(cell, TerrainDefOf.Concrete);
            }
            Thing cabinet = ThingMaker.MakeThing(Def("RimWarehub_GeneralCabinet"), ThingDefOf.Steel);
            cabinet.SetFactionDirect(Faction.OfPlayer);
            var remote = (Building_WarehubStorage)GenSpawn.Spawn(cabinet, center, second);
            Thing jade = GenSpawn.Spawn(Make(ThingDefOf.Jade, 7), remote.Position, second);
            remote.NetworkId = savedNetwork;
            Check("預設只涵蓋自己的地圖", !RimWarehubAPI.NetworkThings(savedNetwork).Contains(jade) && !RimWarehubAPI.NetworksOnMap(second).Any());
            API.NetworkMapProvider provider = _ => new[] { second };
            RimWarehubAPI.RegisterNetworkMapProvider(provider);
            Check("登記提供者後涵蓋第二張地圖", RimWarehubAPI.NetworkThings(savedNetwork).Contains(jade) && RimWarehubAPI.NetworksOnMap(second).Contains(controller));
            Check("跨地圖取出", wallTerminal.Extract(new WarehubEntryKey(ThingDefOf.Jade), 7, false) == 7 && remote.StoredCount == 0);
            API.CrossMapTradeCondition condition = x => x == controller;
            Check("預設不能跨地圖交易", !RimWarehubAPI.CanTradeAcrossMaps(savedNetwork));
            RimWarehubAPI.RegisterCrossMapTradeCondition(condition);
            Check("登記條件後可以", RimWarehubAPI.CanTradeAcrossMaps(savedNetwork));
            RimWarehubAPI.UnregisterCrossMapTradeCondition(condition);
            RimWarehubAPI.UnregisterNetworkMapProvider(provider);
            Check("取消登記後不再涵蓋", !RimWarehubAPI.NetworkMaps(savedNetwork).Contains(second));

            var c2 = (Building_WarehubController)ThingMaker.MakeThing(Def("RimWarehub_Controller"));
            c2.SetFactionDirect(Faction.OfPlayer);
            GenSpawn.Spawn(c2, center + new IntVec3(2, 0, 0), second);
            Check("第二張地圖的控制器已登記", WarehubNetworkManager.Instance.Controllers.Contains(c2));
            Current.Game.CurrentMap = home;
            // 其他模組的粒子還留在這張地圖上時，移除地圖後會報錯
            RealTime.moteList.allMotes.RemoveAll(m => m.Map == second);
            Current.Game.DeinitAndRemoveMap(second, false);
            Check("移除地圖後取消登記", !WarehubNetworkManager.Instance.Controllers.Contains(c2));
            Ticks(5);
        }
    }
}
