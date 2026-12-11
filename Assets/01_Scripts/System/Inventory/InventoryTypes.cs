using System;
using DiceHero.GameSystem.Dice;

namespace DiceHero.GameSystem.Inventory
{
    public enum InventoryError : byte
    {
        None = 0,
        Locked,            // 전투 중 등 변경 불가 상태
        InvalidSlot,       // 범위 밖이거나 아직 열리지 않은 칸
        SlotEmpty,
        Full,              // 빈칸 없음 → 교체 필요
        LastDice,          // 인벤토리에는 최소 1개의 주사위가 남아야 함
        AtMaxCapacity,
        NullDefinition     // 없는 주사위 ID
    }

    // 저장은 RunState가 한다 (RunState.DiceSlots). 별도 InventorySaveData는 두지 않는다.

    /// <summary>주사위 ID → 정의 변환. Data 파트 구현: Data.DiceDefinitions.Lookup. 없으면 null.</summary>
    public interface IDiceDefinitionLookup
    {
        DiceDefinition Get(string diceId);
    }
}
