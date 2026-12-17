using DiceHero.GameSystem.Battle;

namespace AI.MidBoss
{
    /// <summary>힐을 실제 실행하면 다음 턴 공격력 +3. 한 턴만 유지하며 중첩되지 않는다.</summary>
    public sealed class Troll : IMidBoss, IMidBossTurnEffect
    {
        public static readonly Troll Instance = new Troll();
        public string Name => "트롤";
        public string EffectName => "재정비";
        public MidBossActionProfile ActionProfile => new MidBossActionProfile(0d, 4d, 0d, 12d);

        private Troll() { }

        // HP 조건 효과가 아니다. 준비된 강화량은 전투 입력과 결과가 보관한다.
        public bool IsEffectActive(int hp, int maxHp) => false;

        public int GetAttackBonus(BattleAction action, int hp, int maxHp) => 0;

        public void OnTurnResolved(in SideInput input, ref SideResult self, in SideResult opponent)
        {
            self.NextTurnAttackBonus = self.HpAfter > 0 && opponent.HpAfter > 0
                && self.Acted && self.Action == BattleAction.Heal ? 3 : 0;
        }
    }
}