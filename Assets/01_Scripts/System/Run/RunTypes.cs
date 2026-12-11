using Data;

namespace DiceHero.GameSystem.Run
{
    public enum NodeType : byte
    {
        Normal = 0,    // 일반 전투
        MidBoss = 1,   // 중간 보스 (디버프 없음)
        Boss = 2,      // 최종 보스 (루프의 마지막, 디버프)
        Shop = 3
    }

    public enum NodeOutcome : byte
    {
        Cleared = 0,   // 전투 승리(보상까지 끝남) 또는 상점 이용 종료
        Failed = 1     // 전투 패배 → 게임 오버
    }

    public enum RunPhase : byte
    {
        NotStarted = 0,
        Map = 1,         // 다음 노드 진입 대기
        InNode = 2,      // 전투/상점 진행 중
        Ending = 3,      // 루프 3회 클리어 후 엔딩 연출 + 엔드리스 선택 대기
        GameOver = 4,
        Completed = 5    // 엔드리스를 선택하지 않고 마무리
    }

    /// <summary>노드 진입 시 다른 시스템(적 생성/전투/상점)에 전달하는 정보.</summary>
    public readonly struct NodeEncounter
    {
        public readonly NodeType Type;
        public readonly int LoopIndex;        // 1부터
        public readonly int NodeIndex;        // 루프 안의 위치 (0부터, 최종 보스가 마지막)
        public readonly int TargetNumber;     // 전투 노드만 유효 (상점은 0)
        public readonly int EnemyDiceCount;   // 전투 노드만 유효 (상점은 0)
        public readonly int StatScalePercent; // 적 HP/공격력 배율 (100 = 등배)
        public readonly int BossId;           // Boss 노드만 유효 (아니면 -1)
        public readonly DropSource RewardSource;   // 보상 등급 확률 (DropRate 탭)

        public NodeEncounter(NodeType type, int loopIndex, int nodeIndex, int targetNumber, int enemyDiceCount,
                             int statScalePercent, int bossId, DropSource rewardSource)
        {
            Type = type; LoopIndex = loopIndex; NodeIndex = nodeIndex; TargetNumber = targetNumber;
            EnemyDiceCount = enemyDiceCount; StatScalePercent = statScalePercent; BossId = bossId; RewardSource = rewardSource;
        }

        /// <summary>기본 수치에 루프 배율을 적용 (사사오입).</summary>
        public int ScaleStat(int baseValue) => (int)(((long)baseValue * StatScalePercent + 50) / 100);
    }

    // 저장 데이터는 Data.RunSaveData / Data.SaveManager가 맡는다 (런 상태는 Data.RunState).
}
