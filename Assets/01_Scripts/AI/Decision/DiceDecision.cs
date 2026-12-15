using System;
using System.Collections.Generic;

namespace AI
{
    public static class DiceDecision
    {
        private const float _blackjackWeight = 100f;
        private const float _burstWeight = 150f;
        private const float _sumWeight = 50f;

        public static bool TrySelectBestDice(int[][] diceFaces, int currentSum, int targetNumber, out DiceDecisionResult result)
        {
            DiceProbability.ValidateInput(diceFaces, currentSum, targetNumber, true);

            result = default;

            if (diceFaces.Length == 0)
                return false;

            int[][] candidate = new int[1][];
            int bestIndex = -1;
            float bestScore = float.NegativeInfinity;
            DiceProbabilityResult bestProbability = default;

            for (int i = 0; i < diceFaces.Length; i++)
            {
                candidate[0] = diceFaces[i];

                DiceProbabilityResult probability = DiceProbability.Calculate(candidate, currentSum, targetNumber);
                float score = CalculateScore(probability, targetNumber);

                if (bestIndex >= 0 && score <= bestScore)
                    continue;

                bestIndex = i;
                bestScore = score;
                bestProbability = probability;
            }

            result = new DiceDecisionResult(new[] { bestIndex }, bestProbability, bestScore);

            return true;
        }

        public static DiceDecisionResult SelectBestDice(int[][] diceFaces, int currentSum, int targetNumber)
        {
            if (!TrySelectBestDice(diceFaces, currentSum, targetNumber, out DiceDecisionResult result))
                throw new InvalidOperationException("사용 가능한 주사위가 없습니다. TrySelectBestDice를 사용하세요.");

            return result;
        }

        // 기존 호출 이름을 유지한다.
        // 각 결과는 주사위 한 개에 대한 평가다.
        public static List<DiceDecisionResult> EvaluateCombinations(int[][] diceFaces, int currentSum, int targetNumber)
        {
            DiceProbability.ValidateInput(diceFaces, currentSum, targetNumber, true);

            List<DiceDecisionResult> results = new List<DiceDecisionResult>(diceFaces.Length);
            int[][] candidate = new int[1][];

            for (int i = 0; i < diceFaces.Length; i++)
            {
                candidate[0] = diceFaces[i];

                DiceProbabilityResult probability = DiceProbability.Calculate(candidate, currentSum, targetNumber);

                results.Add(new DiceDecisionResult(
                    new[] { i },
                    probability,
                    CalculateScore(probability, targetNumber)));
            }

            results.Sort((a, b) =>
            {
                int comparison = b.score.CompareTo(a.score);

                return comparison != 0
                    ? comparison
                    : a.selectedIndices[0].CompareTo(b.selectedIndices[0]);
            });

            return results;
        }

        public static float CalculateScore(DiceProbabilityResult probability, int targetNumber)
        {
            if (targetNumber <= 0)
                throw new ArgumentOutOfRangeException(nameof(targetNumber));

            return probability.blackjackProbability * _blackjackWeight -
                probability.burstProbability * _burstWeight +
                probability.effectiveExpectedSum / targetNumber * _sumWeight;
        }
    }
}