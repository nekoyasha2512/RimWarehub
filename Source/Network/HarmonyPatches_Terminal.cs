using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace RimWarehub
{
    /// <summary>
    /// 原版在優先度相同時一定選儲存格，不選容器型目的地。
    /// 優先度相同、走到終端的實際路程比較短而且收得下時改送終端。
    /// </summary>
    internal static class TerminalTieBreak
    {
        internal static bool TryPreferTerminal(Thing t, Pawn carrier, Map map, Faction faction, IntVec3 foundCell,
            IHaulDestination current, ICollection<Thing> skip, out Building_WarehubTerminal best)
        {
            best = null;
            if (t == null || map == null || !foundCell.IsValid || !(current is ISlotGroupParent parent))
                return false;
            IReadOnlyList<Building_WarehubTerminal> terminals = Building_WarehubTerminal.SpawnedOn(map);
            if (terminals.Count == 0)
                return false;
            StoragePriority priority = parent.GetStoreSettings().Priority;
            IntVec3 from = t.SpawnedOrAnyParentSpawned ? t.PositionHeld : carrier?.PositionHeld ?? IntVec3.Invalid;
            if (!from.IsValid)
                return false;
            // 有小人時比實際路程；沒有小人（只是問有沒有地方放）時用直線距離
            float bestDist = -1f;
            Faction user = carrier?.Faction ?? faction;
            foreach (Building_WarehubTerminal terminal in terminals)
            {
                if (terminal.Faction != user || terminal.GetStoreSettings().Priority != priority)
                    continue;
                if (skip != null && skip.Contains(terminal))
                    continue;
                if (carrier != null)
                {
                    if (!terminal.AllowsUser(carrier) || terminal.IsForbidden(carrier))
                        continue;
                }
                else if (terminal.IsForbidden(user))
                {
                    continue;
                }
                if (!terminal.Accepts(t))
                    continue;
                // 用 CanReserve 而不是 CanReserveNew：Pick Up And Haul 在小人背不動時，會在已經預約終端的情況下替剩下的部分再找一次
                if (carrier != null && (!carrier.CanReserve(terminal)
                    || !map.reachability.CanReach(from, terminal, PathEndMode.Touch, TraverseParms.For(carrier))))
                    continue;
                if (bestDist < 0f)
                    bestDist = carrier != null ? WarehubRoute.Cost(carrier, from, foundCell) : from.DistanceTo(foundCell);
                if (carrier != null && WarehubRoute.LowerBound(carrier, from, terminal.Position) >= bestDist)
                    continue;
                float dist = carrier != null ? WarehubRoute.Cost(carrier, from, terminal.Position) : from.DistanceTo(terminal.Position);
                if (dist >= bestDist)
                    continue;
                best = terminal;
                bestDist = dist;
            }
            return best != null;
        }
    }

    [HarmonyPatch(typeof(StoreUtility), nameof(StoreUtility.TryFindBestBetterStorageFor))]
    internal static class Patch_StoreUtility_TryFindBestBetterStorageFor
    {
        private static void Postfix(bool __result, Thing t, Pawn carrier, Map map, Faction faction, ref IntVec3 foundCell, ref IHaulDestination haulDestination)
        {
            if (!__result || !TerminalTieBreak.TryPreferTerminal(t, carrier, map, faction, foundCell, haulDestination, null, out Building_WarehubTerminal terminal))
                return;
            foundCell = IntVec3.Invalid;
            haulDestination = terminal;
        }
    }

    /// <summary>
    /// Pick Up And Haul 用自己的版本找儲存位置，套用同樣的判斷。
    /// 同一趟已經選過的終端（skipThings）不再選。
    /// </summary>
    internal static class Compat_PickUpAndHaul
    {
        private static FieldInfo skipThingsField;

        internal static bool Active { get; private set; }

        internal static void TryPatch(Harmony harmony)
        {
            Type type = AccessTools.TypeByName("PickUpAndHaul.WorkGiver_HaulToInventory");
            if (type == null)
                return;
            MethodInfo method = AccessTools.DeclaredMethod(type, "TryFindBestBetterStorageFor");
            skipThingsField = AccessTools.Field(type, "skipThings");
            string[] needed = { "t", "carrier", "map", "faction", "foundCell", "haulDestination", "innerInteractableThingOwner" };
            if (method == null || needed.Any(n => method.GetParameters().All(p => p.Name != n)))
            {
                Log.Warning("[RimWarehub] Pick Up And Haul has changed; pawns using it will not pick the closer wall terminal.");
                return;
            }
            harmony.Patch(method,
                prefix: new HarmonyMethod(typeof(Compat_PickUpAndHaul), nameof(Prefix)),
                postfix: new HarmonyMethod(typeof(Compat_PickUpAndHaul), nameof(Postfix)));
            Active = true;
        }

        private static HashSet<Thing> SkipThings => skipThingsField != null && skipThingsField.IsStatic ? skipThingsField.GetValue(null) as HashSet<Thing> : null;

        /// <summary>原方法會把「考慮過」的容器都加進 skipThings，所以先記下呼叫前就在裡面的終端。</summary>
        private static void Prefix(out List<Thing> __state)
        {
            __state = SkipThings?.Where(t => t is Building_WarehubTerminal).ToList();
        }

        private static void Postfix(bool __result, List<Thing> __state, Thing t, Pawn carrier, Map map, Faction faction,
            ref IntVec3 foundCell, ref IHaulDestination haulDestination, ref ThingOwner innerInteractableThingOwner)
        {
            if (!__result || !TerminalTieBreak.TryPreferTerminal(t, carrier, map, faction, foundCell, haulDestination, __state, out Building_WarehubTerminal terminal))
                return;
            // 原本選的格子這一趟沒有用到，還給其他物品
            foundCell = IntVec3.Invalid;
            haulDestination = terminal;
            innerInteractableThingOwner = terminal.TryGetInnerInteractableThingOwner();
            SkipThings?.Add(terminal);
        }
    }

    /// <summary>
    /// 多位小人可以同時使用同一座終端。原版要求同一目標的 maxPawns 一致、堆疊數加總不超過物品數，
    /// 所以終端的預約固定成 maxPawns 1000、stackCount 0。不被允許的單位種類預約失敗，會自動改去櫃子。
    /// </summary>
    internal static class TerminalReservation
    {
        internal const int MaxPawns = 1000;

        /// <summary>回傳 false = 不允許預約。</summary>
        internal static bool Apply(Pawn claimant, LocalTargetInfo target, ReservationLayerDef layer, ref int maxPawns, ref int stackCount)
        {
            if (layer != null || !(target.Thing is Building_WarehubTerminal terminal) || !terminal.Spawned)
                return true;
            bool allowed = terminal.AllowsUser(claimant);
            if (!allowed && !terminal.BeingRemoved)
                return false;
            maxPawns = MaxPawns;
            stackCount = 0;
            return true;
        }
    }

    [HarmonyPatch(typeof(ReservationManager), nameof(ReservationManager.CanReserve))]
    internal static class Patch_ReservationManager_CanReserve
    {
        private static bool Prefix(Pawn claimant, LocalTargetInfo target, ReservationLayerDef layer, ref int maxPawns, ref int stackCount, ref bool __result)
        {
            if (TerminalReservation.Apply(claimant, target, layer, ref maxPawns, ref stackCount))
                return true;
            __result = false;
            return false;
        }
    }

    [HarmonyPatch(typeof(ReservationManager), nameof(ReservationManager.Reserve))]
    internal static class Patch_ReservationManager_Reserve
    {
        private static bool Prefix(Pawn claimant, LocalTargetInfo target, ReservationLayerDef layer, ref int maxPawns, ref int stackCount, ref bool __result)
        {
            if (TerminalReservation.Apply(claimant, target, layer, ref maxPawns, ref stackCount))
                return true;
            __result = false;
            return false;
        }
    }
}
