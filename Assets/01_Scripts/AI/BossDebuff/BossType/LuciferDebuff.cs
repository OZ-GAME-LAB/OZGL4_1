using System;
using DiceHero.GameSystem.Battle;
using DiceHero.GameSystem.Dice;

namespace AI.BossDebuff
{
    public sealed class LuciferDebuff :
        IBossDebuff,
        IBossRollEffect,
        IBossStopRule
    {
        private readonly int _requiredRolls;
        private bool _blackjackAchieved;

        public LuciferDebuff(int requiredRolls)
        {
            if (requiredRolls <= 0 ||
                requiredRolls > DiceRoller.MaxRollsPerTurn)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(requiredRolls));
            }

            _requiredRolls = requiredRolls;
        }

        public void Begin(BattleSetup setup) => End();

        public void End()
        {
            _blackjackAchieved = false;
        }

        public void OnPlayerRolled(
            in DiceRollBatch batch,
            int target)
        {
            if (batch.RunningTotal == target)
                _blackjackAchieved = true;
        }

        public bool CanStop(
            in DiceHero.GameSystem.Dice.DiceTurnState turn,
            bool hasRollableDice,
            int target)
        {
            return _blackjackAchieved ||
                   turn.Total >= target ||
                   turn.RollCount >= _requiredRolls ||
                   !hasRollableDice;
        }
    }
}