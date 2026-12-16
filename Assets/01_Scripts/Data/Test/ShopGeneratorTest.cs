using System.Collections.Generic;
using System.Linq;
using Core;
using UnityEngine;

namespace Data.Test
{
    /// <summary>
    /// 상점 품목 추첨 / 구매 확인용. 빈 오브젝트에 붙이고 Play. 각 줄이 [OK]로 나오면 통과.
    /// 확인 후 지워도 된다.
    /// </summary>
    public class ShopGeneratorTest : MonoBehaviour
    {
        [SerializeField] private int generateTimes = 500;

        private int _pass, _fail;

        private void Start()
        {
            TestGenerate();
            TestStoreInRun();
            TestBuy();
            TestSaveRoundTrip();
            TestReroll();

            // 예시 출력
            var sample = RunState.CreateNew();
            sample.TakeDamage(30);
            Utils.Log("[ShopTest] 예시: " + string.Join(" / ", ShopGenerator.Generate(sample).Select(i =>
                $"{i.Grade} {i.Reward.desc}" + (i.IsDice ? $" → {i.Dice.name}" : "") + $" {i.Price}G")));

            if (_fail == 0) Utils.Log($"[ShopTest] 전체 통과 ({_pass}개)");
            else Utils.LogError($"[ShopTest] 실패 {_fail}개 / 통과 {_pass}개");
        }

        // ① 품목 구성
        private void TestGenerate()
        {
            var hurt = RunState.CreateNew();
            hurt.TakeDamage(30);   // 회복 품목도 나오게

            bool countOk = true, orderOk = true, noDup = true, noGold = true, inShopOk = true;
            bool priceOk = true, diceOk = true;
            int diceItems = 0;

            for (int n = 0; n < generateTimes; n++)
            {
                var items = ShopGenerator.Generate(hurt);

                int c = items.Count(i => i.Grade == Grade.Common);
                int r = items.Count(i => i.Grade == Grade.Rare);
                int l = items.Count(i => i.Grade == Grade.Legend);
                if (c != GameData.GetShop(Grade.Common).count || r != GameData.GetShop(Grade.Rare).count ||
                    l != GameData.GetShop(Grade.Legend).count) countOk = false;

                for (int i = 1; i < items.Count; i++)
                    if (items[i].Grade < items[i - 1].Grade) orderOk = false;

                if (items.Select(i => i.Offer.rewardId).Distinct().Count() != items.Count) noDup = false;

                foreach (var item in items)
                {
                    var reward = item.Reward;
                    if (reward.type == RewardType.Gold) noGold = false;
                    if (!reward.inShop || !reward.enabled) inShopOk = false;
                    if (item.Sold) inShopOk = false;

                    var shop = GameData.GetShop(reward.grade);
                    if (item.Price < shop.priceMin || item.Price > shop.priceMax || item.Price % ShopGenerator.PriceStep != 0)
                        priceOk = false;

                    if (reward.type == RewardType.Dice)
                    {
                        diceItems++;
                        var dice = item.Dice;
                        if (dice == null || dice.grade != reward.diceGrade || !dice.inRewardPool || dice.usableBy == UsableBy.Enemy)
                            diceOk = false;
                    }
                }
            }

            Check("등급별 개수 (Shop 탭 Count, 일반 3 / 희귀 2 / 전설 1)", countOk);
            Check("일반 → 희귀 → 전설 순서", orderOk);
            Check("같은 품목 중복 없음", noDup);
            Check("골드 보상 안 나옴", noGold);
            Check("InShop 품목만, 처음엔 품절 아님", inShopOk);
            Check($"가격이 등급 범위 안, {ShopGenerator.PriceStep} 단위", priceOk);
            Check($"주사위 품목 {diceItems}개 모두 등급에 맞는 보상용 주사위", diceItems > 0 && diceOk);

            // HP 가득이면 회복 품목 제외
            var full = RunState.CreateNew();
            bool noHeal = true;
            for (int n = 0; n < generateTimes; n++)
                if (ShopGenerator.Generate(full).Any(i => i.Reward.type == RewardType.Heal)) noHeal = false;
            Check("HP 가득이면 회복 품목 안 나옴", noHeal);
        }

        // ② RunState 보관
        private void TestStoreInRun()
        {
            var run = RunState.CreateNew();
            Check("처음엔 상점 품목 없음", !run.HasShopItems);

            var first = ShopGenerator.GetOrCreate(run).Select(i => i.ToString()).ToList();
            var again = ShopGenerator.GetOrCreate(run).Select(i => i.ToString()).ToList();
            Check("GetOrCreate 두 번 → 같은 품목 (다시 뽑지 않음)", first.Count == 6 && first.SequenceEqual(again));

            run.ClearNode();
            Check("ClearNode(상점 나가기) → 품목 비워짐", !run.HasShopItems);

            ShopGenerator.GetOrCreate(run);
            run.NextLoop();
            Check("NextLoop → 품목 비워짐", !run.HasShopItems);
        }

        // ③ 구매
        private void TestBuy()
        {
            var run = RunState.CreateNew();
            run.SetShopItems(new List<ShopItem>
            {
                new ShopItem(new RewardOffer("RWD_ATK_C"), 10),               // 0
                new ShopItem(new RewardOffer("RWD_HEAL_C"), 15),              // 1
                new ShopItem(new RewardOffer("RWD_DICE_R", "DICE_GIANT"), 30), // 2
            });

            var r = ShopGenerator.TryBuy(run, 0, out _);
            Check("골드 0 → NotEnoughGold, 변화 없음", r == BuyResult.NotEnoughGold && run.Gold == 0 && run.Atk == 0 && !run.ShopItems[0].Sold);

            run.AddGold(50);
            Check("CanBuy는 확인만 (골드 그대로)", ShopGenerator.CanBuy(run, 0) == BuyResult.Ok && run.Gold == 50);

            r = ShopGenerator.TryBuy(run, 0, out var d0);
            Check("공격력 품목 구매 → 골드 50→40, 공격력 +1, 품절", r == BuyResult.Ok && run.Gold == 40 && run.Atk == 1 && run.ShopItems[0].Sold && d0 == null);

            r = ShopGenerator.TryBuy(run, 0, out _);
            Check("같은 품목 다시 → SoldOut, 골드 그대로", r == BuyResult.SoldOut && run.Gold == 40 && run.Atk == 1);

            r = ShopGenerator.TryBuy(run, 1, out _);
            Check("HP 가득인데 회복 → NotUseful, 골드 그대로", r == BuyResult.NotUseful && run.Gold == 40);

            run.TakeDamage(20);
            r = ShopGenerator.TryBuy(run, 1, out _);
            Check("회복 구매 → HP 80→90, 골드 40→25", r == BuyResult.Ok && run.Hp == 90 && run.Gold == 25);

            int before = run.DiceCount;
            r = ShopGenerator.TryBuy(run, 2, out _);
            Check("주사위 30G, 골드 25 → NotEnoughGold", r == BuyResult.NotEnoughGold && run.Gold == 25);

            run.AddGold(5);
            r = ShopGenerator.TryBuy(run, 2, out var d2);
            Check("주사위 구매 → diceId만 돌려주고 인벤토리 그대로, 골드 0",
                r == BuyResult.Ok && d2 == "DICE_GIANT" && run.DiceCount == before && run.Gold == 0);

            Check("잘못된 번호 → Invalid",
                ShopGenerator.TryBuy(run, -1, out _) == BuyResult.Invalid && ShopGenerator.TryBuy(run, 99, out _) == BuyResult.Invalid);
        }

        // ④ 저장 / 불러오기 (JsonUtility)
        private void TestSaveRoundTrip()
        {
            var run = RunState.CreateNew();
            ShopGenerator.GetOrCreate(run);
            run.AddGold(500);
            ShopGenerator.TryBuy(run, 0, out _);

            string json = JsonUtility.ToJson(run);
            var loaded = JsonUtility.FromJson<RunState>(json);

            bool same = loaded.ShopItems.Count == run.ShopItems.Count &&
                        loaded.ShopItems.Select(i => i.ToString()).SequenceEqual(run.ShopItems.Select(i => i.ToString()));
            Check("JSON 저장 → 불러오기 후 품목·가격·품절 그대로", same && loaded.ShopItems[0].Sold);
        }

        // ⑤ 다시 굴리기 (비용은 시트 Config 값 기준이라 숫자를 고정하지 않는다)
        private void TestReroll()
        {
            var cfg = GameData.Config;
            int baseCost = cfg.shopRerollCost, step = cfg.shopRerollCostStep;

            var run = RunState.CreateNew();
            Check("상점 품목 없음 → 다시 굴리기 Invalid", ShopGenerator.CanReroll(run) == BuyResult.Invalid);

            ShopGenerator.GetOrCreate(run);
            Check($"첫 비용 = ShopRerollCost({baseCost}), 굴린 횟수 0", ShopGenerator.RerollCost(run) == baseCost && run.ShopRerollCount == 0);

            string before = string.Join("|", run.ShopItems);
            if (baseCost > 0)
            {
                var fail = ShopGenerator.TryReroll(run);
                Check("Dopa 부족 → NotEnoughGold, 진열·횟수·Dopa 그대로",
                    fail == BuyResult.NotEnoughGold && string.Join("|", run.ShopItems) == before && run.ShopRerollCount == 0 && run.Gold == 0);
            }

            run.AddGold(1000);
            ShopGenerator.TryBuy(run, 0, out _);   // 품절 하나 만들어 두기
            int gold = run.Gold;

            var r = ShopGenerator.TryReroll(run);
            bool gradesOk = run.ShopItems.Count(i => i.Grade == Grade.Common) == GameData.GetShop(Grade.Common).count &&
                            run.ShopItems.Count(i => i.Grade == Grade.Rare) == GameData.GetShop(Grade.Rare).count &&
                            run.ShopItems.Count(i => i.Grade == Grade.Legend) == GameData.GetShop(Grade.Legend).count;
            Check($"1번째 → Dopa -{baseCost}, 굴린 횟수 1",
                r == BuyResult.Ok && run.Gold == gold - baseCost && run.ShopRerollCount == 1);
            Check("새 진열: 품절 없음, 등급 구성 그대로", run.ShopItems.All(i => !i.Sold) && gradesOk);
            Check($"다음 비용 = {baseCost} + {step} = {baseCost + step}", ShopGenerator.RerollCost(run) == baseCost + step);

            gold = run.Gold;
            ShopGenerator.TryReroll(run);
            Check($"2번째 → Dopa -{baseCost + step}, 다음 비용 {baseCost + step * 2}",
                run.Gold == gold - (baseCost + step) && ShopGenerator.RerollCost(run) == baseCost + step * 2);

            var loaded = JsonUtility.FromJson<RunState>(JsonUtility.ToJson(run));
            Check("JSON 저장 후 굴린 횟수 유지 (이어 하기 후 비용 그대로)",
                loaded.ShopRerollCount == 2 && ShopGenerator.RerollCost(loaded) == ShopGenerator.RerollCost(run));

            run.ClearNode();
            Check("상점 나가기 → 굴린 횟수 0, 비용 처음으로", run.ShopRerollCount == 0 && ShopGenerator.RerollCost(run) == baseCost);

            ShopGenerator.GetOrCreate(run);
            run.AddGold(1000);
            ShopGenerator.TryReroll(run);
            run.NextLoop();
            Check("다음 루프 → 굴린 횟수 0", run.ShopRerollCount == 0);
        }

        private void Check(string label, bool ok)
        {
            if (ok) { _pass++; Utils.Log($"[ShopTest][OK] {label}"); }
            else { _fail++; Utils.LogError($"[ShopTest][FAIL] {label}"); }
        }
    }
}
