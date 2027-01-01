using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using Verse;

namespace RimWarehub
{
    /// <summary>
    /// 櫃子靠顏色分辨種類，所以不讓建材把整座染色（鋼鐵會染成深灰）。
    /// 用原版的「每種建材指定顏色」，地圖上和建造圖示都會照圖檔的顏色畫，其他模組的建材也一樣；玩家仍然可以上漆。
    /// </summary>
    [StaticConstructorOnStartup]
    internal static class WarehubStuffColor
    {
        static WarehubStuffColor()
        {
            ModContentPack content = LoadedModManager.GetMod<RimWarehubMod>()?.Content;
            var white = new List<ColorForStuff>();
            foreach (ThingDef stuff in DefDatabase<ThingDef>.AllDefs)
            {
                if (!stuff.IsStuff)
                    continue;
                var entry = new ColorForStuff();
                Traverse.Create(entry).Field("stuff").SetValue(stuff);
                Traverse.Create(entry).Field("color").SetValue(Color.white);
                white.Add(entry);
            }
            foreach (ThingDef def in DefDatabase<ThingDef>.AllDefs)
            {
                if (def.modContentPack == content && content != null && def.MadeFromStuff && def.colorPerStuff.NullOrEmpty())
                    def.colorPerStuff = white;
            }
        }
    }
}
