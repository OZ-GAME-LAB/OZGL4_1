using DiceHero.GameSystem.Battle;

namespace AI.MonsterEffect.MidBoss
{
    /// <summary>일반 공격 피해 -2. 양수 공격은 최소 1, 블랙잭 공격과 카운터 반사는 감소하지 않는다.</summary>
    public sealed class Gatekeeper : MonsterEffectBase
    {
        public static readonly Gatekeeper Instance = new Gatekeeper();
        public override string Name => "마족 수문장";
        public override string EffectName => "철갑";
        public override MonsterActionProfile ActionProfile => new MonsterActionProfile(4d, 0d, -4d, 4d);

        public override MonsterEffectKind EffectKind => MonsterEffectKind.IncomingDamage;

        private Gatekeeper() { }

        public override bool IsEffectActive(int hp, int maxHp) => hp > 0 && maxHp > 0;

        public override int ModifyAttackDamage(int damage, RollOutcome attackerOutcome)
        {
            if (damage <= 0) return 0;
            if (attackerOutcome != RollOutcome.Under) return damage;
            return damage > 2 ? damage - 2 : 1;
        }
    }
}