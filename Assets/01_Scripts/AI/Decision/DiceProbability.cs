using System;

namespace AI
{
    // 무작위 주사위의 확률과 기대값 계산

    public static class DiceProbability
    {
        public static DiceProbabilityResult Calculate(int[][] diceFaces, int currentSum, int targetNumber)
        {
            ValidateInput(diceFaces, currentSum, targetNumber, false);

            int totalCount = 0;
            int normalCount = 0;
            int blackjackCount = 0;
            int burstCount = 0;

            long totalFaceValue = 0;
            long totalSumValue = 0;
            long effectiveSumValue = 0;

            void Explore(int index, long diceSum)
            {
                if (index == diceFaces.Length)
                {
                    long finalSum = Math.Max(0L, currentSum + diceSum);

                    checked
                    {
                        totalCount++;
                        totalFaceValue += diceSum;
                        totalSumValue += finalSum;

                        if (finalSum == targetNumber)
                        {
                            blackjackCount++;
                            effectiveSumValue += finalSum;
                        }
                        else if (finalSum > targetNumber)
                        {
                            burstCount++;
                        }
                        else
                        {
                            normalCount++;
                            effectiveSumValue += finalSum;
                        }
                    }

                    return;
                }

                foreach (int face in diceFaces[index])
                {
                    Explore(index + 1, checked(diceSum + face));
                }
            }

            Explore(0, 0);

            return new DiceProbabilityResult(totalCount, (float)normalCount / totalCount, (float)blackjackCount / totalCount, (float)burstCount / totalCount, (float)totalFaceValue / totalCount, (float)totalSumValue / totalCount, (float)effectiveSumValue / totalCount);
        }

        internal static void ValidateInput(int[][] diceFaces, int currentSum, int targetNumber, bool allowEmptyDice)
        {
            if (diceFaces == null)
            {
                throw new ArgumentNullException(nameof(diceFaces));
            }

            if (currentSum < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(currentSum), "현재 총합은 0 이상이어야 합니다.");
            }

            if (targetNumber <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(targetNumber), "목표 숫자는 0보다 커야 합니다.");
            }

            if (!allowEmptyDice && diceFaces.Length == 0)
            {
                throw new ArgumentException("확률 계산에는 주사위가 한 개 이상 필요합니다.", nameof(diceFaces));
            }

            for (int i = 0; i < diceFaces.Length; i++)
            {
                if (diceFaces[i] == null || diceFaces[i].Length == 0)
                {
                    throw new ArgumentException($"주사위 인덱스 {i}의 눈금이 비어 있습니다.", nameof(diceFaces));
                }
            }
        }
    }
}