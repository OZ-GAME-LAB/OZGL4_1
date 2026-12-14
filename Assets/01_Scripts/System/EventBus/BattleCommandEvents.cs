using DiceHero.Core.Events;

namespace DiceHero.UI.Events
{
    

    /// <summary>화면 가운데 주사위 굴림 연출이 끝났다. 이 시점부터 총합 표시가 갱신되고 ROLL/STOP이 다시 켜진다.</summary>
    public readonly struct RollAnimationFinishedEvent : IUIEvent
    {
        public readonly int SlotIndex;
        public readonly string DiceId;
        public readonly int Value;           // 나온 눈 (황금/마이너스 주사위는 음수 가능)
        public readonly int RunningTotal;    // 이번 굴림까지의 누적 총합 (0 보정)
        public RollAnimationFinishedEvent(int slotIndex, string diceId, int value, int runningTotal)
        { SlotIndex = slotIndex; DiceId = diceId; Value = value; RunningTotal = runningTotal; }
    }
}
