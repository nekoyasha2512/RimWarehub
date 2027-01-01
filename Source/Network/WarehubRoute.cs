using System.Collections.Generic;
using UnityEngine;
using Verse;
using Verse.AI;

namespace RimWarehub
{
    /// <summary>用原版尋路算出的實際路程（會繞牆、走門）。同一位小人的同一段路短時間內只算一次。</summary>
    public static class WarehubRoute
    {
        private const int CacheTicks = 600;
        private const int CacheLimit = 4000;
        private static readonly Dictionary<(int pawn, int map, IntVec3 from, IntVec3 to), (float cost, int tick)> cache =
            new Dictionary<(int, int, IntVec3, IntVec3), (float, int)>();

        /// <summary>除錯計數，不存檔。</summary>
        public static int pathsSearched;

        internal static void ClearCache() => cache.Clear();

        /// <summary>直線走過去的成本，不可能比這個更少；已經比不過時就不用尋路。</summary>
        public static float LowerBound(Pawn pawn, IntVec3 from, IntVec3 to) => from.DistanceTo(to) * Mathf.Min(13f, pawn.TicksPerMoveCardinal);

        /// <summary>從 from 走到 to 旁邊的成本；走不到時是無限大。</summary>
        public static float Cost(Pawn pawn, IntVec3 from, IntVec3 to)
        {
            if (from == to || from.AdjacentTo8WayOrInside(to) && GenSight.LineOfSight(from, to, pawn.Map))
                return LowerBound(pawn, from, to);
            int now = Find.TickManager.TicksGame;
            var key = (pawn.thingIDNumber, pawn.Map.uniqueID, from, to);
            if (cache.TryGetValue(key, out (float cost, int tick) hit) && now >= hit.tick && now - hit.tick < CacheTicks)
                return hit.cost;
            float cost;
            pathsSearched++;
            using (PawnPath path = pawn.Map.pathFinder.FindPathNow(from, to, pawn, null, PathEndMode.Touch))
                cost = path.Found ? Mathf.Max(path.TotalCost, LowerBound(pawn, from, to)) : float.PositiveInfinity;
            if (cache.Count >= CacheLimit)
                cache.Clear();
            cache[key] = (cost, now);
            return cost;
        }
    }
}
