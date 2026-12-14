using UnityEngine;

namespace Data
{
    /// <summary>
    /// 시트 Config 탭(Key / Value). 필드 이름이 시트의 Key와 같아야 한다 (대소문자 무시).
    /// 시트에 새 Key를 추가하면 여기에도 같은 이름의 필드를 추가할 것.
    /// </summary>
    public class GameConfig : ScriptableObject
    {
        [Header("시작 스탯")]
        public int startHP = 100;
        public int startATK = 0;
        public int startCounter = 1;
        public int maxCounter = 3;

        [Header("인벤토리")]
        public int startSlot = 3;
        public int maxSlot = 5;
        public int minDiceInInventory = 1;
        public int maxRollDice = 3;         // 한 턴에 함께 굴릴 수 있는 최대 주사위 수 (기획서 6장)
        public string[] startDice = { "DICE_NORMAL", "DICE_NORMAL" };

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
        public float loopHpStep = 0.3f;     // 루프마다 늘어나는 HP 배율: 1 → 1.3 → 1.6 …
        public int loopAtkStep = 2;         // 루프마다 더해지는 공격력: +0 → +2 → +4 …

        [Header("적 AI")]
        public float enemyHealHpRatio = 0.3f;
    }
}
