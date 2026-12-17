using AI.MidBoss;
using DiceHero.GameSystem.Battle;

namespace AI.MidBoss
{
    /// <summary>살아 있는 오우거의 체력이 50% 이하이면 공격 행동의 공격력 +2. 중첩과 상태 저장 없음.</summary>
    public sealed class Ogre : IMidBoss
    {
        public static readonly Ogre Instance = new Ogre();
        public string Name => "오우거";
        public string EffectName => "분노";
        public MidBossActionProfile ActionProfile => new MidBossActionProfile(20d, 0d, 0d, 35d);

        private Ogre() { }

        public bool IsEffectActive(int hp, int maxHp)
        {
            return hp > 0 && maxHp > 0 && (long)hp * 100 < (long)maxHp * 50;
        }

        public int GetAttackBonus(BattleAction action, int hp, int maxHp)
        {
            return action == BattleAction.Attack && IsEffectActive(hp, maxHp) ? 2 : 0;
        }
    }
}