using DiceHero.GameSystem.Battle;

namespace AI.MonsterEffect.MidBoss
{
    /// <summary>공격으로 실제 피해를 주면 즉시 HP를 최대 2 회복한다. 카운터 반사와 차단된 공격에는 적용하지 않는다.</summary>
    public sealed class DemonRaider : MonsterEffectBase
    {
        public static readonly DemonRaider Instance = new DemonRaider();
        public override string Name => "마족 약탈자";
        public override string EffectName => "약탈";
        public override MonsterActionProfile ActionProfile => new MonsterActionProfile(0d, 0d, 0d, 0d);
        public override MonsterEffectKind EffectKind => MonsterEffectKind.AttackRecovery;

        private DemonRaider() { }

        public override void OnActionResolved(in SideInput input, in SideInput opponentInput, ref SideResult self, ref SideResult opponent)
        {
            if (!self.Acted || self.Action != BattleAction.Attack || self.WasBlocked || self.DamageDealt <= 0 || self.HpAfter <= 0) return;
            int room = self.MaxHp - self.HpAfter;
            if (room <= 0) return;
            int healed = room < 2 ? room : 2;
            self.HpAfter += healed;
            self.HealedAmount += healed;
        }
    }
}