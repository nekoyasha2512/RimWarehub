using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimWarehub
{
    /// <summary>不印櫃內物品。</summary>
    [HarmonyPatch(typeof(SectionLayer_ThingsGeneral), "TakePrintFrom")]
    internal static class Patch_SectionLayer_TakePrintFrom
    {
        private static bool Prefix(Thing t) => !WarehubUtility.IsHiddenInWarehub(t);
    }

    /// <summary>不能單獨點選櫃內物品，點到的是櫃子。</summary>
    [HarmonyPatch(typeof(ThingSelectionUtility), nameof(ThingSelectionUtility.SelectableByMapClick))]
    internal static class Patch_SelectableByMapClick
    {
        private static void Postfix(Thing t, ref bool __result)
        {
            if (__result && WarehubUtility.IsHiddenInWarehub(t))
                __result = false;
        }
    }

    /// <summary>不畫櫃內物品的禁止標記。</summary>
    [HarmonyPatch(typeof(OverlayDrawer), "RenderForbiddenOverlay")]
    internal static class Patch_OverlayDrawer_Forbidden
    {
        private static bool Prefix(Thing t) => !WarehubUtility.IsHiddenInWarehub(t);
    }

    [HarmonyPatch(typeof(OverlayDrawer), "RenderForbiddenBigOverlay")]
    internal static class Patch_OverlayDrawer_ForbiddenBig
    {
        private static bool Prefix(Thing t) => !WarehubUtility.IsHiddenInWarehub(t);
    }

    internal static class Patch_DynamicDraw
    {
        internal static bool Prefix(Thing __instance) => !WarehubUtility.IsHiddenInWarehub(__instance);
    }

    internal static class Patch_DrawGUIOverlay
    {
        internal static bool Prefix(Thing __instance) => !WarehubUtility.IsHiddenInWarehub(__instance);
    }

    /// <summary>
    /// 即時繪製與數量標籤的補丁要碰到所有物品類別，包含其他模組的。
    /// 在 Mod 建構子（背景執行緒）套用會讓那些類別提早初始化、在背景執行緒載入貼圖，所以延後到主執行緒。
    /// </summary>
    [StaticConstructorOnStartup]
    internal static class HideItemsLatePatches
    {
        internal static readonly List<MethodBase> Patched = new List<MethodBase>();

        static HideItemsLatePatches()
        {
            var itemClasses = new HashSet<Type>();
            foreach (ThingDef def in DefDatabase<ThingDef>.AllDefsListForReading)
            {
                if (def.category != ThingCategory.Item || def.thingClass == null)
                    continue;
                for (Type type = def.thingClass; type != null && typeof(Thing).IsAssignableFrom(type); type = type.BaseType)
                    itemClasses.Add(type);
            }
            itemClasses.Add(typeof(Thing));
            itemClasses.Add(typeof(ThingWithComps));

            var drawPrefix = new HarmonyMethod(typeof(Patch_DynamicDraw), nameof(Patch_DynamicDraw.Prefix));
            var guiPrefix = new HarmonyMethod(typeof(Patch_DrawGUIOverlay), nameof(Patch_DrawGUIOverlay.Prefix));
            foreach (Type type in itemClasses)
            {
                PatchDeclared(type, "DynamicDrawPhaseAt", drawPrefix);
                PatchDeclared(type, "DrawGUIOverlay", guiPrefix);
            }
        }

        private static void PatchDeclared(Type type, string name, HarmonyMethod prefix)
        {
            MethodInfo method = null;
            try
            {
                method = AccessTools.DeclaredMethod(type, name);
                if (method == null || method.IsAbstract || method.ContainsGenericParameters)
                    return;
                RimWarehubMod.Harmony.Patch(method, prefix: prefix);
                Patched.Add(method);
            }
            catch (Exception e)
            {
                Log.Warning("[RimWarehub] Could not patch " + type.FullName + "." + name + ": " + e.Message);
            }
        }
    }
}
