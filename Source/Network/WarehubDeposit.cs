using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace RimWarehub
{
    /// <summary>把物品存入網路：先補同種未滿的堆疊，再放到第一個可以放的格子。</summary>
    public static class WarehubDeposit
    {
        /// <summary>收這個物品的櫃子，順序：儲存優先度高、同一張地圖、距離近。</summary>
        public static List<Building_WarehubStorage> OrderedStorages(int networkId, Thing thing, Map sourceMap, IntVec3 sourcePos)
        {
            WarehubNetworkManager manager = WarehubNetworkManager.Instance;
            if (manager == null)
                return new List<Building_WarehubStorage>();
            return manager.StoragesOf(networkId)
                .Where(s => s.Accepts(thing))
                .OrderByDescending(s => (int)s.GetStoreSettings().Priority)
                .ThenBy(s => s.Map == sourceMap ? 0 : 1)
                .ThenBy(s => s.Map == sourceMap && sourcePos.IsValid ? s.Position.DistanceToSquared(sourcePos) : 0)
                .ToList();
        }

        /// <summary>網路裡有沒有地方可以放（至少放一部分）。搬運掃描時會大量呼叫，所以只查還有空位的櫃子。</summary>
        public static bool CanDeposit(int networkId, Thing thing, Map sourceMap = null, IntVec3 sourcePos = default)
        {
            WarehubNetworkManager manager = WarehubNetworkManager.Instance;
            return manager != null && thing != null && manager.IsOnline(networkId) && manager.SpaceOf(networkId).CanDeposit(thing);
        }

        internal static bool HasRoomFor(Building_WarehubStorage storage, Thing thing)
        {
            if (!storage.Accepts(thing))
                return false;
            List<IntVec3> cells = storage.AllSlotCellsList();
            for (int i = 0; i < cells.Count; i++)
            {
                if (IsOpenCell(cells[i], storage.Map, thing))
                    return true;
            }
            return false;
        }

        /// <summary>
        /// 只看放不放得下，不看有沒有人預約：櫃子只有一兩格，有人正要直接搬東西過去時整格都會被預約，
        /// 傳陣營的話終端就會以為櫃子不能放。派系傳 null 時原版不檢查預約。
        /// </summary>
        private static bool IsOpenCell(IntVec3 cell, Map map, Thing thing) => StoreUtility.IsGoodStoreCell(cell, map, thing, null, null);

        /// <summary>
        /// 存入網路，回傳存進去的數量。物品可以在地圖上、在容器裡（1.2，例如旅隊背包）或還沒放到任何地方；
        /// 放不下的留在原處。旅隊在世界地圖上時 sourceMap 傳 null。
        /// </summary>
        public static int Deposit(int networkId, Thing thing, Map sourceMap, IntVec3 sourcePos)
        {
            if (thing == null || thing.Destroyed || thing.stackCount <= 0)
                return 0;
            int initial = thing.stackCount;
            List<Building_WarehubStorage> storages = OrderedStorages(networkId, thing, sourceMap, sourcePos);
            if (storages.Count == 0)
                return 0;

            foreach (Building_WarehubStorage storage in storages)
            {
                foreach (Thing held in storage.StoredThings.Where(h => h.def == thing.def && h != thing && h.stackCount < h.def.stackLimit).ToList())
                {
                    if (!held.CanStackWith(thing))
                        continue;
                    // 完全吸收時原版會銷毀來源，並自己從容器移除
                    bool absorbed = held.TryAbsorbStack(thing, true);
                    // 併入堆疊時原版不會通知櫃子
                    WarehubNetworkManager.Instance.SpaceOf(networkId).Received();
                    if (absorbed)
                        return initial;
                }
            }

            foreach (Building_WarehubStorage storage in storages)
            {
                foreach (IntVec3 cell in storage.AllSlotCellsList())
                {
                    while (IsOpenCell(cell, storage.Map, thing))
                    {
                        int before = thing.stackCount;
                        if (PlaceInCell(thing, cell, storage.Map))
                            return initial;
                        if (thing.stackCount >= before)
                            break;
                    }
                }
            }
            return initial - thing.stackCount;
        }

        /// <summary>放進櫃子的格子。整疊都放進去時回傳 true；沒放完的物品會回到原本的地方。</summary>
        private static bool PlaceInCell(Thing thing, IntVec3 cell, Map map)
        {
            // 已生成的物品 holdingOwner 是地圖的容器，要先看 Spawned
            Map oldMap = null;
            IntVec3 oldPos = default;
            ThingOwner oldOwner = null;
            if (thing.Spawned)
            {
                oldMap = thing.Map;
                oldPos = thing.Position;
                thing.DeSpawn();
            }
            else if (thing.holdingOwner != null)
            {
                oldOwner = thing.holdingOwner;
                oldOwner.Remove(thing);
            }

            bool done = GenPlace.TryPlaceThing(thing, cell, map, ThingPlaceMode.Direct,
                (Thing placed, int _) => placed.SetForbidden(false, false));
            if (done || thing.Destroyed || thing.Spawned)
                return true;

            if (oldOwner != null)
                oldOwner.TryAdd(thing, false);
            else if (oldMap != null)
                GenSpawn.Spawn(thing, oldPos, oldMap);
            return false;
        }

        /// <summary>把多個物品存入網路，回傳存進去的總數量。</summary>
        public static int DepositAll(int networkId, IEnumerable<Thing> things, Map sourceMap, IntVec3 sourcePos)
        {
            int total = 0;
            foreach (Thing thing in things.ToList())
                total += Deposit(networkId, thing, sourceMap, sourcePos);
            return total;
        }
    }
}
