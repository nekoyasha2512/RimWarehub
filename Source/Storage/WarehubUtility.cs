using Verse;

namespace RimWarehub
{
    public static class WarehubUtility
    {
        public static Building_WarehubStorage WarehubAt(IntVec3 cell, Map map)
        {
            return map != null && cell.InBounds(map) ? cell.GetEdifice(map) as Building_WarehubStorage : null;
        }

        /// <summary>物品是不是被櫃子藏起來（不畫、不能點選）。</summary>
        public static bool IsHiddenInWarehub(Thing t)
        {
            if (t == null || t.def.category != ThingCategory.Item || !t.Spawned)
                return false;
            Building_WarehubStorage storage = WarehubAt(t.Position, t.Map);
            return storage != null && storage.Ext.hideStoredItems;
        }
    }
}
