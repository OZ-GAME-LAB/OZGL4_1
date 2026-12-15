using Team = DiceHero.GameSystem.Battle;

namespace AI
{
    // 실제 플레이어 선택은 넣지 않는다. 공개된 상태와 지난 적 행동만 전달한다.
    public readonly struct EnemyActionContext
    {
        public BattleFighterState enemy { get; }
        public BattleFighterState player { get; }
        public int targetNumber { get; }
        public int playerComboCount { get; }
        public bool totalsRevealed { get; }
        public EnemyActionType lastEnemyAction { get; }
        public int consecutiveEnemyActions { get; }
        public Team.BattleRuleSet rules { get; }

        public int enemyHp => enemy.hp;
        public int enemyMaxHp => enemy.maxHp;
        public int enemySum => BattleTurnResolver.ClampTotal(enemy.sum);
        public int playerSum => BattleTurnResolver.ClampTotal(player.sum);
        public int remainingCounterCount => enemy.counterCount;

        public EnemyActionContext(BattleFighterState enemy, BattleFighterState player, int targetNumber, int playerComboCount, bool totalsRevealed, EnemyActionType lastEnemyAction = EnemyActionType.None, int consecutiveEnemyActions = 0, Team.BattleRuleSet? rules = null)
        {
            this.enemy = enemy;
            this.player = player;
            this.targetNumber = targetNumber;
            this.playerComboCount = playerComboCount;
            this.totalsRevealed = totalsRevealed;
            this.lastEnemyAction = lastEnemyAction;
            this.consecutiveEnemyActions = consecutiveEnemyActions;
            this.rules = rules ?? Team.BattleRuleSet.Default;
        }

        // 예전 개별 테스트와의 컴파일 호환용. 통합 테스트는 위 생성자를 사용한다.
        public EnemyActionContext(int enemyHp, int enemyMaxHp, int enemySum, int playerSum, int targetNumber, int remainingCounterCount, bool totalsRevealed) : this(new BattleFighterState(enemyHp, enemyMaxHp, 0, enemySum, remainingCounterCount), new BattleFighterState(100, 100, 0, playerSum, 1), targetNumber, 0, totalsRevealed)
        {
        }
    }
}

