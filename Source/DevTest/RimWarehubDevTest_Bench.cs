using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI;

namespace RimWarehub.DevTest
{
    /// <summary>RIMWAREHUB_DEVTEST_BENCH：量測櫃子數量不同時各個常用動作花多少時間，不做其他測試。</summary>
    public partial class RimWarehubDevTest
    {
        private static bool BenchOnly => !Environment.GetEnvironmentVariable("RIMWAREHUB_DEVTEST_BENCH").NullOrEmpty();

        private static double Micros(int times, Action action)
        {
            for (int i = 0; i < Math.Min(times, 30); i++)
                action();
            // 取 5 輪裡最快的一輪，避開其他程式造成的干擾
            double best = double.MaxValue;
            for (int round = 0; round < 5; round++)
            {
                Stopwatch watch = Stopwatch.StartNew();
                for (int i = 0; i < times; i++)
                    action();
                best = Math.Min(best, watch.Elapsed.TotalMilliseconds * 1000.0 / times);
            }
            return best;
        }

        private static void RunBench()
        {
            Setup();
            worker = Colonist();
            List<ThingDef> items = DefDatabase<ThingDef>.AllDefs.Where(d => d.category == ThingCategory.Item && d.stackLimit > 1 && !d.MadeFromStuff && d.EverStorable(false)
                && Def("RimWarehub_GeneralCabinet").building.fixedStorageSettings.AllowedToAccept(d) && d != ThingDefOf.Steel && !typeof(Corpse).IsAssignableFrom(d.thingClass)).Take(40).ToList();
            report.AppendLine("單位：微秒（1000 微秒 = 1 毫秒；60 FPS 時一格畫面有 16.7 毫秒）");
            report.AppendLine("櫃子數 | 物品疊數 | 能不能存(全滿) | 能不能存(最後一座有空位) | 找存放處(全滿,終端停用) | 找存放處(全滿,1 終端) | 找存放處(全滿,10 終端) | 找存放處(有空位,1 終端) | 列出網路物品 | 內容視窗更新 | 存入一疊 | 讀取物品溫度 | 一個遊戲 tick");
            // 第一輪只是讓 .NET 把常用程式最佳化，不列入結果
            foreach (int signed in new[] { -200, -200, 0, 10, 50, 100, 200, 400 })
            {
                bool warmup = signed < 0;
                int count = Math.Abs(signed);
                ClearArena();
                Build(ThingDefOf.Wall, At(1, 1));
                wallTerminal = Build<Building_WarehubTerminal>("RimWarehub_Terminal", At(1, 0), Rot4.North);
                controller = Build<Building_WarehubController>("RimWarehub_Controller", At(3, 0));
                var cabinets = new List<Building_WarehubStorage>();
                for (int i = 0; i < count; i++)
                    cabinets.Add(Cabinet("GeneralCabinet", At(4 + i % 20 * 2, 3 + i / 20 * 2)));
                controller.LinkAllUnlinkedOnMap();
                int n = 0;
                foreach (Building_WarehubStorage cabinet in cabinets)
                {
                    for (int i = 0; i < 8; i++)
                    {
                        Thing thing = Make(items[n++ % items.Count]);
                        thing.stackCount = thing.def.stackLimit;
                        GenSpawn.Spawn(thing, cabinet.Position, Map);
                    }
                }
                Thing steel = Put(ThingDefOf.Steel, 10, At(6, 1));
                Teleport(worker, At(5, 0));
                Map.regionAndRoomUpdater.TryRebuildDirtyRegionsAndRooms();
                WarehubNetworkManager manager = WarehubNetworkManager.Instance;
                int id = controller.NetworkId;
                void Find() => StoreUtility.TryFindBestBetterStorageFor(steel, worker, Map, StoragePriority.Unstored, Faction.OfPlayer, out _, out _);
                double fullCan = Micros(200, () => WarehubDeposit.CanDeposit(id, steel, Map, At(1, 0)));
                double fullFind = Micros(200, Find);
                var extra = new List<Building_WarehubTerminal>();
                for (int i = 0; i < 9; i++)
                    extra.Add(Build<Building_WarehubTerminal>("RimWarehub_Terminal", At(8 + i, 1), Rot4.North));
                controller.LinkAllUnlinkedOnMap();
                double fullFind10 = Micros(100, Find);
                foreach (Building_WarehubTerminal terminal in extra)
                    terminal.Destroy();
                wallTerminal.PawnUseEnabled = false;
                double fullFind0 = Micros(200, Find);
                wallTerminal.PawnUseEnabled = true;
                double tick = Micros(60, () => Verse.Find.TickManager.DoSingleTick());
                Teleport(worker, At(5, 0));
                Thing removed = cabinets.LastOrDefault()?.StoredThings.First();
                removed?.Destroy();
                double lastCan = Micros(200, () => WarehubDeposit.CanDeposit(id, steel, Map, At(1, 0)));
                double lastFind = Micros(200, Find);
                double list = Micros(100, () => manager.ThingsOf(id).Count());
                var model = new WarehubContentsModel(new NetworkItemSource(id));
                double ui = Micros(20, model.Refresh);
                double deposit = count == 0 ? 0 : Micros(20, () =>
                {
                    Thing one = GenSpawn.Spawn(Make(ThingDefOf.Steel, 1), At(2, 0), Map);
                    WarehubDeposit.Deposit(id, one, Map, At(2, 0));
                    Thing held = cabinets.Last().StoredThings.FirstOrDefault(t => t.def == ThingDefOf.Steel);
                    held?.Destroy();
                });
                Thing sample = cabinets.LastOrDefault()?.StoredThings.First() ?? steel;
                double temp = Micros(5000, () => { float unused = sample.AmbientTemperature; });
                if (!warmup)
                    report.AppendLine(string.Join(" | ", new object[] { count, manager.ThingsOf(id).Count(), fullCan.ToString("F1"), lastCan.ToString("F1"), fullFind0.ToString("F1"), fullFind.ToString("F1"), fullFind10.ToString("F1"), lastFind.ToString("F1"),
                    list.ToString("F1"), ui.ToString("F1"), deposit.ToString("F1"), temp.ToString("F2"), tick.ToString("F0") }));
            }
            // 尋路：對角跨過場地
            Teleport(worker, At(1, 2));
            Ticks(3);
            double path = Micros(20, () =>
            {
                WarehubRoute.ClearCache();
                WarehubRoute.Cost(worker, At(1, 2), At(42, 42));
            });
            report.AppendLine("算一次約 60 格的實際路程：" + path.ToString("F0"));
            Finish();
        }
    }
}
