using DiceHero.GameSystem.Battle;

namespace AI.MonsterEffect.Normal
{
    public sealed class Slime : NormalMonsterBase
    {
        public static readonly Slime Instance = new Slime();
        public override string Name => "슬라임";
        public override string EffectName => "점액막";
        public override string EffectValueLabel => "피해 감소";

        private Slime() { }

        /// <summary>첫 직접 공격 피해를 10% 줄인다. 블랙잭 포함, 반사 제외. 실제 감소했을 때 한 번만 소모한다.</summary>
        public override int ModifyAttackDamage(int damage, RollOutcome attackerOutcome, ref SideResult self)
        {
            if (self.EffectState != 0 || damage <= 0 || self.HpAfter <= 0) return damage;
            int prevented = Percent(damage, 10);
            self.EffectState = 1;
            self.EffectAmount = prevented;
            return damage - prevented;
        }
    }
}