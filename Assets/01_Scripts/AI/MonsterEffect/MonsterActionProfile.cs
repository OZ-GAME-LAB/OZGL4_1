namespace AI.MonsterEffect
{
    /// <summary>공통 전투 점수에 더하는 성향 값. 후보 제거 또는 행동 강제에는 사용하지 않는다.</summary>
    public readonly struct MonsterActionProfile
    {
        public readonly double Attack;
        public readonly double Heal;
        public readonly double Counter;
        public readonly double ActiveAttack;

        public MonsterActionProfile(double attack, double heal, double counter, double activeAttack)
        {
            Attack = attack; Heal = heal; Counter = counter; ActiveAttack = activeAttack;
        }

        public double GetBias(EnemyActionType action, bool effectActive)
        {
            switch (action)
            {
                case EnemyActionType.Attack: return effectActive ? ActiveAttack : Attack;
                case EnemyActionType.Heal: return Heal;
                case EnemyActionType.Counter: return Counter;
                default: return 0d;
            }
        }
    }
}