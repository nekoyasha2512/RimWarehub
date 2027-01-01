using Verse;

namespace RimWarehub
{
    public enum WarehubCapacityMode
    {
        Stacks,
        Items
    }

    /// <summary>儲存櫃的 XML 設定。</summary>
    public class WarehubStorageExtension : DefModExtension
    {
        /// <summary>只影響說明；兩種模式的計數方式相同，每疊算 1。</summary>
        public WarehubCapacityMode capacityMode = WarehubCapacityMode.Stacks;

        public bool hideStoredItems = true;

        public bool protectStoredItems = true;

        /// <summary>分類規則名稱，空白 = 不自動產生過濾，用 XML 的設定。</summary>
        public string filterRule;

        /// <summary>設了就是冰箱。實際溫度用調溫元件的設定，沒有元件時才用這個值。</summary>
        public float coolTemperature = float.NaN;

        /// <summary>每格屍體總重上限（kg），0 = 不限制。整座上限 = 每格 × 格數，不隨容量修正器改變。</summary>
        public float maxCorpseMassPerCell;

        public bool IsFridge => !float.IsNaN(coolTemperature);
    }
}
