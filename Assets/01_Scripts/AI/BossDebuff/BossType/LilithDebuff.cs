using DiceHero.GameSystem.Battle;
using Core;
using DiceHero.GameSystem.Dice;
using System;
using System.Collections.Generic;

namespace AI.BossDebuff
{
    public sealed class LilithDebuff : IBossDebuff, IBossTurnEffect
    {
        private readonly int _count;
        private readonly DiceRng _rng;
        private BattleSetup _setup;

        private readonly List<int> _candidates =
            new List<int>(5);

        private readonly List<int> _previousCandidates =
            new List<int>(5);

        private readonly List<DiceSlot> _sealedSlots =
            new List<DiceSlot>(5);

        public LilithDebuff(int count, DiceRng rng)
        {
            if (count < 0)
                throw new ArgumentOutOfRangeException(nameof(count));

            if (count > 0 && rng == null)
                throw new ArgumentNullException(nameof(rng));

            _count = count;
            _rng = rng;
        }

        public void Begin(BattleSetup setup)
        {
            if (setup?.Inventory == null)
            {
                throw new ArgumentException(
                    "플레이어 인벤토리가 필요합니다.",
                    nameof(setup));
            }

            End();
            _setup = setup;
        }

        public void BeginTurn(int turn)
        {
            if (_setup == null || _count == 0)
                return;

            var inventory = _setup.Inventory;
            _candidates.Clear();
            _previousCandidates.Clear();

            for (int i = 0; i < inventory.Capacity; i++)
            {
                DiceSlot slot = inventory.GetSlot(i);

                if (slot == null || slot.UsageLimitReached)
                    continue;

                if (_sealedSlots.Contains(slot))
                    _previousCandidates.Add(i);
                else if (!slot.Sealed)
                    _candidates.Add(i);
            }

            ReleaseSeals();

            // 강제 테스트나 잘못된 설정에서도
            // 사용 가능한 주사위 하나는 남긴다.
            int available = _candidates.Count + _previousCandidates.Count;
            int count = Math.Min(_count, Math.Max(0, available - 1));

            for (int i = 0; i < count; i++)
            {
                List<int> candidates = _candidates.Count > 0
                    ? _candidates
                    : _previousCandidates;

                int picked = _rng.NextInt(candidates.Count);
                int index = candidates[picked];
                candidates.RemoveAt(picked);

                DiceSlot slot = inventory.GetSlot(index);
                slot.Sealed = true;
                _sealedSlots.Add(slot);

                Utils.Log(
                    $"<color=#FF9AD5>[릴리트 봉인][{turn}턴] 플레이어 " +
                    $"{slot.Definition.Id} {(char)('A' + index)} · " +
                    "이번 턴 사용 불가</color>");
            }

            if (count == 0)
            {
                Utils.Log(
                    $"[릴리트 봉인][{turn}턴] 사용 가능한 주사위가 " +
                    "두 개 미만이므로 봉인을 적용하지 않았습니다.");
            }
        }

        public void End()
        {
            ReleaseSeals();
            _candidates.Clear();
            _previousCandidates.Clear();
            _setup = null;
        }

        private void ReleaseSeals()
        {
            for (int i = 0; i < _sealedSlots.Count; i++)
                _sealedSlots[i].Sealed = false;

            _sealedSlots.Clear();
        }
    }
}