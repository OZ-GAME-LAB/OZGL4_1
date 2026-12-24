using System;
using DiceHero.GameSystem.Dice;

namespace AI
{
    // 상태와 난수를 변경하지 않는 단일 주사위 평가. 테스트와 실제 전투가 함께 사용한다.
    public static class EnemyRollPolicy
    {
        public const float ScoreTolerance = 0.0001f;

        public static float StopScore(int rawTotal, int targetNumber, DiceRiskProfile profile)
        {
            if (targetNumber <= 0) throw new ArgumentOutOfRangeException(nameof(targetNumber));
            int total = Math.Max(0, rawTotal);
            bool blackjack = total == targetNumber;
            bool burst = total > targetNumber;
            var p = new DiceProbabilityResult(1, !blackjack && !burst ? 1f : 0f, blackjack ? 1f : 0f, burst ? 1f : 0f, 0f, total, burst ? 0f : total);
            return Score(p, targetNumber, profile);
        }

        public static float Evaluate(ReadOnlySpan<int> faces, bool choose, int rawTotal, int targetNumber, DiceRiskProfile profile, out int chosenValue, out DiceProbabilityResult probability, DiceEffect effect = DiceEffect.None, int previousUses = 0)
        {
            if (targetNumber <= 0) throw new ArgumentOutOfRangeException(nameof(targetNumber));
            if (faces.Length == 0) throw new ArgumentException("주사위 눈금이 필요합니다.");
            chosenValue = 0;
            if (!choose)
            {
                if (DiceRoller.RequiresFaceChoice(effect))
                    return EvaluateChoice(faces, rawTotal, targetNumber, profile, effect, out probability);
                probability = Calculate(faces, rawTotal, targetNumber, effect, previousUses);
                return Score(probability, targetNumber, profile);
            }

            probability = default;
            float best = float.NegativeInfinity;
            Span<int> fixedFace = stackalloc int[1];
            for (int i = 0; i < faces.Length; i++)
            {
                fixedFace[0] = faces[i];
                DiceProbabilityResult candidate = Calculate(fixedFace, rawTotal, targetNumber, effect, previousUses);
                float score = Score(candidate, targetNumber, profile);
                if (i > 0 && score <= best + ScoreTolerance) continue;
                best = score;
                chosenValue = faces[i];
                probability = candidate;
            }
            return best;
        }

        public static float EvaluateFate(int rawTotal, int targetNumber, DiceRiskProfile profile, out int value, out DiceProbabilityResult probability)
        {
            long face = DiceHero.GameSystem.Dice.DiceRoller.GetFateFace(rawTotal, targetNumber);
            if (face > int.MaxValue || face < int.MinValue)
            {
                value = 0;
                probability = default;
                return float.NegativeInfinity;
            }

            value = (int)face;
            return EvaluateFixedFace(value, rawTotal, targetNumber, profile, out probability);
        }

        public static float EvaluateFixedFace(int value, int rawTotal, int targetNumber, DiceRiskProfile profile, out DiceProbabilityResult probability)
        {
            Span<int> faces = stackalloc int[1];
            faces[0] = value;
            return Evaluate(faces, false, rawTotal, targetNumber, profile, out _, out probability);
        }

        private static float EvaluateChoice(ReadOnlySpan<int> faces, int rawTotal, int target, DiceRiskProfile profile, DiceEffect effect, out DiceProbabilityResult probability)
        {
            int samples = effect == DiceEffect.ChooseFromTwoRolls ? faces.Length : 1;
            int n = 0, blackjack = 0, under = 0, burst = 0;
            long faceSum = 0, finalSum = 0, safeSum = 0;
            for (int i = 0; i < faces.Length; i++)
            for (int j = 0; j < samples; j++)
            {
                int option = effect == DiceEffect.ChooseFromTwoRolls ? faces[j] : faces[i] - 1;
                int face = PreferSecond(faces[i], option, rawTotal, target, DiceRiskProfile.Balanced) ? option : faces[i];
                long sum = Math.Max(0L, (long)rawTotal + face);
                n++;
                faceSum += face;
                finalSum += sum;
                if (sum > target) burst++;
                else
                {
                    safeSum += sum;
                    if (sum == target) blackjack++;
                    else under++;
                }
            }

            probability = new DiceProbabilityResult(n, (float)under / n, (float)blackjack / n, (float)burst / n,
                (float)faceSum / n, (float)finalSum / n, (float)safeSum / n);
            return Score(probability, target, profile);
        }

        public static bool PreferSecond(int first, int second, int rawTotal, int target, DiceRiskProfile profile)
        {
            float a = EvaluateFixedFace(first, rawTotal, target, profile, out _);
            float b = EvaluateFixedFace(second, rawTotal, target, profile, out _);
            return b > a + ScoreTolerance;
        }

        private static DiceProbabilityResult Calculate(ReadOnlySpan<int> faces, int rawTotal, int targetNumber, DiceEffect effect, int previousUses)
        {
            int normal = 0, blackjack = 0, burst = 0;
            long faceSum = 0, finalSum = 0, effectiveSum = 0;
            foreach (int baseFace in faces)
            {
                int face = DiceRoller.GetAdjustedFace(baseFace, effect, previousUses, rawTotal, targetNumber);
                long total = Math.Max(0L, (long)rawTotal + face);
                faceSum += face;
                finalSum += total;
                if (total == targetNumber) { blackjack++; effectiveSum += total; }
                else if (total > targetNumber) burst++;
                else { normal++; effectiveSum += total; }
            }
            int count = faces.Length;
            return new DiceProbabilityResult(count, (float)normal / count, (float)blackjack / count, (float)burst / count, (float)faceSum / count, (float)finalSum / count, (float)effectiveSum / count);
        }

        private static float Score(DiceProbabilityResult p, int targetNumber, DiceRiskProfile profile)
        {
            float blackjack = profile == DiceRiskProfile.Aggressive ? 160f : profile == DiceRiskProfile.Balanced ? 120f : 100f;
            float burst = profile == DiceRiskProfile.Aggressive ? 40f : profile == DiceRiskProfile.Balanced ? 90f : 150f;
            return p.blackjackProbability * blackjack - p.burstProbability * burst + p.effectiveExpectedSum / targetNumber * 50f;
        }
    }
}
