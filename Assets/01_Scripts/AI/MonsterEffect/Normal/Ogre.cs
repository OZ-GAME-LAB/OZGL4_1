using DiceHero.GameSystem.Battle;

namespace AI.MonsterEffect.Normal
{
    public sealed class Ogre : NormalMonsterBase
    {
        public static readonly Ogre Instance = new Ogre();
        public override string Name => "오우거";
        public override string EffectName => "준비된 강타";
        public override string EffectValueLabel => "공격 위력 증가";

        private Ogre() { }

        /// <summary>완료된 턴이 하나일 때, 즉 2턴에만 공격 위력을 10% 높인다. 힐·카운터에는 적용하지 않는다.</summary>
        public override void OnBeforeAction(in SideInput input, in SideInput opponentInput, ref SideResult self, in SideResult opponent)
        {
            if (self.EffectState != 1 || self.Action != BattleAction.Attack || self.HpAfter <= 0) return;
            IncreaseAttackPower(ref self);
        }

        public override void OnTurnResolved(in SideInput input, ref SideResult self, in SideResult opponent)
        {
            if (self.EffectState < 2) self.EffectState++;
        }
    }
}