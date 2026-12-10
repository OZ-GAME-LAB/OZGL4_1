namespace AI
{
    // 굴리기 또는 스탑 판단 결과 저장

    public readonly struct RollStopDecisionResult
    {
        public bool shouldRoll { get; }
        public DiceDecisionResult diceDecision { get; }
        public float stopScore { get; }
        public string reason { get; }

        public RollStopDecisionResult(bool shouldRoll, DiceDecisionResult diceDecision, float stopScore, string reason)
        {
            this.shouldRoll = shouldRoll;
            this.diceDecision = diceDecision;
            this.stopScore = stopScore;
            this.reason = reason;
        }
    }

    // 현재 스탑 점수와 다음 굴리기의 기대 점수를 비교

    public static class DiceRollDecision
    {
        private const float _scoreTolerance = 0.0001f;

        public static RollStopDecisionResult Decide(int[][] diceFaces, int currentSum, int targetNumber)
        {
            DiceProbability.ValidateInput(diceFaces, currentSum, targetNumber, true);

            bool isBlackjack = currentSum == targetNumber;
            bool isBurst = currentSum > targetNumber;

            DiceProbabilityResult stopProbability = new DiceProbabilityResult(1, !isBlackjack && !isBurst ? 1f : 0f, isBlackjack ? 1f : 0f, isBurst ? 1f : 0f, 0f, currentSum, isBurst ? 0f : currentSum);

            float stopScore = DiceDecision.CalculateScore(stopProbability, targetNumber);

            if (isBurst)
            {
                return new RollStopDecisionResult(false, default, stopScore, "이미 버스트 상태입니다.");
            }

            if (isBlackjack)
            {
                return new RollStopDecisionResult(false, default, stopScore, "블랙잭을 달성했습니다.");
            }

            if (!DiceDecision.TrySelectBestDice(diceFaces, currentSum, targetNumber, out DiceDecisionResult best))
            {
                return new RollStopDecisionResult(false, default, stopScore, "남은 주사위가 없습니다.");
            }

            if (best.score <= stopScore + _scoreTolerance)
            {
                return new RollStopDecisionResult(false, best, stopScore, "스탑 점수가 굴리기 점수보다 높거나 같습니다.");
            }

            return new RollStopDecisionResult(true, best, stopScore, "굴리기 점수가 스탑 점수보다 높습니다.");
        }
    }
}