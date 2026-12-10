namespace AI
{
    // 행동 선택 시점에 AI가 확인할 수 있는 전투 정보

    public readonly struct EnemyActionContext
    {
        public int enemyHp { get; }
        public int enemyMaxHp { get; }
        public int enemySum { get; }
        public int playerSum { get; }
        public int targetNumber { get; }
        public int remainingCounterCount { get; }
        public bool totalsRevealed { get; }

        public EnemyActionContext(int enemyHp, int enemyMaxHp, int enemySum, int playerSum, int targetNumber, int remainingCounterCount, bool totalsRevealed)
        {
            this.enemyHp = enemyHp;
            this.enemyMaxHp = enemyMaxHp;
            this.enemySum = enemySum;
            this.playerSum = playerSum;
            this.targetNumber = targetNumber;
            this.remainingCounterCount = remainingCounterCount;
            this.totalsRevealed = totalsRevealed;
        }
    }
}