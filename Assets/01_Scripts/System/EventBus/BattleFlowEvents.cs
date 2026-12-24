using DiceHero.Core.Events;
using DiceHero.GameSystem.Battle;

namespace DiceHero.GameSystem.Events
{
    public readonly struct BattlePhaseChangedEvent : ISystemEvent
    {
        public readonly BattlePhase Phase;
        public readonly int TurnIndex;   // 1부터
        public readonly bool HidePlayerTotal;

        public BattlePhaseChangedEvent(BattlePhase phase, int turnIndex, bool hidePlayerTotal = false)
        {
            Phase = phase;
            TurnIndex = turnIndex;
            HidePlayerTotal = hidePlayerTotal;
        }
    }

    /// <summary>
    /// 양쪽이 스탑해서 총합이 동시에 공개됐다. 플레이어 버튼 활성화 정보 포함.
    /// PlayerTotal / EnemyTotal은 판정용(0 보정), PlayerRawTotal / EnemyRawTotal은 화면 표시용(음수 가능, 마이너스 주사위).
    /// </summary>
    public readonly struct TotalsRevealedEvent : ISystemEvent
    {
        public readonly int PlayerTotal;
        public readonly int EnemyTotal;
        public readonly int PlayerRawTotal;      // 보정 전 총합 (음수 가능). 화면 표시용 (RMS)
        public readonly int EnemyRawTotal;
        public readonly int TargetNumber;
        public readonly RollOutcome PlayerOutcome;
        public readonly RollOutcome EnemyOutcome;
        public readonly bool PlayerCanAct;       // false = 버스트, 행동 선택 없음
        public readonly bool PlayerCanCounter;


        /// <param name="playerRawTotal">보정 전 총합. 생략하면 playerTotal과 같게 둔다 (기존 호출 호환).</param>
        public TotalsRevealedEvent(int playerTotal, int enemyTotal, int target, RollOutcome playerOutcome,
                                   RollOutcome enemyOutcome, bool playerCanAct, bool playerCanCounter,
                                   int playerRawTotal = int.MinValue, int enemyRawTotal = int.MinValue)
        {
            PlayerTotal = playerTotal; EnemyTotal = enemyTotal; TargetNumber = target;
            PlayerRawTotal = playerRawTotal == int.MinValue ? playerTotal : playerRawTotal;
            EnemyRawTotal = enemyRawTotal == int.MinValue ? enemyTotal : enemyRawTotal;
            PlayerOutcome = playerOutcome; EnemyOutcome = enemyOutcome;
            PlayerCanAct = playerCanAct; PlayerCanCounter = playerCanCounter;
        }
    }
}
