using DiceHero.Core.Events;

namespace DiceHero.GameSystem.Events
{
    public enum ItemChangeKind : byte
    {
        Added = 0,
        Replaced = 1,
        Removed = 2,
        Reset = 3        // 전체 초기화 또는 저장 데이터 복원 → UI는 전체 갱신
    }

    /// <summary>아이템 칸이 바뀌었다. 없는 칸 번호는 -1, 없는 아이템 ID는 null.</summary>
    public readonly struct ItemInventoryChangedEvent : ISystemEvent
    {
        public readonly ItemChangeKind Kind;
        public readonly int SlotIndex;
        public readonly string ItemId;
        public readonly string PreviousItemId;

        public ItemInventoryChangedEvent(ItemChangeKind kind, int slotIndex, string itemId, string previousItemId)
        { Kind = kind; SlotIndex = slotIndex; ItemId = itemId; PreviousItemId = previousItemId; }
    }

    /// <summary>전투 중 아이템이 발동했다 (UI 연출/로그용). Amount = 효과 수치(없으면 0).</summary>
    public readonly struct ItemTriggeredEvent : ISystemEvent
    {
        public readonly int SlotIndex;
        public readonly string ItemId;
        public readonly int Amount;

        public ItemTriggeredEvent(int slotIndex, string itemId, int amount)
        { SlotIndex = slotIndex; ItemId = itemId; Amount = amount; }
    }
}
