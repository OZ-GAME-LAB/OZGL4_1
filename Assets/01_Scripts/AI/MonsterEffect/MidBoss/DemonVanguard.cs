using AI.MonsterEffect;
using DiceHero.GameSystem.Battle;

namespace AI.MonsterEffect.MidBoss
{
    /// <summary>살아 있는 마족 돌격대장의 체력이 50% 미만이면 공격 행동의 공격력 +2. 중첩과 상태 저장 없음.</summary>
    public sealed class DemonVanguard : MonsterEffectBase
    {
        public static readonly DemonVanguard Instance = new DemonVanguard();
        public override string Name => "마족 돌격대장";
        public override string EffectName => "분노";
        public override MonsterActionProfile ActionProfile => new MonsterActionProfile(20d, 0d, 0d, 35d);

        private DemonVanguard() { }

        public override bool IsEffectActive(int hp, int maxHp)
        {
            return hp > 0 && maxHp > 0 && (long)hp * 100 < (long)maxHp * 50;
        }

        public override int GetAttackBonus(BattleAction action, int hp, int maxHp)
        {
            return action == BattleAction.Attack && IsEffectActive(hp, maxHp) ? 2 : 0;
        }
    }
}