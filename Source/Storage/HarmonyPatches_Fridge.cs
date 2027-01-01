using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace RimWarehub
{
    [StaticConstructorOnStartup]
    internal static class FridgeTex
    {
        internal static readonly Texture2D ResetTex = ContentFinder<Texture2D>.Get("UI/Commands/TempReset");
    }

    /// <summary>
    /// 冰箱的調溫元件。原版「重置」固定回到 21°C，這裡改成回到 Def 的預設溫度；
    /// 也不顯示空調的耗電模式文字，因為冰箱不推熱。
    /// </summary>
    public class CompWarehubFridgeTemp : CompTempControl
    {
        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            string resetLabel = "CommandResetTemp".Translate();
            foreach (Gizmo gizmo in base.CompGetGizmosExtra())
            {
                if (gizmo is Command_Action command && command.defaultLabel == resetLabel)
                {
                    yield return new Command_Action
                    {
                        defaultLabel = resetLabel,
                        defaultDesc = "RimWarehub_FridgeResetTempDesc".Translate(Props.defaultTargetTemperature.ToStringTemperature("F0")),
                        icon = FridgeTex.ResetTex,
                        hotKey = KeyBindingDefOf.Misc1,
                        action = ResetTemperature
                    };
                    continue;
                }
                yield return gizmo;
            }
        }

        public void ResetTemperature()
        {
            TargetTemperature = Props.defaultTargetTemperature;
            SoundDefOf.Tick_Tiny.PlayOneShotOnCamera();
            ThrowCurrentTemperatureText();
        }

        public override string CompInspectStringExtra() => null;
    }

    /// <summary>冰箱只冷卻櫃內的物品，不影響房間溫度。</summary>
    [HarmonyPatch(typeof(Thing), nameof(Thing.AmbientTemperature), MethodType.Getter)]
    internal static class Patch_Thing_AmbientTemperature
    {
        private static void Postfix(Thing __instance, ref float __result)
        {
            if (__instance.def.category != ThingCategory.Item || !__instance.Spawned)
                return;
            Building_WarehubStorage storage = WarehubUtility.WarehubAt(__instance.Position, __instance.Map);
            if (storage != null && storage.IsCooling)
                __result = Mathf.Min(__result, storage.CoolTarget);
        }
    }

    /// <summary>冰箱的屍體總重上限。網路存入也走這個判斷。</summary>
    [HarmonyPatch(typeof(StoreUtility), nameof(StoreUtility.IsGoodStoreCell))]
    internal static class Patch_StoreUtility_IsGoodStoreCell
    {
        private static void Postfix(IntVec3 c, Map map, Thing t, ref bool __result)
        {
            if (!__result || !(t is Corpse))
                return;
            Building_WarehubStorage storage = WarehubUtility.WarehubAt(c, map);
            if (storage == null || storage.MaxCorpseMass <= 0f)
                return;
            // 本來就在這座櫃子裡的屍體不重複計算
            if (t.Spawned && WarehubUtility.WarehubAt(t.Position, t.Map) == storage)
                return;
            if (storage.StoredCorpseMass + t.GetStatValue(StatDefOf.Mass) * t.stackCount > storage.MaxCorpseMass)
                __result = false;
        }
    }
}
