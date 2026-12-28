using Data;
using DiceHero.Core.Events;

namespace DiceHero.GameSystem.Events
{
    public enum ItemChangeKind : byte
    {
        Added = 0,
        Replaced = 1,
        Removed = 2,
        Reset = 3        // 전체 초기화 또는 저장 데이터 복원 → UI는 전체 갱신
    }

    /// <summary>아이템 칸이 바뀌었다. 없는 칸 번호는 -1, 없는 아이템 ID는 null.</summary>
    public readonly struct ItemInventoryChangedEvent : ISystemEvent
    {
        public readonly ItemChangeKind Kind;
        public readonly int SlotIndex;
        public readonly string ItemId;
        public readonly string PreviousItemId;

        public ItemInventoryChangedEvent(ItemChangeKind kind, int slotIndex, string itemId, string previousItemId)
        { Kind = kind; SlotIndex = slotIndex; ItemId = itemId; PreviousItemId = previousItemId; }
    }

    /// <summary>유물 보상을 골랐는데 열린 칸이 모두 찼다 → UI는 교체할 유물 칸 선택(또는 취소)을 띄운다. 확정은 RewardFlow.TryReplaceItemSlot.</summary>
    public readonly struct RewardItemReplaceRequiredEvent : ISystemEvent
    {
        public readonly RewardOffer Offer;
        public readonly int OfferIndex;
        public RewardItemReplaceRequiredEvent(RewardOffer offer, int offerIndex) { Offer = offer; OfferIndex = offerIndex; }
    }

    /// <summary>유물을 사려는데 열린 칸이 모두 찼다 → 교체할 칸을 고르게 한다. 확정은 ShopFlow.TryConfirmItemReplace, 취소는 TryCancelReplace.</summary>
    public readonly struct ShopItemReplaceRequiredEvent : ISystemEvent
    {
        public readonly int ItemIndex;
        public readonly string ItemId;
        public ShopItemReplaceRequiredEvent(int itemIndex, string itemId) { ItemIndex = itemIndex; ItemId = itemId; }
    }

    /// <summary>전투 중 아이템이 발동했다 (UI 연출/로그용). Amount = 효과 수치(없으면 0).</summary>
    public readonly struct ItemTriggeredEvent : ISystemEvent
    {
        public readonly int SlotIndex;
        public readonly string ItemId;
        public readonly int Amount;

        public ItemTriggeredEvent(int slotIndex, string itemId, int amount)
        { SlotIndex = slotIndex; ItemId = itemId; Amount = amount; }
    }
}
