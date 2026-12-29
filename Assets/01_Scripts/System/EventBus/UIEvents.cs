using DiceHero.Core.Events;
using DiceHero.GameSystem.Battle;

namespace DiceHero.UI.Events
{
    public readonly struct DamageTextRequestedEvent : IUIEvent
    {
        public readonly bool TargetIsPlayer;
        public readonly int Amount;
        public readonly bool IsHeal;
        public DamageTextRequestedEvent(bool targetIsPlayer, int amount, bool isHeal)
        { TargetIsPlayer = targetIsPlayer; Amount = amount; IsHeal = isHeal; }
    }

    public readonly struct BlackjackEffectRequestedEvent : IUIEvent
    {
        public readonly float Multiplier;
        public BlackjackEffectRequestedEvent(float multiplier) { Multiplier = multiplier; }
    }

    /// <summary>ROLL 버튼: 선택한 주사위 칸 하나를 굴린다. Choose 주사위만 chosenValue 지정.</summary>
    public readonly struct RollPressedEvent : IUIEvent
    {
        public readonly int SlotIndex;
        public readonly int ChosenValue;
        public RollPressedEvent(int slotIndex, int chosenValue = 0) { SlotIndex = slotIndex; ChosenValue = chosenValue; }
    }

    public readonly struct StopPressedEvent : IUIEvent { }

    /// <summary>공격 / 힐 / 카운터 버튼.</summary>
    public readonly struct ActionPressedEvent : IUIEvent
    {
        public readonly BattleAction Action;
        public ActionPressedEvent(BattleAction action) { Action = action; }
    }

    /// <summary>주사위 칸을 눌러 선택했다 (선택 해제는 제외). 튜토리얼의 "주사위 고르기" 단계가 쓴다.</summary>
    public readonly struct DiceSlotSelectedEvent : IUIEvent
    {
        public readonly int SlotIndex;
        public DiceSlotSelectedEvent(int slotIndex) { SlotIndex = slotIndex; }
    }

    /// <summary>전투 중 주사위 두 칸의 위치를 맞바꿨다 (이미 굴린 주사위 표시를 칸과 함께 옮기기 위해).</summary>
    public readonly struct DiceSlotsSwappedEvent : IUIEvent
    {
        public readonly int A, B;
        public DiceSlotsSwappedEvent(int a, int b) { A = a; B = b; }
    }

    /// <summary>연출(총합 공개, 결과)이 끝났을 때 연출 담당이 발행.</summary>
    public readonly struct PresentationFinishedEvent : IUIEvent { }
}
