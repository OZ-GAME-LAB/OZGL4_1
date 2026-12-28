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
        Full,             // 열린 칸이 모두 찼음 → 호출 측이 TryReplace로 이어간다
        InvalidSlot,
        NullRun,
        Duplicate         // 같은 유물(등급만 다름)이 이미 있음 → TryAcquire를 쓰면 그 칸을 교체한다
    }

    /// <summary>TryAcquire 결과.</summary>
    public enum ItemAcquireResult : byte
    {
        Added = 0,        // 빈칸에 넣음
        Replaced,         // 같은 유물이 있어 그 칸을 교체함 (등급이 달라진다)
        AlreadyOwned,     // 똑같은 아이템을 이미 갖고 있음 (변화 없음)
        Full,             // 같은 유물은 없고 열린 칸이 모두 참 (호출 측이 교체할 칸을 고른다)
        Failed            // 없는 ID, 런 없음 등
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
        public const int Capacity = RunState.ItemSlotMax;   // 최대 칸 수 (열려 있는 칸은 OpenSlots)

        public static int OpenSlots(RunState run) => run == null ? 0 : run.ItemSlotsOpen;
        public static int Count(RunState run) => run == null ? 0 : run.ItemCount;
        public static bool IsFull(RunState run) => run != null && run.ItemCount >= run.ItemSlotsOpen;

        /// <summary>유물 칸을 더 연다 (보상). 이미 5칸이면 false.</summary>
        public static bool TryOpenSlot(RunState run, int amount = 1)
        {
            if (run == null || !run.TryOpenItemSlot(amount)) return false;
            SystemEventBus.Publish(new ItemInventoryChangedEvent(ItemChangeKind.Reset, -1, null, null));   // 칸 수가 바뀌었으니 UI가 다시 그린다
            return true;
        }

        /// <summary>똑같은 아이템(ID까지 같음)을 이미 갖고 있나. 보상 / 상점에서 이미 가진 것을 또 내놓지 않을 때 쓴다.</summary>
        public static bool Owns(RunState run, string itemId)
        {
            if (run == null || string.IsNullOrEmpty(itemId)) return false;
            for (int i = 0; i < Capacity; i++) if (run.GetItemId(i) == itemId) return true;
            return false;
        }

        /// <summary>같은 유물(등급 무관)이 들어 있는 칸. 없으면 -1.</summary>
        public static int FindSameRelic(RunState run, ItemDefinition def)
        {
            if (run == null || def == null) return -1;
            for (int i = 0; i < Capacity; i++)
            {
                string id = run.GetItemId(i);
                if (string.IsNullOrEmpty(id)) continue;
                if (def.IsSameRelic(ItemCatalog.Get(id))) return i;
            }
            return -1;
        }

        /// <summary>
        /// 유물을 얻는 표준 경로 (보상 / 상점). 같은 유물이 있으면 그 칸을 교체하고(등급이 바뀐다), 없으면 빈칸에 넣는다.
        /// Full이면 아무것도 바꾸지 않았으니 호출 측이 칸을 골라 TryReplace를 부른다.
        /// </summary>
        public static bool TryAcquire(RunState run, string itemId, out int slot, out ItemAcquireResult result)
        {
            slot = -1;
            ItemDefinition def = ItemCatalog.Get(itemId);
            if (run == null || def == null) { result = ItemAcquireResult.Failed; return false; }

            int same = FindSameRelic(run, def);
            if (same >= 0)
            {
                slot = same;
                if (run.GetItemId(same) == itemId) { result = ItemAcquireResult.AlreadyOwned; return false; }
                string old = run.GetItemId(same);
                if (!run.TryReplaceItem(same, itemId)) { result = ItemAcquireResult.Failed; return false; }
                SystemEventBus.Publish(new ItemInventoryChangedEvent(ItemChangeKind.Replaced, same, itemId, old));
                result = ItemAcquireResult.Replaced;
                return true;
            }

            if (!run.TryAddItem(itemId, out slot)) { slot = -1; result = ItemAcquireResult.Full; return false; }
            SystemEventBus.Publish(new ItemInventoryChangedEvent(ItemChangeKind.Added, slot, itemId, null));
            result = ItemAcquireResult.Added;
            return true;
        }

        public static ItemDefinition Get(RunState run, int slot)
            => run == null ? null : ItemCatalog.Get(run.GetItemId(slot));

        /// <summary>쿨타임이 끝나 쓸 수 있는 상태인가.</summary>
        public static bool IsReady(RunState run, int slot) => run != null && run.GetItemCooldown(slot) <= 0;

        public static bool TryAdd(RunState run, string itemId, out int slot, out ItemError error)
        {
            slot = -1;
            if (run == null) return Fail(ItemError.NullRun, out error);
            ItemDefinition def = ItemCatalog.Get(itemId);
            if (def == null) return Fail(ItemError.NullDefinition, out error);
            if (FindSameRelic(run, def) >= 0) return Fail(ItemError.Duplicate, out error);   // 같은 유물은 중첩 불가 (TryAcquire가 교체해 준다)
            if (!run.TryAddItem(itemId, out slot)) return Fail(ItemError.Full, out error);

            error = ItemError.None;
            SystemEventBus.Publish(new ItemInventoryChangedEvent(ItemChangeKind.Added, slot, itemId, null));
            return true;
        }

        /// <summary>그 칸의 아이템을 새 아이템으로 바꾼다 (이전 아이템은 사라지고, 새 아이템은 쿨타임 없이 시작).</summary>
        public static bool TryReplace(RunState run, int slot, string itemId, out ItemError error)
        {
            if (run == null) return Fail(ItemError.NullRun, out error);
            ItemDefinition def = ItemCatalog.Get(itemId);
            if (def == null) return Fail(ItemError.NullDefinition, out error);
            string old = run.GetItemId(slot);
            if (string.IsNullOrEmpty(old)) return Fail(ItemError.InvalidSlot, out error);
            int same = FindSameRelic(run, def);
            if (same >= 0 && same != slot) return Fail(ItemError.Duplicate, out error);   // 다른 칸에 같은 유물이 있음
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
            if (amount <= 0 || run == null) return amount;   // 같은 유물은 중첩되지 않으므로 보통 한 개분만 더해진다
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
            string name = ZString.Format("[{0}] {1}", GradeLabel(d.Grade), d.Name);
            return cd > 0 ? ZString.Format("{0} (쿨타임 {1})", name, cd) : name;
        }

        public static string GradeLabel(Grade g) => g switch
        {
            Grade.Common => "일반",
            Grade.Rare => "희귀",
            Grade.Epic => "영웅",
            Grade.Legend => "전설",
            _ => ""
        };

        private static bool Fail(ItemError e, out ItemError error) { error = e; return false; }
    }
}
