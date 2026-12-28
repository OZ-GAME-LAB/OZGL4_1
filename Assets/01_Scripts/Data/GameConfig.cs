using UnityEngine;

namespace Data
{
    /// <summary>
    /// 시트 Config 탭(Key / Value). 필드 이름이 시트의 Key와 같아야 한다 (대소문자 무시).
    /// 시트에 새 Key를 추가하면 여기에도 같은 이름의 필드를 추가할 것.
    /// </summary>
    public class GameConfig : ScriptableObject
    {
        [Header("적 주사위 보유 제한")]
        public int enemyMinusDiceMinCount = 3;
        public int enemyMinusDiceMaxOwned = 1;
        public int enemyLimitedDiceMinCount = 3;
        public int enemyLimitedDiceMaxOwned = 1;

        [Header("시작 스탯")]
        public int startHP = 100;
        public int startATK = 0;
        public int startHeal = 0;
        public int startCounter = 1;
        public int maxCounter = 3;
        [Tooltip("새 런 시작 Dopa. 테스트할 때만 올리고 커밋 전에 되돌린다.")]
        public int startGold = 0;

        [Header("몬스터 처치 DP")]
        public int dropDpNormalMin;
        public int dropDpNormalMax;
        public int dropDpMidBossMin;
        public int dropDpMidBossMax;
        public int dropDpBossMin;
        public int dropDpBossMax;

        [Header("인벤토리")]
        public int startSlot = 3;
        public int maxSlot = 5;
        public int minDiceInInventory = 1;
        public int maxRollDice = 3;         // 한 턴에 함께 굴릴 수 있는 최대 주사위 수 (기획서 6장)
        public string[] startDice = { "DICE_NORMAL", "DICE_NORMAL" };

        [Header("루프")]
        [Tooltip("다음 루프로 넘어갈 때 회복하는 체력 (최대 체력 대비 비율). 0.3 = 30%, 1 = 전부 회복")]
        [Range(0f, 1f)] public float loopHealRatio = 0.3f;

        [Header("보상 리롤 (루프마다 횟수가 채워진다)")]
        [Tooltip("루프 시작 때 기본으로 주어지는 보상 리롤 횟수 (보상 '리롤 +1'을 받으면 늘어난다)")]
        public int rewardRerollBase = 1;
        [Tooltip("루프당 보상 리롤 최대 횟수. 테스트 도구에서 실행 중에도 바꿀 수 있다.")]
        public int rewardRerollMax = 5;

        [Header("콤보")]
        public float comboBase = 2f;
        public float comboStep = 0.25f;
        public float comboMax = 3f;

        [Header("루프 구성")]
        public int normalBattleMin = 6;
        public int normalBattleMax = 7;
        public int midBossMin = 1;
        public int midBossMax = 2;
        public int shopMin = 1;
        public int shopMax = 2;
        public int endingLoop = 3;

        [Header("루프별 적 강화 (1루프는 기본값, 2루프부터 적용. 0이면 강화 없음)")]
        public float loopHpStep = 1f;           // 루프마다 늘어나는 HP 배율: 1 → 2 → 3 …
        public int loopAtkStepNormal = 3;       // 루프마다 더해지는 공격력 (일반): +0 → +3 → +6 …
        public int loopAtkStepMidBoss = 5;      // 〃 (중간 보스)
        public int loopAtkStepBoss = 7;         // 〃 (최종 보스)

        [Header("적 AI")]
        public float enemyHealHpRatio = 0.3f;

        [Header("상점 다시 굴리기 (비용 = 첫 비용 + 증가량 × 이 상점에서 굴린 횟수)")]
        public int shopRerollCost = 25;         // 첫 비용 (Dopa)
        public int shopRerollCostStep = 25;     // 굴릴 때마다 오르는 비용 (0이면 고정). 상점을 나가면 처음 비용으로

        /// <summary>루프마다 더해지는 적 공격력. 등급이 높을수록 크게 해서 뒤 루프에서도 보스가 더 아프게 한다.</summary>
        public int GetLoopAtkStep(MonsterTier tier) => tier switch
        {
            MonsterTier.Boss => loopAtkStepBoss,
            MonsterTier.MidBoss => loopAtkStepMidBoss,
            _ => loopAtkStepNormal,
        };
    }
}
