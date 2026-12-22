using DiceHero.GameSystem.Battle;

namespace AI.MonsterEffect.Normal
{
    public sealed class Skeleton : NormalMonsterBase
    {
        public static readonly Skeleton Instance = new Skeleton();
        public override string Name => "스켈레톤";
        public override string EffectName => "뼈 투척";
        public override string EffectValueLabel => "공격 위력 증가";

        private Skeleton() { }

        /// <summary>전투당 첫 선공 공격의 위력을 20% 높인다. 동점·후공·힐·카운터·버스트에는 사용하지 않으며 차단된 공격도 기회를 소모한다.</summary>
        public override void OnBeforeAction(in SideInput input, in SideInput opponentInput, ref SideResult self, in SideResult opponent)
        {
            if (self.EffectState != 0 || self.Action != BattleAction.Attack || self.HpAfter <= 0 || self.Total >= opponent.Total) return;
            IncreaseAttackPower(ref self, 20);
            self.EffectState = 1;
        }
    }
}