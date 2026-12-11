using System;
using System.Collections.Generic;

namespace AI
{
    public enum DiceRiskProfile { Cautious, Balanced, Aggressive }
    public enum EnemyAITurnPhase { Rolling, WaitingForReveal, ActionChosen }

    // 독립 테스트 실행기를 유지하며 데이터 주사위의 선택형·전투당 제한을 반영한다.
    public sealed class EnemyAITurn
    {
        private readonly EnemyDiceDefinition[] _dice;
        private readonly int[][] _faces;
        private readonly int[] _usesThisBattle;
        private readonly DiceTurnState _diceState;
        private readonly int _maxRollCount;
        private int[] _lastRolledIndices = Array.Empty<int>();
        private int[] _lastRolledValues = Array.Empty<int>();

        public int targetNumber { get; }
        public int rawTotal { get; private set; }
        public int currentSum => BattleTurnResolver.ClampTotal(rawTotal);
        public int turnNumber => _diceState.turnNumber;
        public int usedCount => _diceState.usedCount;
        public EnemyAITurnPhase phase { get; private set; }
        public string stopReason { get; private set; } = string.Empty;
        public EnemyActionDecisionResult actionResult { get; private set; }
        public DiceRiskProfile riskProfile { get; private set; }
        public string riskName => riskProfile == DiceRiskProfile.Aggressive ? "공격형" : riskProfile == DiceRiskProfile.Balanced ? "균형형" : "신중형";
        public int[] lastRolledIndices => (int[])_lastRolledIndices.Clone();
        public int[] lastRolledValues => (int[])_lastRolledValues.Clone();
        public int remainingCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < _dice.Length; i++) if (IsAvailable(i)) count++;
                return count;
            }
        }

        public EnemyAITurn(int[][] diceFaces, int currentSum, int targetNumber, DiceRiskProfile riskProfile = DiceRiskProfile.Balanced) : this(CreateDefinitions(diceFaces), currentSum, targetNumber, riskProfile)
        {
        }

        public EnemyAITurn(EnemyDiceDefinition[] dice, int initialRawTotal, int targetNumber, DiceRiskProfile riskProfile = DiceRiskProfile.Balanced, int maxRollCount = 3)
        {
            if (dice == null || dice.Length == 0) throw new ArgumentException("주사위가 필요합니다.");
            if (targetNumber <= 0) throw new ArgumentOutOfRangeException(nameof(targetNumber));
            if (maxRollCount < 1 || maxRollCount > 3) throw new ArgumentOutOfRangeException(nameof(maxRollCount));
            _dice = (EnemyDiceDefinition[])dice.Clone();
            _faces = new int[dice.Length][];
            _usesThisBattle = new int[dice.Length];
            for (int i = 0; i < dice.Length; i++)
            {
                if (dice[i] == null) throw new ArgumentException("주사위 정의가 비어 있습니다.");
                _faces[i] = dice[i].CopyFaces();
            }
            _diceState = new DiceTurnState(dice.Length);
            _maxRollCount = maxRollCount;
            this.targetNumber = targetNumber;
            rawTotal = initialRawTotal;
            phase = EnemyAITurnPhase.Rolling;
            SetRiskProfile(riskProfile);
        }

        public RollStopDecisionResult EvaluateRoll()
        {
            RequirePhase(EnemyAITurnPhase.Rolling);
            return BuildPlan(out _, out _);
        }

        public RollStopDecisionResult ExecuteRollStep(Func<int, int> selectFaceIndex)
        {
            RequirePhase(EnemyAITurnPhase.Rolling);
            if (selectFaceIndex == null) throw new ArgumentNullException(nameof(selectFaceIndex));
            RollStopDecisionResult result = BuildPlan(out int[] indices, out int[] choices);
            _lastRolledIndices = Array.Empty<int>();
            _lastRolledValues = Array.Empty<int>();
            if (!result.shouldRoll) { Stop(result.reason); return result; }

            int[] values = new int[indices.Length];
            long added = 0;
            for (int i = 0; i < indices.Length; i++)
            {
                int index = indices[i];
                if (_dice[index].canChooseValue)
                {
                    values[i] = choices[i];
                }
                else
                {
                    int faceIndex = selectFaceIndex(_faces[index].Length);
                    if (faceIndex < 0 || faceIndex >= _faces[index].Length) throw new ArgumentOutOfRangeException(nameof(selectFaceIndex), "고정 눈금 인덱스가 범위를 벗어났습니다.");
                    values[i] = _faces[index][faceIndex];
                }
                added += values[i];
            }
            long finalRaw = (long)rawTotal + added;
            if (finalRaw > int.MaxValue || finalRaw < int.MinValue) throw new OverflowException("원본 합계가 int 범위를 벗어났습니다.");
            if (!_diceState.TryUseDice(indices)) throw new InvalidOperationException("주사위 사용 처리에 실패했습니다.");
            foreach (int index in indices) _usesThisBattle[index]++;
            rawTotal = (int)finalRaw;
            _lastRolledIndices = indices;
            _lastRolledValues = values;
            if (currentSum > targetNumber) Stop("버스트입니다.");
            else if (currentSum == targetNumber) Stop("블랙잭입니다.");
            else if (remainingCount == 0) Stop("사용 가능한 주사위가 없습니다.");
            return result;
        }

        public EnemyActionDecisionResult RevealAndChooseAction(bool playerStopped, int enemyHp, int enemyMaxHp, int playerSum, int remainingCounterCount, float healHpRatio = 0.3f, float counterSumRatio = 0.8f)
        {
            RequirePhase(EnemyAITurnPhase.WaitingForReveal);
            if (!playerStopped) throw new InvalidOperationException("플레이어가 스탑해야 합니다.");
            EnemyActionContext context = new EnemyActionContext(enemyHp, enemyMaxHp, currentSum, BattleTurnResolver.ClampTotal(playerSum), targetNumber, remainingCounterCount, true);
            actionResult = EnemyActionDecision.Decide(context, healHpRatio, counterSumRatio);
            phase = EnemyAITurnPhase.ActionChosen;
            return actionResult;
        }

        public void BeginNextTurn()
        {
            RequirePhase(EnemyAITurnPhase.ActionChosen);
            _diceState.BeginNextTurn();
            rawTotal = 0;
            phase = EnemyAITurnPhase.Rolling;
            stopReason = string.Empty;
            actionResult = default;
            _lastRolledIndices = Array.Empty<int>();
            _lastRolledValues = Array.Empty<int>();
            // _usesThisBattle은 다음 턴에도 유지한다.
        }

        public EnemyActionDecisionResult RevealAndChooseAction(EnemyActionContext context, double randomSample, EnemyActionSettings settings)
        {
            RequirePhase(EnemyAITurnPhase.WaitingForReveal);
            if (!context.totalsRevealed || context.targetNumber != targetNumber || context.enemySum != currentSum)
                throw new ArgumentException("공개 여부와 현재 턴의 총합·목표 숫자를 확인하세요.");
            actionResult = EnemyActionDecision.Decide(context, randomSample, settings);
            phase = EnemyAITurnPhase.ActionChosen;
            return actionResult;
        }

        public void SetRiskProfile(DiceRiskProfile profile)
        {
            RequirePhase(EnemyAITurnPhase.Rolling);
            if (!Enum.IsDefined(typeof(DiceRiskProfile), profile)) throw new ArgumentOutOfRangeException(nameof(profile));
            riskProfile = profile;
        }

        private bool IsAvailable(int index)
        {
            return !_diceState.IsUsed(index) && (_dice[index].perBattleLimit == 0 || _usesThisBattle[index] < _dice[index].perBattleLimit);
        }

        private RollStopDecisionResult BuildPlan(out int[] bestIndices, out int[] bestChoices)
        {
            bool blackjack = currentSum == targetNumber, burst = currentSum > targetNumber;
            DiceProbabilityResult stop = new DiceProbabilityResult(1, !blackjack && !burst ? 1f : 0f, blackjack ? 1f : 0f, burst ? 1f : 0f, 0f, currentSum, burst ? 0f : currentSum);
            float stopScore = Score(stop);
            bestIndices = Array.Empty<int>();
            bestChoices = Array.Empty<int>();
            if (blackjack || burst || remainingCount == 0)
                return new RollStopDecisionResult(false, default, stopScore, burst ? "버스트" : blackjack ? "블랙잭" : "사용 가능한 주사위 없음");

            List<int> selected = new List<int>();
            List<int> chosenValues = new List<int>();
            List<int[]> selectedFaces = new List<int[]>();
            int[] best = Array.Empty<int>(), choices = Array.Empty<int>();
            DiceDecisionResult bestResult = default;

            void Explore(int start)
            {
                if (selected.Count > 0)
                {
                    DiceProbabilityResult probability = DiceProbability.Calculate(selectedFaces.ToArray(), rawTotal, targetNumber);
                    float score = Score(probability);
                    if (best.Length == 0 || score > bestResult.score + 0.0001f || (Math.Abs(score - bestResult.score) <= 0.0001f && selected.Count < best.Length))
                    {
                        best = selected.ToArray();
                        choices = chosenValues.ToArray();
                        bestResult = new DiceDecisionResult(best, probability, score);
                    }
                }
                if (selected.Count >= _maxRollCount) return;
                for (int i = start; i < _dice.Length; i++)
                {
                    if (!IsAvailable(i)) continue;
                    int count = _dice[i].canChooseValue ? _faces[i].Length : 1;
                    for (int choice = 0; choice < count; choice++)
                    {
                        int value = _faces[i][choice];
                        if (_dice[i].canChooseValue && Array.IndexOf(_faces[i], value) != choice) continue;
                        selected.Add(i);
                        chosenValues.Add(value);
                        selectedFaces.Add(_dice[i].canChooseValue ? new[] { value } : _faces[i]);
                        Explore(i + 1);
                        selected.RemoveAt(selected.Count - 1);
                        chosenValues.RemoveAt(chosenValues.Count - 1);
                        selectedFaces.RemoveAt(selectedFaces.Count - 1);
                    }
                }
            }

            Explore(0);
            bestIndices = best;
            bestChoices = choices;
            bool roll = bestResult.score > stopScore + 0.0001f;
            return new RollStopDecisionResult(roll, bestResult, stopScore, $"{riskName} · {(roll ? "굴리기 기대 점수가 높음" : "스탑 점수가 높거나 같음")}");
        }

        private float Score(DiceProbabilityResult p)
        {
            float blackjack = riskProfile == DiceRiskProfile.Aggressive ? 160f : riskProfile == DiceRiskProfile.Balanced ? 120f : 100f;
            float burst = riskProfile == DiceRiskProfile.Aggressive ? 40f : riskProfile == DiceRiskProfile.Balanced ? 90f : 150f;
            return p.blackjackProbability * blackjack - p.burstProbability * burst + p.effectiveExpectedSum / targetNumber * 50f;
        }

        private void Stop(string reason) { stopReason = reason; phase = EnemyAITurnPhase.WaitingForReveal; }

        private void RequirePhase(EnemyAITurnPhase expected)
        {
            if (phase != expected) throw new InvalidOperationException($"{expected} 단계에서 실행하세요.");
        }

        private static EnemyDiceDefinition[] CreateDefinitions(int[][] faces)
        {
            DiceProbability.ValidateInput(faces, 0, 1, false);
            EnemyDiceDefinition[] dice = new EnemyDiceDefinition[faces.Length];
            for (int i = 0; i < dice.Length; i++) dice[i] = new EnemyDiceDefinition(string.Empty, $"주사위 {i + 1}", faces[i]);
            return dice;
        }
    }
}
