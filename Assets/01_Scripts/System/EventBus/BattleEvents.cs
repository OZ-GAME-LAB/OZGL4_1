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

    /// <summary>
    /// 적이 가진 주사위 목록 (전투 시작 직후 1회, BattleStartedEvent 바로 다음). 몬스터 옆 아이콘 표시용.
    /// DiceIds는 슬롯 순서이며 빈칸은 제외된다. 배열은 전투 동안 유지되는 읽기 전용 공유 배열이므로 수정 금지.
    /// 주사위 종류는 id로 DiceDefinition/아이콘을 찾아 표시한다 (기본 주사위 id = 0).
    /// </summary>
    public readonly struct EnemyDiceInfoEvent : ISystemEvent
    {
        public readonly int EnemyId;
        public readonly int Count;
        public readonly string[] DiceIds;   // 슬롯 순서의 주사위 ID (예: "DICE_NORMAL"), 수정 금지
        public EnemyDiceInfoEvent(int enemyId, int count, string[] diceIds) { EnemyId = enemyId; Count = count; DiceIds = diceIds; }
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
