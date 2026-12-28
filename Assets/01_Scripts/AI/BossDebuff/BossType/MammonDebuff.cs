using System;
using DiceHero.GameSystem.Battle;

namespace AI.BossDebuff
{
    public sealed class MammonDebuff : IBossDebuff
    {
        private readonly int _percent;

        private BattleSetup _setup;
        private int _previousPenalty;

        public MammonDebuff(int percent)
        {
            _percent = percent;
        }

        public void Begin(BattleSetup setup)
        {
            if (setup == null)
                throw new ArgumentNullException(nameof(setup));

            End();

            _setup = setup;
            _previousPenalty = setup.PlayerAttackPenalty;

            setup.PlayerAttackPenalty = CalculatePenalty(setup.Player.Atk, _percent);
        }

        public static int CalculatePenalty(int attack, int percent)
        {
            long value = (long)Math.Max(0, attack) * Math.Clamp(percent, 0, 100);
            return value == 0 ? 0 : Math.Max(1, (int)((value + 50) / 100));
        }

        public void End()
        {
            if (_setup == null)
                return;

            _setup.PlayerAttackPenalty = _previousPenalty;
            _setup = null;
        }
    }
}