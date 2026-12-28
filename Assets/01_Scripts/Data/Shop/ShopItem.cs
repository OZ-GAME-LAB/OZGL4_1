using System;
using UnityEngine;

namespace Data
{
    /// <summary>
    /// 상점 품목 하나. ShopGenerator가 만들고 RunState가 들고 있다 (저장 대상).
    /// 세이브에 넣을 수 있도록 ID와 숫자만 들고 있다.
    /// </summary>
    [Serializable]
    public class ShopItem
    {
        [SerializeField] private RewardOffer offer;
        [SerializeField] private int price;
        [SerializeField] private bool sold;

        public ShopItem() { }

        public ShopItem(RewardOffer offer, int price)
        {
            this.offer = offer;
            this.price = price;
        }

        /// <summary>파는 물건 (보상과 같은 형태: rewardId + 주사위면 diceId).</summary>
        public RewardOffer Offer => offer;
        public int Price => price;
        public bool Sold => sold;

        /// <summary>보상 정보 (이름, 종류, 수치, 등급). UI 표시용.</summary>
        public RewardData Reward => offer?.Reward;

        /// <summary>주사위 품목이면 그 주사위 정보, 아니면 null. UI 표시용.</summary>
        public DiceData Dice => offer?.Dice;

        public bool IsDice => offer != null && offer.IsDice;

        /// <summary>유물 품목이면 그 유물 정보, 아니면 null. UI 표시용.</summary>
        public DiceHero.GameSystem.Items.ItemDefinition Item => offer?.Item;

        public bool IsItem => offer != null && offer.IsItem;

        /// <summary>품목 등급 (진열 순서 / 색 표시용).</summary>
        public Grade Grade => Reward != null ? Reward.grade : Grade.Common;

        // 구매 처리는 ShopGenerator.TryBuy만 한다
        internal void MarkSold() => sold = true;

        internal ShopItem Clone()
        {
            var copy = offer != null ? new RewardOffer(offer.rewardId, offer.diceId, offer.itemId) : null;
            return new ShopItem(copy, price) { sold = sold };
        }

        public override string ToString() => $"{offer} {price}G" + (sold ? " (품절)" : "");
    }
}
