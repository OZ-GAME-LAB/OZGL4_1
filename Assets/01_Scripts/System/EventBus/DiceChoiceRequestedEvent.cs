using DiceHero.Core.Events;

namespace DiceHero.GameSystem.Events
{
    /// <summary>굴림이 선택 입력을 기다릴 때 한 번 발행된다. Option 0과 1을 TryChooseDiceOption에 전달한다.</summary>
    public readonly struct DiceChoiceRequestedEvent : ISystemEvent
    {
        public readonly int SlotIndex;
        public readonly string DiceId;
        public readonly bool IsBonusRoll;
        public readonly int FirstValue, SecondValue;

        public DiceChoiceRequestedEvent(int slotIndex, string diceId, bool isBonusRoll, int firstValue, int secondValue)
        {
            SlotIndex = slotIndex;
            DiceId = diceId;
            IsBonusRoll = isBonusRoll;
            FirstValue = firstValue;
            SecondValue = secondValue;
        }
    }
}
