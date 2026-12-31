using DiceHero.Core.Events;
using DiceHero.GameSystem.Battle;
using DiceHero.GameSystem.Dice;

namespace DiceHero.GameSystem.Events
{
    /// <summary>
    /// 양쪽이 스탑한 뒤, 교환·강탈이 총합에 적용되기 직전의 굴림 상태. TotalsRevealedEvent 바로 앞에 온다.
    /// 교환·강탈·폭군·치유·파괴 주사위의 연출용 (몬스터가 무엇을 굴렸는지는 공개 전까지 알리지 않으므로 이때 함께 보낸다).
    /// 작성자: RMS
    /// </summary>
    public readonly struct DiceTurnsRevealedEvent : ISystemEvent
    {
        public readonly DiceTurnState Player;
        public readonly DiceTurnState Enemy;
        public DiceTurnsRevealedEvent(in DiceTurnState player, in DiceTurnState enemy) { Player = player; Enemy = enemy; }
    }

    /// <summary>치유·파괴 주사위로 쌓인 강화량이 바뀌었다. 스탯 숫자 옆에 더해서 보여 준다 (0이면 강화 없음).</summary>
    public readonly struct DiceBoostChangedEvent : IUIEvent
    {
        public readonly bool IsPlayer;
        public readonly int Attack;   // 다음 공격에 더해질 공격력
        public readonly int Heal;     // 다음 회복에 더해질 회복력
        public DiceBoostChangedEvent(bool isPlayer, int attack, int heal) { IsPlayer = isPlayer; Attack = attack; Heal = heal; }
    }

    /// <summary>BLACK JACK!! / BUST!! 문구가 화면에 나오는 순간. 효과음은 이걸 받으면 연출 시간이 달라져도 화면과 맞는다.</summary>
    public readonly struct OutcomeShownEvent : IUIEvent
    {
        public readonly bool IsPlayer;
        public readonly RollOutcome Outcome;
        public OutcomeShownEvent(bool isPlayer, RollOutcome outcome) { IsPlayer = isPlayer; Outcome = outcome; }
    }
}
