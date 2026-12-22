using DiceHero.GameSystem.Battle;

namespace AI.MonsterEffect.Normal
{
    public sealed class Zombie : NormalMonsterBase
    {
        public static readonly Zombie Instance = new Zombie();
        public override string Name => "좀비";
        public override string EffectName => "느린 재생";
        public override string EffectValueLabel => "재생 회복";

        private Zombie() { }

        /// <summary>2턴 종료 시 살아 있고 전투가 계속되면 최대 HP의 15%를 회복한다. 회복 여유가 없어도 기회는 종료한다.</summary>
        public override void OnTurnResolved(in SideInput input, ref SideResult self, in SideResult opponent)
        {
            int elapsed = self.EffectState;
            if (elapsed < 2) self.EffectState = elapsed + 1;
            if (elapsed != 1 || self.HpAfter <= 0 || opponent.HpAfter <= 0) return;
            int room = self.MaxHp - self.HpAfter;
            if (room <= 0) return;
            int healed = Percent(self.MaxHp, 15);
            if (healed > room) healed = room;
            self.HpAfter += healed;
            self.HealedAmount += healed;
            self.EffectAmount = healed;
        }
    }
}