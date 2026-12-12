namespace DiceHero.GameSystem.Dice
{
    /// <summary>
    /// PCG32 난수기. UnityEngine.Random과 달리 인스턴스별 시드/상태를 가지므로
    /// 런 시드 고정, 이어하기(상태 저장/복원), 테스트 재현이 가능하다. 할당 없음.
    /// </summary>
    public sealed class DiceRng
    {
        private const ulong Multiplier = 6364136223846793005UL;
        private ulong _state;
        private ulong _inc;

        public DiceRng(ulong seed, ulong sequence = 54UL)
        {
            _state = 0UL;
            _inc = (sequence << 1) | 1UL;
            NextUInt();
            _state += seed;
            NextUInt();
        }

        public uint NextUInt()
        {
            ulong old = _state;
            _state = unchecked(old * Multiplier + _inc);
            uint xorShifted = (uint)(((old >> 18) ^ old) >> 27);
            int rot = (int)(old >> 59);
            return (xorShifted >> rot) | (xorShifted << ((-rot) & 31));
        }

        /// <summary>[0, maxExclusive) 균등 분포 (Lemire 방식, 모듈로 편향 없음).</summary>
        public int NextInt(int maxExclusive)
        {
            uint n = (uint)maxExclusive;
            ulong m = (ulong)NextUInt() * n;
            uint low = (uint)m;
            if (low < n)
            {
                uint threshold = (uint)((0x100000000UL - n) % n);
                while (low < threshold)
                {
                    m = (ulong)NextUInt() * n;
                    low = (uint)m;
                }
            }
            return (int)(m >> 32);
        }

        /// <summary>JSON 저장용. (Data 파트의 이어하기 저장에 포함)</summary>
        public void GetState(out ulong state, out ulong inc) { state = _state; inc = _inc; }

        public void SetState(ulong state, ulong inc) { _state = state; _inc = inc; }
    }
}
