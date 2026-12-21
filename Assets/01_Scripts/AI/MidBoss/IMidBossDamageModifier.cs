using DiceHero.GameSystem.Battle;

namespace AI.MidBoss
{
    /// <summary>플레이어의 직접 공격 피해를 보정한다. 실제 피해 적용 전에 호출하며 상태는 변경하지 않는다.</summary>
    public interface IMidBossDamageModifier
    {
        int ModifyAttackDamage(int damage, RollOutcome attackerOutcome);
    }
}