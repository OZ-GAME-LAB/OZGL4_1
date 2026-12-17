using DiceHero.GameSystem.Battle;
using Core;
using DiceHero.GameSystem.Dice;
using System;
using System.Collections.Generic;

namespace AI.BossDebuff
{
    public sealed class LilithDebuff : IBossDebuff
    {
        private readonly int _count;
        private readonly DiceRng _rng;

        private readonly List<int> _candidates =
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

            if (_count == 0)
                return;

            var inventory = setup.Inventory;

            for (int i = 0; i < inventory.Capacity; i++)
            {
                DiceSlot slot = inventory.GetSlot(i);

                if (slot != null &&
                    !slot.Sealed &&
                    !slot.UsageLimitReached)
                {
                    _candidates.Add(i);
                }
            }

            // 강제 테스트나 잘못된 설정에서도
            // 사용 가능한 주사위 하나는 남긴다.
            int count = Math.Min(
                _count,
                Math.Max(0, _candidates.Count - 1));

            for (int i = 0; i < count; i++)
            {
                int picked = _rng.NextInt(_candidates.Count);
                int index = _candidates[picked];

                int last = _candidates.Count - 1;
                _candidates[picked] = _candidates[last];
                _candidates.RemoveAt(last);

                DiceSlot slot = inventory.GetSlot(index);

                slot.Sealed = true;
                _sealedSlots.Add(slot);

                Utils.Log(
                    $"<color=#FF9AD5>[릴리트 봉인] 플레이어 " +
                    $"{slot.Definition.Id} {(char)('A' + index)} · " +
                    "전투 동안 사용 불가</color>");
            }

            if (count == 0)
            {
                Utils.Log(
                    "[릴리트 봉인] 사용 가능한 주사위가 " +
                    "두 개 미만이므로 봉인을 적용하지 않았습니다.");
            }
        }

        public void End()
        {
            for (int i = 0; i < _sealedSlots.Count; i++)
                _sealedSlots[i].Sealed = false;

            _sealedSlots.Clear();
            _candidates.Clear();
        }
    }
}