using DiceHero.GameSystem.Battle;

namespace AI.MidBoss
{
    /// <summary>후공으로 공격할 때 공격력 +2. 동점은 플레이어 선공이므로 추격 조건에 포함한다.</summary>
    public sealed class DemonPursuer : MidBossBase
    {
        public static readonly DemonPursuer Instance = new DemonPursuer();
        public override string Name => "마족 추격자";
        public override string EffectName => "추격";
        public override MidBossActionProfile ActionProfile => new MidBossActionProfile(0d, 0d, 0d, 0d);
        public override MidBossEffectKind EffectKind => MidBossEffectKind.FollowUpAttack;

        private DemonPursuer() { }

        public override void OnBeforeAction(in SideInput input, in SideInput opponentInput, ref SideResult self, in SideResult opponent)
        {
            if (self.Action != BattleAction.Attack || self.HpAfter <= 0 || self.Total < opponent.Total) return;
            self.Power = BattleResolver.ComputePower(self.Total, input.Attack + input.AttackBonus + 2, self.MultiplierPercent);
        }
    }
}