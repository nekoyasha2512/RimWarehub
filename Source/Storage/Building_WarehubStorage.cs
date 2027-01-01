using System.Collections.Generic;
using System.Linq;
using System.Text;
using RimWarehub.API;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimWarehub
{
    /// <summary>
    /// 所有儲存櫃的類別。物品仍是地圖上的原版物品，放在櫃子的格子上，
    /// 所以搬運、腐壞、資源統計、工作取材與交易都照原版運作，只是不畫出來。
    /// </summary>
    public class Building_WarehubStorage : Building_Storage, IWarehubNetworkMember
    {
        private static readonly WarehubStorageExtension DefaultExt = new WarehubStorageExtension();

        private WarehubStorageExtension ext;
        private int upgradeLevel;
        private int networkId;
        private CompPowerTrader power;
        private CompWarehubFridgeTemp fridgeTemp;

        public WarehubStorageExtension Ext => ext ??= def.GetModExtension<WarehubStorageExtension>() ?? DefaultExt;

        // ───────── 容量 ─────────

        /// <summary>升級等級。本體不使用，給附加模組存放。</summary>
        public int UpgradeLevel
        {
            get => upgradeLevel;
            set
            {
                int level = Mathf.Max(0, value);
                if (level == upgradeLevel)
                    return;
                upgradeLevel = level;
                RimWarehubAPI.Notify_CapacityChanged(this);
            }
        }

        public override int MaxItemsInCell => RimWarehubAPI.ModifyCapacityPerCell(this, base.MaxItemsInCell);

        public int CellCount => def.size.x * def.size.z;

        public int TotalCapacity => MaxItemsInCell * CellCount;

        public int StoredCount
        {
            get
            {
                int count = 0;
                foreach (Thing _ in StoredThings)
                    count++;
                return count;
            }
        }

        public IEnumerable<Thing> StoredThings
        {
            get
            {
                if (!Spawned)
                    yield break;
                Map map = Map;
                foreach (IntVec3 cell in this.OccupiedRect())
                {
                    List<Thing> things = map.thingGrid.ThingsListAtFast(cell);
                    for (int i = 0; i < things.Count; i++)
                    {
                        Thing t = things[i];
                        if (t.def.category == ThingCategory.Item && t.def.EverStorable(false) || t is MinifiedThing)
                            yield return t;
                    }
                }
            }
        }

        // ───────── 網路 ─────────

        public int NetworkId
        {
            get => networkId;
            set
            {
                networkId = value;
                WarehubNetworkManager.Instance?.SetSpacesDirty();
            }
        }

        // ───────── 冰箱 ─────────

        public bool IsFridge => Ext.IsFridge;

        public bool IsCooling => IsFridge && Spawned && (power == null || power.PowerOn);

        public float CoolTarget => fridgeTemp?.TargetTemperature ?? Ext.coolTemperature;

        /// <summary>整座的屍體總重上限（kg），0 = 不限制。</summary>
        public float MaxCorpseMass => Ext.maxCorpseMassPerCell * CellCount;

        public float StoredCorpseMass
        {
            get
            {
                float mass = 0f;
                foreach (Thing t in StoredThings)
                {
                    if (t is Corpse)
                        mass += t.GetStatValue(StatDefOf.Mass) * t.stackCount;
                }
                return mass;
            }
        }

        // ───────── 空位紀錄 ─────────

        public override void Notify_ReceivedThing(Thing newItem)
        {
            base.Notify_ReceivedThing(newItem);
            if (networkId > 0)
                WarehubNetworkManager.Instance?.SpaceOf(networkId).Received();
        }

        public override void Notify_LostThing(Thing newItem)
        {
            base.Notify_LostThing(newItem);
            if (networkId > 0)
                WarehubNetworkManager.Instance?.SpaceOf(networkId).Lost(this);
        }

        // ───────── 生命週期 ─────────

        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            power = GetComp<CompPowerTrader>();
            fridgeTemp = GetComp<CompWarehubFridgeTemp>();
            if (!respawningAfterLoad)
                WarehubReplacement.Take(this);
            WarehubNetworkManager.Instance?.SetSpacesDirty();
            DirtyItemMeshes(map);
        }

        public override void DeSpawn(DestroyMode mode = DestroyMode.Vanish)
        {
            Map map = Map;
            WarehubReplacement.Record(this, mode);
            base.DeSpawn(mode);
            WarehubNetworkManager.Instance?.SetSpacesDirty();
            // 物品留在原地，要重新畫出來
            DirtyItemMeshes(map);
        }

        private void DirtyItemMeshes(Map map)
        {
            if (map?.mapDrawer == null)
                return;
            foreach (IntVec3 cell in this.OccupiedRect())
                map.mapDrawer.MapMeshDirty(cell, MapMeshFlagDefOf.Things);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref upgradeLevel, "rimwarehubUpgradeLevel");
            Scribe_Values.Look(ref networkId, "rimwarehubNetworkId");
        }

        // ───────── 介面 ─────────

        public override IEnumerable<Gizmo> GetGizmos()
        {
            HashSet<string> selectLabels = null;
            if (Spawned && Find.Selector.NumSelected == 1)
            {
                selectLabels = new HashSet<string>();
                foreach (Thing t in StoredThings)
                    selectLabels.Add("CommandSelectStoredThing".Translate(t));
            }
            foreach (Gizmo gizmo in base.GetGizmos())
            {
                // 櫃內物品改用「查看內容」，不顯示原版的「選取 xx」
                if (selectLabels != null && gizmo is Command command && command.defaultLabel != null && selectLabels.Contains(command.defaultLabel))
                    continue;
                yield return gizmo;
            }
            if (!Spawned || Faction != Faction.OfPlayer)
                yield break;
            yield return new Command_Action
            {
                defaultLabel = "RimWarehub_OpenContents".Translate(),
                defaultDesc = "RimWarehub_OpenContentsDesc".Translate(),
                icon = WarehubTextures.OpenContents,
                groupable = false,
                action = () => Find.WindowStack.Add(new Dialog_WarehubContents(new StorageItemSource(this)))
            };
            yield return WarehubNetworkUtility.LinkCommand(this);
        }

        public override string GetInspectString()
        {
            var sb = new StringBuilder(StripStoredThingsLine(base.GetInspectString()));
            if (!Spawned)
                return sb.ToString();
            if (IsFridge)
            {
                AppendLine(sb, IsCooling
                    ? "RimWarehub_FridgeCooling".Translate(CoolTarget.ToStringTemperature("F0"))
                    : "RimWarehub_FridgeNoPower".Translate());
            }
            AppendLine(sb, "RimWarehub_CapacityUsed".Translate(StoredCount, TotalCapacity));
            AppendLine(sb, WarehubNetworkUtility.MemberInspectLine(this));
            return sb.ToString();
        }

        /// <summary>拿掉原版「倉庫：…」那一行，內容太長而且和「查看內容」重複。</summary>
        internal static string StripStoredThingsLine(string text)
        {
            if (text.NullOrEmpty())
                return "";
            string prefix = "StoresThings".Translate() + ": ";
            if (!text.Contains(prefix))
                return text;
            return string.Join("\n", text.Split('\n').Where(line => !line.StartsWith(prefix)));
        }

        private static void AppendLine(StringBuilder sb, string line)
        {
            if (line.NullOrEmpty())
                return;
            if (sb.Length > 0)
                sb.Append('\n');
            sb.Append(line);
        }

        public override void DrawExtraSelectionOverlays()
        {
            base.DrawExtraSelectionOverlays();
            WarehubNetworkUtility.DrawLinkLine(this);
        }
    }
}
