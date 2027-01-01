using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimWarehub
{
    /// <summary>多選時合併成一顆、只執行一次的按鈕。</summary>
    public class Command_WarehubGrouped : Command_Action
    {
        public override bool InheritInteractionsFrom(Gizmo other) => false;
    }

    public static class WarehubNetworkUtility
    {
        /// <summary>涵蓋這張地圖的網路，包含離線的。</summary>
        public static IEnumerable<Building_WarehubController> NetworksOnMap(Map map)
        {
            WarehubNetworkManager manager = WarehubNetworkManager.Instance;
            return manager == null
                ? Enumerable.Empty<Building_WarehubController>()
                : manager.Controllers.Where(c => c.Spawned && c.Faction == Faction.OfPlayer && manager.Reaches(c, map));
        }

        // ───────── 連結 ─────────

        /// <summary>「連結網路」按鈕。多選時一次套用到所有選取的裝置。</summary>
        public static Command LinkCommand(IWarehubNetworkMember member)
        {
            return new Command_WarehubGrouped
            {
                defaultLabel = "RimWarehub_LinkNetwork".Translate(),
                defaultDesc = "RimWarehub_LinkNetworkDesc".Translate(),
                icon = WarehubTextures.Link,
                action = () =>
                {
                    List<IWarehubNetworkMember> members = Find.Selector.SelectedObjectsListForReading.OfType<IWarehubNetworkMember>()
                        .Where(m => (m as Thing)?.Faction == Faction.OfPlayer).ToList();
                    if (!members.Contains(member))
                        members.Add(member);
                    Find.WindowStack.Add(new FloatMenu(LinkOptions(members)));
                }
            };
        }

        public static List<FloatMenuOption> LinkOptions(List<IWarehubNetworkMember> members)
        {
            WarehubNetworkManager manager = WarehubNetworkManager.Instance;
            var options = new List<FloatMenuOption>();
            Map map = members.OfType<Thing>().Select(t => t.MapHeld).FirstOrDefault(m => m != null);
            foreach (Building_WarehubController controller in NetworksOnMap(map))
            {
                Building_WarehubController target = controller;
                string label = target.IsOnline ? target.NetworkName : (string)"RimWarehub_NetworkOffline".Translate(target.NetworkName);
                options.Add(new FloatMenuOption(label, () =>
                {
                    foreach (IWarehubNetworkMember m in members)
                    {
                        if (target.Spawned && m is Thing thing && manager.Reaches(target, thing.MapHeld))
                            m.NetworkId = target.NetworkId;
                    }
                }));
            }
            if (options.Count == 0)
                options.Add(new FloatMenuOption("RimWarehub_NoNetworks".Translate(), null));
            if (members.Any(m => manager.NetworkOf(m, m.NetworkId, true) != null))
            {
                options.Add(new FloatMenuOption("RimWarehub_Unlink".Translate(), () =>
                {
                    foreach (IWarehubNetworkMember m in members)
                        m.NetworkId = 0;
                }));
            }
            return options;
        }

        /// <summary>成員資訊欄的網路那一行。</summary>
        public static string MemberInspectLine(IWarehubNetworkMember member)
        {
            Building_WarehubController controller = WarehubNetworkManager.Instance?.NetworkOf(member, member.NetworkId, true);
            if (controller == null)
                return "RimWarehub_NotLinked".Translate();
            return controller.IsOnline
                ? "RimWarehub_LinkedTo".Translate(controller.NetworkName)
                : "RimWarehub_NetworkOffline".Translate(controller.NetworkName);
        }

        /// <summary>選取成員時，畫出到控制器的連線。</summary>
        public static void DrawLinkLine(IWarehubNetworkMember member)
        {
            if (!(member is Thing thing) || !thing.Spawned)
                return;
            Building_WarehubController controller = WarehubNetworkManager.Instance?.NetworkOf(member, member.NetworkId, true);
            if (controller != null && controller.Map == thing.Map)
                GenDraw.DrawLineBetween(thing.TrueCenter(), controller.TrueCenter());
        }

        // ───────── 取出 ─────────

        private static List<Thing> Matching(int networkId, WarehubEntryKey key, Map preferMap, IntVec3 near)
        {
            return (WarehubNetworkManager.Instance?.ThingsOf(networkId) ?? Enumerable.Empty<Thing>())
                .Where(key.Matches)
                .OrderBy(t => t.Map == preferMap ? 0 : 1)
                .ThenBy(t => t.Map == preferMap && near.IsValid ? t.Position.DistanceToSquared(near) : 0)
                .ToList();
        }

        /// <summary>
        /// 從網路取出物品，放在 dropCell 附近（不放到櫃子上）。同一張地圖、離放置點近的櫃子優先。回傳實際取出的數量。
        /// </summary>
        public static int Extract(int networkId, WarehubEntryKey key, int count, Map map, IntVec3 dropCell, bool forbid, List<Thing> placed = null)
        {
            int taken = 0;
            foreach (Thing thing in Matching(networkId, key, map, dropCell))
            {
                if (taken >= count)
                    break;
                Building_WarehubStorage home = WarehubUtility.WarehubAt(thing.Position, thing.Map);
                int wanted = Mathf.Min(count - taken, thing.stackCount);
                Thing piece = thing.SplitOff(wanted);
                int left = PlaceNear(piece, dropCell, map, forbid, placed);
                taken += wanted - left;
                if (left > 0)
                {
                    ReturnTo(home, piece);
                    break;
                }
            }
            WarehubNetworkManager.Instance?.SetSpacesDirty();
            return taken;
        }

        /// <summary>
        /// （1.2）取出直接放進容器，並解除禁止。容器收不下的放回原來的櫃子並停止。不檢查重量。回傳實際放進去的數量。
        /// </summary>
        public static int ExtractTo(int networkId, WarehubEntryKey key, int count, ThingOwner destination, Map preferMap = null)
        {
            if (destination == null)
                return 0;
            int taken = 0;
            foreach (Thing thing in Matching(networkId, key, preferMap, IntVec3.Invalid))
            {
                if (taken >= count)
                    break;
                int wanted = Mathf.Min(count - taken, thing.stackCount);
                int accepted = Mathf.Min(wanted, destination.GetCountCanAccept(thing));
                if (accepted <= 0)
                    break;
                Building_WarehubStorage home = WarehubUtility.WarehubAt(thing.Position, thing.Map);
                Thing piece = thing.SplitOff(accepted);
                piece.SetForbidden(false, false);
                int before = piece.stackCount;
                if (destination.TryAdd(piece))
                {
                    taken += before;
                }
                else
                {
                    // 可能只有一部分併進容器內的堆疊
                    int left = piece.Destroyed ? 0 : piece.stackCount;
                    taken += before - left;
                    if (left > 0)
                    {
                        ReturnTo(home, piece);
                        break;
                    }
                }
                if (accepted < wanted)
                    break;
            }
            WarehubNetworkManager.Instance?.SetSpacesDirty();
            return taken;
        }

        /// <summary>放在附近的地上，不放到櫃子上。回傳放不下的數量。</summary>
        internal static int PlaceNear(Thing thing, IntVec3 cell, Map map, bool forbid, List<Thing> placed)
        {
            var results = new List<Thing>();
            bool done = GenPlace.TryPlaceThing(thing, cell, map, ThingPlaceMode.Near,
                (Thing t, int _) =>
                {
                    if (!results.Contains(t))
                        results.Add(t);
                },
                c => WarehubUtility.WarehubAt(c, map) == null);
            foreach (Thing t in results)
            {
                if (!t.Destroyed)
                    t.SetForbidden(forbid, false);
            }
            placed?.AddRange(results);
            return done || thing.Destroyed || thing.Spawned ? 0 : thing.stackCount;
        }

        /// <summary>把取出後放不下的物品放回原來的櫃子；櫃子不見了就放在地上。</summary>
        private static void ReturnTo(Building_WarehubStorage home, Thing thing)
        {
            if (thing.Destroyed || thing.Spawned || home == null || !home.Spawned)
                return;
            foreach (IntVec3 cell in home.AllSlotCellsList())
            {
                if (GenPlace.TryPlaceThing(thing, cell, home.Map, ThingPlaceMode.Direct))
                    return;
            }
            GenPlace.TryPlaceThing(thing, home.Position, home.Map, ThingPlaceMode.Near);
        }
    }
}
