using System;
using DiceHero.GameSystem.Battle;

namespace AI.BossDebuff
{
    public sealed class BelphegorDebuff :
        IBossDebuff,
        IBossTurnEffect,
        IBossVisibilityRule
    {
        private readonly int _period;

        public bool HidePlayerFaces
        {
            get;
            private set;
        }

        public BelphegorDebuff(int period)
        {
            if (period <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(period));
            }

            _period = period;
        }

        public void Begin(BattleSetup setup) => End();

        public void End()
        {
            HidePlayerFaces = false;
        }

        public void BeginTurn(int turn)
        {
            HidePlayerFaces =
                turn > 0 &&
                turn % _period == 0;
        }
    }
}