using DiceHero.GameSystem.Battle;

namespace AI.MonsterEffect.Normal
{
    public sealed class Goblin : NormalMonsterBase
    {
        public static readonly Goblin Instance = new Goblin();
        public override string Name => "고블린";
        public override string EffectName => "빈틈 노리기";
        public override string EffectValueLabel => "공격 위력 증가";

        private Goblin() { }

        /// <summary>공개된 상대 판정이 버스트일 때 공격 위력을 10% 높인다. 실제 상대의 선택은 읽지 않는다.</summary>
        public override void OnBeforeAction(in SideInput input, in SideInput opponentInput, ref SideResult self, in SideResult opponent)
        {
            if (self.Action != BattleAction.Attack || self.HpAfter <= 0 || opponent.Outcome != RollOutcome.Burst) return;
            IncreaseAttackPower(ref self);
        }
    }
}