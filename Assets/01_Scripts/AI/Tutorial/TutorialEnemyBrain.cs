using DiceHero.GameSystem.Dice;
using DiceHero.GameSystem.Battle;

namespace DiceHero.GameSystem.Tutorial
{
    /// <summary>
    /// 튜토리얼 전용 적 AI (스크립트대로만 움직인다). 턴마다 굴리는 횟수가 정해져 있고 행동은 항상 공격.
    /// 눈 값은 BattleSetup.EnemyForcedRolls가 정한다 (이 AI는 "몇 번 굴릴지"만 정함).
    /// </summary>
    public sealed class TutorialEnemyBrain : IEnemyBrain, IEnemyBattleLifecycle
    {
        // 1~4턴에 굴리는 횟수. 이후 턴이 생기면 1번.
        private static readonly int[] RollsPerTurn = { 1, 2, 2, 2 };

        private int _turn;

        void IEnemyBattleLifecycle.OnBattleStarted() => _turn = 0;
        void IEnemyBattleLifecycle.OnRollResolved(in DiceRollBatch batch) { }
        void IEnemyBattleLifecycle.OnTurnResolved(in TurnResult result) => _turn++;

        public int DecideRoll(in EnemyRollContext context, DiceSelection[] buffer)
        {
            int planned = _turn < RollsPerTurn.Length ? RollsPerTurn[_turn] : 1;
            if (context.RollCount >= planned) return 0;

            int slot = context.RollCount;
            if (slot >= context.SlotCount) return 0;
            buffer[0] = new DiceSelection(slot);
            return 1;
        }

        public BattleAction DecideAction(in EnemyActionContext context) => BattleAction.Attack;
    }
}
