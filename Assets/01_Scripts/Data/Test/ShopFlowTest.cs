using System.Collections.Generic;
using System.Linq;
using Core;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Events;
using DiceHero.GameSystem.Inventory;
using DiceHero.GameSystem.Shop;
using UnityEngine;

namespace Data.Test
{
    /// <summary>
    /// 상점 흐름(ShopFlow) 확인용: 다시 굴리기, 단계별 막기, 저장 호출, 이벤트, Dopa 갱신.
    /// 빈 오브젝트에 붙이고 Play. 각 줄이 [OK]로 나오면 통과. 파일은 쓰지 않는다. 확인 후 지워도 된다.
    /// </summary>
    public class ShopFlowTest : MonoBehaviour
    {
        private int _pass, _fail;

        private int _rerolled, _lastCost, _lastNextCost, _lastGoldAfter;
        private int _failed, _lastFailIndex;
        private ShopError _lastFailError;
        private int _goldEvents, _lastGoldTotal;
        private int _persisted;

        private void Start()
        {
            SystemEventBus.Subscribe<ShopRerolledEvent>(OnRerolled);
            SystemEventBus.Subscribe<ShopPurchaseFailedEvent>(OnFailed);
            SystemEventBus.Subscribe<GoldChangedEvent>(OnGold);
            try
            {
                TestReroll();
                TestRerollBlockedWhileReplacing();
            }
            finally
            {
                SystemEventBus.Unsubscribe<ShopRerolledEvent>(OnRerolled);
                SystemEventBus.Unsubscribe<ShopPurchaseFailedEvent>(OnFailed);
                SystemEventBus.Unsubscribe<GoldChangedEvent>(OnGold);
            }

            if (_fail == 0) Utils.Log($"[ShopFlowTest] 전체 통과 ({_pass}개)");
            else Utils.LogError($"[ShopFlowTest] 실패 {_fail}개 / 통과 {_pass}개");
        }

        // ① 다시 굴리기 기본 (비용은 시트 Config 값 기준)
        private void TestReroll()
        {
            var cfg = GameData.Config;
            int baseCost = cfg.shopRerollCost, step = cfg.shopRerollCostStep;

            var run = RunState.CreateNew();
            var flow = new ShopFlow(run, new DiceInventory(run), () => true, () => _persisted++);

            Check("열기 전 → 다시 굴리기 WrongPhase", !flow.TryReroll(out var e0) && e0 == ShopError.WrongPhase);

            flow.TryOpen();
            int persistedAfterOpen = _persisted;
            Check($"버튼 문구용 비용 = {baseCost}", flow.RerollCost == baseCost);

            if (baseCost > 0)
            {
                ResetCounts();
                string before = string.Join("|", run.ShopItems);
                bool ok = flow.TryReroll(out var e1);
                Check("Dopa 0 → NotEnoughGold, 실패 이벤트(ItemIndex -1), 진열·저장 그대로",
                    !ok && e1 == ShopError.NotEnoughGold && _failed == 1 && _lastFailIndex == ShopFlow.RerollIndex &&
                    _lastFailError == ShopError.NotEnoughGold && string.Join("|", run.ShopItems) == before &&
                    _persisted == persistedAfterOpen && !flow.CanReroll);
            }

            run.AddGold(1000);
            Check("Dopa 충분 → CanReroll", flow.CanReroll);

            ResetCounts();
            bool rerolled = flow.TryReroll(out var e2);
            Check($"다시 굴리기 성공 → 이벤트(비용 {baseCost}, 다음 {baseCost + step}, 남은 Dopa {1000 - baseCost})",
                rerolled && e2 == ShopError.None && _rerolled == 1 && _lastCost == baseCost &&
                _lastNextCost == baseCost + step && _lastGoldAfter == 1000 - baseCost && run.Gold == 1000 - baseCost);
            Check("성공하면 바로 저장, 단계는 둘러보기 그대로", _persisted == persistedAfterOpen + 1 && flow.Phase == ShopPhase.Browsing);
            if (baseCost > 0)
                Check("HUD용 GoldChangedEvent (총액 / 차감)", _goldEvents == 1 && _lastGoldTotal == run.Gold);
            Check("버튼 문구 비용도 올라감", flow.RerollCost == baseCost + step);

            flow.TryLeave();
            Check("나간 뒤 → 다시 굴리기 WrongPhase", !flow.TryReroll(out var e3) && e3 == ShopError.WrongPhase && !flow.CanReroll);
        }

        // ② 교체 선택 중에는 다시 굴리기 금지
        private void TestRerollBlockedWhileReplacing()
        {
            var run = RunState.CreateNew();
            var inventory = new DiceInventory(run);
            while (!inventory.IsFull) inventory.TryAdd("DICE_NORMAL", out _, out _);   // 인벤토리 꽉 채우기
            run.SetShopItems(new List<ShopItem> { new ShopItem(new RewardOffer("RWD_DICE_R", "DICE_GIANT"), 30) });
            run.AddGold(1000);

            var flow = new ShopFlow(run, inventory, () => true, null);
            flow.TryOpen();
            flow.TryBuy(0, out _);
            Check("주사위 + 인벤토리 꽉 참 → 교체 선택 단계", flow.Phase == ShopPhase.ChoosingReplace);

            string before = string.Join("|", run.ShopItems);
            Check("교체 선택 중 → 다시 굴리기 WrongPhase, 진열·Dopa 그대로",
                !flow.TryReroll(out var e) && e == ShopError.WrongPhase && !flow.CanReroll &&
                string.Join("|", run.ShopItems) == before && run.Gold == 1000);

            flow.TryCancelReplace();
            Check("교체 취소 후 → 다시 굴리기 가능", flow.CanReroll && flow.TryReroll(out _));
            Check("다시 굴리면 진열 6칸으로 새로 뽑힘", run.ShopItems.Count == 6 && run.ShopItems.All(i => !i.Sold));
        }

        private void ResetCounts()
        {
            _rerolled = _failed = _goldEvents = 0;
        }

        private void OnRerolled(in ShopRerolledEvent e)
        {
            _rerolled++; _lastCost = e.Cost; _lastNextCost = e.NextCost; _lastGoldAfter = e.GoldAfter;
        }

        private void OnFailed(in ShopPurchaseFailedEvent e)
        {
            _failed++; _lastFailIndex = e.ItemIndex; _lastFailError = e.Error;
        }

        private void OnGold(in GoldChangedEvent e)
        {
            _goldEvents++; _lastGoldTotal = e.Total;
        }

        private void Check(string label, bool ok)
        {
            if (ok) { _pass++; Utils.Log($"[ShopFlowTest][OK] {label}"); }
            else { _fail++; Utils.LogError($"[ShopFlowTest][FAIL] {label}"); }
        }
    }
}
