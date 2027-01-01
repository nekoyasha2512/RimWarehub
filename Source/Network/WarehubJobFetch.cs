using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace RimWarehub
{
    [DefOf]
    public static class WarehubJobDefOf
    {
        public static JobDef RimWarehub_FetchFromTerminal;

        static WarehubJobDefOf()
        {
            DefOfHelper.EnsureInitializedInCtor(typeof(WarehubJobDefOf));
        }
    }

    /// <summary>
    /// 小人要用的東西在網路的櫃子裡、而且經由終端比較近時，先走到終端拿，再繼續原本的工作。
    /// 要拿什麼、拿多少都由原版決定，這裡只換拿的地點。走到終端才真的取出，掃描工作與右鍵選單都不會有副作用。
    /// 做法和原版的「順路搬運」相同：原本的工作排在佇列最前面，先做取用。
    /// 工作台的材料由 <see cref="WarehubFetch"/> 處理。
    /// </summary>
    public static class WarehubJobFetch
    {
        /// <summary>取出時停留的時間，也算進路程比較：一樣近時直接去櫃子。</summary>
        internal const int WaitTicks = 30;

        /// <summary>除錯計數，不存檔。</summary>
        public static int fetched;
        /// <summary>測試用：誰為了哪個工作取出了什麼。</summary>
        internal static Action<Pawn, Job, Thing> onFetched;

        private class Rule
        {
            public Type driver;
            public TargetIndex item;
            public TargetIndex dest;
            /// <summary>需要的數量；null = 看工作的 count。有些原版工作要到拿東西時才決定數量。</summary>
            public Func<Pawn, Job, int> count;
        }

        private static readonly List<Rule> rules = new List<Rule>
        {
            new Rule { driver = typeof(JobDriver_Ingest), item = TargetIndex.A },
            new Rule { driver = typeof(JobDriver_TakeInventory), item = TargetIndex.A },
            new Rule { driver = typeof(JobDriver_TakeCountToInventory), item = TargetIndex.A },
            new Rule { driver = typeof(JobDriver_Wear), item = TargetIndex.A, count = (p, j) => 1 },
            new Rule { driver = typeof(JobDriver_Equip), item = TargetIndex.A, count = (p, j) => 1 },
            new Rule { driver = typeof(JobDriver_TendPatient), item = TargetIndex.B, dest = TargetIndex.A,
                count = (p, j) => j.targetA.Thing is Pawn patient ? Medicine.GetMedicineCountToFullyHeal(patient) : 1 },
            new Rule { driver = typeof(JobDriver_Refuel), item = TargetIndex.B, dest = TargetIndex.A,
                count = (p, j) => j.targetA.Thing?.TryGetComp<CompRefuelable>()?.GetFuelCountToFullyRefuel() ?? 1 },
            new Rule { driver = typeof(JobDriver_FoodFeedPatient), item = TargetIndex.A, dest = TargetIndex.B },
            new Rule { driver = typeof(JobDriver_FoodDeliver), item = TargetIndex.A, dest = TargetIndex.B },
            new Rule { driver = typeof(JobDriver_HaulToContainer), item = TargetIndex.A, dest = TargetIndex.B },
        };

        /// <summary>每位小人上一個改派過的工作：取用失敗後照原版去櫃子，不重複改派。</summary>
        private static readonly Dictionary<int, int> lastRouted = new Dictionary<int, int>();

        private static Rule RuleFor(Job job)
        {
            Type driver = job.def.driverClass;
            for (int i = 0; i < rules.Count; i++)
            {
                if (rules[i].driver.IsAssignableFrom(driver))
                    return rules[i];
            }
            return null;
        }

        internal static Job TryMakeFetchJob(Pawn pawn, Job job)
        {
            if (pawn?.Map == null || job == null || pawn.Faction == null || Building_WarehubTerminal.SpawnedOn(pawn.Map).Count == 0)
                return null;
            Rule rule = RuleFor(job);
            if (rule == null || pawn.Drafted || pawn.Downed || pawn.InMentalState || pawn.carryTracker?.CarriedThing != null)
                return null;
            Thing item = job.GetTarget(rule.item).Thing;
            if (item == null || !item.Spawned || item.Map != pawn.Map || item.def.category != ThingCategory.Item)
                return null;
            Building_WarehubStorage storage = WarehubUtility.WarehubAt(item.Position, item.Map);
            if (storage == null || WarehubNetworkManager.Instance?.NetworkOf(storage, storage.NetworkId) == null)
                return null;
            if (lastRouted.TryGetValue(pawn.thingIDNumber, out int last) && last == job.loadID)
                return null;
            IntVec3 dest = rule.dest == TargetIndex.None ? IntVec3.Invalid : job.GetTarget(rule.dest).Thing?.PositionHeld ?? IntVec3.Invalid;
            Building_WarehubTerminal terminal = BestTerminal(pawn, item, storage.NetworkId, dest, WaitTicks);
            if (terminal == null)
                return null;
            lastRouted[pawn.thingIDNumber] = job.loadID;
            Job fetch = JobMaker.MakeJob(WarehubJobDefOf.RimWarehub_FetchFromTerminal, item, terminal);
            int count = rule.count != null ? rule.count(pawn, job) : job.count;
            // 要拿在手上送去別處的，不超過一次拿得動的量
            if (rule.dest != TargetIndex.None)
                count = Mathf.Min(count, pawn.carryTracker.MaxStackSpaceEver(item.def));
            fetch.count = Mathf.Max(1, count);
            fetch.playerForced = job.playerForced;
            return fetch;
        }

        /// <summary>「小人→終端→目的地」的實際路程比「小人→櫃子→目的地」短的終端裡最近的一座；沒有就回傳 null。</summary>
        internal static Building_WarehubTerminal BestTerminal(Pawn pawn, Thing item, int networkId, IntVec3 dest, float extraCost)
        {
            List<Building_WarehubTerminal> usable = null;
            foreach (Building_WarehubTerminal terminal in Building_WarehubTerminal.SpawnedOn(pawn.Map))
            {
                if (terminal.NetworkId != networkId || terminal.Faction != pawn.Faction || !terminal.AllowsUser(pawn))
                    continue;
                if (!terminal.HaulDestinationEnabled || !terminal.CanExtract || terminal.IsForbidden(pawn) || !pawn.CanReach(terminal, PathEndMode.Touch, Danger.Some))
                    continue;
                (usable ?? (usable = new List<Building_WarehubTerminal>())).Add(terminal);
            }
            if (usable == null)
                return null;
            Building_WarehubTerminal best = null;
            float bestCost = Via(pawn, item.Position, dest);
            foreach (Building_WarehubTerminal terminal in usable.OrderBy(t => ViaLowerBound(pawn, t.Position, dest)))
            {
                if (ViaLowerBound(pawn, terminal.Position, dest) + extraCost >= bestCost)
                    break;
                float cost = Via(pawn, terminal.Position, dest) + extraCost;
                if (cost >= bestCost)
                    continue;
                best = terminal;
                bestCost = cost;
            }
            return best;
        }

        private static float Via(Pawn pawn, IntVec3 via, IntVec3 dest)
        {
            float cost = WarehubRoute.Cost(pawn, pawn.Position, via);
            return dest.IsValid ? cost + WarehubRoute.Cost(pawn, via, dest) : cost;
        }

        private static float ViaLowerBound(Pawn pawn, IntVec3 via, IntVec3 dest)
        {
            float cost = WarehubRoute.LowerBound(pawn, pawn.Position, via);
            return dest.IsValid ? cost + WarehubRoute.LowerBound(pawn, via, dest) : cost;
        }

        /// <summary>小人已經在終端旁：取出需要的數量，並把等著的工作改成用取出的那一份。</summary>
        internal static bool Complete(Pawn pawn, Building_WarehubTerminal terminal, Thing item, int count)
        {
            Job next = pawn.jobs.jobQueue.FirstOrDefault(q => RuleFor(q.job) is Rule r && q.job.GetTarget(r.item).Thing == item)?.job;
            if (next == null || !item.Spawned || !terminal.HaulDestinationEnabled || !terminal.CanExtract || !terminal.AllowsUser(pawn))
                return false;
            Building_WarehubStorage storage = WarehubUtility.WarehubAt(item.Position, item.Map);
            if (storage == null || storage.NetworkId != terminal.NetworkId)
                return false;
            Rule rule = RuleFor(next);
            if (!terminal.Dispense(item, Mathf.Min(count, item.stackCount), pawn, out Thing piece))
                return false;
            if (piece != item)
                pawn.Map.reservationManager.Release(item, pawn, next);
            next.SetTarget(rule.item, piece);
            GatherQueue(pawn, terminal, next, rule, piece, count);
            // 下一個工作要隔一小段時間才開始，先預約起來，免得被別人當成地上的雜物搬走
            pawn.Reserve(piece, next, 1, -1, null, false);
            fetched++;
            onFetched?.Invoke(pawn, next, piece);
            return true;
        }

        /// <summary>送建材時原版會順便拿旁邊的幾疊補足數量，同一個網路裡的一起取出。</summary>
        private static void GatherQueue(Pawn pawn, Building_WarehubTerminal terminal, Job job, Rule rule, Thing piece, int count)
        {
            List<LocalTargetInfo> queue = job.GetTargetQueue(rule.item);
            for (int i = queue.Count - 1; i >= 0; i--)
            {
                int missing = Mathf.Min(count, piece.def.stackLimit) - piece.stackCount;
                Thing other = queue[i].Thing;
                if (missing <= 0 || other == null || !other.Spawned || other == piece || !piece.CanStackWith(other))
                    continue;
                if (WarehubUtility.WarehubAt(other.Position, other.Map)?.NetworkId != terminal.NetworkId)
                    continue;
                pawn.Map.reservationManager.Release(other, pawn, job);
                piece.TryAbsorbStack(other.SplitOff(Mathf.Min(missing, other.stackCount)), true);
                queue.RemoveAt(i);
            }
        }
    }

    public class JobDriver_FetchFromTerminal : JobDriver
    {
        private Building_WarehubTerminal Terminal => job.GetTarget(TargetIndex.B).Thing as Building_WarehubTerminal;

        // 物品由排在後面的原本工作預約著；終端可以多人同時使用
        public override bool TryMakePreToilReservations(bool errorOnFailed) => true;

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedNullOrForbidden(TargetIndex.B);
            this.FailOnDespawnedOrNull(TargetIndex.A);
            this.FailOn(() => !Terminal.HaulDestinationEnabled || !Terminal.CanExtract || !Terminal.AllowsUser(pawn));
            yield return Toils_Goto.GotoThing(TargetIndex.B, PathEndMode.Touch);
            yield return Toils_General.Wait(WarehubJobFetch.WaitTicks, TargetIndex.B);
            Toil take = ToilMaker.MakeToil("WarehubTakeFromTerminal");
            take.initAction = () =>
            {
                if (!WarehubJobFetch.Complete(pawn, Terminal, job.GetTarget(TargetIndex.A).Thing, job.count))
                    EndJobWith(JobCondition.Incompletable);
            };
            take.defaultCompleteMode = ToilCompleteMode.Instant;
            yield return take;
        }
    }

    [HarmonyPatch(typeof(Pawn_JobTracker), "TryOpportunisticJob")]
    internal static class Patch_Pawn_JobTracker_TryOpportunisticJob
    {
        private static void Postfix(Pawn ___pawn, Job finalizerJob, Job job, ref Job __result)
        {
            if (__result == null && finalizerJob == null)
                __result = WarehubJobFetch.TryMakeFetchJob(___pawn, job);
        }
    }
}
