using Data;

namespace DiceHero.GameSystem.Run
{
    // 노드 종류는 Data.NodeType { Battle, MidBoss, Shop, Boss }를 쓴다.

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
        Ending = 3,      // 엔딩 루프 클리어 후 엔딩 연출 + 엔드리스 선택 대기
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
        public readonly int EnemyDiceCount;   // 전투 노드만 유효 (상점은 0). 적이 들고 나올 주사위 수
        public readonly bool AfterMidBoss;    // 적 주사위 뽑기용 (GameData.GetEnemyDice의 afterMidBoss)
        public readonly string MonsterId;     // 전투 노드의 몬스터 ID (Monster 탭). 상점은 ""
        public readonly DropSource RewardSource;   // 보상 등급 확률 (DropRate 탭)

        public NodeEncounter(NodeType type, int loopIndex, int nodeIndex, int targetNumber, int enemyDiceCount,
                              bool afterMidBoss, string monsterId, DropSource rewardSource)
        {
            Type = type; LoopIndex = loopIndex; NodeIndex = nodeIndex; TargetNumber = targetNumber;
            EnemyDiceCount = enemyDiceCount; AfterMidBoss = afterMidBoss; MonsterId = monsterId ?? "";
            RewardSource = rewardSource;
        }

        public bool IsBattle => Type != NodeType.Shop;

        /// <summary>몬스터 데이터 (HP, 공격력, 고정 주사위 …). 상점이거나 없으면 null.</summary>
        public MonsterData Monster => string.IsNullOrEmpty(MonsterId) ? null : GameData.Monsters.Get(MonsterId);

        /// <summary>이 몬스터의 디버프/특성 (BossDebuff 탭의 BossId = 몬스터 ID). 상점이거나 없으면 null.</summary>
        public BossDebuffData BossDebuff => string.IsNullOrEmpty(MonsterId) ? null : GameData.GetBossDebuff(MonsterId);
    }

    // 저장은 Data.SaveManager가 맡는다 (런 상태 전체 = Data.RunState).
}
