using System;
using System.Collections.Generic;
using Team = DiceHero.GameSystem.Battle;
using Dice = DiceHero.GameSystem.Dice;

namespace AI
{
    public enum EnemyIntelligence
    {
        Normal,
        MidBoss,
        FinalBoss
    }

    // 실제 난수와 주사위 상태를 변경하지 않는 보스 전용 탐색.
    public sealed class EnemyBossPlanner
    {
        private readonly Dictionary<
            (long total, uint mask, int depth),
            double> _cache
            = new Dictionary<(long, uint, int), double>();

        private int[][] _faces;
        private Dice.DiceSlot[] _slots;
        private bool[] _choose;
        private int _target;
        private DiceRiskProfile _profile;

        public int Select(
            in Team.EnemyRollContext context,
            int[][] faces,
            bool[] choose,
            uint mask,
            int depth,
            DiceRiskProfile profile,
            Dice.DiceSelection[] buffer)
        {
            _cache.Clear();

            _faces = faces;
            _slots = context.Slots;
            _choose = choose;
            _target = context.TargetNumber;
            _profile = profile;

            depth = Math.Min(
                depth,
                Dice.DiceRoller.MaxRollsPerTurn - context.RollCount);

            double best = Stop(context.RawTotal);
            int bestSlot = -1;
            int bestValue = 0;

            for (int i = 0; i < faces.Length && depth > 0; i++)
            {
                if ((mask & (1u << i)) == 0)
                    continue;

                double score = Roll(
                    context.RawTotal,
                    mask,
                    depth,
                    i,
                    out int value);

                if (score <= best + EnemyRollPolicy.ScoreTolerance)
                    continue;

                best = score;
                bestSlot = i;
                bestValue = value;
            }

            if (bestSlot < 0)
                return 0;

            buffer[0] = new Dice.DiceSelection(
                bestSlot,
                bestValue);

            return 1;
        }

        private double Search(
            long total,
            uint mask,
            int depth)
        {
            double best = Stop(total);

            if (depth <= 0 ||
                mask == 0 ||
                Math.Max(0L, total) >= _target)
            {
                return best;
            }

            var key = (total, mask, depth);

            if (_cache.TryGetValue(key, out double saved))
                return saved;

            for (int i = 0; i < _faces.Length; i++)
            {
                if ((mask & (1u << i)) == 0)
                    continue;

                best = Math.Max(
                    best,
                    Roll(total, mask, depth, i, out _));
            }

            _cache.Add(key, best);

            return best;
        }

        private double Roll(
            long total,
            uint mask,
            int depth,
            int slot,
            out int chosenValue)
        {
            int[] faces = _faces[slot];
            uint nextMask = mask & ~(1u << slot);

            if (_slots[slot].Definition.Effect == Dice.DiceEffect.Fate)
            {
                chosenValue = 0;
                long face = Dice.DiceRoller.GetFateFace(total, _target);
                return face > int.MaxValue || face < int.MinValue
                    ? double.NegativeInfinity
                    : Search(total + face, nextMask, depth - 1);
            }

            chosenValue = faces[0];

            double result = _choose[slot]
                ? double.NegativeInfinity
                : 0;

            for (int i = 0; i < faces.Length; i++)
            {
                double score = Search(
                    total + faces[i],
                    nextMask,
                    depth - 1);

                if (!_choose[slot])
                {
                    result += score;
                }
                else if (
                    score > result + EnemyRollPolicy.ScoreTolerance)
                {
                    result = score;
                    chosenValue = faces[i];
                }
            }

            return _choose[slot]
                ? result
                : result / faces.Length;
        }

        private double Stop(long total)
        {
            // 음수 누적값은 유지한다.
            // 점수를 평가할 때만 기존 정책에서 0으로 보정한다.
            int value = (int)Math.Max(
                int.MinValue,
                Math.Min(int.MaxValue, total));

            return EnemyRollPolicy.StopScore(
                value,
                _target,
                _profile);
        }
    }
}