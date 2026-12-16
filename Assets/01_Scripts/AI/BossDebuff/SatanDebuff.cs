using System;
using DiceHero.GameSystem.Battle;
using DiceHero.GameSystem.Dice;

namespace AI.BossDebuff
{
    public sealed class SatanDebuff :
        IBossDebuff,
        IBossTurnEffect,
        IBossRollEffect,
        IBossBurstRule
    {
        private readonly int _multiple;

        public bool ForcePlayerBurst
        {
            get;
            private set;
        }

        public SatanDebuff(int multiple)
        {
            if (multiple <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(multiple));
            }

            _multiple = multiple;
        }

        public void Begin(BattleSetup setup) => End();

        public void End()
        {
            ForcePlayerBurst = false;
        }

        public void BeginTurn(int turn)
        {
            ForcePlayerBurst = false;
        }

        public void OnPlayerRolled(
            in DiceRollBatch batch,
            int target)
        {
            if (IsMultiple(batch.RunningTotal))
                ForcePlayerBurst = true;

            for (int i = 0;
                 i < batch.Count && !ForcePlayerBurst;
                 i++)
            {
                if (IsMultiple(batch.Get(i).Value))
                    ForcePlayerBurst = true;
            }
        }

        private bool IsMultiple(int value)
        {
            return value != 0 &&
                   value % _multiple == 0;
        }
    }
}