using DiceHero.Core.Events;
using DiceHero.GameSystem.Shop;

namespace DiceHero.GameSystem.Events
{
    /// <summary>상점 진열이 정해졌다. UI는 Data.Run.Current.ShopItems를 읽어 그린다.</summary>
    public readonly struct ShopOpenedEvent : ISystemEvent
    {
        public readonly int ItemCount;
        public ShopOpenedEvent(int itemCount) { ItemCount = itemCount; }
    }

    /// <summary>구매 성공. 골드 차감과 효과 반영, 인벤토리 반영이 모두 끝난 뒤에 나온다.</summary>
    public readonly struct ShopPurchasedEvent : ISystemEvent
    {
        public readonly int ItemIndex;
        public readonly int Price;
        public readonly int GoldAfter;
        public ShopPurchasedEvent(int itemIndex, int price, int goldAfter)
        { ItemIndex = itemIndex; Price = price; GoldAfter = goldAfter; }
    }

    /// <summary>
    /// 다시 굴리기 성공. 진열이 전부 새로 바뀌었다 (Data.Run.Current.ShopItems를 다시 읽어 그린다).
    /// NextCost = 다음 다시 굴리기 비용 (버튼 문구 갱신용).
    /// </summary>
    public readonly struct ShopRerolledEvent : ISystemEvent
    {
        public readonly int Cost;
        public readonly int GoldAfter;
        public readonly int NextCost;
        public ShopRerolledEvent(int cost, int goldAfter, int nextCost)
        { Cost = cost; GoldAfter = goldAfter; NextCost = nextCost; }
    }

    /// <summary>구매(또는 다시 굴리기) 거절. 골드도 RunState도 바뀌지 않았다. 다시 굴리기면 ItemIndex = ShopFlow.RerollIndex(-1).</summary>
    public readonly struct ShopPurchaseFailedEvent : ISystemEvent
    {
        public readonly int ItemIndex;
        public readonly ShopError Error;
        public ShopPurchaseFailedEvent(int itemIndex, ShopError error) { ItemIndex = itemIndex; Error = error; }
    }

    /// <summary>주사위를 사려는데 인벤토리가 꽉 찼다 → 교체할 칸을 고르게 한다. 골드는 교체가 확정될 때 차감된다.</summary>
    public readonly struct ShopReplaceRequiredEvent : ISystemEvent
    {
        public readonly int ItemIndex;
        public readonly string DiceId;
        public ShopReplaceRequiredEvent(int itemIndex, string diceId) { ItemIndex = itemIndex; DiceId = diceId; }
    }

    /// <summary>교체 선택이 끝났다 (구매 확정 또는 취소). 교체 팝업을 닫는다.</summary>
    public readonly struct ShopReplaceClosedEvent : ISystemEvent { }

    /// <summary>상점을 나갔다.</summary>
    public readonly struct ShopClosedEvent : ISystemEvent
    {
        public readonly int PurchaseCount;
        public ShopClosedEvent(int purchaseCount) { PurchaseCount = purchaseCount; }
    }
}
