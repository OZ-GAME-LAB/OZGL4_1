using System;

namespace AI
{
    public enum DiceRiskProfile { Cautious, Balanced, Aggressive }
    public enum EnemyAITurnPhase { Rolling, WaitingForReveal, ActionChosen }

    public sealed class EnemyAITurn
    {
        private const float _scoreTolerance = 0.0001f;

        private readonly EnemyDiceDefinition[] _dice;
        private readonly int[][] _faces;
        private readonly int[] _usesThisBattle;
        private readonly DiceTurnState _diceState;
        private readonly int _maxRollsPerTurn;

        private int _lastFace;
        private bool _hasLastFace;
        private int[] _lastRolledIndices = Array.Empty<int>();
        private int[] _lastRolledValues = Array.Empty<int>();

        public int targetNumber { get; }
        public int rawTotal { get; private set; }
        public int currentSum => BattleTurnResolver.ClampTotal(rawTotal);
        public int turnNumber => _diceState.turnNumber;
        public int usedCount => _diceState.usedCount;

        // 한 번에 하나씩 사용하므로 사용 수와 실제 굴림 횟수가 같다.
        public int rollCount => _diceState.usedCount;

        public EnemyAITurnPhase phase { get; private set; }
        public string stopReason { get; private set; } = string.Empty;
        public EnemyActionDecisionResult actionResult { get; private set; }
        public DiceRiskProfile riskProfile { get; private set; }

        public string riskName => riskProfile == DiceRiskProfile.Aggressive
            ? "공격형"
            : riskProfile == DiceRiskProfile.Balanced
                ? "균형형"
                : "신중형";

        public int[] lastRolledIndices => (int[])_lastRolledIndices.Clone();
        public int[] lastRolledValues => (int[])_lastRolledValues.Clone();

        // 미사용 상태이며 전투당 사용 제한도 남아 있는 주사위 수.
        // 이 값이 남아 있어도 턴당 횟수를 모두 사용하면 스탑한다.
        public int remainingCount
        {
            get
            {
                int count = 0;

                for (int i = 0; i < _dice.Length; i++)
                {
                    if (IsAvailable(i))
                        count++;
                }

                return count;
            }
        }

        public EnemyAITurn(int[][] diceFaces, int currentSum, int targetNumber, DiceRiskProfile riskProfile = DiceRiskProfile.Balanced) : this(CreateDefinitions(diceFaces), currentSum, targetNumber, riskProfile)
        {
        }

        public EnemyAITurn(EnemyDiceDefinition[] dice, int initialRawTotal, int targetNumber, DiceRiskProfile riskProfile = DiceRiskProfile.Balanced, int maxRollCount = 3)
        {
            if (dice == null || dice.Length == 0)
                throw new ArgumentException("주사위가 필요합니다.");

            if (targetNumber <= 0)
                throw new ArgumentOutOfRangeException(nameof(targetNumber));

            if (maxRollCount < 1 || maxRollCount > 3)
                throw new ArgumentOutOfRangeException(nameof(maxRollCount));

            _dice = (EnemyDiceDefinition[])dice.Clone();
            _faces = new int[dice.Length][];
            _usesThisBattle = new int[dice.Length];

            for (int i = 0; i < dice.Length; i++)
            {
                if (dice[i] == null)
                    throw new ArgumentException("주사위 정의가 비어 있습니다.");

                _faces[i] = dice[i].CopyFaces();
            }

            _diceState = new DiceTurnState(dice.Length);
            _maxRollsPerTurn = maxRollCount;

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

            if (selectFaceIndex == null)
                throw new ArgumentNullException(nameof(selectFaceIndex));

            RollStopDecisionResult result = BuildPlan(out int index, out int chosenValue);

            _lastRolledIndices = Array.Empty<int>();
            _lastRolledValues = Array.Empty<int>();

            if (!result.shouldRoll)
            {
                Stop(result.reason);
                return result;
            }

            int value = chosenValue;

            if (!_dice[index].canChooseValue && !_dice[index].hasFateEffect && _dice[index].faceEffect != DiceHero.GameSystem.Dice.DiceEffect.CopyLastFace)
            {
                int faceIndex = selectFaceIndex(_faces[index].Length);

                if (faceIndex < 0 || faceIndex >= _faces[index].Length)
                    throw new ArgumentOutOfRangeException(nameof(selectFaceIndex), "고정 눈금 인덱스가 범위를 벗어났습니다.");

                value = DiceHero.GameSystem.Dice.DiceRoller.GetAdjustedFace(_faces[index][faceIndex], _dice[index].faceEffect, _usesThisBattle[index], rawTotal, targetNumber);
            }

            long nextRaw = (long)rawTotal + value;

            if (nextRaw > int.MaxValue || nextRaw < int.MinValue)
                throw new OverflowException("원본 합계가 int 범위를 벗어났습니다.");

            int[] indices = result.diceDecision.selectedIndices;

            if (!_diceState.TryUseDice(indices))
                throw new InvalidOperationException("주사위 사용 처리에 실패했습니다.");

            _usesThisBattle[index]++;
            rawTotal = (int)nextRaw;
            _lastFace = value;
            _hasLastFace = true;

            _lastRolledIndices = indices;
            _lastRolledValues = new[] { value };

            if (currentSum > targetNumber)
                Stop("버스트입니다.");
            else if (currentSum == targetNumber)
                Stop("블랙잭입니다.");
            else if (rollCount >= _maxRollsPerTurn)
                Stop($"턴당 최대 {_maxRollsPerTurn}회 굴림을 마쳤습니다.");
            else if (remainingCount == 0)
                Stop("사용 가능한 주사위가 없습니다.");

            return result;
        }

        // 기존 개별 테스트와의 호출 호환을 유지한다.
        public EnemyActionDecisionResult RevealAndChooseAction(bool playerStopped, int enemyHp, int enemyMaxHp, int playerSum, int remainingCounterCount, float healHpRatio = 0.3f, float counterSumRatio = 0.8f)
        {
            RequirePhase(EnemyAITurnPhase.WaitingForReveal);

            if (!playerStopped)
                throw new InvalidOperationException("플레이어가 스탑해야 합니다.");

            EnemyActionContext context = new EnemyActionContext(enemyHp, enemyMaxHp, currentSum, BattleTurnResolver.ClampTotal(playerSum), targetNumber, remainingCounterCount, true);

            actionResult = EnemyActionDecision.Decide(context, healHpRatio, counterSumRatio);
            phase = EnemyAITurnPhase.ActionChosen;

            return actionResult;
        }

        public EnemyActionDecisionResult RevealAndChooseAction(EnemyActionContext context, double randomSample, EnemyActionSettings settings)
        {
            RequirePhase(EnemyAITurnPhase.WaitingForReveal);

            if (!context.totalsRevealed ||
                context.targetNumber != targetNumber ||
                context.enemySum != currentSum)
            {
                throw new ArgumentException("공개 여부와 현재 턴의 총합·목표 숫자를 확인하세요.");
            }

            actionResult = EnemyActionDecision.Decide(context, randomSample, settings);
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

            // 전투당 사용 횟수는 유지하고 턴 내 사용 기록만 초기화한다.
        }

        public void SetRiskProfile(DiceRiskProfile profile)
        {
            RequirePhase(EnemyAITurnPhase.Rolling);

            if (!Enum.IsDefined(typeof(DiceRiskProfile), profile))
                throw new ArgumentOutOfRangeException(nameof(profile));

            riskProfile = profile;
        }

        private bool IsAvailable(int index)
        {
            return !_diceState.IsUsed(index) &&
                (_dice[index].faceEffect != DiceHero.GameSystem.Dice.DiceEffect.CopyLastFace || _hasLastFace) &&
                (_dice[index].perBattleLimit == 0 ||
                _usesThisBattle[index] < _dice[index].perBattleLimit);
        }

        private RollStopDecisionResult BuildPlan(out int bestIndex, out int bestValue)
        {
            bestIndex = -1;
            bestValue = 0;

            bool blackjack = currentSum == targetNumber;
            bool burst = currentSum > targetNumber;
            float stopScore = EnemyRollPolicy.StopScore(rawTotal, targetNumber, riskProfile);

            if (blackjack || burst || rollCount >= _maxRollsPerTurn)
            {
                string reason = burst
                    ? "버스트"
                    : blackjack
                        ? "블랙잭"
                        : $"턴당 최대 {_maxRollsPerTurn}회 도달";

                return new RollStopDecisionResult(false, default, stopScore, reason);
            }

            float bestScore = float.NegativeInfinity;
            DiceProbabilityResult bestProbability = default;
            for (int i = 0; i < _dice.Length; i++)
            {
                if (!IsAvailable(i)) continue;
                float score = EvaluateDie(i, out int value, out DiceProbabilityResult probability);

                if (bestIndex >= 0 && score <= bestScore + _scoreTolerance) continue;
                bestIndex = i;
                bestValue = value;
                bestScore = score;
                bestProbability = probability;
            }
            if (bestIndex < 0)
                return new RollStopDecisionResult(false, default, stopScore, "사용 가능한 주사위 없음");

            DiceDecisionResult best = new DiceDecisionResult(new[] { bestIndex }, bestProbability, bestScore);
            bool roll = bestScore > stopScore + _scoreTolerance;

            return new RollStopDecisionResult(
                roll,
                best,
                stopScore,
                $"{riskName} · {(roll ? "주사위 1개를 굴린 뒤 다시 판단" : "스탑 점수가 높거나 같음")}");
        }

        private float EvaluateDie(int index, out int value, out DiceProbabilityResult probability)
        {
            EnemyDiceDefinition die = _dice[index];
            if (die.hasFateEffect)
                return EnemyRollPolicy.EvaluateFate(rawTotal, targetNumber, riskProfile, out value, out probability);

            if (die.faceEffect == DiceHero.GameSystem.Dice.DiceEffect.CopyLastFace)
            {
                value = _lastFace;
                return EnemyRollPolicy.EvaluateFixedFace(value, rawTotal, targetNumber, riskProfile, out probability);
            }

            return EnemyRollPolicy.Evaluate(_faces[index], die.canChooseValue, rawTotal, targetNumber, riskProfile, out value, out probability, die.faceEffect, _usesThisBattle[index]);
        }

        private void Stop(string reason)
        {
            stopReason = reason;
            phase = EnemyAITurnPhase.WaitingForReveal;
        }

        private void RequirePhase(EnemyAITurnPhase expected)
        {
            if (phase != expected)
                throw new InvalidOperationException($"{expected} 단계에서 실행하세요.");
        }

        private static EnemyDiceDefinition[] CreateDefinitions(int[][] faces)
        {
            DiceProbability.ValidateInput(faces, 0, 1, false);

            EnemyDiceDefinition[] dice = new EnemyDiceDefinition[faces.Length];

            for (int i = 0; i < dice.Length; i++)
                dice[i] = new EnemyDiceDefinition(string.Empty, $"주사위 {i + 1}", faces[i]);

            return dice;
        }
    }
}
