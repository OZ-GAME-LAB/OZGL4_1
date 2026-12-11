using System;
using System.Collections.Generic;
using DiceHero.GameSystem.Dice;

namespace DiceHero.GameSystem.Reward
{
    /// <summary>등급별 보상 항목 표. Data 파트가 시트에서 만들거나, 지금은 CreateDefault()로 기획서 표를 그대로 쓴다.</summary>
    public sealed class RewardTable
    {
        public const int MaxEntriesPerRarity = 32;   // 중복 방지 마스크(uint) 한계

        private readonly RewardEntry[][] _byRarity;

        public RewardTable(IReadOnlyList<RewardEntry> entries)
        {
            if (entries == null) throw new ArgumentNullException(nameof(entries));

            var counts = new int[3];
            for (int i = 0; i < entries.Count; i++) counts[(int)entries[i].Rarity]++;

            _byRarity = new RewardEntry[3][];
            for (int r = 0; r < 3; r++)
            {
                if (counts[r] > MaxEntriesPerRarity)
                    throw new ArgumentException("등급당 보상 항목은 최대 32개입니다.", nameof(entries));
                _byRarity[r] = new RewardEntry[counts[r]];
            }

            var fill = new int[3];
            for (int i = 0; i < entries.Count; i++)
            {
                int r = (int)entries[i].Rarity;
                _byRarity[r][fill[r]++] = entries[i];
            }
        }

        public RewardEntry[] GetEntries(RewardRarity rarity) => _byRarity[(int)rarity];

        /// <summary>기획서 7-1 보상 표.</summary>
        public static RewardTable CreateDefault()
        {
            const RewardRarity N = RewardRarity.Normal, R = RewardRarity.Rare, L = RewardRarity.Legendary;
            return new RewardTable(new[]
            {
                new RewardEntry(RewardKind.Dice,      L, 0),
                new RewardEntry(RewardKind.SlotUp,    L, 1),
                new RewardEntry(RewardKind.AttackUp,  L, 5),
                new RewardEntry(RewardKind.MaxHpUp,   L, 20),
                new RewardEntry(RewardKind.Gold,      L, 50),

                new RewardEntry(RewardKind.CounterUp, R, 1),
                new RewardEntry(RewardKind.Heal,      R, 20),
                new RewardEntry(RewardKind.AttackUp,  R, 3),
                new RewardEntry(RewardKind.MaxHpUp,   R, 10),
                new RewardEntry(RewardKind.Dice,      R, 0),
                new RewardEntry(RewardKind.Gold,      R, 20),

                new RewardEntry(RewardKind.Dice,      N, 0),
                new RewardEntry(RewardKind.Heal,      N, 10),
                new RewardEntry(RewardKind.AttackUp,  N, 1),
                new RewardEntry(RewardKind.MaxHpUp,   N, 5),
                new RewardEntry(RewardKind.Gold,      N, 5),
            });
        }
    }

    /// <summary>등급별 커스텀 주사위 풀 (기획서 6-1 목록). Data 파트가 시트/ScriptableObject에서 채운다.</summary>
    public sealed class RewardDicePool
    {
        private readonly List<DiceDefinition>[] _byRarity =
        {
            new List<DiceDefinition>(), new List<DiceDefinition>(), new List<DiceDefinition>()
        };
        private readonly Dictionary<int, DiceDefinition> _byId = new Dictionary<int, DiceDefinition>();

        public void Add(DiceDefinition definition, RewardRarity rarity)
        {
            if (definition == null) throw new ArgumentNullException(nameof(definition));
            if (_byId.ContainsKey(definition.Id)) throw new ArgumentException("이미 등록된 주사위 id입니다.", nameof(definition));
            _byId.Add(definition.Id, definition);
            _byRarity[(int)rarity].Add(definition);
        }

        public int Count(RewardRarity rarity) => _byRarity[(int)rarity].Count;
        public DiceDefinition GetAt(RewardRarity rarity, int index) => _byRarity[(int)rarity][index];
        public bool TryGetById(int diceId, out DiceDefinition definition) => _byId.TryGetValue(diceId, out definition);
    }
}
