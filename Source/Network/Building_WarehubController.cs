using System.Collections.Generic;
using System.Linq;
using System.Text;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimWarehub
{
    /// <summary>倉儲控制器：一座就是一個網路。附加模組可以繼承並覆寫 IsOnline。</summary>
    public class Building_WarehubController : Building, IRenameable
    {
        protected int networkId;
        protected string networkName;

        public int NetworkId => networkId;

        /// <summary>網路是否運作中。本體的控制器不需要電力，永遠運作。</summary>
        public virtual bool IsOnline => true;

        public string NetworkName
        {
            get => networkName.NullOrEmpty() ? BaseLabel : networkName;
            set => networkName = value;
        }

        // ───────── 重新命名 ─────────

        public string RenamableLabel
        {
            get => NetworkName;
            set => networkName = value;
        }

        public string BaseLabel => "RimWarehub_DefaultNetworkName".Translate(networkId);

        public string InspectLabel => NetworkName;

        // ───────── 接手網路 ─────────

        /// <summary>
        /// 生成前接手「曾經發出過、目前沒有控制器」的網路編號，用在覆蓋升級。回傳是否成功。
        /// </summary>
        public bool AdoptNetwork(int id, string name)
        {
            WarehubNetworkManager manager = WarehubNetworkManager.Instance;
            if (Spawned || manager == null || id <= 0 || id >= manager.PeekNextNetworkId || manager.GetNetwork(id) != null)
                return false;
            networkId = id;
            networkName = name;
            return true;
        }

        /// <summary>覆蓋替換的交接，在 SpawnSetup 期間呼叫。已經有編號（附加模組自己接手過）就不動。</summary>
        internal void TakeOverNetwork(int id, string name)
        {
            WarehubNetworkManager manager = WarehubNetworkManager.Instance;
            if (networkId > 0 || id <= 0 || id >= manager.PeekNextNetworkId || manager.GetNetwork(id) != null)
                return;
            networkId = id;
            networkName = name;
        }

        // ───────── 生命週期 ─────────

        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            WarehubNetworkManager manager = WarehubNetworkManager.Instance;
            if (!respawningAfterLoad)
                WarehubReplacement.Take(this);
            if (networkId <= 0)
                networkId = manager.NewNetworkId();
            manager.Register(this);
        }

        public override void DeSpawn(DestroyMode mode = DestroyMode.Vanish)
        {
            WarehubReplacement.Record(this, mode);
            WarehubNetworkManager.Instance?.Deregister(this);
            base.DeSpawn(mode);
        }

        /// <summary>整張地圖被移除時不會呼叫 DeSpawn，要自己取消登記。</summary>
        public override void Notify_MyMapRemoved()
        {
            WarehubNetworkManager.Instance?.Deregister(this);
            base.Notify_MyMapRemoved();
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref networkId, "rimwarehubNetworkId");
            Scribe_Values.Look(ref networkName, "rimwarehubNetworkName");
        }

        // ───────── 網路內容 ─────────

        /// <summary>已連結的儲存櫃，離線時也列出（資訊欄用）。</summary>
        public IEnumerable<Building_WarehubStorage> Storages
            => WarehubNetworkManager.Instance.MembersOf(networkId, true).OfType<Building_WarehubStorage>();

        /// <summary>
        /// 合併同種未滿的堆疊。跨地圖的物品不會互相合併。回傳（合併次數, 空出的欄位）。
        /// </summary>
        public (int merges, int freed) OrganizeNetwork()
        {
            int merges = 0;
            int freed = 0;
            // 優先度高的櫃子先補滿
            List<Thing> partial = WarehubNetworkManager.Instance.StoragesOf(networkId)
                .OrderByDescending(s => (int)s.GetStoreSettings().Priority)
                .SelectMany(s => s.StoredThings)
                .Where(t => t.stackCount < t.def.stackLimit && !t.Map.reservationManager.IsReservedByAnyoneOf(t, Faction.OfPlayer))
                .ToList();
            foreach (IGrouping<(ThingDef def, Map map), Thing> group in partial.GroupBy(t => (t.def, t.Map)).ToList())
            {
                List<Thing> stacks = group.ToList();
                for (int i = 0; i < stacks.Count; i++)
                {
                    Thing target = stacks[i];
                    if (target.Destroyed)
                        continue;
                    // 從最後面（優先度最低）開始併進前面的
                    for (int j = stacks.Count - 1; j > i && target.stackCount < target.def.stackLimit; j--)
                    {
                        Thing source = stacks[j];
                        if (source.Destroyed || !target.CanStackWith(source))
                            continue;
                        int before = target.stackCount;
                        bool absorbed = target.TryAbsorbStack(source, true);
                        if (target.stackCount > before)
                            merges++;
                        if (absorbed)
                            freed++;
                    }
                }
            }
            return (merges, freed);
        }

        /// <summary>連結這張地圖上所有還沒連結的裝置，不會搶走其他網路（包含離線網路）的成員。回傳數量。</summary>
        public int LinkAllUnlinkedOnMap()
        {
            WarehubNetworkManager manager = WarehubNetworkManager.Instance;
            int count = 0;
            foreach (IWarehubNetworkMember member in WarehubNetworkManager.MembersOn(Map).ToList())
            {
                if (manager.NetworkOf(member, member.NetworkId, true) != null)
                    continue;
                member.NetworkId = networkId;
                // 自己決定網路的裝置（例如 RE 終端）不理會手動連結，不算在內
                if (member.NetworkId == networkId)
                    count++;
            }
            return count;
        }

        // ───────── 介面 ─────────

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo gizmo in base.GetGizmos())
                yield return gizmo;
            if (!Spawned || Faction != Faction.OfPlayer)
                yield break;
            yield return new Command_Action
            {
                defaultLabel = "RimWarehub_OpenNetwork".Translate(),
                defaultDesc = "RimWarehub_OpenNetworkDesc".Translate(),
                icon = WarehubTextures.OpenNetwork,
                groupable = false,
                action = () => Find.WindowStack.Add(new Dialog_WarehubContents(new NetworkItemSource(networkId)))
            };
            yield return new Command_Action
            {
                defaultLabel = "RimWarehub_RenameNetwork".Translate(),
                icon = TexButton.Rename,
                groupable = false,
                action = () => Find.WindowStack.Add(new Dialog_RenameWarehubNetwork(this))
            };
            yield return new Command_Action
            {
                defaultLabel = "RimWarehub_Organize".Translate(),
                defaultDesc = "RimWarehub_OrganizeDesc".Translate(),
                icon = WarehubTextures.Organize,
                action = () =>
                {
                    (int merges, int freed) = OrganizeNetwork();
                    Messages.Message("RimWarehub_OrganizeResult".Translate(merges, freed), this, MessageTypeDefOf.TaskCompletion, false);
                }
            };
            yield return new Command_Action
            {
                defaultLabel = "RimWarehub_LinkAllOnMap".Translate(),
                defaultDesc = "RimWarehub_LinkAllOnMapDesc".Translate(),
                icon = WarehubTextures.Link,
                groupable = false,
                action = () => Messages.Message("RimWarehub_LinkedCount".Translate(LinkAllUnlinkedOnMap(), NetworkName), this, MessageTypeDefOf.TaskCompletion, false)
            };
        }

        public override string GetInspectString()
        {
            var sb = new StringBuilder(base.GetInspectString());
            if (!Spawned)
                return sb.ToString();
            if (sb.Length > 0)
                sb.Append('\n');
            sb.Append(IsOnline
                ? "RimWarehub_NetworkNameLine".Translate(NetworkName)
                : "RimWarehub_NetworkOffline".Translate(NetworkName));
            int cabinets = 0;
            int used = 0;
            int total = 0;
            foreach (Building_WarehubStorage storage in Storages)
            {
                cabinets++;
                used += storage.StoredCount;
                total += storage.TotalCapacity;
            }
            sb.Append('\n').Append("RimWarehub_NetworkStorages".Translate(cabinets));
            sb.Append('\n').Append("RimWarehub_NetworkUsage".Translate(used, total));
            return sb.ToString();
        }

        public override void DrawExtraSelectionOverlays()
        {
            base.DrawExtraSelectionOverlays();
            foreach (IWarehubNetworkMember member in WarehubNetworkManager.Instance.MembersOf(networkId, true))
            {
                if (member is Thing thing && thing.Map == Map)
                    GenDraw.DrawLineBetween(this.TrueCenter(), thing.TrueCenter());
            }
        }
    }

    public class Dialog_RenameWarehubNetwork : Dialog_Rename<IRenameable>
    {
        public Dialog_RenameWarehubNetwork(Building_WarehubController controller) : base(controller)
        {
        }

        /// <summary>清空名稱 = 改回預設名稱。</summary>
        protected override AcceptanceReport NameIsValid(string name)
        {
            return name.NullOrEmpty() ? true : base.NameIsValid(name);
        }
    }
}
