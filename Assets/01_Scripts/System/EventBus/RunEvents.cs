using DiceHero.Core.Events;
using DiceHero.GameSystem.Run;

namespace DiceHero.GameSystem.Events
{
    public readonly struct RunStartedEvent : ISystemEvent
    {
        public readonly ulong Seed;
        public RunStartedEvent(ulong seed) { Seed = seed; }
    }

    /// <summary>새 루프의 맵이 정해졌다. 노드 종류는 RunFlow.GetNodeType(i)로 읽는다.</summary>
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

    /// <summary>자동 저장 시점(노드 진입). Data 파트가 RunFlow.TryCreateSaveData로 저장한다.</summary>
    public readonly struct RunSaveRequestedEvent : ISystemEvent { }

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
