using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace RimWarehub
{
    /// <summary>被覆蓋替換的建築留下的資料，等新建築蓋好時交接。</summary>
    public class WarehubReplaceRecord : IExposable
    {
        public int mapId;
        public IntVec3 position;
        public ThingDef def;
        public int tick;
        public int networkId;
        public string networkName;
        public StorageSettings settings;
        public List<string> disallowedUsers;
        public bool frameApplied;

        public void ExposeData()
        {
            Scribe_Values.Look(ref mapId, "mapId");
            Scribe_Values.Look(ref position, "position");
            Scribe_Defs.Look(ref def, "def");
            Scribe_Values.Look(ref tick, "tick");
            Scribe_Values.Look(ref networkId, "networkId");
            Scribe_Values.Look(ref networkName, "networkName");
            Scribe_Deep.Look(ref settings, "settings");
            Scribe_Collections.Look(ref disallowedUsers, "disallowedUsers", LookMode.Value);
            Scribe_Values.Look(ref frameApplied, "frameApplied");
        }
    }

    /// <summary>
    /// 覆蓋替換的交接。玩家在 replaceTag 相符的舊建築上放藍圖時，原版會派小人拆掉舊建築再蓋新的；
    /// 這裡在舊建築被拆時記下網路編號、名稱與設定，新建築生成時接手。
    /// </summary>
    public static class WarehubReplacement
    {
        private static List<WarehubReplaceRecord> Records => WarehubNetworkManager.Instance?.replaceRecords;

        public static int PendingCount => Records?.Count ?? 0;

        /// <summary>在 DeSpawn 前呼叫。只有拆除、而且該格有要替換它的藍圖時，紀錄才會留下（見 Tick）。</summary>
        public static void Record(Building building, DestroyMode mode)
        {
            if (mode != DestroyMode.Deconstruct || building.def.replaceTags.NullOrEmpty() || !building.Spawned || Records == null)
                return;
            var record = new WarehubReplaceRecord
            {
                mapId = building.Map.uniqueID,
                position = building.Position,
                def = building.def,
                tick = Find.TickManager.TicksGame
            };
            switch (building)
            {
                case Building_WarehubController controller:
                    record.networkId = controller.NetworkId;
                    record.networkName = controller.NetworkName == controller.BaseLabel ? null : controller.NetworkName;
                    break;
                case Building_WarehubStorage storage:
                    record.networkId = storage.NetworkId;
                    record.settings = Copy(storage.GetStoreSettings());
                    break;
                case Building_WarehubTerminal terminal:
                    record.networkId = terminal.NetworkId;
                    record.settings = Copy(terminal.GetStoreSettings());
                    record.disallowedUsers = terminal.DisallowedUsers.ToList();
                    break;
                default:
                    return;
            }
            Records.Add(record);
        }

        private static StorageSettings Copy(StorageSettings source)
        {
            var copy = new StorageSettings();
            copy.CopyFrom(source);
            return copy;
        }

        /// <summary>紀錄的下一個 tick 起，該格沒有要替換它的藍圖或框架就刪掉紀錄；有的話把儲存設定寫進去一次。</summary>
        public static void Tick(int now)
        {
            List<WarehubReplaceRecord> records = Records;
            if (records == null || records.Count == 0)
                return;
            for (int i = records.Count - 1; i >= 0; i--)
            {
                WarehubReplaceRecord record = records[i];
                if (now <= record.tick)
                    continue;
                Thing pending = PendingConstruction(record);
                if (pending == null)
                {
                    records.RemoveAt(i);
                    continue;
                }
                if (record.frameApplied || record.settings == null)
                    continue;
                StorageSettings target = pending is Blueprint_Storage blueprint ? blueprint.GetStoreSettings()
                    : pending is Frame frame ? frame.storageSettings
                    : null;
                if (target != null)
                {
                    target.CopyFrom(record.settings);
                    record.frameApplied = true;
                }
            }
        }

        private static Thing PendingConstruction(WarehubReplaceRecord record)
        {
            Map map = Find.Maps.FirstOrDefault(m => m.uniqueID == record.mapId);
            if (map == null || !record.position.InBounds(map))
                return null;
            foreach (Thing thing in record.position.GetThingList(map))
            {
                if ((thing is Blueprint_Build || thing is Frame) && thing.def.entityDefToBuild is ThingDef target
                    && GenConstruct.HasMatchingReplacementTag(target, record.def))
                    return thing;
            }
            return null;
        }

        /// <summary>這座建築是不是正要被替換（有相符的藍圖）。</summary>
        internal static bool HasReplacementBlueprint(Building building)
        {
            if (!building.Spawned || building.def.replaceTags.NullOrEmpty())
                return false;
            foreach (Thing thing in building.Position.GetThingList(building.Map))
            {
                if (thing is Blueprint_Build blueprint && GenConstruct.CanReplace(blueprint.def.entityDefToBuild, building.def, blueprint.stuffToUse, building.Stuff))
                    return true;
            }
            return false;
        }

        /// <summary>新建築生成時接手紀錄（讀檔時不呼叫）。</summary>
        public static bool Take(Building building)
        {
            List<WarehubReplaceRecord> records = Records;
            if (records == null || records.Count == 0 || !building.Spawned)
                return false;
            CellRect rect = building.OccupiedRect();
            int index = records.FindIndex(r => r.mapId == building.Map.uniqueID && rect.Contains(r.position)
                && GenConstruct.HasMatchingReplacementTag(building.def, r.def)
                && (building is Building_WarehubController) == typeof(Building_WarehubController).IsAssignableFrom(r.def.thingClass));
            if (index < 0)
                return false;
            WarehubReplaceRecord record = records[index];
            records.RemoveAt(index);

            switch (building)
            {
                case Building_WarehubController controller:
                    controller.TakeOverNetwork(record.networkId, record.networkName);
                    break;
                case Building_WarehubStorage storage:
                    storage.NetworkId = record.networkId;
                    if (record.settings != null)
                        storage.settings.CopyFrom(record.settings);
                    break;
                case Building_WarehubTerminal terminal:
                    terminal.NetworkId = record.networkId;
                    if (record.settings != null)
                        terminal.GetStoreSettings().CopyFrom(record.settings);
                    terminal.SetDisallowedUsers(record.disallowedUsers);
                    break;
            }
            return true;
        }
    }
}
