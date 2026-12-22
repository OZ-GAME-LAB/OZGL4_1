using DiceHero.GameSystem.Battle;

namespace AI.MonsterEffect.MidBoss
{
    /// <summary>3턴마다 전투가 계속되고 살아 있으면 최대 HP의 12%를 회복한다. 소수점 버림, 최소 1, 최대 HP 제한.</summary>
    public sealed class DemonRegenerator : MonsterEffectBase
    {
        public static readonly DemonRegenerator Instance = new DemonRegenerator();
        public override string Name => "마족 재생술사";
        public override string EffectName => "재생술";
        public override MonsterActionProfile ActionProfile => default;

        public override MonsterEffectKind EffectKind => MonsterEffectKind.PeriodicRecovery;

        private DemonRegenerator() { }

        // HP 조건 효과가 아니다. 재생 주기는 전투 입력과 결과가 보관한다.
        public override void OnTurnResolved(in SideInput input, ref SideResult self, in SideResult opponent)
        {
            self.EffectState = self.EffectState >= 2 ? 0 : self.EffectState + 1;
            if (self.EffectState != 0 || self.HpAfter <= 0 || opponent.HpAfter <= 0) return;
            int room = self.MaxHp - self.HpAfter;
            if (room <= 0) return;
            int healed = (int)((long)self.MaxHp * 12 / 100);
            if (healed < 1) healed = 1;
            if (healed > room) healed = room;
            self.HpAfter += healed;
            self.HealedAmount += healed;
            self.EffectAmount = healed;
        }
    }
}