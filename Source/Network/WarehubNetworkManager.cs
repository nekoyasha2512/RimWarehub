using System;
using System.Collections.Generic;
using System.Linq;
using RimWarehub.API;
using RimWorld;
using Verse;

namespace RimWarehub
{
    /// <summary>可以連結到倉儲網路的裝置。附加模組的建築實作這個介面就能被連結。0 = 未連結。</summary>
    public interface IWarehubNetworkMember
    {
        int NetworkId { get; set; }
    }

    /// <summary>
    /// 網路登記處。一座控制器就是一個網路，成員只記網路編號；控制器不見了，成員就視為未連結。
    /// </summary>
    public class WarehubNetworkManager : GameComponent
    {
        public static WarehubNetworkManager Instance { get; private set; }

        private int nextNetworkId = 1;
        internal List<WarehubReplaceRecord> replaceRecords = new List<WarehubReplaceRecord>();
        private readonly List<Building_WarehubController> controllers = new List<Building_WarehubController>();

        /// <summary>不在 DefDatabase 裡的成員 Def，只給自動測試用。</summary>
        internal static readonly HashSet<ThingDef> ExtraMemberDefs = new HashSet<ThingDef>();

        private static readonly List<ThingDef> memberDefs = new List<ThingDef>();
        private static int memberDefsCount = -1;

        public WarehubNetworkManager(Game game)
        {
            Instance = this;
            Building_WarehubTerminal.ClearSpawned();
            RimWarehubAPI.ClearMapCache();
            WarehubFilterRules.EnsureCurrent();
        }

        // ───────── 編號 ─────────

        public int PeekNextNetworkId => nextNetworkId;

        public int NewNetworkId() => nextNetworkId++;

        // ───────── 控制器 ─────────

        public IReadOnlyList<Building_WarehubController> Controllers => controllers;

        internal void Register(Building_WarehubController controller)
        {
            if (!controllers.Contains(controller))
                controllers.Add(controller);
            RimWarehubAPI.ClearMapCache();
        }

        internal void Deregister(Building_WarehubController controller)
        {
            controllers.Remove(controller);
            RimWarehubAPI.ClearMapCache();
        }

        /// <summary>網路的控制器，離線的也會回傳；沒有控制器時是 null。</summary>
        public Building_WarehubController GetNetwork(int id)
        {
            if (id <= 0)
                return null;
            for (int i = 0; i < controllers.Count; i++)
            {
                if (controllers[i].NetworkId == id && controllers[i].Spawned)
                    return controllers[i];
            }
            return null;
        }

        public bool IsOnline(int id) => GetNetwork(id)?.IsOnline ?? false;

        // ───────── 地圖 ─────────

        /// <summary>網路涵蓋的地圖，控制器所在地圖在第一個。</summary>
        public IEnumerable<Map> NetworkMaps(int id)
        {
            Building_WarehubController controller = GetNetwork(id);
            if (controller == null)
                yield break;
            yield return controller.Map;
            if (!RimWarehubAPI.HasNetworkMapProviders)
                yield break;
            List<Map> extra = RimWarehubAPI.ExtraNetworkMaps(controller);
            for (int i = 0; i < extra.Count; i++)
            {
                if (Find.Maps.Contains(extra[i]))
                    yield return extra[i];
            }
        }

        public bool Reaches(Building_WarehubController controller, Map map)
        {
            if (controller == null || map == null)
                return false;
            if (controller.Map == map)
                return true;
            return RimWarehubAPI.HasNetworkMapProviders && RimWarehubAPI.ExtraNetworkMaps(controller).Contains(map);
        }

        // ───────── 成員 ─────────

        /// <summary>成員目前連到的網路。沒有連結、控制器不在、涵蓋不到或離線時是 null。</summary>
        public Building_WarehubController NetworkOf(IWarehubNetworkMember member, int id)
        {
            return NetworkOf(member, id, false);
        }

        public Building_WarehubController NetworkOf(IWarehubNetworkMember member, int id, bool includeOffline)
        {
            Building_WarehubController controller = GetNetwork(id);
            if (controller == null || !includeOffline && !controller.IsOnline)
                return null;
            return Reaches(controller, (member as Thing)?.MapHeld) ? controller : null;
        }

        /// <summary>網路的所有成員。離線網路沒有成員。</summary>
        public IEnumerable<IWarehubNetworkMember> MembersOf(int id) => MembersOf(id, false);

        public IEnumerable<IWarehubNetworkMember> MembersOf(int id, bool includeOffline)
        {
            if (!includeOffline && !IsOnline(id))
                yield break;
            foreach (Map map in NetworkMaps(id))
            {
                foreach (IWarehubNetworkMember member in MembersOn(map))
                {
                    if (member.NetworkId == id)
                        yield return member;
                }
            }
        }

        public IEnumerable<Building_WarehubStorage> StoragesOf(int id) => MembersOf(id).OfType<Building_WarehubStorage>();

        public IEnumerable<Thing> ThingsOf(int id) => StoragesOf(id).SelectMany(s => s.StoredThings);

        /// <summary>
        /// 地圖上所有玩家的網路裝置。用 Def 查原版的清單，不必掃描全部建築（搬運掃描時會被大量呼叫）。
        /// </summary>
        internal static IEnumerable<IWarehubNetworkMember> MembersOn(Map map)
        {
            if (map == null)
                yield break;
            List<ThingDef> defs = MemberDefs();
            for (int i = 0; i < defs.Count; i++)
            {
                List<Thing> things = map.listerThings.ThingsOfDef(defs[i]);
                for (int j = 0; j < things.Count; j++)
                {
                    if (things[j] is IWarehubNetworkMember member && things[j].Faction == Faction.OfPlayer)
                        yield return member;
                }
            }
        }

        private static List<ThingDef> MemberDefs()
        {
            int count = DefDatabase<ThingDef>.DefCount + ExtraMemberDefs.Count * 1000000;
            if (count != memberDefsCount)
            {
                // 成員清單可能正在被列舉，所以換成新的內容前先清空同一個清單是安全的：Def 數量在遊戲中幾乎不變
                memberDefs.Clear();
                memberDefs.AddRange(DefDatabase<ThingDef>.AllDefsListForReading.Concat(ExtraMemberDefs)
                    .Where(d => d.thingClass != null && typeof(IWarehubNetworkMember).IsAssignableFrom(d.thingClass)));
                memberDefsCount = count;
            }
            return memberDefs;
        }

        // ───────── 空位 ─────────

        private readonly Dictionary<int, WarehubSpaceIndex> spaces = new Dictionary<int, WarehubSpaceIndex>();

        internal WarehubSpaceIndex SpaceOf(int id)
        {
            if (!spaces.TryGetValue(id, out WarehubSpaceIndex space))
                spaces.Add(id, space = new WarehubSpaceIndex(id));
            return space;
        }

        /// <summary>裝置、連結、地圖範圍或容量變了，所有網路的空位都重新整理。</summary>
        internal void SetSpacesDirty()
        {
            foreach (WarehubSpaceIndex space in spaces.Values)
                space.SetDirty();
        }

        // ───────── 遊戲元件 ─────────

        public override void GameComponentTick()
        {
            WarehubReplacement.Tick(Find.TickManager.TicksGame);
        }

        public override void ExposeData()
        {
            Scribe_Values.Look(ref nextNetworkId, "nextNetworkId", 1);
            Scribe_Collections.Look(ref replaceRecords, "rimwarehubReplaceRecords", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                replaceRecords ??= new List<WarehubReplaceRecord>();
                replaceRecords.RemoveAll(r => r == null || r.def == null);
            }
        }
    }
}
