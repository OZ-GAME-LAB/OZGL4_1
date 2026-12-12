using System;
using System.Collections.Generic;
using Data;
using DiceHero.Core.Events;


namespace DiceHero.GameSystem.Events
{
    /// <summary>
    /// 보상 후보가 열렸다. 카드 표시: Get(i).Reward → 이름·종류·수치·등급, Get(i).Dice → 주사위 보상이면 주사위 정보.
    /// 보통 3개, 후보가 모자라면 Count가 더 작다.
    /// </summary>
    public readonly struct RewardOffersGeneratedEvent : ISystemEvent
    {
        public readonly RewardOffer Offer0, Offer1, Offer2;
        public readonly int Count;

        public RewardOffersGeneratedEvent(IReadOnlyList<RewardOffer> offers)
        {
            Count = offers.Count < 3 ? offers.Count : 3;
            Offer0 = Count > 0 ? offers[0] : null;
            Offer1 = Count > 1 ? offers[1] : null;
            Offer2 = Count > 2 ? offers[2] : null;
        }

        public RewardOffer Get(int index)
        {
            if ((uint)index >= (uint)Count) throw new IndexOutOfRangeException();
            switch (index)
            {
                case 0: return Offer0;
                case 1: return Offer1;
                default: return Offer2;
            }
        }
    }

    /// <summary>주사위 보상을 골랐는데 인벤토리가 꽉 찼다 → UI는 교체할 칸 선택(또는 취소)을 띄운다.</summary>
    public readonly struct RewardReplaceRequiredEvent : ISystemEvent
    {
        public readonly RewardOffer Offer;
        public readonly int OfferIndex;
        public RewardReplaceRequiredEvent(RewardOffer offer, int offerIndex) { Offer = offer; OfferIndex = offerIndex; }
    }

    /// <summary>보상이 확정·반영되었다. 보상 화면을 닫고 다음 노드로 진행해도 된다.</summary>
    public readonly struct RewardClaimedEvent : ISystemEvent
    {
        public readonly RewardOffer Offer;
        public readonly int OfferIndex;
        public RewardClaimedEvent(RewardOffer offer, int offerIndex) { Offer = offer; OfferIndex = offerIndex; }
    }

    /// <summary>공격력/최대 HP/현재 HP/카운터 횟수가 바뀌었다 (스탯 UI 갱신용). 값은 Data.RunState 기준.</summary>
    public readonly struct PlayerStatsChangedEvent : ISystemEvent
    {
        public readonly int Hp, MaxHp, Attack, CounterCapacity;
        public PlayerStatsChangedEvent(int hp, int maxHp, int attack, int counterCapacity)
        { Hp = hp; MaxHp = maxHp; Attack = attack; CounterCapacity = counterCapacity; }
    }

    /// <summary>골드가 바뀌었다. Total은 반영 후 소지 골드(RunState.Gold), Delta는 실제 증감.</summary>
    public readonly struct GoldChangedEvent : ISystemEvent
    {
        public readonly int Total;
        public readonly int Delta;
        public GoldChangedEvent(int total, int delta) { Total = total; Delta = delta; }
    }
}
