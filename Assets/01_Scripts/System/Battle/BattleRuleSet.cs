using System;

namespace DiceHero.GameSystem.Battle
{
    /// <summary>적에게 붙는 전투 특성 (보스 디버프 탭의 DebuffType으로 켠다). 플레이어에게는 적용되지 않는다.</summary>
    [Flags]
    public enum EnemyTrait : byte
    {
        None = 0,
        CounterWeakness = 1,     // 카운터(반사)가 아닌 피해는 전부 1로 고정된다 (카운터 반사만 제 위력)
        InvertHealAttack = 2,    // 플레이어의 공격은 적을 회복시키고, 플레이어의 회복은 적에게 피해를 준다
    }

    /// <summary>
    /// 배율은 정수 퍼센트(200 = 2.00배)로 다룬다. float 오차 없이 결정적이고, 2.25/2.5 같은 값도 정확히 표현된다.
    /// </summary>
    public readonly struct BattleRuleSet
    {
        public readonly int BlackjackBasePercent;     // 첫 블랙잭 배율
        public readonly int ComboStepPercent;         // 연속 블랙잭마다 추가
        public readonly int ComboMaxPercent;          // 상한
        public readonly int EnemyBlackjackPercent;    // 적은 콤보 없이 고정 배율(기획서상 콤보 보류)
        public readonly EnemyTrait EnemyTrait;        // 적 특성. AI 가상 계산도 같은 규칙을 쓰도록 규칙 묶음에 싣는다

        public BattleRuleSet(int basePercent, int stepPercent, int maxPercent, int enemyPercent)
            : this(basePercent, stepPercent, maxPercent, enemyPercent, EnemyTrait.None) { }

        public BattleRuleSet(int basePercent, int stepPercent, int maxPercent, int enemyPercent, EnemyTrait trait)
        {
            BlackjackBasePercent = basePercent; ComboStepPercent = stepPercent;
            ComboMaxPercent = maxPercent; EnemyBlackjackPercent = enemyPercent;
            EnemyTrait = trait;
        }

        public bool Has(EnemyTrait trait) => (EnemyTrait & trait) != 0;

        /// <summary>특성만 바꾼 복사본.</summary>
        public BattleRuleSet WithEnemyTrait(EnemyTrait trait)
            => new BattleRuleSet(BlackjackBasePercent, ComboStepPercent, ComboMaxPercent, EnemyBlackjackPercent, trait);

        /// <summary>기획서 기본: 2배 → 2.25배 → 2.5배 … 최대 3배.</summary>
        public static readonly BattleRuleSet Default = new BattleRuleSet(200, 25, 300, 200);

        /// <summary>콤보 증가 없이 항상 2배 (현재 구현 단계용 스위치).</summary>
        public static readonly BattleRuleSet FlatDouble = new BattleRuleSet(200, 0, 200, 200);

        /// <param name="comboCount">이번 블랙잭을 포함한 연속 횟수 (1 이상)</param>
        public int PlayerBlackjackPercent(int comboCount)
        {
            int percent = BlackjackBasePercent + ComboStepPercent * (comboCount > 1 ? comboCount - 1 : 0);
            return percent > ComboMaxPercent ? ComboMaxPercent : percent;
        }
    }
}
