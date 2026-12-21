using DiceHero.GameSystem.Battle;

namespace AI.MidBoss
{
    /// <summary>사용하지 않는 기능은 기본 처리한다. 각 보스는 필요한 기능만 재정의하며 가변 전투 상태는 보관하지 않는다.</summary>
    public abstract class MidBossBase : IMidBoss
    {
        public abstract string Name { get; }
        public abstract string EffectName { get; }
        public abstract MidBossActionProfile ActionProfile { get; }
        public virtual MidBossEffectKind EffectKind => MidBossEffectKind.ConditionalAttack;

        public virtual bool IsEffectActive(int hp, int maxHp) => false;
        public virtual int GetAttackBonus(BattleAction action, int hp, int maxHp) => 0;
        public virtual int? GetTurnAttackBonus(int turnIndex) => null;
        public virtual int ModifyAttackDamage(int damage, RollOutcome attackerOutcome) => damage;

        public virtual void OnBeforeAction(in SideInput input, in SideInput opponentInput, ref SideResult self, in SideResult opponent) { }
        public virtual void OnActionResolved(in SideInput input, in SideInput opponentInput, ref SideResult self, ref SideResult opponent) { }
        public virtual void OnTurnResolved(in SideInput input, ref SideResult self, in SideResult opponent) { }
    }
}