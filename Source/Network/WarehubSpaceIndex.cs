using System.Collections.Generic;
using RimWorld;
using Verse;

namespace RimWarehub
{
    /// <summary>
    /// 一個網路裡還有空位的櫃子，加上這個 tick 已經問過的答案。
    /// 原版搬運掃描會替每件物品問每座終端「收不收」，沒有這份紀錄時每問一次都要查完所有櫃子。
    /// <para>只記「確定全滿」：全滿的櫃子跳過，其餘照樣用原版規則逐座檢查，所以選到的櫃子和直接全部檢查一樣。</para>
    /// <para>櫃內的堆疊被拿走一部分時原版不會通知，所以全滿的紀錄最多留 <see cref="RefreshTicks"/>；晚一點發現空位只會讓搬運晚一點開始。</para>
    /// </summary>
    internal class WarehubSpaceIndex
    {
        internal const int RefreshTicks = 120;

        private readonly int networkId;
        private readonly List<Building_WarehubStorage> open = new List<Building_WarehubStorage>();
        private readonly Dictionary<int, bool> answers = new Dictionary<int, bool>();
        private int builtTick = int.MinValue;
        private int answersTick = -1;
        private bool dirty = true;

        internal int OpenCount => open.Count;

        internal WarehubSpaceIndex(int networkId)
        {
            this.networkId = networkId;
        }

        /// <summary>成員、地圖範圍或容量變了，下次詢問時重新整理。</summary>
        internal void SetDirty()
        {
            dirty = true;
            answers.Clear();
        }

        /// <summary>櫃子收到東西：可能剛好滿了，留到詢問時再確認。</summary>
        internal void Received() => answers.Clear();

        /// <summary>櫃子少了東西，一定有空位。</summary>
        internal void Lost(Building_WarehubStorage storage)
        {
            answers.Clear();
            if (!dirty && !open.Contains(storage))
                open.Add(storage);
        }

        internal bool CanDeposit(Thing thing)
        {
            int now = Find.TickManager.TicksGame;
            if (dirty || now - builtTick >= RefreshTicks || now < builtTick)
                Rebuild(now);
            if (answersTick != now)
            {
                answers.Clear();
                answersTick = now;
            }
            if (answers.TryGetValue(thing.thingIDNumber, out bool known))
                return known;
            bool result = Search(thing);
            answers[thing.thingIDNumber] = result;
            return result;
        }

        private void Rebuild(int now)
        {
            dirty = false;
            builtTick = now;
            answers.Clear();
            open.Clear();
            foreach (Building_WarehubStorage storage in WarehubNetworkManager.Instance.StoragesOf(networkId))
            {
                if (!IsFull(storage))
                    open.Add(storage);
            }
        }

        private bool Search(Thing thing)
        {
            for (int i = open.Count - 1; i >= 0; i--)
            {
                Building_WarehubStorage storage = open[i];
                if (!storage.Spawned || IsFull(storage))
                {
                    // 順序不影響答案，和最後一座對調再移除最快
                    open[i] = open[open.Count - 1];
                    open.RemoveAt(open.Count - 1);
                    continue;
                }
                if (WarehubDeposit.HasRoomFor(storage, thing))
                    return true;
            }
            return false;
        }

        /// <summary>每一格都放滿，而且沒有任何一疊還能再補。</summary>
        private static bool IsFull(Building_WarehubStorage storage)
        {
            Map map = storage.Map;
            List<IntVec3> cells = storage.AllSlotCellsList();
            for (int i = 0; i < cells.Count; i++)
            {
                List<Thing> things = map.thingGrid.ThingsListAtFast(cells[i]);
                int items = 0;
                for (int j = 0; j < things.Count; j++)
                {
                    Thing thing = things[j];
                    if (thing.def.category != ThingCategory.Item)
                        continue;
                    if (thing.stackCount < thing.def.stackLimit)
                        return false;
                    items++;
                }
                if (items < storage.MaxItemsInCell)
                    return false;
            }
            return true;
        }
    }
}
