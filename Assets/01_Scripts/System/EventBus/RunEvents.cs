using DiceHero.Core.Events;
using Data;
using DiceHero.GameSystem.Run;

namespace DiceHero.GameSystem.Events
{
    /// <summary>런이 시작됐다. Resumed = 이어 하기로 불러온 런 (Seed는 0).</summary>
    public readonly struct RunStartedEvent : ISystemEvent
    {
        public readonly ulong Seed;
        public readonly bool Resumed;
        public RunStartedEvent(ulong seed, bool resumed = false) { Seed = seed; Resumed = resumed; }
    }

    /// <summary>새 루프의 맵이 정해졌다 (이어 하기 포함). 노드 목록은 Data.Run.Current.Nodes (종류·몬스터 ID).</summary>
    public readonly struct LoopStartedEvent : ISystemEvent
    {
        public readonly int LoopIndex;
        public readonly int MapLength;   // 최종 보스 포함
        public LoopStartedEvent(int loopIndex, int mapLength) { LoopIndex = loopIndex; MapLength = mapLength; }
    }

    /// <summary>노드에 진입했다. 적/전투/상점 담당이 이 정보로 노드를 시작한다.</summary>
    public readonly struct NodeEnteredEvent : ISystemEvent
    {
        public readonly NodeEncounter Encounter;
        public NodeEnteredEvent(in NodeEncounter encounter) { Encounter = encounter; }
    }

    public readonly struct NodeClearedEvent : ISystemEvent
    {
        public readonly NodeType Type;
        public readonly int NodeIndex;
        public readonly int ClearedNodes;   // 점수
        public readonly bool LoopCleared;
        public NodeClearedEvent(NodeType type, int nodeIndex, int clearedNodes, bool loopCleared)
        { Type = type; NodeIndex = nodeIndex; ClearedNodes = clearedNodes; LoopCleared = loopCleared; }
    }

    // 자동 저장은 RunFlow / RewardFlow가 Data.SaveManager로 직접 한다 (노드 진입·클리어, 보상 후보 열림).

    /// <summary>루프 3회 클리어 → 엔딩 연출 후 엔드리스 선택(TryChooseEndless)을 기다린다.</summary>
    public readonly struct EndingReachedEvent : ISystemEvent
    {
        public readonly int ClearedNodes;
        public EndingReachedEvent(int clearedNodes) { ClearedNodes = clearedNodes; }
    }

    public readonly struct RunEndedEvent : ISystemEvent
    {
        public readonly int Score;
        public readonly int HighScore;
        public readonly bool IsNewHighScore;
        public readonly bool Completed;   // true = 엔드리스 없이 마무리, false = 게임 오버
        public RunEndedEvent(int score, int highScore, bool isNewHighScore, bool completed)
        { Score = score; HighScore = highScore; IsNewHighScore = isNewHighScore; Completed = completed; }
    }
}
