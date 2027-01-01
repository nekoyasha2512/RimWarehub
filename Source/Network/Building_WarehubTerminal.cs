using System.Collections.Generic;
using System.Linq;
using System.Text;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace RimWarehub
{
    /// <summary>
    /// 牆掛終端。對小人來說是原版的搬運目的地加容器（像書櫃）：送進來的物品馬上分配到網路的櫃子。
    /// 玩家可以從這裡取出物品，小人工作時也能就近拿材料。
    /// </summary>
    public class Building_WarehubTerminal : Building, IWarehubNetworkMember, IHaulDestination, IThingHolder, IWarehubTakeHandler
    {
        private static readonly Dictionary<Map, List<Building_WarehubTerminal>> spawned = new Dictionary<Map, List<Building_WarehubTerminal>>();
        private static readonly List<Building_WarehubTerminal> none = new List<Building_WarehubTerminal>();

        /// <summary>除錯計數，不存檔。</summary>
        public static int depositedViaTerminals;
        public static readonly HashSet<int> depositedIds = new HashSet<int>();

        private int networkId;
        private StorageSettings settings;
        private ThingOwner<Thing> innerContainer;
        private List<string> disallowedUsers = new List<string>();
        private bool? legacyPawnUse;

        public Building_WarehubTerminal()
        {
            innerContainer = new ThingOwner<Thing>(this, false);
        }

        // ───────── 登記 ─────────

        public static IReadOnlyList<Building_WarehubTerminal> SpawnedOn(Map map)
        {
            return map != null && spawned.TryGetValue(map, out List<Building_WarehubTerminal> list) ? list : none;
        }

        /// <summary>新遊戲與讀檔時清空，避免留著上一場遊戲的地圖。</summary>
        internal static void ClearSpawned() => spawned.Clear();

        // ───────── 網路 ─────────

        public int NetworkId
        {
            get => networkId;
            set => networkId = value;
        }

        /// <summary>連結的網路，離線或未連結時是 null。</summary>
        public Building_WarehubController Network => WarehubNetworkManager.Instance?.NetworkOf(this, networkId);

        /// <summary>不能使用的原因，可以使用時是 null。</summary>
        public virtual string UnusableReason()
        {
            Building_WarehubController controller = WarehubNetworkManager.Instance?.NetworkOf(this, networkId, true);
            if (controller == null)
                return "RimWarehub_NotLinked".Translate();
            return controller.IsOnline ? null : (string)"RimWarehub_NetworkOffline".Translate(controller.NetworkName);
        }

        // ───────── 允許使用 ─────────

        public IEnumerable<string> DisallowedUsers => disallowedUsers;

        internal void SetDisallowedUsers(IEnumerable<string> keys)
        {
            disallowedUsers = keys?.Distinct().ToList() ?? new List<string>();
        }

        public bool AllowsCategory(string key) => !disallowedUsers.Contains(key);

        public void SetAllowed(string key, bool allowed)
        {
            disallowedUsers.Remove(key);
            if (!allowed)
                disallowedUsers.Add(key);
        }

        public virtual bool AllowsUser(Pawn pawn)
        {
            return pawn == null || disallowedUsers.Count == 0 || AllowsCategory(WarehubTerminalUsers.CategoryOf(pawn));
        }

        /// <summary>有任何種類被允許。設定時全部允許或全部禁止（1.2 以前「小人使用」開關的相容層）。</summary>
        public bool PawnUseEnabled
        {
            get => disallowedUsers.Count == 0 || WarehubTerminalUsers.All.Any(c => AllowsCategory(c.key));
            set => disallowedUsers = value ? new List<string>() : WarehubTerminalUsers.All.Select(c => c.key).ToList();
        }

        /// <summary>正要被拆除、打包或替換。這時不收物品，也不限制誰能預約，否則被禁止的單位沒辦法拆它。</summary>
        internal bool BeingRemoved
        {
            get
            {
                if (!Spawned)
                    return false;
                DesignationManager designations = Map.designationManager;
                return designations.DesignationOn(this, DesignationDefOf.Deconstruct) != null
                    || designations.DesignationOn(this, DesignationDefOf.Uninstall) != null
                    || WarehubReplacement.HasReplacementBlueprint(this);
            }
        }

        // ───────── 搬運目的地 ─────────

        public bool StorageTabVisible => true;

        public virtual bool HaulDestinationEnabled => Spawned && Network != null && PawnUseEnabled && !BeingRemoved;

        public StorageSettings GetStoreSettings() => settings;

        public StorageSettings GetParentStoreSettings()
        {
            return def.building.fixedStorageSettings ?? StorageSettings.EverStorableFixedSettings();
        }

        /// <summary>物品不會留在終端裡，沒有需要重新檢查的內容物。</summary>
        public void Notify_SettingsChanged()
        {
        }

        public virtual bool Accepts(Thing t)
        {
            if (t == null || !HaulDestinationEnabled || WarehubUtility.WarehubAt(t.PositionHeld, t.MapHeld) != null && t.Spawned)
                return false;
            return settings.AllowedToAccept(t) && WarehubDeposit.CanDeposit(networkId, t, Map, Position);
        }

        // ───────── 容器 ─────────

        public ThingOwner GetDirectlyHeldThings() => innerContainer;

        public void GetChildHolders(List<IThingHolder> outChildren)
        {
            ThingOwnerUtility.AppendThingHoldersFromThings(outChildren, innerContainer);
        }

        protected override void Tick()
        {
            base.Tick();
            if (innerContainer.Count > 0)
                Flush();
        }

        /// <summary>把物品存進網路，回傳存進去的數量。附加模組可以覆寫，改存到別的地方。</summary>
        protected virtual int DepositToNetwork(Thing t) => WarehubDeposit.Deposit(networkId, t, Map, Position);

        /// <summary>把容器裡的物品分配到網路，放不下的放回終端前方。</summary>
        public void Flush()
        {
            if (!Spawned)
                return;
            foreach (Thing thing in innerContainer.ToList())
            {
                int id = thing.thingIDNumber;
                if (Network != null)
                {
                    int deposited = DepositToNetwork(thing);
                    if (deposited > 0)
                    {
                        depositedViaTerminals += deposited;
                        depositedIds.Add(id);
                    }
                }
                // 存完就不在這個容器裡：被銷毀（併入堆疊）、放到地圖上，或被別的容器收走，都不用再處理
                if (thing.Destroyed || thing.Spawned || thing.holdingOwner != null && thing.holdingOwner != innerContainer)
                    continue;
                if (thing.holdingOwner == innerContainer)
                    innerContainer.Remove(thing);
                WarehubNetworkUtility.PlaceNear(thing, Position, Map, false, null);
            }
        }

        // ───────── 取出 ─────────

        public string TitleSuffix => LabelCap;

        public virtual bool CanExtract => UnusableReason() == null;

        public bool CanTake(out string reason)
        {
            reason = UnusableReason();
            return CanExtract;
        }

        public int Take(WarehubEntryKey key, int count, bool forbid) => Extract(key, count, forbid);

        /// <summary>玩家取出：放在終端那一格附近。回傳實際取出的數量。</summary>
        public virtual int Extract(WarehubEntryKey key, int count, bool forbid, List<Thing> placed = null)
        {
            if (!Spawned || !CanExtract)
                return 0;
            return WarehubNetworkUtility.Extract(networkId, key, count, Map, Position, forbid, placed);
        }

        public virtual void OpenUI()
        {
            string reason = UnusableReason();
            if (reason != null)
            {
                Messages.Message(reason, this, MessageTypeDefOf.RejectInput, false);
                return;
            }
            Find.WindowStack.Add(new Dialog_WarehubContents(new NetworkItemSource(networkId), this));
        }

        /// <summary>
        /// 小人取材料：把物品放到終端附近的空格，不和地上的物品合併，避免被其他人拿走。放不下時回傳 false，物品不動。
        /// </summary>
        internal bool Dispense(Thing source, int count, Pawn pawn, out Thing dispensed)
        {
            dispensed = null;
            if (!TryFindDispenseCell(pawn, out IntVec3 cell))
                return false;
            Thing piece = source.SplitOff(count);
            piece.SetForbidden(false, false);
            if (GenPlace.TryPlaceThing(piece, cell, Map, ThingPlaceMode.Direct, out dispensed))
                return true;
            if (!piece.Destroyed && !piece.Spawned && WarehubDeposit.Deposit(networkId, piece, Map, Position) == 0)
                WarehubNetworkUtility.PlaceNear(piece, Position, Map, false, null);
            dispensed = null;
            return false;
        }

        private bool TryFindDispenseCell(Pawn pawn, out IntVec3 result)
        {
            Room room = Position.GetRoom(Map);
            int cells = GenRadial.NumCellsInRadius(4.9f);
            for (int i = 0; i < cells; i++)
            {
                IntVec3 c = Position + GenRadial.RadialPattern[i];
                if (!c.InBounds(Map) || !c.Standable(Map) || c.GetFirstItem(Map) != null || c.GetRoom(Map) != room)
                    continue;
                if (c.GetEdifice(Map) != null || c.IsForbidden(pawn) || c.ContainsStaticFire(Map))
                    continue;
                if (c.GetThingList(Map).Any(t => t is Blueprint || t is Frame))
                    continue;
                if (!pawn.CanReserveAndReach(c, PathEndMode.OnCell, Danger.Some))
                    continue;
                result = c;
                return true;
            }
            result = IntVec3.Invalid;
            return false;
        }

        // ───────── 生命週期 ─────────

        public override void PostMake()
        {
            base.PostMake();
            settings = new StorageSettings(this);
            if (def.building.defaultStorageSettings != null)
                settings.CopyFrom(def.building.defaultStorageSettings);
        }

        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            if (!spawned.TryGetValue(map, out List<Building_WarehubTerminal> list))
                spawned.Add(map, list = new List<Building_WarehubTerminal>());
            if (!list.Contains(this))
                list.Add(this);
            if (!respawningAfterLoad)
                WarehubReplacement.Take(this);
        }

        public override void DeSpawn(DestroyMode mode = DestroyMode.Vanish)
        {
            Map map = Map;
            WarehubReplacement.Record(this, mode);
            if (spawned.TryGetValue(map, out List<Building_WarehubTerminal> list))
                list.Remove(this);
            // 還沒分配的物品放到地上
            if (innerContainer.Count > 0)
                innerContainer.TryDropAll(Position, map, ThingPlaceMode.Near);
            base.DeSpawn(mode);
        }

        public override void Notify_MyMapRemoved()
        {
            foreach (Map map in spawned.Where(kv => kv.Value.Contains(this)).Select(kv => kv.Key).ToList())
                spawned[map].Remove(this);
            base.Notify_MyMapRemoved();
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref networkId, "rimwarehubNetworkId");
            Scribe_Collections.Look(ref disallowedUsers, "rimwarehubDisallowedUsers", LookMode.Value);
            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                // 1.2 以前的「小人使用」開關，只讀不寫
                bool pawnUse = true;
                Scribe_Values.Look(ref pawnUse, "rimwarehubPawnUse", true);
                legacyPawnUse = pawnUse;
            }
            Scribe_Deep.Look(ref settings, "settings", this);
            Scribe_Deep.Look(ref innerContainer, "innerContainer", this);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
                FixUsersAfterLoad();
        }

        private void FixUsersAfterLoad()
        {
            disallowedUsers ??= new List<string>();
            disallowedUsers.RemoveAll(k => k.NullOrEmpty());
            if (legacyPawnUse == false && disallowedUsers.Count == 0)
                PawnUseEnabled = false;
            legacyPawnUse = null;
            innerContainer ??= new ThingOwner<Thing>(this, false);
            if (settings == null)
            {
                settings = new StorageSettings(this);
                if (def.building.defaultStorageSettings != null)
                    settings.CopyFrom(def.building.defaultStorageSettings);
            }
        }

        // ───────── 介面 ─────────

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo gizmo in base.GetGizmos())
                yield return gizmo;
            if (!Spawned || Faction != Faction.OfPlayer)
                yield break;
            foreach (Gizmo gizmo in StorageSettingsClipboard.CopyPasteGizmosFor(settings))
                yield return gizmo;
            var open = new Command_Action
            {
                defaultLabel = "RimWarehub_OpenTerminal".Translate(),
                defaultDesc = "RimWarehub_OpenTerminalDesc".Translate(),
                icon = WarehubTextures.OpenNetwork,
                groupable = false,
                action = OpenUI
            };
            string reason = UnusableReason();
            if (reason != null)
                open.Disable(reason);
            yield return open;
            yield return WarehubNetworkUtility.LinkCommand(this);
            yield return new Command_TerminalUsers(this);
        }

        public override string GetInspectString()
        {
            var sb = new StringBuilder(base.GetInspectString());
            if (!Spawned)
                return sb.ToString();
            if (sb.Length > 0)
                sb.Append('\n');
            sb.Append(WarehubNetworkUtility.MemberInspectLine(this));
            string users = UsersInspectLine();
            if (users != null)
                sb.Append('\n').Append(users);
            return sb.ToString();
        }

        private string UsersInspectLine()
        {
            if (disallowedUsers.Count == 0)
                return "RimWarehub_TerminalUsersLine".Translate("RimWarehub_TerminalUsersAll".Translate());
            if (!PawnUseEnabled)
                return "RimWarehub_TerminalUsersNone".Translate();
            List<string> allowed = WarehubTerminalUsers.ListFor(Map).Where(c => AllowsCategory(c.key)).Select(c => c.Label).ToList();
            return allowed.Count == 0
                ? "RimWarehub_TerminalUsersNone".Translate()
                : "RimWarehub_TerminalUsersLine".Translate(allowed.ToCommaList());
        }

        public override void DrawExtraSelectionOverlays()
        {
            base.DrawExtraSelectionOverlays();
            WarehubNetworkUtility.DrawLinkLine(this);
        }
    }

    /// <summary>
    /// 終端的貼圖方向是「螢幕面對的方向」：掛在北面牆上時用 _south。
    /// 原版牆掛物的 Rotation 是面對牆的方向，所以前後左右對調。
    /// </summary>
    public class Graphic_WarehubTerminal : Graphic_Multi
    {
        public override Material MatNorth => base.MatSouth;
        public override Material MatSouth => base.MatNorth;
        public override Material MatEast => base.MatWest;
        public override Material MatWest => base.MatEast;
        public override bool WestFlipped => base.EastFlipped;
        public override bool EastFlipped => base.WestFlipped;

        public override Graphic GetColoredVersion(Shader newShader, Color newColor, Color newColorTwo)
        {
            return GraphicDatabase.Get<Graphic_WarehubTerminal>(path, newShader, drawSize, newColor, newColorTwo, data, maskPath);
        }
    }
}
