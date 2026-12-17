using System;
using DiceHero.GameSystem.Battle;

namespace AI.BossDebuff
{
    public sealed class AbaddonDebuff : IBossDebuff
    {
        private BattleSetup _setup;
        private bool _previousCounterBanned;

        public void Begin(BattleSetup setup)
        {
            if (setup == null)
                throw new ArgumentNullException(nameof(setup));

            End();

            _setup = setup;
            _previousCounterBanned = setup.PlayerCounterBanned;

            setup.PlayerCounterBanned = true;
        }

        public void End()
        {
            if (_setup == null)
                return;

            _setup.PlayerCounterBanned = _previousCounterBanned;
            _setup = null;
        }
    }
}