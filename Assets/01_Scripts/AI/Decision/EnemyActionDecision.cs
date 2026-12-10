using System;

namespace AI
{
    // 적이 선택할 수 있는 행동 종류

    public enum EnemyActionType
    {
        None,
        Attack,
        Heal,
        Counter
    }

    // 선택한 행동과 판단 이유 저장

    public readonly struct EnemyActionDecisionResult
    {
        public EnemyActionType action { get; }
        public string reason { get; }

        public EnemyActionDecisionResult(EnemyActionType action, string reason)
        {
            this.action = action;
            this.reason = reason;
        }
    }

    // 공개된 전투 정보를 기준으로 적의 행동 선택

    public static class EnemyActionDecision
    {
        public static EnemyActionDecisionResult Decide(EnemyActionContext context, float healHpRatio = 0.3f, float counterSumRatio = 0.8f)
        {
            ValidateInput(context, healHpRatio, counterSumRatio);

            if (!context.totalsRevealed)
            {
                return new EnemyActionDecisionResult(EnemyActionType.None, "양쪽 총합 공개 전에는 행동을 선택하지 않습니다.");
            }

            if (context.enemyHp == 0)
            {
                return new EnemyActionDecisionResult(EnemyActionType.None, "적이 쓰러진 상태입니다.");
            }

            if (context.enemySum > context.targetNumber)
            {
                return new EnemyActionDecisionResult(EnemyActionType.None, "적이 버스트하여 행동할 수 없습니다.");
            }

            bool needsHealing = context.enemyHp < context.enemyMaxHp && (float)context.enemyHp / context.enemyMaxHp <= healHpRatio;

            if (needsHealing)
            {
                return new EnemyActionDecisionResult(EnemyActionType.Heal, "적 HP가 힐 기준 이하이므로 힐을 우선합니다.");
            }

            bool playerCanAct = context.playerSum <= context.targetNumber;
            bool playerHasHighSum = context.playerSum >= context.targetNumber * counterSumRatio;

            if (playerCanAct && context.remainingCounterCount > 0 && playerHasHighSum)
            {
                return new EnemyActionDecisionResult(EnemyActionType.Counter, "플레이어 총합이 높고 카운터 횟수가 남아 있습니다.");
            }

            if (!playerCanAct)
            {
                return new EnemyActionDecisionResult(EnemyActionType.Attack, "플레이어가 버스트하여 카운터 대신 공격합니다.");
            }

            if (context.remainingCounterCount == 0)
            {
                return new EnemyActionDecisionResult(EnemyActionType.Attack, "카운터 횟수가 남아 있지 않아 공격합니다.");
            }

            return new EnemyActionDecisionResult(EnemyActionType.Attack, "힐 또는 카운터 우선 조건에 해당하지 않아 공격합니다.");
        }

        private static void ValidateInput(EnemyActionContext context, float healHpRatio, float counterSumRatio)
        {
            if (context.enemyMaxHp <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(context), "적 최대 HP는 0보다 커야 합니다.");
            }

            if (context.enemyHp < 0 || context.enemyHp > context.enemyMaxHp)
            {
                throw new ArgumentOutOfRangeException(nameof(context), "적 HP는 0부터 최대 HP 사이여야 합니다.");
            }

            if (context.enemySum < 0 || context.playerSum < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(context), "총합은 0 이상이어야 합니다.");
            }

            if (context.targetNumber <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(context), "목표 숫자는 0보다 커야 합니다.");
            }

            if (context.remainingCounterCount < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(context), "남은 카운터 횟수는 0 이상이어야 합니다.");
            }

            if (!(healHpRatio >= 0f && healHpRatio <= 1f))
            {
                throw new ArgumentOutOfRangeException(nameof(healHpRatio), "힐 기준 비율은 0부터 1 사이여야 합니다.");
            }

            if (!(counterSumRatio >= 0f && counterSumRatio <= 1f))
            {
                throw new ArgumentOutOfRangeException(nameof(counterSumRatio), "카운터 기준 비율은 0부터 1 사이여야 합니다.");
            }
        }
    }
}