using DiceHero.Core.Events;

namespace DiceHero.GameSystem.Events
{
    public enum InventoryChangeKind : byte
    {
        Added = 0,
        Replaced = 1,
        Discarded = 2,
        CapacityExpanded = 3,   // SlotIndex = 새로 열린 칸
        Reset = 4,              // 시작 상태로 초기화 또는 저장 데이터 복원 → UI는 전체 갱신
        Moved = 5               // 두 칸의 위치를 맞바꿨다 (드래그 앤 드롭). SlotIndex = 옮긴 칸, DiceId = 그 칸에 지금 있는 주사위(빈칸이면 null), PreviousDiceId = 맞바꾼 칸에 지금 있는 주사위(빈칸이면 null)
    }

    /// <summary>인벤토리가 바뀌었다. 없는 칸 번호는 -1, 없는 주사위 ID는 null.</summary>
    public readonly struct InventoryChangedEvent : ISystemEvent
    {
        public readonly InventoryChangeKind Kind;
        public readonly int SlotIndex;
        public readonly string DiceId;           // 변경 후 그 칸의 주사위 (Dice 탭 ID)
        public readonly string PreviousDiceId;   // 변경 전 그 칸의 주사위

        public InventoryChangedEvent(InventoryChangeKind kind, int slotIndex, string diceId, string previousDiceId)
        { Kind = kind; SlotIndex = slotIndex; DiceId = diceId; PreviousDiceId = previousDiceId; }
    }
}
