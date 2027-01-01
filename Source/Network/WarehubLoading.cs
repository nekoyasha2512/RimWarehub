using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace RimWarehub
{
    public class WarehubLoadingCabinetExtension : DefModExtension
    {
        public int stacksPerCell = 8;
    }

    public class CompProperties_WarehubLoadingCabinet : CompProperties
    {
        public CompProperties_WarehubLoadingCabinet()
        {
            compClass = typeof(CompWarehubLoadingCabinet);
        }
    }

    /// <summary>裝卸櫃。裝載與搬運沿用原版的 CompTransporter，容量改用疊數計算。不屬於網路。</summary>
    public class CompWarehubLoadingCabinet : ThingComp
    {
        private CompTransporter transporter;

        public CompTransporter Transporter => transporter ??= parent.GetComp<CompTransporter>();

        public int Capacity
        {
            get
            {
                int perCell = parent.def.GetModExtension<WarehubLoadingCabinetExtension>()?.stacksPerCell ?? 8;
                return perCell * parent.def.size.x * parent.def.size.z;
            }
        }

        public int Used => Transporter.innerContainer.Sum(t => StacksFor(t.def, t.stackCount));

        internal static int StacksFor(ThingDef def, int count)
        {
            return count <= 0 ? 0 : Mathf.CeilToInt((float)count / Mathf.Max(1, def.stackLimit));
        }

        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            if (!parent.Spawned || parent.Faction != Faction.OfPlayer)
                yield break;
            yield return new Command_Action
            {
                defaultLabel = "RimWarehub_OpenContents".Translate(),
                defaultDesc = "RimWarehub_OpenContentsDesc".Translate(),
                icon = WarehubTextures.OpenContents,
                groupable = false,
                action = () =>
                {
                    var source = new LoadingCabinetItemSource(this);
                    Find.WindowStack.Add(new Dialog_WarehubContents(source, source));
                }
            };
        }

        public override string CompInspectStringExtra()
        {
            return parent.Spawned ? (string)"RimWarehub_CapacityUsed".Translate(Used, Capacity) : null;
        }
    }

    /// <summary>
    /// 裝載視窗。清單、計算與確認借用原版 Dialog_LoadTransporters 的實例（不加入畫面），
    /// 只換掉畫面：沒有人員分頁、不顯示重量、容量用疊數。
    /// </summary>
    public class Dialog_WarehubLoad : Window
    {
        private static readonly FieldInfo TransferablesField = AccessTools.Field(typeof(Dialog_LoadTransporters), "transferables");
        private static readonly FieldInfo TransportersField = AccessTools.Field(typeof(Dialog_LoadTransporters), "transporters");
        private static readonly MethodInfo CalculateMethod = AccessTools.Method(typeof(Dialog_LoadTransporters), "CalculateAndRecacheTransferables");
        private static readonly MethodInfo SetLoadedMethod = AccessTools.Method(typeof(Dialog_LoadTransporters), "SetLoadedItemsToLoad");
        private static readonly MethodInfo TryAcceptMethod = AccessTools.Method(typeof(Dialog_LoadTransporters), "TryAccept");
        private static readonly MethodInfo CanChangeGetter = AccessTools.PropertyGetter(typeof(Dialog_LoadTransporters), "CanChangeAssignedThingsAfterStarting");
        private static readonly MethodInfo LoadingGetter = AccessTools.PropertyGetter(typeof(Dialog_LoadTransporters), "LoadingInProgressOrReadyToLaunch");

        private static readonly Vector2 ButtonSize = new Vector2(160f, 40f);

        private readonly Dialog_LoadTransporters vanilla;
        private readonly List<CompTransporter> transporters;
        private TransferableOneWayWidget itemsWidget;

        internal static bool Supported => TransferablesField != null && TransportersField != null && CalculateMethod != null
            && SetLoadedMethod != null && TryAcceptMethod != null && CanChangeGetter != null && LoadingGetter != null;

        internal static List<CompTransporter> TransportersOf(Dialog_LoadTransporters dialog)
            => TransportersField?.GetValue(dialog) as List<CompTransporter>;

        public Dialog_WarehubLoad(Dialog_LoadTransporters vanilla)
        {
            this.vanilla = vanilla;
            transporters = TransportersOf(vanilla).ToList();
            forcePause = true;
            absorbInputAroundWindow = true;
        }

        public override Vector2 InitialSize => new Vector2(1024f, UI.screenHeight);

        protected override float Margin => 0f;

        public List<TransferableOneWay> Transferables => TransferablesField.GetValue(vanilla) as List<TransferableOneWay> ?? new List<TransferableOneWay>();

        private bool Valid => transporters.Count > 0 && transporters.All(t => t?.parent != null && t.parent.Spawned);

        public int Capacity => transporters.Sum(t => t.parent.GetComp<CompWarehubLoadingCabinet>().Capacity);

        /// <summary>選好的疊數。已經在櫃子裡、但不在清單上的物品也要算。</summary>
        public int Selected
        {
            get
            {
                List<TransferableOneWay> transferables = Transferables;
                int stacks = 0;
                var listed = new HashSet<Thing>();
                foreach (TransferableOneWay transferable in transferables)
                {
                    if (!transferable.HasAnyThing)
                        continue;
                    stacks += CompWarehubLoadingCabinet.StacksFor(transferable.ThingDef, transferable.CountToTransfer);
                    listed.AddRange(transferable.things);
                }
                foreach (CompTransporter transporter in transporters)
                    stacks += transporter.innerContainer.Where(t => !listed.Contains(t)).Sum(t => CompWarehubLoadingCabinet.StacksFor(t.def, t.stackCount));
                return stacks;
            }
        }

        public override void PostOpen()
        {
            base.PostOpen();
            Recalculate();
        }

        private void Recalculate()
        {
            CalculateMethod.Invoke(vanilla, null);
            if ((bool)CanChangeGetter.Invoke(vanilla, null) && (bool)LoadingGetter.Invoke(vanilla, null))
                SetLoadedMethod.Invoke(vanilla, null);
            itemsWidget = new TransferableOneWayWidget(Transferables, null, null, "FormCaravanColonyThingCountTip".Translate(),
                drawMass: false, extraHeaderSpace: 0f, tile: transporters[0].parent.Map.Tile, drawMarketValue: true);
        }

        public override void WindowUpdate()
        {
            base.WindowUpdate();
            if (!Valid)
                Close(false);
        }

        public override void DoWindowContents(Rect inRect)
        {
            if (!Valid)
            {
                Close(false);
                return;
            }
            Text.Font = GameFont.Medium;
            Text.Anchor = TextAnchor.MiddleCenter;
            Widgets.Label(new Rect(0f, 0f, inRect.width, 35f), "RimWarehub_LoadTitle".Translate());
            Text.Font = GameFont.Small;
            int selected = Selected;
            int capacity = Capacity;
            GUI.color = selected > capacity ? ColorLibrary.RedReadable : Color.white;
            Widgets.Label(new Rect(0f, 38f, inRect.width, 26f), "RimWarehub_LoadSpace".Translate(capacity - selected, capacity));
            GUI.color = Color.white;
            Text.Anchor = TextAnchor.UpperLeft;

            var body = new Rect(17f, 70f, inRect.width - 34f, inRect.height - 70f - ButtonSize.y - 34f);
            Widgets.DrawMenuSection(body);
            // 原版清單把排序與搜尋列畫在座標 (0, 0)，要包在群組裡才會落在清單框內，不會蓋到標題。
            Rect list = body.ContractedBy(17f);
            Widgets.BeginGroup(list);
            itemsWidget.OnGUI(list.AtZero(), out bool _);
            Widgets.EndGroup();

            float y = inRect.height - ButtonSize.y - 17f;
            var accept = new Rect(inRect.width / 2f - ButtonSize.x / 2f, y, ButtonSize.x, ButtonSize.y);
            if (Widgets.ButtonText(accept, "AcceptButton".Translate()))
                Accept();
            if (Widgets.ButtonText(new Rect(accept.x - ButtonSize.x - 10f, y, ButtonSize.x, ButtonSize.y), "ResetButton".Translate()))
            {
                SoundDefOf.Tick_Low.PlayOneShotOnCamera();
                Recalculate();
            }
            if (Widgets.ButtonText(new Rect(accept.xMax + 10f, y, ButtonSize.x, ButtonSize.y), "CancelButton".Translate()))
                Close();
        }

        /// <summary>超過容量時擋下。回傳是否確認成功。</summary>
        public bool Accept()
        {
            int selected = Selected;
            if (selected > Capacity)
            {
                Messages.Message("RimWarehub_LoadOverCapacity".Translate(selected, Capacity), MessageTypeDefOf.RejectInput, false);
                return false;
            }
            if (!(bool)TryAcceptMethod.Invoke(vanilla, null))
                return false;
            SoundDefOf.Tick_High.PlayOneShotOnCamera();
            Close(false);
            return true;
        }

        public override void OnAcceptKeyPressed()
        {
            Accept();
        }
    }

    internal static class WarehubLoadingUtility
    {
        internal static bool AllLoadingCabinets(Dialog_LoadTransporters dialog)
        {
            List<CompTransporter> transporters = Dialog_WarehubLoad.TransportersOf(dialog);
            return !transporters.NullOrEmpty() && transporters.All(t => t.parent.GetComp<CompWarehubLoadingCabinet>() != null);
        }
    }

    [HarmonyPatch(typeof(WindowStack), nameof(WindowStack.Add))]
    internal static class Patch_WindowStack_Add_LoadCabinet
    {
        private static void Prefix(ref Window window)
        {
            if (window is Dialog_LoadTransporters dialog && Dialog_WarehubLoad.Supported && WarehubLoadingUtility.AllLoadingCabinets(dialog))
                window = new Dialog_WarehubLoad(dialog);
        }
    }

    /// <summary>裝卸櫃不能裝人員與動物。</summary>
    [HarmonyPatch(typeof(Dialog_LoadTransporters), "AddPawnsToTransferables")]
    internal static class Patch_Dialog_LoadTransporters_AddPawns
    {
        private static bool Prefix(Dialog_LoadTransporters __instance) => !WarehubLoadingUtility.AllLoadingCabinets(__instance);
    }

    /// <summary>裝卸櫃的「內容：…」太長時截斷，不讓資訊欄換行擠滿。</summary>
    [HarmonyPatch(typeof(CompTransporter), nameof(CompTransporter.CompInspectStringExtra))]
    internal static class Patch_CompTransporter_InspectTruncate
    {
        private const float Width = 400f;

        private static void Postfix(CompTransporter __instance, ref string __result)
        {
            if (__result.NullOrEmpty() || __instance.parent.GetComp<CompWarehubLoadingCabinet>() == null)
                return;
            GameFont font = Text.Font;
            Text.Font = GameFont.Small;
            __result = string.Join("\n", __result.Split('\n').Select(line => line.TrimEnd('\r').Truncate(Width)));
            Text.Font = font;
        }
    }
}
