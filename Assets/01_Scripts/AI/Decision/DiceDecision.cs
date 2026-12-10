using System;
using System.Collections.Generic;

namespace AI
{
    // 주사위 조합별 확률과 점수를 평가하여 최적의 조합 선택

    public static class DiceDecision
    {
        private const int _maxRollCount = 3;

        private const float _blackjackWeight = 100f;
        private const float _burstWeight = 150f;
        private const float _sumWeight = 50f;

        public static bool TrySelectBestDice(int[][] diceFaces, int currentSum, int targetNumber, out DiceDecisionResult result)
        {
            List<DiceDecisionResult> results = EvaluateCombinations(diceFaces, currentSum, targetNumber);

            result = default;

            if (results.Count == 0)
            {
                return false;
            }

            result = results[0];

            return true;
        }

        public static DiceDecisionResult SelectBestDice(int[][] diceFaces, int currentSum, int targetNumber)
        {
            if (!TrySelectBestDice(diceFaces, currentSum, targetNumber, out DiceDecisionResult result))
            {
                throw new InvalidOperationException("굴릴 수 있는 주사위가 없습니다. TrySelectBestDice를 사용해주세요.");
            }

            return result;
        }

        public static List<DiceDecisionResult> EvaluateCombinations(int[][] diceFaces, int currentSum, int targetNumber)
        {
            DiceProbability.ValidateInput(diceFaces, currentSum, targetNumber, true);

            List<DiceDecisionResult> results = new List<DiceDecisionResult>();
            List<int> selectedIndices = new List<int>();

            void Explore(int startIndex)
            {
                if (selectedIndices.Count > 0)
                {
                    results.Add(Evaluate(diceFaces, selectedIndices.ToArray(), currentSum, targetNumber));
                }

                if (selectedIndices.Count >= _maxRollCount)
                {
                    return;
                }

                for (int i = startIndex; i < diceFaces.Length; i++)
                {
                    selectedIndices.Add(i);

                    Explore(i + 1);

                    selectedIndices.RemoveAt(selectedIndices.Count - 1);
                }
            }

            Explore(0);

            results.Sort((a, b) =>
            {
                int comparison = b.score.CompareTo(a.score);

                if (comparison != 0)
                {
                    return comparison;
                }

                comparison = a.selectedIndices.Length.CompareTo(b.selectedIndices.Length);

                if (comparison != 0)
                {
                    return comparison;
                }

                for (int i = 0; i < a.selectedIndices.Length; i++)
                {
                    comparison = a.selectedIndices[i].CompareTo(b.selectedIndices[i]);

                    if (comparison != 0)
                    {
                        return comparison;
                    }
                }

                return 0;
            });

            return results;
        }

        public static float CalculateScore(DiceProbabilityResult probability, int targetNumber)
        {
            if (targetNumber <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(targetNumber));
            }

            return probability.blackjackProbability * _blackjackWeight - probability.burstProbability * _burstWeight + probability.effectiveExpectedSum / targetNumber * _sumWeight;
        }

        private static DiceDecisionResult Evaluate(int[][] diceFaces, int[] selectedIndices, int currentSum, int targetNumber)
        {
            int[][] selectedDice = new int[selectedIndices.Length][];

            for (int i = 0; i < selectedIndices.Length; i++)
            {
                selectedDice[i] = diceFaces[selectedIndices[i]];
            }

            DiceProbabilityResult probability = DiceProbability.Calculate(selectedDice, currentSum, targetNumber);
            float score = CalculateScore(probability, targetNumber);

            return new DiceDecisionResult(selectedIndices, probability, score);
        }
    }
}