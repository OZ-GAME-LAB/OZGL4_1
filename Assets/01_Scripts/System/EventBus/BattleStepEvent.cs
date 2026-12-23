using DiceHero.Core.Events;
using DiceHero.GameSystem.Battle;

namespace DiceHero.UI.Events
{
    /// <summary>결과 연출의 한 순간. 선공 → 후공 순서로 하나씩 온다.</summary>
    public enum BattleStep : byte
    {
        ActionReveal = 0,   // 행동 배지가 뜬다 (공격 / 회복 / 카운터 / 행동 불가)
        ComboApply = 1,     // "x2" 배율이 붙는다
        AttackStart = 2,    // 공격 동작 시작 (휘두르기. 카운터 반격도 포함, Action으로 구분)
        Hit = 3,            // 공격이 닿아 상대가 맞는다. Amount = 피해
        Heal = 4,           // 회복한다. Amount = 회복량 (체력이 가득 차면 0)
        CounterBlock = 5,   // 카운터로 막았다 "막음!"
        CounterMiss = 6,    // 카운터가 헛돌았다 "빗나감"
        NoEffect = 7,       // 공격했는데 피해가 0이거나 행동하지 못했다
        Death = 8,          // 쓰러진다
    }

    /// <summary>
    /// 결과 연출이 진행되는 순간마다 BattlePresentationDirector가 발행한다. 효과음처럼 연출과 딱 맞춰야 하는 곳에서 구독한다.
    /// 시간을 따로 재지 않아도 화면과 같은 순간에 온다.
    /// 작성자: RMS
    /// </summary>
    public readonly struct BattleStepEvent : IUIEvent
    {
        public readonly BattleStep Step;
        /// <summary>이 순간의 주인공이 플레이어인지. Hit은 때린 쪽(맞은 쪽은 반대), 나머지는 그 행동을 하거나 당한 본인.</summary>
        public readonly bool ActorIsPlayer;
        /// <summary>주인공이 고른 행동. 버스트면 None.</summary>
        public readonly BattleAction Action;
        public readonly bool IsBlackjack;
        public readonly int Amount;

        public BattleStepEvent(BattleStep step, bool actorIsPlayer, BattleAction action, bool isBlackjack, int amount = 0)
        { Step = step; ActorIsPlayer = actorIsPlayer; Action = action; IsBlackjack = isBlackjack; Amount = amount; }
    }
}
