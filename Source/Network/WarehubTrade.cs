using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWarehub.API;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimWarehub
{
    public class CompProperties_WarehubTradeLink : CompProperties
    {
        public CompProperties_WarehubTradeLink()
        {
            compClass = typeof(CompWarehubTradeLink);
        }
    }

    /// <summary>掛在軌道貿易信標上，資訊欄顯示可以交易的網路。</summary>
    public class CompWarehubTradeLink : ThingComp
    {
        public override string CompInspectStringExtra()
        {
            if (!parent.Spawned || !(parent is Building_OrbitalTradeBeacon beacon))
                return null;
            List<string> names = WarehubTrade.ControllersInRange(beacon).Select(c => c.NetworkName).ToList();
            return names.Count == 0 ? null : (string)"RimWarehub_TradeLinked".Translate(string.Join(", ", names));
        }
    }

    /// <summary>
    /// 軌道交易：信標範圍內有網路的控制器時，整個網路都可以交易。不改原版信標的規則，只補上範圍外的物品。
    /// </summary>
    public static class WarehubTrade
    {
        /// <summary>信標可以交易的網路。附加模組登記的跨地圖條件成立時，範圍內有任一成員就算。</summary>
        public static List<Building_WarehubController> ControllersInRange(Building_OrbitalTradeBeacon beacon)
        {
            var result = new List<Building_WarehubController>();
            WarehubNetworkManager manager = WarehubNetworkManager.Instance;
            if (manager == null || !beacon.Spawned || manager.Controllers.Count == 0)
                return result;
            var cells = new HashSet<IntVec3>(beacon.TradeableCells);
            foreach (Building_WarehubController controller in manager.Controllers)
            {
                if (!controller.Spawned || !controller.IsOnline || controller.Faction != Faction.OfPlayer)
                    continue;
                if (controller.Map == beacon.Map && cells.Contains(controller.Position))
                {
                    result.Add(controller);
                }
                else if (RimWarehubAPI.HasCrossMapTradeConditions && RimWarehubAPI.CanTradeAcrossMaps(controller)
                    && manager.MembersOf(controller.NetworkId).OfType<Thing>().Any(m => m.Map == beacon.Map && m.OccupiedRect().Any(cells.Contains)))
                {
                    result.Add(controller);
                }
            }
            return result;
        }

        /// <summary>可交易網路裡、不在任何信標範圍內的物品。</summary>
        public static IEnumerable<Thing> ExtraThings(Map map)
        {
            WarehubNetworkManager manager = WarehubNetworkManager.Instance;
            if (map == null || manager == null || manager.Controllers.Count == 0)
                return Enumerable.Empty<Thing>();
            List<Building_OrbitalTradeBeacon> beacons = Building_OrbitalTradeBeacon.AllPowered(map).ToList();
            List<Building_WarehubController> controllers = beacons.SelectMany(ControllersInRange).Distinct().ToList();
            if (controllers.Count == 0)
                return Enumerable.Empty<Thing>();
            var covered = new HashSet<IntVec3>(beacons.SelectMany(b => b.TradeableCells));
            var result = new List<Thing>();
            foreach (Building_WarehubController controller in controllers)
            {
                bool acrossMaps = RimWarehubAPI.CanTradeAcrossMaps(controller);
                foreach (Thing thing in manager.ThingsOf(controller.NetworkId))
                {
                    if (thing.Map == map ? !covered.Contains(thing.Position) : acrossMaps)
                        result.Add(thing);
                }
            }
            return result;
        }

        internal static int AmountAtBeacons(ThingDef def, Map map)
        {
            var seen = new HashSet<Thing>();
            foreach (Building_OrbitalTradeBeacon beacon in Building_OrbitalTradeBeacon.AllPowered(map))
            {
                foreach (IntVec3 cell in beacon.TradeableCells)
                {
                    foreach (Thing thing in cell.GetThingList(map))
                    {
                        if (thing.def == def)
                            seen.Add(thing);
                    }
                }
            }
            return seen.Sum(t => t.stackCount);
        }
    }

    [HarmonyPatch(typeof(TradeUtility), nameof(TradeUtility.AllLaunchableThingsForTrade))]
    internal static class Patch_TradeUtility_AllLaunchableThingsForTrade
    {
        private static IEnumerable<Thing> Postfix(IEnumerable<Thing> __result, Map map, ITrader trader)
        {
            foreach (Thing thing in __result)
                yield return thing;
            foreach (Thing thing in WarehubTrade.ExtraThings(map))
            {
                if (TradeUtility.PlayerSellableNow(thing, trader))
                    yield return thing;
            }
        }
    }

    /// <summary>付款時原版只從信標範圍內找，不夠就會報錯，所以先從網路補上不足的部分。</summary>
    [HarmonyPatch(typeof(TradeUtility), nameof(TradeUtility.LaunchThingsOfType))]
    internal static class Patch_TradeUtility_LaunchThingsOfType
    {
        private static void Prefix(ThingDef resDef, ref int debt, Map map, TradeShip trader)
        {
            if (debt <= 0 || map == null)
                return;
            int shortfall = debt - WarehubTrade.AmountAtBeacons(resDef, map);
            if (shortfall <= 0)
                return;
            foreach (Thing thing in WarehubTrade.ExtraThings(map).Where(t => t.def == resDef).ToList())
            {
                int count = Mathf.Min(shortfall, thing.stackCount);
                if (trader != null)
                    trader.GiveSoldThingToTrader(thing, count, TradeSession.playerNegotiator);
                else
                    thing.SplitOff(count).Destroy();
                shortfall -= count;
                debt -= count;
                if (shortfall <= 0)
                    break;
            }
        }
    }
}
