using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace RimWarehub
{
    /// <summary>內容視窗：左側是原版的物品分類樹，右側列出物品，可以搜尋、排序、切換方格與清單。</summary>
    public class Dialog_WarehubContents : Window
    {
        private const float LeftWidth = 220f;
        private const float Gap = 10f;
        private const float ToolbarHeight = 30f;
        private const float RowHeight = 32f;
        private const float CategoryRowHeight = 26f;
        private const float CellSize = 78f;
        private const int RefreshInterval = 30;

        // 記住上次的選擇，只在這次遊戲執行期間
        private static bool gridView = true;
        private static bool forbidExtracted = true;
        private static WarehubSortMode lastSort = WarehubSortMode.Category;
        private static bool lastDescending;

        private readonly IWarehubItemSource source;
        private readonly IWarehubTakeHandler take;
        private Vector2 categoryScroll;
        private Vector2 itemScroll;
        private int framesSinceRefresh;

        public WarehubContentsModel Model { get; }

        public IWarehubItemSource Source => source;

        public IWarehubTakeHandler TakeHandler => take;

        public Dialog_WarehubContents(IWarehubItemSource source, IWarehubTakeHandler take = null)
        {
            this.source = source;
            this.take = take;
            Model = new WarehubContentsModel(source) { sort = lastSort, descending = lastDescending };
            Model.ApplyFilter();
            doCloseX = true;
            draggable = true;
            resizeable = true;
            closeOnClickedOutside = false;
            absorbInputAroundWindow = false;
            preventCameraMotion = false;
        }

        /// <summary>舊的相容建構子。</summary>
        public Dialog_WarehubContents(IWarehubItemSource source, Building_WarehubTerminal terminal) : this(source, (IWarehubTakeHandler)terminal)
        {
        }

        public override Vector2 InitialSize => new Vector2(Mathf.Min(940f, UI.screenWidth), Mathf.Min(680f, UI.screenHeight));

        /// <summary>測試與展示用。</summary>
        internal static bool GridView
        {
            get => gridView;
            set => gridView = value;
        }

        public override void WindowUpdate()
        {
            base.WindowUpdate();
            if (!source.Valid)
            {
                Close(false);
                return;
            }
            if (++framesSinceRefresh >= RefreshInterval)
                Refresh();
        }

        private void Refresh()
        {
            framesSinceRefresh = 0;
            Model.Refresh();
        }

        public override void DoWindowContents(Rect inRect)
        {
            if (!source.Valid)
            {
                Close(false);
                return;
            }
            Text.Font = GameFont.Medium;
            string title = source.Label;
            if (take != null && !take.TitleSuffix.NullOrEmpty())
                title += " - " + take.TitleSuffix;
            Widgets.Label(new Rect(0f, 0f, inRect.width - 30f, 34f), title.Truncate(inRect.width - 30f));
            Text.Font = GameFont.Small;

            DrawToolbar(new Rect(0f, 40f, inRect.width, ToolbarHeight));

            var body = new Rect(0f, 40f + ToolbarHeight + 6f, inRect.width, inRect.height - 40f - ToolbarHeight - 6f - 30f);
            DrawCategories(new Rect(body.x, body.y, LeftWidth, body.height));
            var items = new Rect(body.x + LeftWidth + Gap, body.y, body.width - LeftWidth - Gap, body.height);
            Widgets.DrawMenuSection(items);
            items = items.ContractedBy(6f);
            if (Model.entries.Count == 0)
            {
                Text.Anchor = TextAnchor.MiddleCenter;
                GUI.color = Color.gray;
                Widgets.Label(items, "RimWarehub_Empty".Translate());
                GUI.color = Color.white;
                Text.Anchor = TextAnchor.UpperLeft;
            }
            else if (gridView)
            {
                DrawGrid(items);
            }
            else
            {
                DrawList(items);
            }

            (int used, int total) = source.Capacity;
            var footer = new Rect(0f, inRect.height - 24f, inRect.width, 24f);
            Widgets.Label(footer, "RimWarehub_FooterKinds".Translate(Model.TotalKinds, Model.TotalCount));
            Text.Anchor = TextAnchor.UpperRight;
            Widgets.Label(new Rect(footer.x, footer.y, footer.width - 24f, footer.height), "RimWarehub_CapacityUsed".Translate(used, total));
            Text.Anchor = TextAnchor.UpperLeft;
        }

        // ───────── 工具列 ─────────

        private void DrawToolbar(Rect rect)
        {
            float x = rect.x;
            GUI.DrawTexture(new Rect(x, rect.y + 5f, 20f, 20f), TexButton.Search);
            x += 26f;
            string search = Widgets.TextField(new Rect(x, rect.y + 2f, 200f, 26f), Model.search);
            if (search != Model.search)
            {
                Model.search = search;
                Model.ApplyFilter();
            }
            x += 210f;

            if (Widgets.ButtonText(new Rect(x, rect.y, 130f, rect.height), ("RimWarehub_Sort" + Model.sort).Translate()))
            {
                Find.WindowStack.Add(new FloatMenu(Enum.GetValues(typeof(WarehubSortMode)).Cast<WarehubSortMode>()
                    .Select(mode => new FloatMenuOption(("RimWarehub_Sort" + mode).Translate(), () =>
                    {
                        Model.sort = lastSort = mode;
                        Model.ApplyFilter();
                    })).ToList()));
            }
            x += 134f;
            if (Widgets.ButtonText(new Rect(x, rect.y, 30f, rect.height), Model.descending ? "▼" : "▲"))
            {
                Model.descending = lastDescending = !Model.descending;
                Model.ApplyFilter();
            }
            x += 40f;
            if (Widgets.ButtonText(new Rect(x, rect.y, 110f, rect.height), (gridView ? "RimWarehub_ViewGrid" : "RimWarehub_ViewList").Translate()))
            {
                gridView = !gridView;
                itemScroll = Vector2.zero;
            }
            x += 120f;
            if (take != null)
                Widgets.CheckboxLabeled(new Rect(x, rect.y + 3f, Mathf.Min(240f, rect.xMax - x), 24f), "RimWarehub_ForbidExtracted".Translate(), ref forbidExtracted);
        }

        // ───────── 分類 ─────────

        private void DrawCategories(Rect rect)
        {
            Widgets.DrawMenuSection(rect);
            rect = rect.ContractedBy(4f);
            List<WarehubTab> tabs = WarehubContentsTabs.Custom.Where(t => Model.tabCounts.TryGetValue(t.key, out int n) && n > 0).ToList();
            float height = (1 + Model.categoryRows.Count + tabs.Count) * CategoryRowHeight + (tabs.Count > 0 ? 12f : 0f);
            var view = new Rect(0f, 0f, rect.width - (height > rect.height ? 16f : 0f), height);
            Widgets.BeginScrollView(rect, ref categoryScroll, view);
            float y = 0f;
            if (CategoryRow(new Rect(0f, y, view.width, CategoryRowHeight), "RimWarehub_TabAll".Translate(), Model.TotalKinds, 0,
                Model.category == null && Model.tab == WarehubContentsTabs.AllKey, null))
                Model.SelectCategory(null);
            y += CategoryRowHeight;

            WarehubCategoryRow clicked = null;
            WarehubCategoryRow toggled = null;
            foreach (WarehubCategoryRow row in Model.categoryRows)
            {
                var rowRect = new Rect(0f, y, view.width, CategoryRowHeight);
                if (row.hasChildren)
                {
                    bool open = Model.expanded.Contains(row.category);
                    if (Widgets.ButtonImage(new Rect(row.depth * 12f, y + 4f, 18f, 18f), open ? TexButton.Collapse : TexButton.Reveal))
                        toggled = row;
                }
                if (CategoryRow(rowRect, row.category.LabelCap, row.count, row.depth, Model.category == row.category, null) && toggled == null)
                    clicked = row;
                y += CategoryRowHeight;
            }

            if (tabs.Count > 0)
            {
                Widgets.DrawLineHorizontal(4f, y + 5f, view.width - 8f, Color.gray);
                y += 12f;
                foreach (WarehubTab tab in tabs)
                {
                    if (CategoryRow(new Rect(0f, y, view.width, CategoryRowHeight), tab.label, Model.tabCounts[tab.key], 0, Model.tab == tab.key, tab.icon))
                        Model.SelectTab(tab.key);
                    y += CategoryRowHeight;
                }
            }
            Widgets.EndScrollView();

            // 繪製時不能改動正在列舉的清單
            if (toggled != null)
                Model.ToggleExpanded(toggled.category);
            else if (clicked != null)
                Model.SelectCategory(clicked.category);
        }

        private static bool CategoryRow(Rect rect, string label, int count, int depth, bool selected, Texture2D icon)
        {
            if (selected)
                Widgets.DrawHighlightSelected(rect);
            else if (Mouse.IsOver(rect))
                Widgets.DrawHighlight(rect);
            float x = 20f + depth * 12f;
            if (icon != null)
                GUI.DrawTexture(new Rect(0f, rect.y + 4f, 18f, 18f), icon);
            Text.Anchor = TextAnchor.MiddleLeft;
            Text.WordWrap = false;
            float width = rect.width - x - 40f;
            Widgets.Label(new Rect(x, rect.y, width, rect.height), label.Truncate(width));
            Text.Anchor = TextAnchor.MiddleRight;
            GUI.color = Color.gray;
            Widgets.Label(new Rect(rect.xMax - 40f, rect.y, 36f, rect.height), count.ToString());
            GUI.color = Color.white;
            Text.WordWrap = true;
            Text.Anchor = TextAnchor.UpperLeft;
            if (!Widgets.ButtonInvisible(rect))
                return false;
            SoundDefOf.Tick_Tiny.PlayOneShotOnCamera();
            return true;
        }

        // ───────── 物品 ─────────

        private void DrawGrid(Rect rect)
        {
            int columns = Mathf.Max(1, Mathf.FloorToInt((rect.width - 16f) / CellSize));
            int rows = Mathf.CeilToInt(Model.entries.Count / (float)columns);
            var view = new Rect(0f, 0f, rect.width - 16f, rows * CellSize);
            Widgets.BeginScrollView(rect, ref itemScroll, view);
            WarehubEntry clicked = null;
            for (int i = 0; i < Model.entries.Count; i++)
            {
                var cell = new Rect(i % columns * CellSize, i / columns * CellSize, CellSize - 4f, CellSize - 4f);
                if (cell.yMax < itemScroll.y || cell.y > itemScroll.y + rect.height)
                    continue;
                WarehubEntry entry = Model.entries[i];
                Widgets.DrawBoxSolid(cell, new Color(1f, 1f, 1f, 0.04f));
                DrawIcon(new Rect(cell.x + 11f, cell.y + 4f, 52f, 52f), entry);
                Text.Font = GameFont.Tiny;
                Text.Anchor = TextAnchor.LowerRight;
                Widgets.Label(new Rect(cell.x, cell.y, cell.width - 4f, cell.height - 1f), entry.count.ToStringCached());
                Text.Anchor = TextAnchor.UpperLeft;
                Text.Font = GameFont.Small;
                if (EntryButton(cell, entry))
                    clicked = entry;
            }
            Widgets.EndScrollView();
            if (clicked != null)
                OpenMenu(clicked);
        }

        private void DrawList(Rect rect)
        {
            bool showLocation = source is NetworkItemSource;
            float width = rect.width - 16f;
            float infoX = width - 26f;
            float locationW = showLocation ? 150f : 0f;
            float locationX = infoX - locationW - 4f;
            float valueX = locationX - 90f;
            float countX = valueX - 80f;

            Text.Font = GameFont.Tiny;
            GUI.color = Color.gray;
            Widgets.Label(new Rect(rect.x + 36f, rect.y, 200f, 20f), "RimWarehub_ColName".Translate());
            Text.Anchor = TextAnchor.UpperRight;
            Widgets.Label(new Rect(rect.x + countX, rect.y, 74f, 20f), "RimWarehub_ColCount".Translate());
            Widgets.Label(new Rect(rect.x + valueX, rect.y, 80f, 20f), "RimWarehub_ColValue".Translate());
            Text.Anchor = TextAnchor.UpperLeft;
            if (showLocation)
                Widgets.Label(new Rect(rect.x + locationX, rect.y, locationW, 20f), "RimWarehub_Location".Translate());
            GUI.color = Color.white;
            Text.Font = GameFont.Small;

            rect.yMin += 20f;
            var view = new Rect(0f, 0f, width, Model.entries.Count * RowHeight);
            Widgets.BeginScrollView(rect, ref itemScroll, view);
            WarehubEntry clicked = null;
            Text.WordWrap = false;
            for (int i = 0; i < Model.entries.Count; i++)
            {
                var row = new Rect(0f, i * RowHeight, width, RowHeight);
                if (row.yMax < itemScroll.y || row.y > itemScroll.y + rect.height)
                    continue;
                WarehubEntry entry = Model.entries[i];
                if (i % 2 == 1)
                    Widgets.DrawLightHighlight(row);
                DrawIcon(new Rect(2f, row.y + 2f, 28f, 28f), entry);
                Text.Anchor = TextAnchor.MiddleLeft;
                Widgets.Label(new Rect(36f, row.y, countX - 40f, RowHeight), entry.label.Truncate(countX - 40f));
                Text.Anchor = TextAnchor.MiddleRight;
                Widgets.Label(new Rect(countX, row.y, 74f, RowHeight), entry.count.ToString());
                Widgets.Label(new Rect(valueX, row.y, 80f, RowHeight), entry.totalValue.ToStringMoney("F0"));
                Text.Anchor = TextAnchor.MiddleLeft;
                if (showLocation)
                    Widgets.Label(new Rect(locationX, row.y, locationW, RowHeight), LocationLabel(entry).Truncate(locationW));
                Text.Anchor = TextAnchor.UpperLeft;
                if (Widgets.InfoCardButton(infoX, row.y + 4f, entry.First.GetInnerIfMinified()))
                    continue;
                if (EntryButton(new Rect(0f, row.y, infoX - 2f, RowHeight), entry))
                    clicked = entry;
            }
            Text.WordWrap = true;
            Widgets.EndScrollView();
            if (clicked != null)
                OpenMenu(clicked);
        }

        private static void DrawIcon(Rect rect, WarehubEntry entry)
        {
            Thing thing = entry.First;
            if (!thing.Destroyed)
                Widgets.ThingIcon(rect, thing.GetInnerIfMinified());
        }

        private bool EntryButton(Rect rect, WarehubEntry entry)
        {
            if (Mouse.IsOver(rect))
                Widgets.DrawHighlight(rect);
            // 選單開著時不顯示提示，否則會蓋住選單
            if (!Find.WindowStack.IsOpen<FloatMenu>())
                TooltipHandler.TipRegion(rect, () => Tooltip(entry), entry.key.GetHashCode());
            return Widgets.ButtonInvisible(rect);
        }

        private static string Tooltip(WarehubEntry entry)
        {
            string text = entry.label + "\n" + "RimWarehub_TipCount".Translate(entry.count, entry.totalValue.ToStringMoney("F0"));
            return text + "\n\n" + "RimWarehub_TipClickMenu".Translate().Colorize(Color.gray);
        }

        private static string LocationLabel(WarehubEntry entry)
        {
            List<Building_WarehubStorage> storages = entry.Storages.ToList();
            if (storages.Count == 0)
                return "";
            return storages.Count == 1 ? storages[0].LabelCap : (string)"RimWarehub_LocationMulti".Translate(storages.Count);
        }

        // ───────── 選單 ─────────

        private void OpenMenu(WarehubEntry entry)
        {
            List<FloatMenuOption> options = MenuOptions(entry);
            if (options.Count > 0)
                Find.WindowStack.Add(new FloatMenu(options));
        }

        public List<FloatMenuOption> MenuOptions(WarehubEntry entry)
        {
            var options = new List<FloatMenuOption>();
            if (take != null)
            {
                if (!take.CanTake(out string reason))
                {
                    options.Add(new FloatMenuOption(reason ?? "", null));
                }
                else
                {
                    int count = entry.count;
                    int stack = Mathf.Min(count, entry.First.def.stackLimit);
                    options.Add(new FloatMenuOption("RimWarehub_TakeOne".Translate(), () => DoTake(entry.key, 1)));
                    if (stack > 1)
                        options.Add(new FloatMenuOption("RimWarehub_TakeStack".Translate(stack), () => DoTake(entry.key, stack)));
                    if (count > stack)
                        options.Add(new FloatMenuOption("RimWarehub_TakeAll".Translate(count), () => DoTake(entry.key, count)));
                    if (count > 1)
                    {
                        options.Add(new FloatMenuOption("RimWarehub_TakeCustom".Translate(), () => Find.WindowStack.Add(
                            new Dialog_Slider(n => entry.label + " x" + n, 1, count, n => DoTake(entry.key, n), stack))));
                    }
                }
            }
            if (source is NetworkItemSource && entry.Storages.Any())
                options.Add(new FloatMenuOption("RimWarehub_SelectStorage".Translate(), () => SelectStorages(entry)));
            if (!entry.First.Destroyed)
                options.Add(new FloatMenuOption("RimWarehub_ShowInfo".Translate(), () => Find.WindowStack.Add(new Dialog_InfoCard(entry.First.GetInnerIfMinified()))));
            return options;
        }

        private void DoTake(WarehubEntryKey key, int count)
        {
            take.Take(key, count, forbidExtracted);
            Refresh();
        }

        /// <summary>關閉視窗、把鏡頭移過去（需要時切換地圖），再選取櫃子。</summary>
        public void SelectStorages(WarehubEntry entry)
        {
            List<Building_WarehubStorage> storages = entry.Storages.ToList();
            if (storages.Count == 0)
                return;
            Building_WarehubStorage target = storages.FirstOrDefault(s => s.Map == Find.CurrentMap) ?? storages[0];
            Close(false);
            CameraJumper.TryJump(target);
            Find.Selector.ClearSelection();
            foreach (Building_WarehubStorage storage in storages.Where(s => s.Map == Find.CurrentMap))
                Find.Selector.Select(storage);
        }
    }
}
