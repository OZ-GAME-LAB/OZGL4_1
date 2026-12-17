using System;
using DiceHero.GameSystem.Battle;

namespace AI.BossDebuff
{
    public sealed class MammonDebuff : IBossDebuff
    {
        private readonly int _penalty;

        private BattleSetup _setup;
        private int _previousPenalty;

        public MammonDebuff(int penalty)
        {
            _penalty = penalty;
        }

        public void Begin(BattleSetup setup)
        {
            if (setup == null)
                throw new ArgumentNullException(nameof(setup));

            End();

            _setup = setup;
            _previousPenalty = setup.PlayerAttackPenalty;

            setup.PlayerAttackPenalty = _penalty;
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