using System;
using System.Collections.Generic;

namespace AI
{
    // 주사위 인덱스를 기준으로 턴마다 사용 여부 관리

    public sealed class DiceTurnState
    {
        private const int _maxRollCount = 3;

        private readonly bool[] _usedDice;

        public int diceCount => _usedDice.Length;
        public int usedCount { get; private set; }
        public int remainingCount => diceCount - usedCount;
        public int turnNumber { get; private set; }

        public DiceTurnState(int diceCount)
        {
            if (diceCount <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(diceCount), "주사위는 한 개 이상 필요합니다.");
            }

            _usedDice = new bool[diceCount];

            usedCount = 0;
            turnNumber = 1;
        }

        public bool IsUsed(int index)
        {
            if (index < 0 || index >= diceCount)
            {
                throw new ArgumentOutOfRangeException(nameof(index));
            }

            return _usedDice[index];
        }

        public int[] GetAvailableIndices()
        {
            List<int> indices = new List<int>();

            for (int i = 0; i < diceCount; i++)
            {
                if (!_usedDice[i])
                {
                    indices.Add(i);
                }
            }

            return indices.ToArray();
        }

        public bool TryUseDice(int[] indices)
        {
            if (indices == null || indices.Length == 0 || indices.Length > _maxRollCount)
            {
                return false;
            }

            HashSet<int> selectedIndices = new HashSet<int>();

            foreach (int index in indices)
            {
                if (index < 0 || index >= diceCount)
                {
                    return false;
                }

                if (_usedDice[index] || !selectedIndices.Add(index))
                {
                    return false;
                }
            }

            foreach (int index in indices)
            {
                _usedDice[index] = true;
            }

            usedCount += indices.Length;

            return true;
        }

        public void BeginNextTurn()
        {
            Array.Clear(_usedDice, 0, _usedDice.Length);

            usedCount = 0;
            turnNumber++;
        }
    }
}