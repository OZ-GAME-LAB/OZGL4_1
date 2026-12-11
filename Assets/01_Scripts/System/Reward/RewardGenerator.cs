using System;
using DiceHero.GameSystem.Battle;
using DiceHero.GameSystem.Dice;
using DiceHero.GameSystem.Inventory;

namespace DiceHero.GameSystem.Reward
{
    /// <summary>
    /// 보상 후보 3개 생성. 후보마다 등급을 굴린 뒤(RewardDropRates) 그 등급의 "지금 받을 수 있는" 항목 중 균등 추첨한다.
    /// 규칙: 한 번의 후보 3개 안에서 같은 표 항목은 중복되지 않는다 / 상한에 도달한 항목(카운터 3회, 슬롯 5칸)과
    /// 풀이 비어 있는 주사위 항목은 제외한다 / 해당 등급에 후보가 없으면 낮은 등급 → 높은 등급 순으로 대체한다.
    /// </summary>
    public static class RewardGenerator
    {
        // 등급을 굴린 뒤 시도할 순서: 같은 등급 → 낮은 등급 → 높은 등급
        private static readonly RewardRarity[][] FallbackOrder =
        {
            new[] { RewardRarity.Normal,    RewardRarity.Rare,   RewardRarity.Legendary },
            new[] { RewardRarity.Rare,      RewardRarity.Normal, RewardRarity.Legendary },
            new[] { RewardRarity.Legendary, RewardRarity.Rare,   RewardRarity.Normal    },
        };

        public static void Generate(RewardTable table, RewardDicePool pool, in RewardDropRates rates,
                                    PlayerStats player, DiceInventory inventory, DiceRng rng, RewardOffer[] output)
        {
            Span<uint> used = stackalloc uint[3];   // 등급별로 이미 뽑은 표 항목 비트마스크

            for (int i = 0; i < RewardRules.OfferCount; i++)
            {
                RewardRarity rolled = rates.Roll(rng.NextInt(100));
                RewardRarity[] order = FallbackOrder[(int)rolled];

                bool picked = false;
                for (int k = 0; k < order.Length && !picked; k++)
                    picked = TryPick(order[k], table, pool, player, inventory, rng, used, out output[i]);

                if (!picked)   // 표가 비정상적으로 비어 있는 경우에도 흐름이 멈추지 않도록
                    output[i] = new RewardOffer(RewardKind.Gold, RewardRarity.Normal, 5);
            }
        }

        public static bool IsAvailable(in RewardEntry entry, RewardDicePool pool, PlayerStats player, DiceInventory inventory)
        {
            switch (entry.Kind)
            {
                case RewardKind.CounterUp: return player.CounterCapacity < RewardRules.MaxCounterCapacity;
                case RewardKind.SlotUp:    return inventory.CanExpand;
                case RewardKind.Dice:      return pool != null && pool.Count(entry.Rarity) > 0;
                default:                   return true;
            }
        }

        private static bool TryPick(RewardRarity rarity, RewardTable table, RewardDicePool pool, PlayerStats player,
                                    DiceInventory inventory, DiceRng rng, Span<uint> used, out RewardOffer offer)
        {
            RewardEntry[] entries = table.GetEntries(rarity);
            uint usedMask = used[(int)rarity];

            int available = 0;
            for (int e = 0; e < entries.Length; e++)
                if ((usedMask & (1u << e)) == 0 && IsAvailable(in entries[e], pool, player, inventory)) available++;

            if (available == 0) { offer = default; return false; }

            int target = rng.NextInt(available);
            for (int e = 0; e < entries.Length; e++)
            {
                if ((usedMask & (1u << e)) != 0 || !IsAvailable(in entries[e], pool, player, inventory)) continue;
                if (target-- > 0) continue;

                used[(int)rarity] = usedMask | (1u << e);
                RewardEntry entry = entries[e];
                int diceId = -1;
                if (entry.Kind == RewardKind.Dice)
                    diceId = pool.GetAt(rarity, rng.NextInt(pool.Count(rarity))).Id;
                offer = new RewardOffer(entry.Kind, rarity, entry.Amount, diceId);
                return true;
            }

            offer = default;   // 도달 불가
            return false;
        }
    }
}
