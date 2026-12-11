using System;

namespace AI
{
    // currentSum은 0 보정 전 원본 합계다. 팀 DiceTurnState.RawTotal과 같은 값이다.
    public static class DiceProbability
    {
        public static DiceProbabilityResult Calculate(int[][] diceFaces, int currentSum, int targetNumber)
        {
            ValidateInput(diceFaces, currentSum, targetNumber, false);
            int total = 0, normal = 0, blackjack = 0, burst = 0;
            long faceSum = 0, finalSum = 0, effectiveSum = 0;

            void Explore(int index, long added)
            {
                if (index == diceFaces.Length)
                {
                    long value = Math.Max(0L, currentSum + added);
                    checked
                    {
                        total++;
                        faceSum += added;
                        finalSum += value;
                        if (value == targetNumber) { blackjack++; effectiveSum += value; }
                        else if (value > targetNumber) burst++;
                        else { normal++; effectiveSum += value; }
                    }
                    return;
                }
                foreach (int face in diceFaces[index]) Explore(index + 1, checked(added + face));
            }

            Explore(0, 0);
            return new DiceProbabilityResult(total, (float)normal / total, (float)blackjack / total, (float)burst / total, (float)faceSum / total, (float)finalSum / total, (float)effectiveSum / total);
        }

        internal static void ValidateInput(int[][] diceFaces, int currentSum, int targetNumber, bool allowEmptyDice)
        {
            if (diceFaces == null) throw new ArgumentNullException(nameof(diceFaces));
            if (targetNumber <= 0) throw new ArgumentOutOfRangeException(nameof(targetNumber));
            if (!allowEmptyDice && diceFaces.Length == 0) throw new ArgumentException("주사위가 한 개 이상 필요합니다.");
            for (int i = 0; i < diceFaces.Length; i++)
                if (diceFaces[i] == null || diceFaces[i].Length == 0) throw new ArgumentException($"{i + 1}번째 주사위 눈금이 비어 있습니다.");
            // 음수 원본 합계를 허용한다. 판정할 때만 0으로 보정한다.
        }
    }
}
