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
        NullDefinition,
        InvalidSaveData
    }

    /// <summary>저장용 데이터(JsonUtility 호환). DiceIds의 -1은 빈칸.</summary>
    [Serializable]
    public struct InventorySaveData
    {
        public int Capacity;
        public int[] DiceIds;
    }

    /// <summary>저장된 id → 정의 변환. Data 파트(시트/ScriptableObject)가 구현한다. 없으면 null.</summary>
    public interface IDiceDefinitionLookup
    {
        DiceDefinition Get(int diceId);
    }
}
