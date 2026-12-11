using System;
using System.Collections.Generic;

namespace AI
{
    public enum EnemyActionType { None, Attack, Heal, Counter }

    public readonly struct EnemyActionSettings
    {
        public float variety { get; }
        public float repeatPenalty { get; }
        public float counterCost { get; }
        public float counterCap { get; }
        public static EnemyActionSettings Default => new EnemyActionSettings(0.7f, 8f, 10f, 0.4f);

        public EnemyActionSettings(float variety, float repeatPenalty, float counterCost, float counterCap)
        {
            this.variety = variety;
            this.repeatPenalty = repeatPenalty;
            this.counterCost = counterCost;
            this.counterCap = counterCap;
        }
    }

    public readonly struct EnemyActionOption
    {
        public EnemyActionType action { get; }
        public double score { get; }
        public double probability { get; }
        public EnemyActionOption(EnemyActionType action, double score, double probability)
        {
            this.action = action;
            this.score = score;
            this.probability = probability;
        }
    }

    public sealed class EnemyActionAnalysis
    {
        public IReadOnlyList<EnemyActionOption> options { get; }
        public double playerAttackEstimate { get; }
        public double playerHealEstimate { get; }
        public double playerCounterEstimate { get; }
        public string reason { get; }

        public EnemyActionAnalysis(EnemyActionOption[] options, double attack, double heal, double counter, string reason)
        {
            this.options = Array.AsReadOnly((EnemyActionOption[])options.Clone());
            playerAttackEstimate = attack;
            playerHealEstimate = heal;
            playerCounterEstimate = counter;
            this.reason = reason;
        }
    }

    public readonly struct EnemyActionDecisionResult
    {
        public EnemyActionType action { get; }
        public string reason { get; }
        public EnemyActionAnalysis analysis { get; }

        public EnemyActionDecisionResult(EnemyActionType action, string reason, EnemyActionAnalysis analysis = null)
        {
            this.action = action;
            this.reason = reason;
            this.analysis = analysis;
        }
    }

    // 공개된 상태로 가능한 상대 행동을 가정한다. 실제 선택은 받지 않는다.
    public static class EnemyActionDecision
    {
        public static EnemyActionDecisionResult Decide(EnemyActionContext context, double randomSample, EnemyActionSettings settings)
        {
            if (!(randomSample >= 0d && randomSample < 1d)) throw new ArgumentOutOfRangeException(nameof(randomSample));
            EnemyActionAnalysis analysis = Analyze(context, settings);
            if (analysis.options.Count == 0) return new EnemyActionDecisionResult(EnemyActionType.None, analysis.reason, analysis);
            double accumulated = 0d;
            EnemyActionOption chosen = analysis.options[analysis.options.Count - 1];
            foreach (EnemyActionOption option in analysis.options)
            {
                if (option.probability <= 0d) continue;
                accumulated += option.probability;
                chosen = option;
                if (randomSample < accumulated) break;
            }
            return new EnemyActionDecisionResult(chosen.action, $"{analysis.reason} · 선택 확률 {chosen.probability:P0} / 예상 점수 {chosen.score:F2}", analysis);
        }

        // 이전 테스트 호출 호환용. 과거의 30%·80% 강제 분기는 사용하지 않는다.
        public static EnemyActionDecisionResult Decide(EnemyActionContext context, float healHpRatio = 0.3f, float counterSumRatio = 0.8f)
        {
            if (!(healHpRatio >= 0f && healHpRatio <= 1f && counterSumRatio >= 0f && counterSumRatio <= 1f)) throw new ArgumentException("비율 설정을 확인하세요.");
            return Decide(context, 0.5d, EnemyActionSettings.Default);
        }

        public static EnemyActionAnalysis Analyze(EnemyActionContext context, EnemyActionSettings settings)
        {
            Validate(context, settings);
            if (!context.totalsRevealed) return Empty("양쪽 총합 공개 전에는 행동하지 않습니다.");
            if (context.enemy.hp == 0 || context.player.hp == 0) return Empty("이미 전투가 종료된 상태입니다.");
            if (context.enemySum > context.targetNumber) return Empty("적이 버스트하여 행동할 수 없습니다.");

            bool playerBurst = context.playerSum > context.targetNumber;
            bool playerCounterAllowed = !playerBurst && !context.player.counterBanned && context.player.counterCount > 0;
            bool enemyCounterAllowed = !playerBurst && !context.enemy.counterBanned && context.enemy.counterCount > 0;
            BattleTurnResult baseline = Simulate(context, EnemyActionType.Attack, playerBurst ? EnemyActionType.None : EnemyActionType.Attack);
            int enemyPower = baseline.enemyResult.power;
            int playerPower = baseline.playerResult.power;
            bool enemyFirst = context.enemySum < context.playerSum;

            double attackWeight = playerBurst ? 0d : 1.4d + (playerPower >= context.enemy.hp ? 1.2d : 0d);
            double missingPlayer = 1d - (double)context.player.hp / context.player.maxHp;
            double healWeight = playerBurst ? 0d : missingPlayer > 0d && playerPower > 0 ? 0.35d + missingPlayer * 2.2d : 0.05d;
            double counterWeight = playerCounterAllowed ? 0.25d + Math.Min(1d, (double)enemyPower / context.player.maxHp) * 0.75d + (enemyPower >= context.player.hp ? 0.6d : 0d) : 0d;
            double totalWeight = attackWeight + healWeight + counterWeight;
            double playerAttack = playerBurst ? 0d : attackWeight / totalWeight;
            double playerHeal = playerBurst ? 0d : healWeight / totalWeight;
            double playerCounter = playerBurst ? 0d : counterWeight / totalWeight;

            // 상대 카운터가 불가능한 선공 처치는 확률 선택보다 우선한다.
            if (enemyFirst && enemyPower >= context.player.hp && !playerCounterAllowed)
                return new EnemyActionAnalysis(new[] { new EnemyActionOption(EnemyActionType.Attack, Utility(context, baseline, 1d - (double)context.enemy.hp / context.enemy.maxHp), 1d) }, playerAttack, playerHeal, playerCounter, "상대 카운터가 불가능하고 선공 공격으로 처치 가능");

            List<EnemyActionType> actions = new List<EnemyActionType> { EnemyActionType.Attack };
            if (context.enemy.hp < context.enemy.maxHp && enemyPower > 0) actions.Add(EnemyActionType.Heal);
            if (enemyCounterAllowed) actions.Add(EnemyActionType.Counter);
            double[] scores = new double[actions.Count];
            double[] chances = new double[actions.Count];
            double missingEnemy = 1d - (double)context.enemy.hp / context.enemy.maxHp;
            double bestScore = double.NegativeInfinity;
            int bestIndex = 0, counterIndex = -1;

            for (int i = 0; i < actions.Count; i++)
            {
                EnemyActionType action = actions[i];
                double score = playerBurst ? Utility(context, Simulate(context, action, EnemyActionType.None), missingEnemy) :
                    playerAttack * Utility(context, Simulate(context, action, EnemyActionType.Attack), missingEnemy) +
                    playerHeal * Utility(context, Simulate(context, action, EnemyActionType.Heal), missingEnemy);
                if (playerCounter > 0d) score += playerCounter * Utility(context, Simulate(context, action, EnemyActionType.Counter), missingEnemy);
                if (action == EnemyActionType.Counter)
                {
                    counterIndex = i;
                    score -= settings.counterCost * (context.enemy.counterCount == 1 ? 1.5d : 1d);
                }
                if (action == context.lastEnemyAction) score -= settings.repeatPenalty * Math.Min(3, context.consecutiveEnemyActions);
                scores[i] = score;
                if (score > bestScore) { bestScore = score; bestIndex = i; }
            }

            bool capped = false;
            bool dangerousAttack = !playerBurst && playerPower >= context.enemy.hp * 0.65d;
            if (settings.variety <= 0.0001f)
            {
                chances[bestIndex] = 1d;
            }
            else
            {
                double temperature = 3d + 12d * settings.variety;
                double window = 8d + 32d * settings.variety;
                double sum = 0d;
                for (int i = 0; i < actions.Count; i++)
                {
                    chances[i] = scores[i] >= bestScore - window ? Math.Exp((scores[i] - bestScore) / temperature) : 0d;
                    sum += chances[i];
                }
                for (int i = 0; i < chances.Length; i++) chances[i] /= sum;

                // 평상시에는 제한 자원을 보존한다. 큰 피해 위협에는 상한을 풀어 생존 판단을 허용한다.
                if (counterIndex >= 0 && !dangerousAttack && chances[counterIndex] > settings.counterCap)
                {
                    capped = true;
                    double otherBest = double.NegativeInfinity;
                    for (int i = 0; i < scores.Length; i++) if (i != counterIndex) otherBest = Math.Max(otherBest, scores[i]);
                    double otherSum = 0d;
                    for (int i = 0; i < chances.Length; i++)
                    {
                        if (i == counterIndex) continue;
                        chances[i] = scores[i] >= otherBest - window ? Math.Exp((scores[i] - otherBest) / temperature) : 0d;
                        otherSum += chances[i];
                    }
                    for (int i = 0; i < chances.Length; i++) if (i != counterIndex) chances[i] = chances[i] / otherSum * (1d - settings.counterCap);
                    chances[counterIndex] = settings.counterCap;
                }
            }

            EnemyActionOption[] options = new EnemyActionOption[actions.Count];
            for (int i = 0; i < options.Length; i++) options[i] = new EnemyActionOption(actions[i], scores[i], chances[i]);
            string reason = settings.variety <= 0.0001f ? "예상 점수 최상위 행동" : capped ? "카운터 보존 상한과 상황별 확률 선택" : dangerousAttack ? "큰 피해 위협을 고려한 상황별 선택" : "공격·회복·생존 기대값과 반복 감점 반영";
            return new EnemyActionAnalysis(options, playerAttack, playerHeal, playerCounter, reason);
        }

        private static BattleTurnResult Simulate(EnemyActionContext context, EnemyActionType enemyAction, EnemyActionType hypotheticalPlayerAction)
        {
            return BattleTurnResolver.Resolve(context.player, hypotheticalPlayerAction, context.enemy, enemyAction, context.targetNumber, context.playerComboCount);
        }

        private static double Utility(EnemyActionContext context, BattleTurnResult result, double missingEnemy)
        {
            double value = result.enemyResult.damageDealt + result.enemyResult.healedAmount * (1d + 0.8d * missingEnemy) - result.playerResult.damageDealt * 1.1d - result.playerResult.healedAmount * 0.6d;
            value = value / context.targetNumber * 50d;
            if (result.enemy.hp == 0) value -= 220d;
            if (result.player.hp == 0) value += 180d;
            return value;
        }

        private static EnemyActionAnalysis Empty(string reason) => new EnemyActionAnalysis(Array.Empty<EnemyActionOption>(), 0d, 0d, 0d, reason);

        private static void Validate(EnemyActionContext c, EnemyActionSettings s)
        {
            if (c.targetNumber <= 0 || c.playerComboCount < 0 || c.consecutiveEnemyActions < 0 || !Enum.IsDefined(typeof(EnemyActionType), c.lastEnemyAction)) throw new ArgumentException("행동 판단 문맥을 확인하세요.");
            ValidateFighter(c.enemy); ValidateFighter(c.player);
            if (!(s.variety >= 0f && s.variety <= 1f && s.counterCap >= 0f && s.counterCap <= 1f) || !(s.repeatPenalty >= 0f) || float.IsInfinity(s.repeatPenalty) || !(s.counterCost >= 0f) || float.IsInfinity(s.counterCost)) throw new ArgumentException("행동 다양성·반복 감점·카운터 비용·상한을 확인하세요.");
        }

        private static void ValidateFighter(BattleFighterState f)
        {
            if (f.maxHp <= 0 || f.hp < 0 || f.hp > f.maxHp || f.attackPower < 0 || f.counterCount < 0) throw new ArgumentException("공개된 HP·공격력·카운터 상태를 확인하세요.");
        }
    }
}
