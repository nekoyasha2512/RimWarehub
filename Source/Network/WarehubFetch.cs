using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace RimWarehub
{
    /// <summary>
    /// 工作台取材料經由終端：材料在網路的櫃子裡、而且「小人→終端→工作台」比「小人→櫃子→工作台」的實際路程短時，
    /// 把需要的數量送到終端前方，再把工作的材料換成它。
    /// </summary>
    public static class WarehubFetch
    {
        /// <summary>除錯計數，不存檔。</summary>
        public static int fetchedViaTerminals;
        public static readonly HashSet<int> fetchedIds = new HashSet<int>();

        /// <summary>
        /// 只在工作真正開始時呼叫。原版在掃描工作與右鍵選單時也會產生工作（JobOnThing），那時不能移動物品。
        /// </summary>
        public static void RouteThroughTerminals(Pawn pawn, Job job)
        {
            if (pawn?.Map == null || job == null || job.targetQueueB.NullOrEmpty() || job.countQueue == null)
                return;
            Thing bench = job.GetTarget(TargetIndex.A).Thing;
            if (bench == null || !bench.Spawned || Building_WarehubTerminal.SpawnedOn(pawn.Map).Count == 0 || !pawn.CanReserve(bench))
                return;
            for (int i = 0; i < job.targetQueueB.Count && i < job.countQueue.Count; i++)
            {
                Thing thing = job.targetQueueB[i].Thing;
                int count = job.countQueue[i];
                if (thing == null || !thing.Spawned || thing.Map != pawn.Map || count <= 0)
                    continue;
                Building_WarehubStorage storage = WarehubUtility.WarehubAt(thing.Position, thing.Map);
                if (storage == null || WarehubNetworkManager.Instance.NetworkOf(storage, storage.NetworkId) == null)
                    continue;
                Building_WarehubTerminal terminal = WarehubJobFetch.BestTerminal(pawn, thing, storage.NetworkId, bench.Position, 0f);
                if (terminal == null || !pawn.CanReserve(thing))
                    continue;
                if (!terminal.Dispense(thing, Mathf.Min(count, thing.stackCount), pawn, out Thing dispensed))
                    continue;
                job.targetQueueB[i] = dispensed;
                fetchedViaTerminals++;
                fetchedIds.Add(dispensed.thingIDNumber);
            }
        }
    }

    /// <summary>
    /// 附加模組要攔截同一個方法時請用較高的 Harmony 優先度，處理完替換 targetQueueB；
    /// 本體只在裡面還有網路櫃子內的材料時才動作。
    /// </summary>
    [HarmonyPatch(typeof(JobDriver_DoBill), nameof(JobDriver_DoBill.TryMakePreToilReservations))]
    internal static class Patch_JobDriver_DoBill_Reservations
    {
        private static void Prefix(JobDriver_DoBill __instance)
        {
            WarehubFetch.RouteThroughTerminals(__instance.pawn, __instance.job);
        }
    }
}
