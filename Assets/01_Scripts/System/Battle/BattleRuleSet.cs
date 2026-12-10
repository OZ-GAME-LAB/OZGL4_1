namespace DiceHero.GameSystem.Battle
{
    /// <summary>
    /// 배율은 정수 퍼센트(200 = 2.00배)로 다룬다. float 오차 없이 결정적이고, 2.25/2.5 같은 값도 정확히 표현된다.
    /// </summary>
    public readonly struct BattleRuleSet
    {
        public readonly int BlackjackBasePercent;     // 첫 블랙잭 배율
        public readonly int ComboStepPercent;         // 연속 블랙잭마다 추가
        public readonly int ComboMaxPercent;          // 상한
        public readonly int EnemyBlackjackPercent;    // 적은 콤보 없이 고정 배율(기획서상 콤보 보류)

        public BattleRuleSet(int basePercent, int stepPercent, int maxPercent, int enemyPercent)
        {
            BlackjackBasePercent = basePercent; ComboStepPercent = stepPercent;
            ComboMaxPercent = maxPercent; EnemyBlackjackPercent = enemyPercent;
        }

        /// <summary>기획서 기본: 2배 → 2.25배 → 2.5배 … 최대 3배.</summary>
        public static readonly BattleRuleSet Default = new BattleRuleSet(200, 25, 300, 200);

        /// <summary>콤보 증가 없이 항상 2배 (현재 구현 단계용 스위치). 배율 적용시 수치만 바꾸면 됌</summary>
        public static readonly BattleRuleSet FlatDouble = new BattleRuleSet(200, 0, 200, 200);

        /// <param name="comboCount">이번 블랙잭을 포함한 연속 횟수 (1 이상)</param>
        public int PlayerBlackjackPercent(int comboCount)
        {
            int percent = BlackjackBasePercent + ComboStepPercent * (comboCount > 1 ? comboCount - 1 : 0);
            return percent > ComboMaxPercent ? ComboMaxPercent : percent;
        }
    }
}
