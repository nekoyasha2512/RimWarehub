using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimWarehub.DevTest
{
    /// <summary>
    /// RIMWAREHUB_DEVTEST_DEMO：擺好展示場景，依序開各個畫面並截圖，最後停在終端視窗讓人操作，不會自己關閉。
    /// </summary>
    public partial class RimWarehubDevTest
    {
        private static bool DemoOnly => !Environment.GetEnvironmentVariable("RIMWAREHUB_DEVTEST_DEMO").NullOrEmpty();

        /// <summary>RIMWAREHUB_DEVTEST_DEMO=look：只看場景外觀，拍一張後停在地圖上。</summary>
        private static bool DemoLook => Environment.GetEnvironmentVariable("RIMWAREHUB_DEVTEST_DEMO") == "look";

        private static int demoStep;
        private static int demoFrame;
        private static Building_WarehubController demoController;
        private static Building_WarehubTerminal demoTerminal;
        private static Building_WarehubStorage demoGeneral;
        private static Building_WarehubStorage demoFridge;
        private static Building demoLoading;

        private static void RunDemo()
        {
            if (LongEventHandler.AnyEventNowOrWaiting)
                return;
            if (demoStep == 0)
            {
                BuildDemo();
                demoStep = 1;
                return;
            }
            // 每個畫面：開啟 → 等畫面穩定 → 截圖 → 關閉
            demoFrame++;
            if (demoFrame == 1)
            {
                CloseDemoWindows();
                Messages.Clear();
                if (!OpenDemoView(demoStep))
                {
                    finished = true;
                    CollectLog();
                    System.IO.File.WriteAllText(OutputPath, report + "\n" + string.Join("\n", logLines.Skip(logBeforeTest)) + "\nDEMO READY");
                }
            }
            else if (demoFrame == 60)
            {
                ScreenshotTaker.TakeNonSteamShot("demo" + demoStep);
            }
            else if (demoFrame >= 90)
            {
                demoFrame = 0;
                demoStep++;
            }
        }

        private static void CloseDemoWindows()
        {
            foreach (Window window in Find.WindowStack.Windows.Where(w => w is Dialog_WarehubContents || w is Dialog_WarehubLoad || w is FloatMenu).ToList())
                window.Close(false);
            Find.Selector.ClearSelection();
        }

        private static bool OpenDemoView(int step)
        {
            if (DemoLook && step > 1)
                return false;
            switch (step)
            {
                case 1:
                    break;
                case 2:
                    Find.Selector.Select(demoGeneral);
                    break;
                case 3:
                    Find.Selector.Select(demoFridge);
                    break;
                case 4:
                    Find.Selector.Select(demoController);
                    break;
                case 5:
                    Find.Selector.Select(demoTerminal);
                    break;
                case 6:
                    Find.Selector.Select(demoTerminal);
                    Find.WindowStack.Add(new FloatMenu(new Command_TerminalUsers(demoTerminal).Options()));
                    break;
                case 7:
                    Dialog_WarehubContents.GridView = true;
                    demoTerminal.OpenUI();
                    break;
                case 8:
                    Dialog_WarehubContents.GridView = false;
                    demoTerminal.OpenUI();
                    break;
                case 9:
                    Find.Selector.Select(demoLoading);
                    break;
                case 10:
                    Find.WindowStack.Add(new Dialog_LoadTransporters(Map, new List<CompTransporter> { demoLoading.GetComp<CompTransporter>() }));
                    break;
                default:
                    Dialog_WarehubContents.GridView = true;
                    demoTerminal.OpenUI();
                    return false;
            }
            return true;
        }

        private static void Fill(Building_WarehubStorage storage, params (string def, int count)[] items)
        {
            List<IntVec3> cells = storage.AllSlotCellsList();
            for (int i = 0; i < items.Length; i++)
            {
                Thing thing = Make(Def(items[i].def), items[i].count);
                if (thing.def.Minifiable)
                    thing = thing.MakeMinified();
                thing.TryGetComp<CompQuality>()?.SetQuality((QualityCategory)(2 + i % 3), null);
                GenPlace.TryPlaceThing(thing, cells[i % cells.Count], Map, ThingPlaceMode.Direct);
                thing.SetForbidden(false, false);
            }
        }

        private static void BuildDemo()
        {
            Setup();
            var room = new CellRect(At(8, 8).x, At(8, 8).z, 23, 15);
            foreach (IntVec3 cell in room)
            {
                if (room.EdgeCells.Contains(cell) && cell != At(19, 8))
                    Build(ThingDefOf.Wall, cell, null, ThingDefOf.WoodLog);
                else
                    Map.terrainGrid.SetTerrain(cell, TerrainDefOf.WoodPlankFloor);
            }
            Build(ThingDefOf.Door, At(19, 8), null, ThingDefOf.WoodLog);

            Building_WarehubStorage At7(string kind, int x) => Cabinet(kind, At(x, 18));
            demoGeneral = At7("GeneralCabinet", 11);
            Building_WarehubStorage large = At7("GeneralCabinetLarge", 13);
            Building_WarehubStorage armory = At7("ArmoryCabinet", 16);
            Building_WarehubStorage wardrobe = At7("WardrobeCabinet", 18);
            Building_WarehubStorage armor = At7("ArmorCabinet", 20);
            Building_WarehubStorage misc = At7("MiscCabinet", 22);
            demoFridge = At7("FridgeCabinet", 24);
            demoLoading = Build<Building>("RimWarehub_LoadingCabinet", At(26, 18));
            // 其他方向
            string[] kinds = { "GeneralCabinet", "ArmoryCabinet", "WardrobeCabinet", "ArmorCabinet", "MiscCabinet", "FridgeCabinet" };
            for (int i = 0; i < kinds.Length; i++)
            {
                Cabinet(kinds[i], At(10 + i, 15), Rot4.East);
                Cabinet(kinds[i], At(17 + i, 15), Rot4.North);
            }
            Cabinet("GeneralCabinetLarge", At(25, 14), Rot4.East);
            demoController = Build<Building_WarehubController>("RimWarehub_Controller", At(12, 11));
            demoController.RenamableLabel = "主倉庫";
            demoTerminal = Build<Building_WarehubTerminal>("RimWarehub_Terminal", At(16, 21), Rot4.North);
            Build<Building_WarehubTerminal>("RimWarehub_Terminal", At(9, 13), Rot4.West);
            Build<Building_WarehubTerminal>("RimWarehub_Terminal", At(29, 13), Rot4.East);
            Build<Building_WarehubTerminal>("RimWarehub_Terminal", At(15, 9), Rot4.South);
            var generator = Build<Building>("WoodFiredGenerator", At(27, 11));
            generator.GetComp<CompRefuelable>()?.Refuel(60f);
            for (int x = 16; x <= 27; x++)
                Build(ThingDefOf.PowerConduit, At(x, 12));
            for (int z = 13; z <= 17; z++)
                Build(ThingDefOf.PowerConduit, At(24, z));
            demoController.LinkAllUnlinkedOnMap();

            Fill(demoGeneral, ("Steel", 75), ("Steel", 40), ("WoodLog", 75), ("ComponentIndustrial", 18), ("MedicineIndustrial", 12));
            Fill(large, ("Cloth", 75), ("Plasteel", 60), ("Gold", 35), ("Silver", 420), ("Beer", 20), ("Shell_HighExplosive", 9), ("BlocksGranite", 75));
            Fill(armory, ("Gun_AssaultRifle", 1), ("Gun_BoltActionRifle", 1), ("MeleeWeapon_LongSword", 1), ("Gun_AssaultRifle", 1));
            Fill(wardrobe, ("Apparel_Parka", 1), ("Apparel_Pants", 1), ("Apparel_CollarShirt", 1));
            Fill(armor, ("Apparel_PowerArmor", 1), ("Apparel_PowerArmorHelmet", 1));
            Fill(misc, ("Bed", 1), ("DiningChair", 1));
            Fill(demoFridge, ("MealSimple", 10), ("RawPotatoes", 75), ("MealSurvivalPack", 8));
            Put(ThingDefOf.Steel, 30, At(18, 11));
            // 電網平常在畫面更新時建立，這裡一口氣跑時間，要自己先建立；小人徵召起來，免得把櫃子裡的衣甲穿走
            Map.powerNetManager.UpdatePowerNetsAndConnections_First();
            int column = 0;
            foreach (Pawn pawn in Map.mapPawns.FreeColonistsSpawned.ToList())
            {
                pawn.Position = At(20 + column++ * 2, 11);
                pawn.Notify_Teleported();
                pawn.drafter.Drafted = true;
            }
            // 清晨的光會把顏色染橘，調到中午才看得準
            Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + (36 - GenLocalDate.HourOfDay(Map)) % 24 * GenDate.TicksPerHour);
            Ticks(600);
            Check("冰箱有電", demoFridge.IsCooling);
            Find.CameraDriver.SetRootPosAndSize(At(19, 15).ToVector3Shifted(), DemoLook ? 8f : 11f);
            CollectLog();
            logBeforeTest = logLines.Count;
        }
    }
}
