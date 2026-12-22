using DiceHero.GameSystem.Battle;

namespace AI.MonsterEffect.MidBoss
{
    /// <summary>힐을 실제 실행하면 다음 턴 공격력 +3. 한 턴만 유지하며 중첩되지 않는다.</summary>
    public sealed class DemonRegenerator : MonsterEffectBase
    {
        public static readonly DemonRegenerator Instance = new DemonRegenerator();
        public override string Name => "마족 재생술사";
        public override string EffectName => "재정비";
        public override MonsterActionProfile ActionProfile => new MonsterActionProfile(0d, 4d, 0d, 12d);

        public override MonsterEffectKind EffectKind => MonsterEffectKind.NextTurnAttack;

        private DemonRegenerator() { }

        // HP 조건 효과가 아니다. 준비된 강화량은 전투 입력과 결과가 보관한다.
        public override void OnTurnResolved(in SideInput input, ref SideResult self, in SideResult opponent)
        {
            self.NextTurnAttackBonus = self.HpAfter > 0 && opponent.HpAfter > 0
                && self.Acted && self.Action == BattleAction.Heal ? 3 : 0;
        }
    }
}