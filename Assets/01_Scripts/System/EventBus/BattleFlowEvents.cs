using DiceHero.Core.Events;
using DiceHero.GameSystem.Battle;

namespace DiceHero.GameSystem.Events
{
    public readonly struct BattlePhaseChangedEvent : ISystemEvent
    {
        public readonly BattlePhase Phase;
        public readonly int TurnIndex;   // 1부터
        public BattlePhaseChangedEvent(BattlePhase phase, int turnIndex) { Phase = phase; TurnIndex = turnIndex; }
    }

    /// <summary>양쪽이 스탑해서 총합이 동시에 공개됐다. 플레이어 버튼 활성화 정보 포함.</summary>
    public readonly struct TotalsRevealedEvent : ISystemEvent
    {
        public readonly int PlayerTotal;
        public readonly int EnemyTotal;
        public readonly int TargetNumber;
        public readonly RollOutcome PlayerOutcome;
        public readonly RollOutcome EnemyOutcome;
        public readonly bool PlayerCanAct;       // false = 버스트, 행동 선택 없음
        public readonly bool PlayerCanCounter;

        public TotalsRevealedEvent(int playerTotal, int enemyTotal, int target, RollOutcome playerOutcome,
                                   RollOutcome enemyOutcome, bool playerCanAct, bool playerCanCounter)
        {
            PlayerTotal = playerTotal; EnemyTotal = enemyTotal; TargetNumber = target;
            PlayerOutcome = playerOutcome; EnemyOutcome = enemyOutcome;
            PlayerCanAct = playerCanAct; PlayerCanCounter = playerCanCounter;
        }
    }
}
