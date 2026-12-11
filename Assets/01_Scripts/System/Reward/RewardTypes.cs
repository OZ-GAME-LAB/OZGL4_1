namespace DiceHero.GameSystem.Reward
{
    public enum RewardRarity : byte { Normal = 0, Rare = 1, Legendary = 2 }

    public enum RewardKind : byte
    {
        Gold = 0,
        Dice = 1,        // 커스텀 주사위 획득 (후보로 나올 때 구체적인 주사위 하나로 확정됨)
        AttackUp = 2,    // 스탯: 공격력
        MaxHpUp = 3,     // 스탯: 체력 (최대 HP와 현재 HP가 함께 증가)
        Heal = 4,        // 체력 회복
        CounterUp = 5,   // 카운터 횟수 +n (최대 3회)
        SlotUp = 6       // 주사위 슬롯 +n (최대 5칸)
    }

    public enum RewardSource : byte { NormalBattle = 0, MidBoss = 1, FinalBoss = 2 }

    public enum RewardPhase : byte { Idle = 0, Offering = 1, AwaitingReplace = 2, Done = 3 }

    public enum RewardError : byte
    {
        None = 0,
        WrongPhase,
        InvalidIndex,
        Unavailable,   // 이미 상한이거나 데이터가 없어 적용 불가
        InvalidSlot
    }

    public enum RewardApplyResult : byte { Applied = 0, NeedsReplace = 1, Unavailable = 2 }

    public static class RewardRules
    {
        public const int OfferCount = 3;
        public const int MaxCounterCapacity = 3;
    }

    /// <summary>보상 표의 한 줄 (기획서 7-1). Dice 종류의 Amount는 사용하지 않는다.</summary>
    public readonly struct RewardEntry
    {
        public readonly RewardKind Kind;
        public readonly RewardRarity Rarity;
        public readonly int Amount;
        public RewardEntry(RewardKind kind, RewardRarity rarity, int amount) { Kind = kind; Rarity = rarity; Amount = amount; }
    }

    /// <summary>플레이어에게 보여 주는 확정된 후보. DiceId는 Dice 종류일 때만 유효(아니면 -1).</summary>
    public readonly struct RewardOffer
    {
        public readonly RewardKind Kind;
        public readonly RewardRarity Rarity;
        public readonly int Amount;
        public readonly int DiceId;
        public RewardOffer(RewardKind kind, RewardRarity rarity, int amount, int diceId = -1)
        { Kind = kind; Rarity = rarity; Amount = amount; DiceId = diceId; }
    }

    /// <summary>
    /// 후보 한 칸의 등급 확률(%). 일반 = 100 - 희귀 - 전설.
    /// 기획서 7-2: 일반 전투 희귀 20 / 전설 1, 중간 보스 50 / 5, 최종 보스 60 / 25.
    /// </summary>
    public readonly struct RewardDropRates
    {
        public readonly int RarePercent;
        public readonly int LegendaryPercent;
        public RewardDropRates(int rarePercent, int legendaryPercent) { RarePercent = rarePercent; LegendaryPercent = legendaryPercent; }

        /// <param name="roll">[0, 100) 난수</param>
        public RewardRarity Roll(int roll)
            => roll < LegendaryPercent ? RewardRarity.Legendary
             : roll < LegendaryPercent + RarePercent ? RewardRarity.Rare
             : RewardRarity.Normal;

        public static RewardDropRates For(RewardSource source)
        {
            switch (source)
            {
                case RewardSource.FinalBoss: return new RewardDropRates(60, 25);
                case RewardSource.MidBoss:   return new RewardDropRates(50, 5);
                default:                     return new RewardDropRates(20, 1);
            }
        }
    }
}
