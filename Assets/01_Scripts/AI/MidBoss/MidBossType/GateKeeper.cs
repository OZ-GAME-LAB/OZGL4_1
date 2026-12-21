using DiceHero.GameSystem.Battle;

namespace AI.MidBoss
{
    /// <summary>일반 공격 피해 -2. 양수 공격은 최소 1, 블랙잭 공격과 카운터 반사는 감소하지 않는다.</summary>
    public sealed class Gatekeeper : IMidBoss, IMidBossDamageModifier
    {
        public static readonly Gatekeeper Instance = new Gatekeeper();
        public string Name => "마족 수문장";
        public string EffectName => "철갑";
        public MidBossActionProfile ActionProfile => new MidBossActionProfile(4d, 0d, -4d, 4d);

        private Gatekeeper() { }

        public bool IsEffectActive(int hp, int maxHp) => hp > 0 && maxHp > 0;

        public int GetAttackBonus(BattleAction action, int hp, int maxHp) => 0;

        public int ModifyAttackDamage(int damage, RollOutcome attackerOutcome)
        {
            if (damage <= 0) return 0;
            if (attackerOutcome != RollOutcome.Under) return damage;
            return damage > 2 ? damage - 2 : 1;
        }
    }
}