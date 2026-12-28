using System.Collections.Generic;
using System.Linq;
using Core;
using UnityEngine;

namespace Data
{
    /// <summary>구매 결과. Ok가 아니면 골드도 RunState도 바뀌지 않는다.</summary>
    public enum BuyResult
    {
        Ok,
        SoldOut,        // 이미 산 품목
        NotEnoughGold,  // 골드 부족
        NotUseful,      // 지금 사도 효과 없음 (HP 가득인데 회복, 카운터·슬롯 최대치)
        Invalid,        // 품목 번호가 틀림 / 상점 품목이 없음
    }

    /// <summary>
    /// 상점 품목 추첨과 구매 반영 (기획서 7-3).
    ///
    ///   var items = ShopGenerator.GetOrCreate(Run.Current);            // 상점 입장 → 6품목 (이미 있으면 그대로)
    ///   var result = ShopGenerator.TryBuy(Run.Current, i, out var diceId);
    ///   if (result == BuyResult.Ok && diceId != null) 인벤토리.추가(diceId);  // 주사위는 인벤토리가 처리
    ///   ShopGenerator.TryReroll(Run.Current);                            // 다시 굴리기 (비용: RerollCost)
    ///   Run.Current.ClearNode();                                         // 상점 나가기 → 품목과 굴린 횟수도 비워짐
    ///
    /// 상점 화면, 구매 버튼, 품절·골드 부족 표시, 인벤토리 추가 / 교체는 메인 시스템 / UI 담당.
    /// 여기는 "무엇이 얼마에 나오는지"와 "사면 RunState가 어떻게 바뀌는지"만 한다.
    /// </summary>
    public static class ShopGenerator
    {
        /// <summary>가격 단위. 가격 범위 안에서 이 배수로만 나온다 (10~20 → 10, 15, 20).</summary>
        public const int PriceStep = 5;

        // ───────────────────────── 추첨 ─────────────────────────

        /// <summary>
        /// 이번 상점의 품목. RunState에 이미 있으면 그대로 돌려주고 (재입장 / 이어 하기),
        /// 없으면 새로 뽑아서 RunState에 넣는다.
        /// </summary>
        public static IReadOnlyList<ShopItem> GetOrCreate(RunState run)
        {
            if (run == null) return new List<ShopItem>();
            if (!run.HasShopItems) run.SetShopItems(Generate(run));
            return run.ShopItems;
        }

        /// <summary>
        /// 품목을 새로 뽑는다 (RunState에 넣지 않음). Shop 탭의 등급별 개수만큼, 일반 → 희귀 → 영웅 → 전설 순서.
        /// - 판매 품목(InShop)만, 골드 보상은 제외, 같은 품목 중복 없음
        /// - 지금 사도 소용없는 품목(HP 가득인데 회복 등)은 빠진다
        /// - 다른 등급으로 대체하지 않는다. 후보가 모자라면 그 등급은 적게 나온다.
        /// </summary>
        public static List<ShopItem> Generate(RunState run)
        {
            var items = new List<ShopItem>();

            // 골드 보상은 상점에서 팔지 않는다 (시트 InShop이 켜져 있어도)
            var picked = new HashSet<string>(
                GameData.Rewards.Rows.Where(r => r.type == RewardType.Gold).Select(r => r.id));

            foreach (var grade in GradeOrder.LowToHigh)
            {
                // Shop 탭에 없는 등급은 팔지 않는다
                if (!GameData.Shop.TryGet(grade.ToString(), out var shop) || shop.count <= 0) continue;

                int made = 0;
                for (int i = 0; i < shop.count; i++)
                {
                    var offer = RewardRoller.PickOffer(grade, run, picked, shopOnly: true);
                    if (offer == null) break;

                    picked.Add(offer.rewardId);
                    items.Add(new ShopItem(offer, RollPrice(shop)));
                    made++;
                }

                if (made < shop.count)
                    Utils.LogWarning($"[ShopGenerator] {grade} 판매 품목이 모자라 {made}/{shop.count}개만 냅니다.");
            }
            return items;
        }

        /// <summary>
        /// 가격 범위 안에서 PriceStep 배수로 하나. 범위 안에 배수가 없으면 범위 안 아무 정수.
        /// </summary>
        public static int RollPrice(ShopData shop)
        {
            int min = Mathf.Min(shop.priceMin, shop.priceMax);
            int max = Mathf.Max(shop.priceMin, shop.priceMax);

            int lo = Mathf.CeilToInt(min / (float)PriceStep);
            int hi = Mathf.FloorToInt(max / (float)PriceStep);
            if (lo > hi) return Random.Range(min, max + 1);

            return Random.Range(lo, hi + 1) * PriceStep;
        }

        // ───────────────────────── 구매 ─────────────────────────

        /// <summary>
        /// RunState에 있는 상점 품목 index번을 산다.
        /// 성공하면 골드 차감 → 효과 반영(RewardRoller.Apply와 같음) → 품절 처리.
        /// 주사위 품목이면 diceId가 나온다 → 인벤토리(메인 시스템)가 추가 / 교체를 처리. 아니면 null.
        /// 실패하면 아무것도 바뀌지 않는다.
        /// </summary>
        public static BuyResult TryBuy(RunState run, int index, out string diceId)
        {
            diceId = null;
            var check = CanBuy(run, index);
            if (check != BuyResult.Ok) return check;

            var item = run.ShopItems[index];
            if (!run.TrySpendGold(item.Price)) return BuyResult.NotEnoughGold;

            diceId = RewardRoller.Apply(item.Offer, run);
            run.MarkShopItemSold(index);
            return BuyResult.Ok;
        }

        // ───────────────────────── 다시 굴리기 ─────────────────────────

        /// <summary>
        /// 다음 다시 굴리기 비용 = Config ShopRerollCost + ShopRerollCostStep × 이 상점에서 굴린 횟수 (최소 0).
        /// 버튼 문구 "(25 Dopa)" 표시용으로도 쓴다.
        /// </summary>
        public static int RerollCost(RunState run)
        {
            var cfg = GameData.Config;
            int count = run != null ? run.ShopRerollCount : 0;
            return Mathf.Max(0, cfg.shopRerollCost + cfg.shopRerollCostStep * count);
        }

        /// <summary>다시 굴릴 수 있는지만 확인 (버튼 활성화용). Ok / NotEnoughGold / Invalid(상점 품목 없음).</summary>
        public static BuyResult CanReroll(RunState run)
        {
            if (run == null || !run.HasShopItems) return BuyResult.Invalid;
            if (run.Gold < RerollCost(run)) return BuyResult.NotEnoughGold;
            return BuyResult.Ok;
        }

        /// <summary>
        /// 진열을 전부 새로 뽑는다 (산 품목 포함, 품절 표시 초기화). 등급 구성과 가격 범위는 처음 진열과 같다.
        /// 성공하면 비용 차감 → 새 진열 → 굴린 횟수 +1 (다음 비용이 오른다). 실패하면 아무것도 바뀌지 않는다.
        /// 저장과 화면 갱신은 호출 쪽(ShopFlow)이 한다.
        /// </summary>
        public static BuyResult TryReroll(RunState run)
        {
            var check = CanReroll(run);
            if (check != BuyResult.Ok) return check;

            var items = Generate(run);   // 먼저 뽑아 보고, 못 뽑으면 비용을 받지 않는다
            if (items.Count == 0) return BuyResult.Invalid;
            if (!run.TrySpendGold(RerollCost(run))) return BuyResult.NotEnoughGold;

            run.SetShopItems(items);
            run.CountShopReroll();
            return BuyResult.Ok;
        }

        /// <summary>살 수 있는지만 확인 (버튼 활성화 / 안내 문구용). 아무것도 바꾸지 않는다.</summary>
        public static BuyResult CanBuy(RunState run, int index)
        {
            if (run == null || index < 0 || index >= run.ShopItems.Count) return BuyResult.Invalid;

            var item = run.ShopItems[index];
            if (item.Reward == null) return BuyResult.Invalid;
            if (item.Sold) return BuyResult.SoldOut;
            if (!RewardRoller.IsUseful(item.Reward, run)) return BuyResult.NotUseful;
            if (item.IsItem && DiceHero.GameSystem.Items.ItemInventory.Owns(run, item.Offer.itemId)) return BuyResult.NotUseful;   // 이미 가진 유물
            if (run.Gold < item.Price) return BuyResult.NotEnoughGold;
            return BuyResult.Ok;
        }
    }
}
