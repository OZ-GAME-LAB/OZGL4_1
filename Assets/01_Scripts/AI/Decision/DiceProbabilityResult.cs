namespace AI
{
    // 주사위 확률 계산 결과를 저장하는 읽기 전용 구조체

    public readonly struct DiceProbabilityResult
    {
        public int totalCount { get; }
        public float normalProbability { get; }
        public float blackjackProbability { get; }
        public float burstProbability { get; }
        public float expectedValue { get; }
        public float expectedSum { get; }
        public float effectiveExpectedSum { get; }

        public DiceProbabilityResult(
            int totalCount,
            float normalProbability,
            float blackjackProbability,
            float burstProbability,
            float expectedValue,
            float expectedSum,
            float effectiveExpectedSum)
        {
            this.totalCount = totalCount;
            this.normalProbability = normalProbability;
            this.blackjackProbability = blackjackProbability;
            this.burstProbability = burstProbability;
            this.expectedValue = expectedValue;
            this.expectedSum = expectedSum;
            this.effectiveExpectedSum = effectiveExpectedSum;
        }
    }
}