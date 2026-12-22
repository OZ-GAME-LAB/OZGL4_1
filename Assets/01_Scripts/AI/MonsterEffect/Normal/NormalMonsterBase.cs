using AI.MonsterEffect;
using DiceHero.GameSystem.Battle;

namespace AI.MonsterEffect.Normal
{
    /// <summary>일반 몬스터도 기존 공통 효과를 사용한다. 사용 여부와 경과 턴은 결과에 기록하며 규칙 객체에는 저장하지 않는다.</summary>
    public abstract class NormalMonsterBase : MonsterEffectBase
    {
        public override MonsterActionProfile ActionProfile => default;
        public override MonsterEffectKind EffectKind => MonsterEffectKind.NormalMonster;
        public abstract string EffectValueLabel { get; }

        protected static int Percent(int value, int percent)
        {
            if (value <= 0) return 0;
            int amount = (int)((long)value * percent / 100);
            return amount > 0 ? amount : 1;
        }

        protected static void IncreaseAttackPower(ref SideResult self, int percent = 10)
        {
            int bonus = Percent(self.Power, percent);
            if (bonus > int.MaxValue - self.Power) bonus = int.MaxValue - self.Power;
            self.Power += bonus;
            self.EffectAmount = bonus;
        }
    }
}