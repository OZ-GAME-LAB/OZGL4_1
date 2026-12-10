using System;

namespace AI
{
    public enum DiceRiskProfile { Cautious, Balanced, Aggressive }

    public enum EnemyAITurnPhase
    {
        Rolling,
        WaitingForReveal,
        ActionChosen
    }

    // 적 한 턴의 굴리기, 스탑, 공개 대기 및 행동 선택 연결
    public sealed class EnemyAITurn
    {
        private readonly int[][] _diceFaces;
        private readonly DiceTurnState _diceState;
        private int[] _lastRolledIndices = Array.Empty<int>();
        private int[] _lastRolledValues = Array.Empty<int>();

        public int targetNumber { get; }
        public int currentSum { get; private set; }
        public EnemyAITurnPhase phase { get; private set; }
        public string stopReason { get; private set; }
        public EnemyActionDecisionResult actionResult { get; private set; }
        public DiceRiskProfile riskProfile { get; private set; }
        public string riskName => riskProfile == DiceRiskProfile.Aggressive ? "공격형" : riskProfile == DiceRiskProfile.Balanced ? "균형형" : "신중형";
        public int turnNumber => _diceState.turnNumber;
        public int usedCount => _diceState.usedCount;
        public int remainingCount => _diceState.remainingCount;
        public int[] lastRolledIndices => (int[])_lastRolledIndices.Clone();
        public int[] lastRolledValues => (int[])_lastRolledValues.Clone();

        public EnemyAITurn(int[][] diceFaces, int currentSum, int targetNumber, DiceRiskProfile riskProfile = DiceRiskProfile.Balanced)
        {
            DiceProbability.ValidateInput(diceFaces, currentSum, targetNumber, false);
            _diceFaces = new int[diceFaces.Length][];
            for (int i = 0; i < diceFaces.Length; i++)
                _diceFaces[i] = (int[])diceFaces[i].Clone();

            _diceState = new DiceTurnState(diceFaces.Length);
            this.currentSum = currentSum;
            this.targetNumber = targetNumber;
            phase = EnemyAITurnPhase.Rolling;
            stopReason = string.Empty;
            SetRiskProfile(riskProfile);
        }

        public RollStopDecisionResult EvaluateRoll()
        {
            RequirePhase(EnemyAITurnPhase.Rolling);
            return DecideRoll(GetAvailableFaces(out _));
        }

        public RollStopDecisionResult ExecuteRollStep(Func<int, int> selectFaceIndex)
        {
            RequirePhase(EnemyAITurnPhase.Rolling);
            if (selectFaceIndex == null)
                throw new ArgumentNullException(nameof(selectFaceIndex));

            int[][] availableFaces = GetAvailableFaces(out int[] originalIndices);
            RollStopDecisionResult decision = DecideRoll(availableFaces);
            _lastRolledIndices = Array.Empty<int>();
            _lastRolledValues = Array.Empty<int>();

            if (!decision.shouldRoll)
            {
                Stop(decision.reason);
                return decision;
            }

            int[] indices = new int[decision.diceDecision.selectedIndices.Length];
            int[] values = new int[indices.Length];
            long rolledSum = 0;

            for (int i = 0; i < indices.Length; i++)
            {
                int originalIndex = originalIndices[decision.diceDecision.selectedIndices[i]];
                int faceIndex = selectFaceIndex(_diceFaces[originalIndex].Length);
                if (faceIndex < 0 || faceIndex >= _diceFaces[originalIndex].Length)
                    throw new ArgumentOutOfRangeException(nameof(selectFaceIndex), "선택한 눈금 인덱스가 범위를 벗어났습니다.");

                indices[i] = originalIndex;
                values[i] = _diceFaces[originalIndex][faceIndex];
                rolledSum += values[i];
            }

            long finalSum = Math.Max(0L, currentSum + rolledSum);
            if (finalSum > int.MaxValue)
                throw new OverflowException("주사위 총합이 int 범위를 초과했습니다.");
            if (!_diceState.TryUseDice(indices))
                throw new InvalidOperationException("주사위 사용 처리에 실패했습니다.");

            _lastRolledIndices = indices;
            _lastRolledValues = values;
            currentSum = (int)finalSum;

            if (currentSum > targetNumber)
                Stop("버스트로 이번 턴은 행동불능입니다.");
            else if (currentSum == targetNumber)
                Stop("블랙잭을 달성했습니다.");
            else if (remainingCount == 0)
                Stop("모든 주사위를 사용했습니다.");

            return decision;
        }

        public EnemyActionDecisionResult RevealAndChooseAction(bool playerStopped, int enemyHp, int enemyMaxHp, int playerSum, int remainingCounterCount, float healHpRatio = 0.3f, float counterSumRatio = 0.8f)
        {
            RequirePhase(EnemyAITurnPhase.WaitingForReveal);
            if (!playerStopped)
                throw new InvalidOperationException("플레이어가 아직 스탑하지 않아 총합을 공개할 수 없습니다.");

            EnemyActionContext context = new EnemyActionContext(enemyHp, enemyMaxHp, currentSum, playerSum, targetNumber, remainingCounterCount, true);
            actionResult = EnemyActionDecision.Decide(context, healHpRatio, counterSumRatio);
            phase = EnemyAITurnPhase.ActionChosen;
            return actionResult;
        }

        public void BeginNextTurn()
        {
            RequirePhase(EnemyAITurnPhase.ActionChosen);
            _diceState.BeginNextTurn();
            currentSum = 0;
            phase = EnemyAITurnPhase.Rolling;
            stopReason = string.Empty;
            actionResult = default;
            _lastRolledIndices = Array.Empty<int>();
            _lastRolledValues = Array.Empty<int>();
        }

        public void SetRiskProfile(DiceRiskProfile profile)
        {
            RequirePhase(EnemyAITurnPhase.Rolling);
            if (!Enum.IsDefined(typeof(DiceRiskProfile), profile))
                throw new ArgumentOutOfRangeException(nameof(profile));
            riskProfile = profile;
        }

        private RollStopDecisionResult DecideRoll(int[][] faces)
        {
            bool blackjack = currentSum == targetNumber;
            bool burst = currentSum > targetNumber;
            DiceProbabilityResult stop = new DiceProbabilityResult(1, !blackjack && !burst ? 1f : 0f, blackjack ? 1f : 0f, burst ? 1f : 0f, 0f, currentSum, burst ? 0f : currentSum);
            float stopScore = Score(stop);
            if (burst || blackjack || faces.Length == 0)
                return new RollStopDecisionResult(false, default, stopScore, burst ? "이미 버스트 상태입니다." : blackjack ? "블랙잭을 달성했습니다." : "남은 주사위가 없습니다.");

            DiceDecisionResult best = default;
            foreach (DiceDecisionResult candidate in DiceDecision.EvaluateCombinations(faces, currentSum, targetNumber))
            {
                float score = Score(candidate.probability);
                if (best.selectedIndices == null || score > best.score + 0.0001f || (Math.Abs(score - best.score) <= 0.0001f && candidate.selectedIndices.Length < best.selectedIndices.Length))
                    best = new DiceDecisionResult(candidate.selectedIndices, candidate.probability, score);
            }
            bool roll = best.score > stopScore + 0.0001f;
            return new RollStopDecisionResult(roll, best, stopScore, $"{riskName} 성향 · {(roll ? "굴리기 기대 점수가 더 높음" : "스탑 점수가 높거나 같음")}");
        }

        private float Score(DiceProbabilityResult probability)
        {
            float blackjackWeight = riskProfile == DiceRiskProfile.Aggressive ? 160f : riskProfile == DiceRiskProfile.Balanced ? 120f : 100f;
            float burstWeight = riskProfile == DiceRiskProfile.Aggressive ? 40f : riskProfile == DiceRiskProfile.Balanced ? 90f : 150f;
            return probability.blackjackProbability * blackjackWeight - probability.burstProbability * burstWeight + probability.effectiveExpectedSum / targetNumber * 50f;
        }

        private int[][] GetAvailableFaces(out int[] originalIndices)
        {
            originalIndices = _diceState.GetAvailableIndices();
            int[][] availableFaces = new int[originalIndices.Length][];
            for (int i = 0; i < originalIndices.Length; i++)
                availableFaces[i] = _diceFaces[originalIndices[i]];
            return availableFaces;
        }

        private void Stop(string reason)
        {
            stopReason = reason;
            phase = EnemyAITurnPhase.WaitingForReveal;
        }

        private void RequirePhase(EnemyAITurnPhase expected)
        {
            if (phase != expected)
                throw new InvalidOperationException($"현재 단계는 {phase}입니다. {expected} 단계에서만 실행할 수 있습니다.");
        }
    }
}
