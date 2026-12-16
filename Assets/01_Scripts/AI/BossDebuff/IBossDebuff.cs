using DiceHero.GameSystem.Battle;
using DiceHero.GameSystem.Dice;

namespace AI.BossDebuff
{
    public interface IBossDebuff
    {
        void Begin(BattleSetup setup);
        void End();
    }

    public interface IBossTurnEffect
    {
        void BeginTurn(int turn);
    }

    public interface IBossRollEffect
    {
        void OnPlayerRolled(
            in DiceRollBatch batch,
            int target);
    }

    public interface IBossBurstRule
    {
        bool ForcePlayerBurst { get; }
    }

    public interface IBossVisibilityRule
    {
        bool HidePlayerFaces { get; }
    }

    public interface IBossStopRule
    {
        bool CanStop(
            in DiceHero.GameSystem.Dice.DiceTurnState turn,
            bool hasRollableDice,
            int target);
    }
}