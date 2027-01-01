using HarmonyLib;
using Verse;

namespace RimWarehub
{
    /// <summary>櫃內物品不受傷害；櫃子本身照常受損。</summary>
    [HarmonyPatch(typeof(Thing), nameof(Thing.TakeDamage))]
    internal static class Patch_Thing_TakeDamage
    {
        [HarmonyPriority(Priority.High)]
        private static bool Prefix(Thing __instance, ref DamageWorker.DamageResult __result)
        {
            if (__instance.def.category != ThingCategory.Item || !__instance.Spawned)
                return true;
            Building_WarehubStorage storage = WarehubUtility.WarehubAt(__instance.Position, __instance.Map);
            if (storage == null || !storage.Ext.protectStoredItems)
                return true;
            __result = new DamageWorker.DamageResult();
            return false;
        }
    }
}
