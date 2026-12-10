using UnityEngine;

namespace AI
{

    // 주사위 눈금을 기반으로 블랙잭, 버스트 및 기대값을 계산하는 클래스.

    public static class DiceProbability
    {
        public static float CalculateBlackjackProbability(
            int[] faces, int currentSum, int targetNumber)
        {
            int successCount = 0;

            foreach (int face in faces)
            {
                int sum = System.Math.Max(0, currentSum + face);

                if (sum == targetNumber)
                    successCount++;
            }

            return (float)successCount / faces.Length;
        }

        public static float CalculateBurstProbability(
            int[] faces, int currentSum, int targetNumber)
        {
            int burstCount = 0;

            foreach (int face in faces)
            {
                int sum = System.Math.Max(0, currentSum + face);

                if (sum > targetNumber)
                    burstCount++;
            }

            return (float)burstCount / faces.Length;
        }

        public static float CalculateExpectedValue(int[] faces)
        {
            int total = 0;

            foreach (int face in faces)
                total += face;

            return (float)total / faces.Length;
        }

        public static float CalculateExpectedSum(
            int[] faces, int currentSum)
        {
            int total = 0;

            foreach (int face in faces)
                total += System.Math.Max(0, currentSum + face);

            return (float)total / faces.Length;
        }
    }
}