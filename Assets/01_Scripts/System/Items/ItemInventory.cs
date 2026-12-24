using Cysharp.Text;
using Data;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Events;
using DiceHero.GameSystem.Items;

namespace DiceHero.GameSystem.Items
{
    public enum ItemError : byte
    {
        None = 0,
        NullDefinition,   // 없는 아이템 ID
        Full,             // 5칸이 모두 찼음 → 호출 측이 TryReplace로 이어간다
        InvalidSlot,
        NullRun
    }

    /// <summary>
    /// 아이템 5칸 관리 (패시브 전용). 값은 RunState에 저장되고, 여기서는 규칙 검사와 이벤트 발행만 한다.
    ///
    ///   ItemInventory.TryAdd(run, "ITEM_BURSTGUARD", out int slot, out var err);
    ///   if (err == ItemError.Full) ItemInventory.TryReplace(run, chosenSlot, id, out err);   // 가득 찼을 때 교체
    /// 전투 중에도 호출할 수 있지만, 전투는 시작 시점의 목록으로 계산한다.
    /// </summary>
    public static class ItemInventory
    {
        public const int Capacity = RunState.ItemSlotMax;

        public static int Count(RunState run) => run == null ? 0 : run.ItemCount;
        public static bool IsFull(RunState run) => run != null && run.ItemCount >= Capacity;

        public static ItemDefinition Get(RunState run, int slot)
            => run == null ? null : ItemCatalog.Get(run.GetItemId(slot));

        /// <summary>쿨타임이 끝나 쓸 수 있는 상태인가.</summary>
        public static bool IsReady(RunState run, int slot) => run != null && run.GetItemCooldown(slot) <= 0;

        public static bool TryAdd(RunState run, string itemId, out int slot, out ItemError error)
        {
            slot = -1;
            if (run == null) return Fail(ItemError.NullRun, out error);
            if (ItemCatalog.Get(itemId) == null) return Fail(ItemError.NullDefinition, out error);
            if (!run.TryAddItem(itemId, out slot)) return Fail(ItemError.Full, out error);

            error = ItemError.None;
            SystemEventBus.Publish(new ItemInventoryChangedEvent(ItemChangeKind.Added, slot, itemId, null));
            return true;
        }

        /// <summary>그 칸의 아이템을 새 아이템으로 바꾼다 (이전 아이템은 사라지고, 새 아이템은 쿨타임 없이 시작).</summary>
        public static bool TryReplace(RunState run, int slot, string itemId, out ItemError error)
        {
            if (run == null) return Fail(ItemError.NullRun, out error);
            if (ItemCatalog.Get(itemId) == null) return Fail(ItemError.NullDefinition, out error);
            string old = run.GetItemId(slot);
            if (string.IsNullOrEmpty(old)) return Fail(ItemError.InvalidSlot, out error);
            if (!run.TryReplaceItem(slot, itemId)) return Fail(ItemError.InvalidSlot, out error);

            error = ItemError.None;
            SystemEventBus.Publish(new ItemInventoryChangedEvent(ItemChangeKind.Replaced, slot, itemId, old));
            return true;
        }

        public static bool TryRemove(RunState run, int slot)
        {
            if (run == null) return false;
            string old = run.GetItemId(slot);
            if (string.IsNullOrEmpty(old) || !run.TryRemoveItem(slot)) return false;
            SystemEventBus.Publish(new ItemInventoryChangedEvent(ItemChangeKind.Removed, slot, null, old));
            return true;
        }

        public static void Clear(RunState run)
        {
            if (run == null) return;
            run.ClearItems();
            SystemEventBus.Publish(new ItemInventoryChangedEvent(ItemChangeKind.Reset, -1, null, null));
        }

        /// <summary>종류로 찾기 (같은 종류가 여러 개면 가장 앞 칸).</summary>
        public static bool Find(RunState run, ItemKind kind, out ItemDefinition def, out int slot)
        {
            def = null; slot = -1;
            if (run == null) return false;
            for (int i = 0; i < Capacity; i++)
            {
                ItemDefinition d = ItemCatalog.Get(run.GetItemId(i));
                if (d == null || d.Kind != kind) continue;
                def = d; slot = i;
                return true;
            }
            return false;
        }

        /// <summary>DP(골드) 획득량 보정. 얻는 양(양수)에만 적용한다. 상점 환불처럼 "되돌리는" 경우에는 쓰지 않는다.</summary>
        public static int ScaleGoldGain(RunState run, int amount)
        {
            if (amount <= 0 || run == null) return amount;
            int percent = 0;
            for (int i = 0; i < Capacity; i++)
            {
                ItemDefinition d = ItemCatalog.Get(run.GetItemId(i));
                if (d != null && d.Kind == ItemKind.DpGain) percent += d.Value;
            }
            return percent <= 0 ? amount : (int)(((long)amount * (100 + percent) + 50) / 100);
        }

        public static string Describe(RunState run, int slot)
        {
            ItemDefinition d = Get(run, slot);
            if (d == null) return "";
            int cd = run.GetItemCooldown(slot);
            return cd > 0 ? ZString.Format("{0} (쿨타임 {1})", d.Name, cd) : d.Name;
        }

        private static bool Fail(ItemError e, out ItemError error) { error = e; return false; }
    }
}
