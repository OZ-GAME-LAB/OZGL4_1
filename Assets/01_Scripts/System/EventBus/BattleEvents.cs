using DiceHero.Core.Events;
using DiceHero.GameSystem.Battle;

namespace DiceHero.GameSystem.Events
{
    public readonly struct BattleStartedEvent : ISystemEvent
    {
        public readonly int EnemyId;
        public readonly int TargetNumber;
        public BattleStartedEvent(int enemyId, int targetNumber) { EnemyId = enemyId; TargetNumber = targetNumber; }
    }

    public readonly struct HpChangedEvent : ISystemEvent
    {
        public readonly bool IsPlayer;
        public readonly int Current;
        public readonly int Max;
        public HpChangedEvent(bool isPlayer, int current, int max) { IsPlayer = isPlayer; Current = current; Max = max; }
    }

    public readonly struct ComboChangedEvent : ISystemEvent
    {
        public readonly int Count;
        public readonly float Multiplier;
        public ComboChangedEvent(int count, float multiplier) { Count = count; Multiplier = multiplier; }
    }

    public readonly struct BattleEndedEvent : ISystemEvent
    {
        public readonly bool PlayerWon;
        public BattleEndedEvent(bool playerWon) { PlayerWon = playerWon; }
    }

    /// <summary>한 턴의 판정이 끝났을 때 결과 전체를 전달한다. (연출/로그/진행 UI가 구독)</summary>
    public readonly struct TurnResolvedEvent : ISystemEvent
    {
        public readonly TurnResult Result;
        public TurnResolvedEvent(in TurnResult result) { Result = result; }
    }
}
