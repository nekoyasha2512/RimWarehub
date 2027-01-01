using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI;

namespace RimWarehub.DevTest
{
    /// <summary>實際路程，以及小人經由終端取用東西（吃飯、治療、建造、加燃料、穿戴、攜帶）。</summary>
    public partial class RimWarehubDevTest
    {
        private class FetchCase
        {
            public string name;
            public Action setup;
            public Func<bool> done;
        }

        private static List<FetchCase> fetchCases;
        private static int fetchIndex;
        private static int fetchedByWorker;
        private static Thing lastPiece;
        private static Pawn worker;
        private static Pawn patient;
        private static Building campfire;

        private static void StoreInNetwork(Thing thing)
        {
            int count = thing.stackCount;
            GenSpawn.Spawn(thing, At(30, 6), Map);
            Eq("存入 " + thing.def.defName, WarehubDeposit.Deposit(controller.NetworkId, thing, Map, At(30, 6)), count);
        }

        private static Thing InNetwork(string defName) => WarehubNetworkManager.Instance.ThingsOf(controller.NetworkId).First(t => t.def.defName == defName);

        private static void TestRoute()
        {
            Section("實際路程");
            Building_WarehubStorage near = Cabinet("GeneralCabinet", At(15, 9));
            near.GetStoreSettings().Priority = wallTerminal.GetStoreSettings().Priority;
            controller.LinkAllUnlinkedOnMap();
            var walls = new List<Thing>();
            Thing jade = Put(ThingDefOf.Jade, 10, At(8, 9));
            Teleport(worker, At(9, 9));
            WarehubRoute.ClearCache();
            StoreUtility.TryFindBestBetterStorageFor(jade, worker, Map, StoragePriority.Unstored, Faction.OfPlayer, out _, out IHaulDestination open);
            Check("沒有牆時選比較近的終端", open == wallTerminal, open);
            for (int z = 1; z <= 20; z++)
                walls.Add(Build(ThingDefOf.Wall, At(7, z)));
            // 尋路用的地圖資料每個 tick 才更新一次
            Ticks(5);
            Teleport(worker, At(9, 9));
            WarehubRoute.ClearCache();
            StoreUtility.TryFindBestBetterStorageFor(jade, worker, Map, StoragePriority.Unstored, Faction.OfPlayer, out IntVec3 cell, out IHaulDestination blocked);
            Check("隔著長牆時改選櫃子", blocked != wallTerminal && near.OccupiedRect().Contains(cell), blocked);
            report.AppendLine("  到終端 " + WarehubRoute.Cost(worker, jade.Position, wallTerminal.Position) + "，到櫃子 " + WarehubRoute.Cost(worker, jade.Position, near.Position)
                + "，牆 " + walls.Count(w => w.Spawned) + "，可走 " + At(7, 9).Walkable(Map));
            int searched = WarehubRoute.pathsSearched;
            for (int i = 0; i < 50; i++)
                StoreUtility.TryFindBestBetterStorageFor(jade, worker, Map, StoragePriority.Unstored, Faction.OfPlayer, out _, out _);
            Eq("重複詢問不重新尋路", WarehubRoute.pathsSearched, searched);
            Thing stored = InNetwork("Steel");
            Check("取用也看實際路程", WarehubJobFetch.BestTerminal(worker, stored, controller.NetworkId, IntVec3.Invalid, 0f) == wallTerminal
                == (WarehubRoute.Cost(worker, worker.Position, wallTerminal.Position) < WarehubRoute.Cost(worker, worker.Position, stored.Position)));
            foreach (Thing wall in walls)
                wall.Destroy();
            jade.Destroy();
            near.Destroy();
            Ticks(5);
            WarehubRoute.ClearCache();
        }

        private static void BeginJobFetch()
        {
            foreach (Building_WorkTable bench in Map.listerBuildings.AllBuildingsColonistOfClass<Building_WorkTable>().ToList())
                bench.Destroy();
            foreach (Pawn pawn in Map.mapPawns.FreeColonistsSpawned.ToList())
            {
                AllowWork(pawn);
                Teleport(pawn, At(20, 25));
            }
            foreach (Thing thing in Map.listerThings.AllThings.OfType<UnfinishedThing>().ToList())
                thing.Destroy();
            worker = Map.mapPawns.FreeColonistsSpawned.First(p => p.CombinedDisabledWorkTags == WorkTags.None && !p.Downed);
            patient = Map.mapPawns.FreeColonistsSpawned.First(p => p != worker);
            Cabinet("FridgeCabinet", At(38, 14));
            Cabinet("WardrobeCabinet", At(38, 18));
            Cabinet("ArmoryCabinet", At(38, 22));
            controller.LinkAllUnlinkedOnMap();
            TestRoute();

            Section("小人從終端取用");
            // 櫃子只有 8 疊，前面測試留下的東西先清掉，免得放不下
            foreach (Thing left in farCabinet.StoredThings.Where(t => t.def != ThingDefOf.Steel).ToList())
                left.Destroy();
            StoreInNetwork(Make(Def("MealFine"), 10));
            StoreInNetwork(Make(Def("MedicineIndustrial"), 10));
            StoreInNetwork(Make(ThingDefOf.WoodLog, 60));
            StoreInNetwork(Make(ThingDefOf.Steel, 60));

            campfire = null;
            fetchCases = new List<FetchCase>
            {
                new FetchCase
                {
                    name = "吃飯",
                    setup = () =>
                    {
                        worker.needs.food.CurLevelPercentage = 0.15f;
                        StartFetchJob(new JobGiver_GetFood().TryIssueJobPackage(worker, default).Job);
                    },
                    done = () => fetchedByWorker > 0 && lastPiece.Destroyed
                },
                new FetchCase
                {
                    name = "攜帶藥品",
                    setup = () =>
                    {
                        Job job = JobMaker.MakeJob(JobDefOf.TakeCountToInventory, InNetwork("MedicineIndustrial"));
                        job.count = 2;
                        StartFetchJob(job);
                    },
                    done = () => worker.inventory.innerContainer.TotalStackCountOfDef(Def("MedicineIndustrial")) == 2
                },
                new FetchCase
                {
                    name = "治療",
                    setup = () =>
                    {
                        worker.inventory.innerContainer.ClearAndDestroyContents();
                        patient.playerSettings.medCare = MedicalCareCategory.Best;
                        Teleport(patient, At(8, 6));
                        for (int i = 0; i < 3; i++)
                            patient.health.AddHediff(HediffDefOf.Cut, patient.RaceProps.body.corePart).Severity = 4f;
                        patient.jobs.StartJob(JobMaker.MakeJob(JobDefOf.Wait, 5000), JobCondition.InterruptForced);
                        Job job = JobMaker.MakeJob(JobDefOf.TendPatient, patient, HealthAIUtility.FindBestMedicine(worker, patient));
                        job.count = 1;
                        StartFetchJob(job);
                    },
                    done = () => !patient.health.HasHediffsNeedingTend()
                },
                new FetchCase
                {
                    name = "加燃料",
                    setup = () =>
                    {
                        patient.jobs.StopAll();
                        Teleport(patient, At(20, 25));
                        campfire = (Building)Build(ThingDefOf.Campfire, At(9, 6));
                        CompRefuelable fuel = campfire.GetComp<CompRefuelable>();
                        fuel.ConsumeFuel(fuel.Fuel);
                        StartFetchJob(RefuelWorkGiverUtility.RefuelJob(worker, campfire, true));
                    },
                    done = () => campfire.GetComp<CompRefuelable>().Fuel > 10f
                },
                new FetchCase
                {
                    name = "建造送材料",
                    setup = () =>
                    {
                        campfire.Destroy();
                        GenConstruct.PlaceBlueprintForBuild(ThingDefOf.Wall, At(9, 7), Map, Rot4.North, Faction.OfPlayer, ThingDefOf.Steel);
                        Teleport(worker, At(7, 9));
                        // 技能低時原版會建造失敗、浪費材料，要再拿一次
                        worker.skills.GetSkill(SkillDefOf.Construction).Level = 20;
                        AllowWork(worker, WorkTypeDefOf.Construction);
                    },
                    done = () => At(9, 7).GetEdifice(Map)?.def == ThingDefOf.Wall
                },
                new FetchCase
                {
                    name = "穿衣服",
                    setup = () =>
                    {
                        AllowWork(worker);
                        // 太早放進去的話，其他閒著的小人可能自己先穿走
                        StoreInNetwork(Make(Def("Apparel_CowboyHat")));
                        StartFetchJob(JobMaker.MakeJob(JobDefOf.Wear, InNetwork("Apparel_CowboyHat")));
                    },
                    done = () => worker.apparel.WornApparel.Any(a => a.def.defName == "Apparel_CowboyHat")
                },
                new FetchCase
                {
                    name = "拿武器",
                    setup = () =>
                    {
                        StoreInNetwork(Make(Def("MeleeWeapon_Knife"), 1, ThingDefOf.Steel));
                        StartFetchJob(JobMaker.MakeJob(JobDefOf.Equip, InNetwork("MeleeWeapon_Knife")));
                    },
                    done = () => worker.equipment.Primary?.def.defName == "MeleeWeapon_Knife"
                },
            };
            fetchIndex = 0;
            WarehubJobFetch.onFetched = (pawn, job, thing) =>
            {
                report.AppendLine("  取出：" + pawn + " " + thing + " x" + thing.stackCount + " " + job);
                if (pawn == worker)
                {
                    fetchedByWorker++;
                    lastPiece = thing;
                    Check(fetchCases[fetchIndex].name + "：取出的東西已預約", Map.reservationManager.ReservedBy(thing, pawn, job));
                }
            };
            StartFetchCase();
        }

        private static void StartFetchJob(Job job)
        {
            Check(fetchCases[fetchIndex].name + "：原版有派工作", job != null);
            if (job == null)
                return;
            Teleport(worker, At(7, 9));
            worker.jobs.StartJob(job, JobCondition.InterruptForced);
            Check(fetchCases[fetchIndex].name + "：先去終端", worker.CurJobDef == WarehubJobDefOf.RimWarehub_FetchFromTerminal, worker.CurJob);
            Check(fetchCases[fetchIndex].name + "：走到之前沒有取出東西", fetchedByWorker == 0);
        }

        private static void StartFetchCase()
        {
            fetchedByWorker = 0;
            fetchCases[fetchIndex].setup();
        }

        /// <summary>全部做完時回傳 true。</summary>
        private static bool RunJobFetch()
        {
            FetchCase current = fetchCases[fetchIndex];
            if (!WaitFor(current.done, 4000))
                return false;
            Check(current.name + "：完成", current.done(), worker.CurJob + "，" + worker.Position + "，手上 " + worker.carryTracker.CarriedThing + "，營火 " + (campfire != null && campfire.Spawned ? campfire.GetComp<CompRefuelable>().Fuel : -1f));
            Eq(current.name + "：經由終端取用一次", fetchedByWorker, 1);
            List<Thing> left = arena.Where(c => c.DistanceTo(wallTerminal.Position) < 6f).SelectMany(c => c.GetThingList(Map)).Where(t => t.def.category == ThingCategory.Item).ToList();
            Check(current.name + "：終端旁沒有剩下東西", left.Count == 0, left.ToStringSafeEnumerable());
            foreach (Thing thing in left)
                thing.Destroy();
            waited = 0;
            if (++fetchIndex < fetchCases.Count)
            {
                StartFetchCase();
                return false;
            }
            WarehubJobFetch.onFetched = null;
            TestFetchRules();
            return true;
        }

        private static void TestFetchRules()
        {
            Section("取用的條件");
            Job Eat()
            {
                Job job = JobMaker.MakeJob(JobDefOf.Ingest, InNetwork("MealFine"));
                job.count = 1;
                return job;
            }
            Teleport(worker, At(7, 9));
            Check("一般情況會去終端", WarehubJobFetch.TryMakeFetchJob(worker, Eat()) != null);
            Job once = Eat();
            WarehubJobFetch.TryMakeFetchJob(worker, once);
            Check("同一個工作不重複改派", WarehubJobFetch.TryMakeFetchJob(worker, once) == null);
            wallTerminal.SetAllowed(WarehubTerminalUsers.Colonist, false);
            Check("終端不允許時照原版", WarehubJobFetch.TryMakeFetchJob(worker, Eat()) == null);
            wallTerminal.PawnUseEnabled = true;
            worker.drafter.Drafted = true;
            Check("徵召時照原版", WarehubJobFetch.TryMakeFetchJob(worker, Eat()) == null);
            worker.drafter.Drafted = false;
            Teleport(worker, At(36, 14));
            Check("櫃子比較近時照原版", WarehubJobFetch.TryMakeFetchJob(worker, Eat()) == null);
            Teleport(worker, At(7, 9));
            Thing loose = Put(Def("MealFine"), 1, At(8, 9));
            Job ground = JobMaker.MakeJob(JobDefOf.Ingest, loose);
            ground.count = 1;
            Check("地上的東西照原版", WarehubJobFetch.TryMakeFetchJob(worker, ground) == null);
            loose.Destroy();
            Building_WarehubStorage unlinked = Cabinet("FridgeCabinet", At(34, 26));
            Thing outside = Put(Def("MealFine"), 1, At(34, 26));
            Job local = JobMaker.MakeJob(JobDefOf.Ingest, outside);
            local.count = 1;
            Check("沒連結的櫃子照原版", WarehubJobFetch.TryMakeFetchJob(worker, local) == null);
            outside.Destroy();
            unlinked.Destroy();
        }
    }
}
