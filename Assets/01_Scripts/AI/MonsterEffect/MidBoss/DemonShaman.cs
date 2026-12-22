using DiceHero.GameSystem.Battle;

namespace AI.MonsterEffect.MidBoss
{
    /// <summary>전투의 짝수 턴에 공격력 +2. 공격 행동에만 적용하며 해당 턴이 끝나면 종료한다.</summary>
    public sealed class DemonShaman : MonsterEffectBase
    {
        public static readonly DemonShaman Instance = new DemonShaman();
        public override string Name => "마족 주술사";
        public override string EffectName => "마력 충전";
        public override MonsterActionProfile ActionProfile => new MonsterActionProfile(0d, 0d, 0d, 12d);
        public override MonsterEffectKind EffectKind => MonsterEffectKind.PeriodicAttack;

        private DemonShaman() { }

        public override int? GetTurnAttackBonus(int turnIndex)
        {
            return turnIndex > 0 && (turnIndex & 1) == 0 ? 2 : 0;
        }
    }
}