using System;
using HarmonyLib;
using Verse;

namespace RimWarehub
{
    /// <summary>模組進入點：套用 Harmony 補丁。會碰到其他模組類別的補丁不在這裡套用（見 HideItemsLatePatches）。</summary>
    public class RimWarehubMod : Mod
    {
        public const string HarmonyId = "MatchaNeko.RimWarehub";

        public static Harmony Harmony { get; private set; }

        public RimWarehubMod(ModContentPack content) : base(content)
        {
            Harmony = new Harmony(HarmonyId);
            Harmony.PatchAll(typeof(RimWarehubMod).Assembly);
            Compat_PickUpAndHaul.TryPatch(Harmony);
        }
    }
}
