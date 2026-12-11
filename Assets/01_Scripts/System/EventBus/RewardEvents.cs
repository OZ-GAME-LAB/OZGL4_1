using System;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Reward;

namespace DiceHero.GameSystem.Events
{
    public readonly struct RewardOffersGeneratedEvent : ISystemEvent
    {
        public readonly RewardOffer Offer0, Offer1, Offer2;
        public RewardOffersGeneratedEvent(in RewardOffer a, in RewardOffer b, in RewardOffer c) { Offer0 = a; Offer1 = b; Offer2 = c; }

        public RewardOffer Get(int index)
        {
            switch (index)
            {
                case 0: return Offer0;
                case 1: return Offer1;
                case 2: return Offer2;
                default: throw new IndexOutOfRangeException();
            }
        }
    }

    /// <summary>주사위 보상을 골랐는데 인벤토리가 꽉 찼다 → UI는 교체할 칸 선택(또는 취소)을 띄운다.</summary>
    public readonly struct RewardReplaceRequiredEvent : ISystemEvent
    {
        public readonly RewardOffer Offer;
        public readonly int OfferIndex;
        public RewardReplaceRequiredEvent(in RewardOffer offer, int offerIndex) { Offer = offer; OfferIndex = offerIndex; }
    }

    /// <summary>보상이 확정·반영되었다. 보상 화면을 닫고 다음 노드로 진행해도 된다.</summary>
    public readonly struct RewardClaimedEvent : ISystemEvent
    {
        public readonly RewardOffer Offer;
        public readonly int OfferIndex;
        public RewardClaimedEvent(in RewardOffer offer, int offerIndex) { Offer = offer; OfferIndex = offerIndex; }
    }

    /// <summary>공격력/최대 HP/현재 HP/카운터 횟수가 바뀌었다 (스탯 UI 갱신용).</summary>
    public readonly struct PlayerStatsChangedEvent : ISystemEvent
    {
        public readonly int Hp, MaxHp, Attack, CounterCapacity;
        public PlayerStatsChangedEvent(int hp, int maxHp, int attack, int counterCapacity)
        { Hp = hp; MaxHp = maxHp; Attack = attack; CounterCapacity = counterCapacity; }
    }

    /// <summary>지갑의 골드가 바뀌었다. Total은 반영 후 소지 골드, Delta는 실제 증감.</summary>
    public readonly struct GoldChangedEvent : ISystemEvent
    {
        public readonly int Total;
        public readonly int Delta;
        public GoldChangedEvent(int total, int delta) { Total = total; Delta = delta; }
    }
}
