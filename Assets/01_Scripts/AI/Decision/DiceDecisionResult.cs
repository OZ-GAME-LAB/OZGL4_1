namespace AI
{
    // AI가 선택한 주사위 조합 및 평가 결과 저장

    public readonly struct DiceDecisionResult
    {
        public int[] selectedIndices { get; }
        public DiceProbabilityResult probability { get; }
        public float score { get; }

        public DiceDecisionResult(
            int[] selectedIndices,
            DiceProbabilityResult probability,
            float score)
        {
            this.selectedIndices = selectedIndices;
            this.probability = probability;
            this.score = score;
        }
    }
}