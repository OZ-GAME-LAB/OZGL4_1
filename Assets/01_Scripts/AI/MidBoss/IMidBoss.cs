namespace AI.MidBoss
{
    /// <summary>중간 보스의 불변 규칙. 실제 전투와 AI가 공유하므로 HP·공격력·효과 상태를 저장하거나 변경하지 않는다.</summary>
    public interface IMidBoss : IAttackModifier
    {
        string Name { get; }
        string EffectName { get; }
        MidBossActionProfile ActionProfile { get; }
        bool IsEffectActive(int hp, int maxHp);
    }
}