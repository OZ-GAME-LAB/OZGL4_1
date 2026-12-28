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

        public EnemyActionAnalysis(EnemyActionOption[] options, double attack, double heal, double counter, string reason) : this(options, attack, heal, counter, reason, false)
        {
        }

        private EnemyActionAnalysis(EnemyActionOption[] options, double attack, double heal, double counter, string reason, bool ownsOptions)
        {
            this.options = Array.AsReadOnly(ownsOptions ? options : (EnemyActionOption[])options.Clone());
            playerAttackEstimate = attack;
            playerHealEstimate = heal;
            playerCounterEstimate = counter;
            this.reason = reason;
        }

        // 이 파일에서 새로 만든 결과 배열만 전달한다.
        // 외부 입력은 공개 생성자가 복사한다.
        internal static EnemyActionAnalysis FromOwnedOptions(EnemyActionOption[] options, double attack, double heal, double counter, string reason)
        {
            return new EnemyActionAnalysis(options, attack, heal, counter, reason, true);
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

    // 공개 정보 분석, 점수 계산, 확률 정책, 최종 선택을 분리한다.
    public static class EnemyActionDecision
    {
        private const int _maxActionCount = 3;
        private const float _normalCounterCap = 0.4f;
        private const float _survivalCounterCap = 0.7f;
        private const float _deterministicThreshold = 0.0001f;
        private const double _healBaseWeight = 0.75d;
        private const double _healLowHpBonus = 0.25d;
        private const double _nextTurnAttackWeight = 0.5d;

        private readonly struct PlayerBelief
        {
            public readonly double attack;
            public readonly double heal;
            public readonly double counter;

            public PlayerBelief(double attack, double heal, double counter)
            {
                this.attack = attack;
                this.heal = heal;
                this.counter = counter;
            }
        }

        // 한 번의 분석에 필요한 값만 보관한다.
        // 전역 캐시나 공유 작업 배열은 사용하지 않는다.
        private readonly struct EvaluationState
        {
            public readonly bool playerBurst;
            public readonly bool playerCounterAllowed;
            public readonly bool enemyCounterAllowed;
            public readonly bool enemyFirst;
            public readonly int enemyPower;
            public readonly double missingEnemy;
            public readonly BattleTurnResult baseline;
            public readonly PlayerBelief belief;

            public EvaluationState(EnemyActionContext context, bool playerBurst, bool playerCounterAllowed, bool enemyCounterAllowed, BattleTurnResult baseline, PlayerBelief belief)
            {
                this.playerBurst = playerBurst;
                this.playerCounterAllowed = playerCounterAllowed;
                this.enemyCounterAllowed = enemyCounterAllowed;
                this.baseline = baseline;
                this.belief = belief;

                enemyPower = baseline.enemyResult.power;
                enemyFirst = context.enemySum < context.playerSum;
                missingEnemy = 1d - (double)context.enemy.hp / context.enemy.maxHp;
            }
        }

        public static EnemyActionDecisionResult Decide(EnemyActionContext context, double randomSample, EnemyActionSettings settings)
        {
            if (!(randomSample >= 0d && randomSample < 1d))
                throw new ArgumentOutOfRangeException(nameof(randomSample));

            EnemyActionAnalysis analysis = Analyze(context, settings);

            if (analysis.options.Count == 0)
                return new EnemyActionDecisionResult(EnemyActionType.None, analysis.reason, analysis);

            EnemyActionOption chosen = SelectOption(analysis.options, randomSample);

            return new EnemyActionDecisionResult(chosen.action, $"{analysis.reason} · 선택 확률 {chosen.probability:P0} / 예상 점수 {chosen.score:F2}", analysis);
        }

        // 기존 개별 테스트 호출 호환용.
        public static EnemyActionDecisionResult Decide(EnemyActionContext context, float healHpRatio = 0.3f, float counterSumRatio = 0.8f)
        {
            if (!(healHpRatio >= 0f && healHpRatio <= 1f && counterSumRatio >= 0f && counterSumRatio <= 1f))
                throw new ArgumentException("비율 설정을 확인하세요.");

            return Decide(context, 0.5d, EnemyActionSettings.Default);
        }

        public static EnemyActionAnalysis Analyze(EnemyActionContext context, EnemyActionSettings settings)
        {
            Validate(context, settings);

            if (TryGetInactiveReason(context, out string inactiveReason))
                return Empty(inactiveReason);

            EvaluationState state = BuildEvaluationState(context);

            if (TryGetGuaranteedAttack(context, state, out EnemyActionAnalysis guaranteed))
                return guaranteed;

            Span<EnemyActionType> actionBuffer = stackalloc EnemyActionType[_maxActionCount];
            int count = CollectActions(context, state, actionBuffer);
            ReadOnlySpan<EnemyActionType> actions = actionBuffer.Slice(0, count);

            Span<double> scores = stackalloc double[_maxActionCount];
            Span<double> probabilities = stackalloc double[_maxActionCount];
            scores = scores.Slice(0, count);
            probabilities = probabilities.Slice(0, count);

            int bestIndex = EvaluateScores(context, settings, state, actions, scores, out int counterIndex);
            bool counterRequiredForSurvival = counterIndex >= 0 && IsCounterRequiredForSurvival(context, state);
            bool hasResponseToHeal = counterRequiredForSurvival && HasResponseToPlayerHeal(context, state);
            float counterCap = counterRequiredForSurvival && !hasResponseToHeal
                ? _survivalCounterCap
                : Math.Min(settings.counterCap, _normalCounterCap);
            bool capped = CalculateProbabilities(settings, counterCap, scores, probabilities, bestIndex, counterIndex);
            string initiative = state.enemyFirst ? "적 선공" : context.enemySum == context.playerSum ? "동점 · 플레이어 선공" : "플레이어 선공";
            string reason = $"{initiative} · {GetReason(settings, capped, counterRequiredForSurvival, hasResponseToHeal, counterCap)}";

            return BuildAnalysis(actions, scores, probabilities, state.belief, reason);
        }

        private static bool TryGetInactiveReason(EnemyActionContext context, out string reason)
        {
            if (!context.totalsRevealed)
                reason = "양쪽 총합 공개 전에는 행동하지 않습니다.";
            else if (context.enemy.hp == 0 || context.player.hp == 0)
                reason = "이미 전투가 종료된 상태입니다.";
            else if (context.enemy.forceBurst || context.enemySum > context.targetNumber)
                reason = "적이 버스트하여 행동할 수 없습니다.";
            else
            {
                reason = null;
                return false;
            }

            return true;
        }

        private static EvaluationState BuildEvaluationState(EnemyActionContext context)
        {
            bool playerBurst = context.player.forceBurst || context.playerSum > context.targetNumber;
            bool playerCounterAllowed = !playerBurst && !context.player.counterBanned && context.player.counterCount > 0;
            bool enemyCounterAllowed = !playerBurst && !context.enemy.counterBanned && context.enemy.counterCount > 0;

            BattleTurnResult baseline = Simulate(context, EnemyActionType.Attack, playerBurst ? EnemyActionType.None : EnemyActionType.Attack);
            PlayerBelief belief = EstimatePlayerActions(context, playerBurst, playerCounterAllowed, baseline.enemyResult.power, Math.Max(0, baseline.playerResult.power - baseline.enemyResult.damagePrevented));

            return new EvaluationState(context, playerBurst, playerCounterAllowed, enemyCounterAllowed, baseline, belief);
        }

        private static PlayerBelief EstimatePlayerActions(EnemyActionContext context, bool playerBurst, bool playerCounterAllowed, int enemyPower, int playerPower)
        {
            double attackWeight = playerBurst ? 0d : 1.4d + (playerPower >= context.enemy.hp ? 1.2d : 0d);
            double missingPlayer = 1d - (double)context.player.hp / context.player.maxHp;

            double healWeight = playerBurst ? 0d : HasHealingPower(context.player) ? 0.35d + missingPlayer * 2.2d : 0.05d;
            double counterWeight = playerCounterAllowed ? 0.25d + Math.Min(1d, (double)enemyPower / context.player.maxHp) * 0.75d + (enemyPower >= context.player.hp ? 0.6d : 0d) : 0d;
            double totalWeight = attackWeight + healWeight + counterWeight;

            return new PlayerBelief(playerBurst ? 0d : attackWeight / totalWeight, playerBurst ? 0d : healWeight / totalWeight, playerBurst ? 0d : counterWeight / totalWeight);
        }

        private static bool TryGetGuaranteedAttack(EnemyActionContext context, EvaluationState state, out EnemyActionAnalysis analysis)
        {
            if (!state.enemyFirst || state.enemyPower < context.player.hp || state.playerCounterAllowed)
            {
                analysis = null;
                return false;
            }

            EnemyActionOption[] options =
            {
                new EnemyActionOption(EnemyActionType.Attack, Utility(context, state.baseline, state.missingEnemy), 1d)
            };

            analysis = EnemyActionAnalysis.FromOwnedOptions(options, state.belief.attack, state.belief.heal, state.belief.counter, "상대 카운터가 불가능하고 선공 공격으로 처치 가능");

            return true;
        }

        private static int CollectActions(EnemyActionContext context, EvaluationState state, Span<EnemyActionType> actions)
        {
            int count = 0;
            actions[count++] = EnemyActionType.Attack;

            if (CanHeal(context))
                actions[count++] = EnemyActionType.Heal;

            if (state.enemyCounterAllowed)
                actions[count++] = EnemyActionType.Counter;

            return count;
        }

        private static int EvaluateScores(EnemyActionContext context, EnemyActionSettings settings, EvaluationState state, ReadOnlySpan<EnemyActionType> actions, Span<double> scores, out int counterIndex)
        {
            int bestIndex = 0;
            counterIndex = -1;
            double bestScore = double.NegativeInfinity;

            for (int i = 0; i < actions.Length; i++)
            {
                EnemyActionType action = actions[i];

                double score = EvaluateExpectedUtility(context, state, action);
                score = ApplyStrategicPenalties(context, settings, action, score);
                scores[i] = score;

                if (action == EnemyActionType.Counter)
                    counterIndex = i;

                if (score > bestScore)
                {
                    bestScore = score;
                    bestIndex = i;
                }
            }

            return bestIndex;
        }

        private static double EvaluateExpectedUtility(EnemyActionContext context, EvaluationState state, EnemyActionType action)
        {
            // 공격 대 공격의 기준 결과를 재사용한다.
            BattleTurnResult attackResult = action == EnemyActionType.Attack ? state.baseline : Simulate(context, action, state.playerBurst ? EnemyActionType.None : EnemyActionType.Attack);

            if (state.playerBurst)
                return Utility(context, attackResult, state.missingEnemy);

            double score = state.belief.attack * Utility(context, attackResult, state.missingEnemy) + state.belief.heal * Utility(context, Simulate(context, action, EnemyActionType.Heal), state.missingEnemy);

            if (state.belief.counter > 0d)
                score += state.belief.counter * Utility(context, Simulate(context, action, EnemyActionType.Counter), state.missingEnemy);

            return score;
        }

        private static double ApplyStrategicPenalties(EnemyActionContext context, EnemyActionSettings settings, EnemyActionType action, double score)
        {
            if (action == EnemyActionType.Counter)
                score -= settings.counterCost * (context.enemy.counterCount == 1 ? 1.5d : 1d);

            if (action == context.lastEnemyAction)
                score -= settings.repeatPenalty * Math.Min(3, context.consecutiveEnemyActions);

            if (context.enemy.effect is MonsterEffect.IMonsterEffect monsterEffect)
                score += monsterEffect.ActionProfile.GetBias(action, monsterEffect.IsEffectActive(context.enemy.hp, context.enemy.maxHp) || context.enemy.attackBonus > 0);

            return score;
        }

        private static bool IsCounterRequiredForSurvival(EnemyActionContext context, EvaluationState state)
        {
            // 공개 상태에서 플레이어가 공격한다고 가정해 세 행동의 생존 여부를 비교한다.
            if (state.baseline.enemy.hp > 0)
                return false;

            bool canHeal = CanHeal(context);
            if (canHeal && Simulate(context, EnemyActionType.Heal, EnemyActionType.Attack).enemy.hp > 0)
                return false;

            return Simulate(context, EnemyActionType.Counter, EnemyActionType.Attack).enemy.hp > 0;
        }

        private static bool CanHeal(EnemyActionContext context) => HasHealingPower(context.enemy);

        private static bool HasHealingPower(BattleFighterState fighter)
            => fighter.hp < fighter.maxHp &&
               (fighter.sum > 0 || (long)fighter.healPower + fighter.diceBoost.Heal > 0);

        private static bool HasResponseToPlayerHeal(EnemyActionContext context, EvaluationState state)
        {
            // 플레이어의 실제 선택을 읽지 않고, 회복을 골랐을 때 적이 얻는 결과를 확인한다.
            BattleTurnResult attack = Simulate(context, EnemyActionType.Attack, EnemyActionType.Heal);
            if (attack.enemyResult.damageDealt > 0)
                return true;

            return CanHeal(context) &&
                   Simulate(context, EnemyActionType.Heal, EnemyActionType.Heal).enemyResult.healedAmount > 0;
        }

        private static bool CalculateProbabilities(EnemyActionSettings settings, float counterCap, ReadOnlySpan<double> scores, Span<double> probabilities, int bestIndex, int counterIndex)
        {
            probabilities.Clear();

            double temperature = 3d + 12d * settings.variety;
            double window = 8d + 32d * settings.variety;

            if (settings.variety <= _deterministicThreshold)
                probabilities[bestIndex] = 1d;
            else
                CalculateSoftmax(scores, probabilities, scores[bestIndex], temperature, window);

            return ApplyCounterCap(counterCap, scores, probabilities, counterIndex, temperature, window);
        }

        private static void CalculateSoftmax(ReadOnlySpan<double> scores, Span<double> probabilities, double bestScore, double temperature, double window)
        {
            double sum = 0d;

            for (int i = 0; i < scores.Length; i++)
            {
                probabilities[i] = scores[i] >= bestScore - window ? Math.Exp((scores[i] - bestScore) / temperature) : 0d;
                sum += probabilities[i];
            }

            for (int i = 0; i < probabilities.Length; i++)
                probabilities[i] /= sum;
        }

        private static bool ApplyCounterCap(float cap, ReadOnlySpan<double> scores, Span<double> probabilities, int counterIndex, double temperature, double window)
        {
            if (counterIndex < 0 || probabilities[counterIndex] <= cap)
                return false;

            double otherBest = double.NegativeInfinity;

            for (int i = 0; i < scores.Length; i++)
            {
                if (i != counterIndex)
                    otherBest = Math.Max(otherBest, scores[i]);
            }

            double otherSum = 0d;

            for (int i = 0; i < probabilities.Length; i++)
            {
                if (i == counterIndex)
                    continue;

                probabilities[i] = scores[i] >= otherBest - window ? Math.Exp((scores[i] - otherBest) / temperature) : 0d;
                otherSum += probabilities[i];
            }

            for (int i = 0; i < probabilities.Length; i++)
            {
                if (i != counterIndex)
                    probabilities[i] = probabilities[i] / otherSum * (1d - cap);
            }

            probabilities[counterIndex] = cap;

            return true;
        }

        private static EnemyActionAnalysis BuildAnalysis(ReadOnlySpan<EnemyActionType> actions, ReadOnlySpan<double> scores, ReadOnlySpan<double> probabilities, PlayerBelief belief, string reason)
        {
            EnemyActionOption[] options = new EnemyActionOption[actions.Length];

            for (int i = 0; i < options.Length; i++)
                options[i] = new EnemyActionOption(actions[i], scores[i], probabilities[i]);

            return EnemyActionAnalysis.FromOwnedOptions(options, belief.attack, belief.heal, belief.counter, reason);
        }

        private static EnemyActionOption SelectOption(IReadOnlyList<EnemyActionOption> options, double sample)
        {
            double accumulated = 0d;
            EnemyActionOption chosen = options[options.Count - 1];

            for (int i = 0; i < options.Count; i++)
            {
                EnemyActionOption option = options[i];

                if (option.probability <= 0d)
                    continue;

                accumulated += option.probability;
                chosen = option;

                if (sample < accumulated)
                    break;
            }

            return chosen;
        }

        private static string GetReason(EnemyActionSettings settings, bool capped, bool counterRequiredForSurvival, bool hasResponseToHeal, float counterCap)
        {
            if (hasResponseToHeal)
                return $"상대가 힐하면 공격·회복 대응 가능 · 카운터 상한 {counterCap:P0}";
            if (counterRequiredForSurvival)
                return $"공격을 가정했을 때 카운터만 생존 가능 · 카운터 상한 {counterCap:P0}";
            if (capped)
                return $"평시 카운터 상한 {counterCap:P0} 적용";
            if (settings.variety <= _deterministicThreshold)
                return "예상 점수 최상위 행동";

            return "공격·회복·생존 기대값과 반복 감점 반영";
        }

        private static BattleTurnResult Simulate(EnemyActionContext context, EnemyActionType enemyAction, EnemyActionType hypotheticalPlayerAction)
        {
            return BattleTurnResolver.Preview(context.player, hypotheticalPlayerAction, context.enemy, enemyAction, context.targetNumber, context.playerComboCount, context.rules);
        }

        private static double Utility(EnemyActionContext context, BattleTurnResult result, double missingEnemy)
        {
            double value = result.enemyResult.damageDealt + result.enemyResult.healedAmount * GetHealWeight(context, result, missingEnemy) - result.playerResult.damageDealt * 1.1d - result.playerResult.healedAmount * 0.6d;
            if (result.enemy.hp > 0 && result.player.hp > 0)
                value += result.enemy.attackBonus * _nextTurnAttackWeight;
            value = value / context.targetNumber * 50d;

            if (result.enemy.hp == 0)
                value -= 220d;

            if (result.player.hp == 0)
                value += 180d;

            return value;
        }

        private static double GetHealWeight(EnemyActionContext context, BattleTurnResult result, double missingEnemy)
        {
            // 선공 힐로 상대 공격을 버틴 가정에서는 생존용 회복 가치를 유지한다.
            if (!result.playerActedFirst && result.enemyResult.action == EnemyActionType.Heal
                && result.enemyResult.acted && result.enemyResult.healedAmount > 0
                && result.playerResult.action == EnemyActionType.Attack && result.playerResult.acted
                && Math.Max(0, result.playerResult.power - result.enemyResult.damagePrevented) >= context.enemy.hp && result.enemy.hp > 0)
                return 1d;

            return _healBaseWeight + _healLowHpBonus * missingEnemy;
        }

        private static EnemyActionAnalysis Empty(string reason)
        {
            return EnemyActionAnalysis.FromOwnedOptions(Array.Empty<EnemyActionOption>(), 0d, 0d, 0d, reason);
        }

        private static void Validate(EnemyActionContext c, EnemyActionSettings s)
        {
            if (c.rules.BlackjackBasePercent <= 0 || c.rules.ComboStepPercent < 0 || c.rules.ComboMaxPercent < c.rules.BlackjackBasePercent || c.rules.EnemyBlackjackPercent <= 0)
                throw new ArgumentException("AI에 전달된 전투 배율을 확인하세요.");
            if (c.targetNumber <= 0 || c.playerComboCount < 0 || c.consecutiveEnemyActions < 0 || !Enum.IsDefined(typeof(EnemyActionType), c.lastEnemyAction))
                throw new ArgumentException("행동 판단 문맥을 확인하세요.");

            ValidateFighter(c.enemy);
            ValidateFighter(c.player);

            if (!(s.variety >= 0f && s.variety <= 1f && s.counterCap >= 0f && s.counterCap <= 1f) || !(s.repeatPenalty >= 0f) || float.IsInfinity(s.repeatPenalty) || !(s.counterCost >= 0f && s.counterCost <= float.MaxValue))
                throw new ArgumentException("행동 다양성·반복 감점·카운터 비용·상한을 확인하세요.");
        }

        private static void ValidateFighter(BattleFighterState f)
        {
            if (f.maxHp <= 0 || f.hp < 0 || f.hp > f.maxHp || f.attackPower < 0 || f.counterCount < 0)
                throw new ArgumentException("공개된 HP·공격력·카운터 상태를 확인하세요.");
        }
    }
}