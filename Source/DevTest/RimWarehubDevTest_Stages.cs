using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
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
        private static Building_WarehubStorage farCabinet;
        private static Building_WarehubTerminal wallTerminal;
        private static Building_WarehubController controller;
        private static Thing haulTarget;
        private static Building loading;
        private static Dialog_WarehubLoad loadWindow;
        private static int clothBefore;
        private static int depositedBefore;
        // 75 個鋼鐵 37.5 公斤，超過一般小人的負重，Pick Up And Haul 會分成背包與手上兩部分
        private const int HaulCount = 75;
        private static int loadingGoal;

        private static void RunStage()
        {
            RemoveHostiles();
            switch (stage)
            {
                case 0:
                    Setup();
                    TestStatic();
                    TestFilters();
                    TestCapacityAndHiding();
                    TestFridge();
                    TestNetwork();
                    TestOffline();
                    TestDepositExtract();
                    TestSpaceIndex();
                    TestTerminal();
                    TestUsers();
                    TestReplacement();
                    TestTrade();
                    TestContents();
                    TestApi();
                    SetupHaul();
                    Next(1);
                    break;
                case 1:
                    if (WaitFor(() => Held(farCabinet, ThingDefOf.Steel) >= HaulCount, 4000))
                    {
                        Section("小人搬運到終端");
                        DescribePawn();
                        Eq("鋼鐵全部進了遠處的櫃子", Held(farCabinet, ThingDefOf.Steel), HaulCount);
                        // 背不動而分兩次搬時，第二次可能已經走到櫃子旁邊，直接放櫃子也正確
                        Check("經由終端存入", Building_WarehubTerminal.depositedViaTerminals > depositedBefore, Building_WarehubTerminal.depositedViaTerminals - depositedBefore);
                        SetupBannedHaul();
                        Next(2);
                    }
                    break;
                case 2:
                    if (WaitFor(() => Held(farCabinet, ThingDefOf.WoodLog) >= 30, 6000))
                    {
                        Section("被禁止的小人");
                        DescribePawn();
                        Eq("改送到櫃子", Held(farCabinet, ThingDefOf.WoodLog), 30);
                        Check("沒有經由終端", !Building_WarehubTerminal.depositedIds.Contains(haulTarget.thingIDNumber));
                        SetupUnitHauls();
                        Next(7);
                    }
                    break;
                case 7:
                    if (WaitFor(() => Held(farCabinet, ThingDefOf.Gold) >= 5 && Held(farCabinet, ThingDefOf.Uranium) >= 5, 4000))
                    {
                        CheckUnitHauls();
                        SetupFetch();
                        Next(3);
                    }
                    break;
                case 3:
                    if (WaitFor(() => Map.listerThings.ThingsOfDef(Def("Apparel_Parka")).Any(t => arena.Contains(t.Position)) || Map.listerThings.AllThings.OfType<UnfinishedThing>().Any(), 6000))
                    {
                        Section("小人從終端取材料");
                        Check("材料經由終端", WarehubFetch.fetchedViaTerminals > 0, WarehubFetch.fetchedViaTerminals);
                        Check("小人開始製作", Map.listerThings.AllThings.OfType<UnfinishedThing>().Any() || CountOnMap(Def("Apparel_Parka")) > 0);
                        Check("布減少了", Held(farCabinet, ThingDefOf.Cloth) < clothBefore, Held(farCabinet, ThingDefOf.Cloth));
                        BeginJobFetch();
                        Next(8);
                    }
                    break;
                case 8:
                    if (!RunJobFetch())
                        break;
                    SetupLoading();
                    Next(4);
                    break;
                case 4:
                    if (WaitFor(() => loading.GetComp<CompTransporter>().innerContainer.TotalStackCountOfDef(ThingDefOf.Plasteel) >= loadingGoal, 6000))
                    {
                        CheckLoading();
                        OpenWindows();
                        Next(5);
                    }
                    break;
                case 5:
                    if (++waited < 40)
                        return;
                    CheckWindows();
                    SetupSave();
                    Next(6);
                    GameDataSaveLoader.SaveGame("RimWarehubDevTest");
                    GameDataSaveLoader.LoadGame("RimWarehubDevTest");
                    break;
                case 6:
                    if (Find.TickManager.TicksGame == 0 || LongEventHandler.AnyEventNowOrWaiting)
                        return;
                    VerifyLoaded();
                    TestExample();
                    TestSecondMap();
                    Finish();
                    break;
            }
        }

        // ───────── 小人流程 ─────────

        /// <summary>小人現在在做什麼，逾時的時候用來找原因。</summary>
        private static void DescribePawn()
        {
            Pawn pawn = Colonist();
            report.AppendLine("  負重 " + MassUtility.GearAndInventoryMass(pawn) + " / " + MassUtility.Capacity(pawn) + "，特性：" + pawn.story.traits.allTraits.Select(t => t.Label).ToCommaList());
            report.AppendLine("  等了 " + waited + " tick，工作：" + pawn.CurJob + "，手上：" + pawn.carryTracker.CarriedThing
                + "，背包：" + pawn.inventory.innerContainer.Select(t => t.LabelCap).ToCommaList() + "，位置：" + pawn.Position + "，狀態：" + pawn.jobs.curDriver?.GetReport()
                + "，目標：" + haulTarget + " " + haulTarget?.PositionHeld + " 可搬=" + (haulTarget != null && haulTarget.Spawned && HaulAIUtility.PawnCanAutomaticallyHaul(pawn, haulTarget, false)));
        }

        /// <summary>牆＋終端在左側，櫃子在右側遠處；物品放在終端旁。</summary>
        private static void SetupHaul()
        {
            ClearArena();
            Build(ThingDefOf.Wall, At(5, 11));
            wallTerminal = Build<Building_WarehubTerminal>("RimWarehub_Terminal", At(5, 10), Rot4.North);
            controller = Build<Building_WarehubController>("RimWarehub_Controller", At(30, 30));
            farCabinet = Cabinet("GeneralCabinet", At(38, 10));
            controller.LinkAllUnlinkedOnMap();
            foreach (Pawn pawn in Map.mapPawns.FreeColonistsSpawned.ToList())
            {
                AllowWork(pawn);
                Teleport(pawn, At(20, 20));
            }
            AllowWork(Colonist(), WorkTypeDefOf.Hauling);
            Teleport(Colonist(), At(7, 9));
            depositedBefore = Building_WarehubTerminal.depositedViaTerminals;
            haulTarget = Put(ThingDefOf.Steel, HaulCount, At(8, 9));
        }

        private static void SetupBannedHaul()
        {
            wallTerminal.SetAllowed(WarehubTerminalUsers.Colonist, false);
            Teleport(Colonist(), At(7, 9));
            haulTarget = Put(ThingDefOf.WoodLog, 30, At(8, 9));
        }

        private static Pawn lifter;
        private static Pawn husky;
        private static Thing lifterItem;
        private static Thing huskyItem;

        /// <summary>殖民者被禁止、暫停搬運，機械體與動物用原版的搬運思考節點開工。</summary>
        private static void SetupUnitHauls()
        {
            Section("機械體與動物");
            foreach (Pawn pawn in Map.mapPawns.FreeColonistsSpawned.ToList())
            {
                AllowWork(pawn);
                Teleport(pawn, At(20, 20));
            }
            lifter = PawnGenerator.GeneratePawn(PawnKindDef.Named("Mech_Lifter"), Faction.OfPlayer);
            GenSpawn.Spawn(lifter, At(9, 8), Map);
            husky = PawnGenerator.GeneratePawn(PawnKindDef.Named("Husky"), Faction.OfPlayer);
            GenSpawn.Spawn(husky, At(9, 6), Map);
            lifterItem = Put(ThingDefOf.Gold, 5, At(8, 8));
            StartHaul(lifter, lifterItem);
            huskyItem = Put(ThingDefOf.Uranium, 5, At(8, 6));
            StartHaul(husky, huskyItem);
        }

        private static void StartHaul(Pawn pawn, Thing item)
        {
            Job job = new JobGiver_Haul().TryIssueJobPackage(pawn, default).Job;
            Check(pawn.kindDef.defName + " 選擇終端", job != null && (job.GetTarget(TargetIndex.A).Thing == item || job.targetQueueA?.Any(t => t.Thing == item) == true) && job.GetTarget(TargetIndex.B).Thing == wallTerminal, job);
            if (job != null)
                pawn.jobs.StartJob(job, JobCondition.InterruptForced);
        }

        private static void CheckUnitHauls()
        {
            Check("搬運機送進終端", Building_WarehubTerminal.depositedIds.Contains(lifterItem.thingIDNumber) && Held(farCabinet, ThingDefOf.Gold) == 5, lifter.CurJob);
            Check("哈士奇送進終端", Building_WarehubTerminal.depositedIds.Contains(huskyItem.thingIDNumber) && Held(farCabinet, ThingDefOf.Uranium) == 5, husky.CurJob);
            lifter.Destroy();
            husky.Destroy();
        }

        private static void SetupFetch()
        {
            wallTerminal.PawnUseEnabled = true;
            WarehubDeposit.Deposit(controller.NetworkId, Put(ThingDefOf.Cloth, 75, At(30, 8)), Map, At(30, 8));
            WarehubDeposit.Deposit(controller.NetworkId, Put(ThingDefOf.Cloth, 75, At(30, 8)), Map, At(30, 8));
            clothBefore = Held(farCabinet, ThingDefOf.Cloth);
            var bench = Build<Building_WorkTable>("HandTailoringBench", At(8, 7), Rot4.South);
            var bill = (Bill_Production)DefDatabase<RecipeDef>.GetNamed("Make_Apparel_Parka").MakeNewBill();
            bill.repeatCount = 1;
            bill.ingredientFilter.SetDisallowAll();
            bill.ingredientFilter.SetAllow(ThingDefOf.Cloth, true);
            bench.billStack.AddBill(bill);
            Pawn pawn = Map.mapPawns.FreeColonistsSpawned.OrderBy(p => p.WorkTypeIsDisabled(DefDatabase<WorkTypeDef>.GetNamed("Tailoring")) ? 1 : 0).First();
            foreach (Pawn p in Map.mapPawns.FreeColonistsSpawned.ToList())
                AllowWork(p);
            pawn.skills.GetSkill(SkillDefOf.Crafting).Level = 12;
            AllowWork(pawn, DefDatabase<WorkTypeDef>.GetNamed("Tailoring"));
            Teleport(pawn, At(6, 9));
        }

        // ───────── 裝卸櫃 ─────────

        private static void SetupLoading()
        {
            Section("裝卸櫃");
            foreach (Pawn pawn in Map.mapPawns.FreeColonistsSpawned.ToList())
                AllowWork(pawn, WorkTypeDefOf.Hauling);
            foreach (Building_WorkTable bench in Map.listerBuildings.AllBuildingsColonistOfClass<Building_WorkTable>().ToList())
                bench.Destroy();
            loading = Build<Building>("RimWarehub_LoadingCabinet", At(20, 14));
            var comp = loading.GetComp<CompTransporter>();
            var cabinet = loading.GetComp<CompWarehubLoadingCabinet>();
            Eq("容量 8 疊", cabinet.Capacity, 8);
            int per = ThingDefOf.Plasteel.stackLimit;
            for (int i = 0; i < 10; i++)
                Put(ThingDefOf.Plasteel, per, At(14 + i, 17));
            Put(Def("MealSurvivalPack"), 5, At(14, 18));

            // 沿用原版「裝載」按鈕開視窗
            Command_LoadToTransporter load = loading.GetGizmos().OfType<Command_LoadToTransporter>().FirstOrDefault();
            Check("有原版的裝載按鈕", load != null);
            Find.WindowStack.Add(new Dialog_LoadTransporters(Map, new List<CompTransporter> { comp }));
            loadWindow = Find.WindowStack.WindowOfType<Dialog_WarehubLoad>();
            Check("換成裝卸櫃的視窗", loadWindow != null && Find.WindowStack.WindowOfType<Dialog_LoadTransporters>() == null);
            Check("清單沒有人員與動物", loadWindow.Transferables.Count > 0 && loadWindow.Transferables.All(t => !(t.AnyThing is Pawn)));
            TransferableOneWay plasteel = loadWindow.Transferables.First(t => t.ThingDef == ThingDefOf.Plasteel);
            plasteel.AdjustTo(per * 9);
            Eq("選了 9 疊", loadWindow.Selected, 9);
            Check("超過容量時擋下", !loadWindow.Accept() && Find.WindowStack.IsOpen(loadWindow));
            loadingGoal = per * 2 + 10;
            plasteel.AdjustTo(loadingGoal);
            Eq("選了 3 疊", loadWindow.Selected, 3);
            Check("確認成功", loadWindow.Accept());
            Check("開始裝載", comp.LoadingInProgressOrReadyToLaunch && !comp.leftToLoad.NullOrEmpty());
        }

        private static void CheckLoading()
        {
            Section("裝載結果");
            var comp = loading.GetComp<CompTransporter>();
            var cabinet = loading.GetComp<CompWarehubLoadingCabinet>();
            Eq("小人裝進指定數量", comp.innerContainer.TotalStackCountOfDef(ThingDefOf.Plasteel), loadingGoal);
            Eq("用量 3 疊", cabinet.Used, 3);
            Check("資訊欄顯示用量", loading.GetInspectString().Contains("RimWarehub_CapacityUsed".Translate(3, 8)), loading.GetInspectString());
            Map.resourceCounter.UpdateResourceCounts();
            Check("不計入資源", Map.resourceCounter.GetCount(ThingDefOf.Plasteel) <= ThingDefOf.Plasteel.stackLimit * 10 - loadingGoal, Map.resourceCounter.GetCount(ThingDefOf.Plasteel));
            Check("不是網路成員", !(loading is IWarehubNetworkMember));
            var source = new LoadingCabinetItemSource(cabinet);
            int before = CountOnMap(ThingDefOf.Plasteel);
            Eq("取出 90", source.Take(new WarehubEntryKey(ThingDefOf.Plasteel), 90, true), 90);
            Eq("櫃內剩下", comp.innerContainer.TotalStackCountOfDef(ThingDefOf.Plasteel), loadingGoal - 90);
            Eq("地上增加 90", CountOnMap(ThingDefOf.Plasteel) - before, 90);
            string text = loading.GetInspectString();
            Check("資訊欄沒有空行", !text.Contains("\n\n") && !text.EndsWith("\n"), text);
        }
    }
}
