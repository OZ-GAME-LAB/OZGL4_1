using System;
using System.Collections.Generic;
using Core;
using Cysharp.Text;
using Data;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Events;
using DiceHero.GameSystem.Inventory;
using DiceHero.GameSystem.Items;

namespace DiceHero.GameSystem.Shop
{
    public enum ShopPhase : byte { Closed = 0, Browsing = 1, ChoosingReplace = 2 }

    public enum ShopError : byte
    {
        None = 0,
        SoldOut,
        NotEnoughGold,
        NotUseful,          // 지금 사도 효과 없음
        Invalid,
        WrongPhase,
        InventoryLocked,
        InvalidReplaceSlot,
        PlacementFailed     // 사전 확인을 통과했는데 인벤토리가 거절 (정상이라면 나오지 않음)
    }

    /// <summary>
    /// 상점 노드 입장 ~ 퇴장까지의 흐름. 품목 추첨과 구매 계산은 Data.ShopGenerator가 하고,
    /// 여기는 "주사위 인벤토리 처리(빈칸 추가 / 꽉 차면 교체 선택)", 상태 전환, 저장, 노드 종료만 맡는다.
    ///
    ///   Closed ──TryOpen──▶ Browsing ──TryBuy(주사위+꽉 참)──▶ ChoosingReplace
    ///      ▲                    │  ▲                               │ TryConfirmReplace / TryCancelReplace
    ///      └──────TryLeave──────┘  └───────────────────────────────┘
    ///   TryReroll(다시 굴리기)은 Browsing에서만 된다 (Browsing 유지, 진열만 바뀜).
    ///
    /// 단계는 이벤트를 내보내기 전에 바꾼다 (이벤트 처리 중 재진입해도 상태가 맞도록).
    /// </summary>
    public sealed class ShopFlow
    {
        /// <summary>다시 굴리기가 거절됐을 때 ShopPurchaseFailedEvent.ItemIndex에 들어가는 값.</summary>
        public const int RerollIndex = -1;

        private readonly RunState _run;
        private readonly DiceInventory _inventory;
        private readonly Func<bool> _completeNode;
        private readonly Action _persist;

        private ShopPhase _phase = ShopPhase.Closed;
        private int _pendingIndex = -1;
        private bool _pendingIsItem;   // 교체 대기 중인 품목이 유물인가 (아니면 주사위)
        private int _purchaseCount;

        /// <param name="completeNode">노드 종료 호출. 보통 () => runFlow.TryCompleteNode(NodeOutcome.Cleared)</param>
        /// <param name="persist">구매 직후 저장 (선택). 이어 하기에서 품절 상태가 유지된다.</param>
        public ShopFlow(RunState run, DiceInventory inventory, Func<bool> completeNode, Action persist = null)
        {
            _run = run;
            _inventory = inventory;
            _completeNode = completeNode;
            _persist = persist;
        }

        public ShopPhase Phase => _phase;
        public int PendingIndex => _pendingIndex;
        public IReadOnlyList<ShopItem> Items => _run.ShopItems;

        // ───────────────────────── 입장 ─────────────────────────

        public bool TryOpen()
        {
            if (_phase != ShopPhase.Closed || _run == null) return false;

            IReadOnlyList<ShopItem> items = ShopGenerator.GetOrCreate(_run);   // 재입장 / 이어 하기면 기존 진열 그대로
            _persist?.Invoke();                                                // 진열이 저장되어야 나갔다 와도 같은 품목
            _phase = ShopPhase.Browsing;
            SystemEventBus.Publish(new ShopOpenedEvent(items.Count));
            return true;
        }

        // ───────────────────────── 구매 ─────────────────────────

        /// <summary>
        /// 구매 시도. 주사위 품목인데 인벤토리가 꽉 차 있으면 아직 사지 않고 교체 선택으로 넘어간다 (true).
        /// 거절되면 false + error (ShopPurchaseFailedEvent도 나간다).
        /// </summary>
        public bool TryBuy(int index, out ShopError error)
        {
            if (_phase != ShopPhase.Browsing) return Fail(index, ShopError.WrongPhase, out error);

            ShopError check = Map(ShopGenerator.CanBuy(_run, index));
            if (check != ShopError.None) return Fail(index, check, out error);

            ShopItem item = _run.ShopItems[index];
            if (item.IsDice)
            {
                if (_inventory.IsLocked) return Fail(index, ShopError.InventoryLocked, out error);

                if (_inventory.IsFull)
                {
                    _phase = ShopPhase.ChoosingReplace;
                    _pendingIndex = index;
                    error = ShopError.None;
                    SystemEventBus.Publish(new ShopReplaceRequiredEvent(index, item.Dice != null ? item.Dice.id : ""));
                    return true;
                }
            }
            else if (item.IsItem)
            {
                ItemDefinition def = item.Item;
                if (def == null) return Fail(index, ShopError.Invalid, out error);

                // 같은 유물이 있으면 그 칸을 교체하고, 빈칸이 있으면 추가한다. 열린 칸이 모두 차면 교체할 칸을 고르게 한다
                if (ItemInventory.FindSameRelic(_run, def) < 0 && ItemInventory.IsFull(_run))
                {
                    _phase = ShopPhase.ChoosingReplace;
                    _pendingIndex = index;
                    _pendingIsItem = true;
                    error = ShopError.None;
                    SystemEventBus.Publish(new ShopItemReplaceRequiredEvent(index, def.Id));
                    return true;
                }
            }
            return Purchase(index, -1, out error);
        }

        /// <summary>교체 선택 확정. 고른 칸이 올바르지 않으면 선택 상태를 유지한 채 false.</summary>
        public bool TryConfirmReplace(int slotIndex, out ShopError error)
        {
            if (_phase != ShopPhase.ChoosingReplace || _pendingIsItem) return Fail(_pendingIndex, ShopError.WrongPhase, out error);

            if (!_inventory.IsValidSlot(slotIndex) || _inventory.IsEmpty(slotIndex))
                return Fail(_pendingIndex, ShopError.InvalidReplaceSlot, out error);

            int index = _pendingIndex;
            _phase = ShopPhase.Browsing;
            _pendingIndex = -1;

            bool ok = Purchase(index, slotIndex, out error);
            SystemEventBus.Publish(new ShopReplaceClosedEvent());
            return ok;
        }

        /// <summary>유물 교체 선택 확정 (슬롯은 0부터, 열린 칸 중 유물이 있는 칸). 고른 칸이 올바르지 않으면 선택 상태를 유지한 채 false.</summary>
        public bool TryConfirmItemReplace(int slotIndex, out ShopError error)
        {
            if (_phase != ShopPhase.ChoosingReplace || !_pendingIsItem) return Fail(_pendingIndex, ShopError.WrongPhase, out error);

            if (slotIndex < 0 || slotIndex >= ItemInventory.OpenSlots(_run) || string.IsNullOrEmpty(_run.GetItemId(slotIndex)))
                return Fail(_pendingIndex, ShopError.InvalidReplaceSlot, out error);

            int index = _pendingIndex;
            _phase = ShopPhase.Browsing;
            _pendingIndex = -1;
            _pendingIsItem = false;

            bool ok = Purchase(index, slotIndex, out error);
            SystemEventBus.Publish(new ShopReplaceClosedEvent());
            return ok;
        }

        public bool TryCancelReplace()
        {
            if (_phase != ShopPhase.ChoosingReplace) return false;
            _phase = ShopPhase.Browsing;
            _pendingIndex = -1;
            _pendingIsItem = false;
            SystemEventBus.Publish(new ShopReplaceClosedEvent());
            return true;
        }

        private bool Purchase(int index, int replaceSlot, out ShopError error)
        {
            ShopItem shopItem = _run.ShopItems[index];
            int price = shopItem.Price;

            BuyResult result = ShopGenerator.TryBuy(_run, index, out string diceId);
            if (result != BuyResult.Ok) return Fail(index, Map(result), out error);

            if (shopItem.IsItem && !PlaceItem(shopItem.Offer.itemId, replaceSlot))
            {
                _run.AddGold(price);   // 골드만 되돌린다. 사전 확인이 있어 정상이라면 여기 오지 않는다
                Utils.LogError(ZString.Format("[Shop] 유물 {0} 반영 실패 → 골드 환불", shopItem.Offer.itemId));
                return Fail(index, ShopError.PlacementFailed, out error);
            }

            if (diceId != null && !PlaceDice(diceId, replaceSlot))
            {
                _run.AddGold(price);   // 골드만 되돌린다. 사전 확인이 있어 정상이라면 여기 오지 않는다
                Utils.LogError(ZString.Format("[Shop] 주사위 {0} 인벤토리 반영 실패 → 골드 환불", diceId));
                return Fail(index, ShopError.PlacementFailed, out error);
            }

            _purchaseCount++;
            _persist?.Invoke();
            error = ShopError.None;
            SystemEventBus.Publish(new GoldChangedEvent(_run.Gold, -price));   // HUD 보유 Dopa 갱신
            // HUD 공격력·최대 HP·체력바 갱신 (보상 화면 RewardFlow.PublishPlayerChanged와 같은 이벤트)
            SystemEventBus.Publish(new PlayerStatsChangedEvent(_run.Hp, _run.MaxHp, _run.Atk, _run.CounterCount));
            SystemEventBus.Publish(new HpChangedEvent(true, _run.Hp, _run.MaxHp));
            SystemEventBus.Publish(new ShopPurchasedEvent(index, price, _run.Gold));
            return true;
        }

        // 유물 API 호출은 이 한 곳. 칸을 안 골랐으면(-1) 같은 유물 교체 / 빈칸 추가, 골랐으면 그 칸 교체
        private bool PlaceItem(string itemId, int replaceSlot)
            => replaceSlot < 0
                ? ItemInventory.TryAcquire(_run, itemId, out _, out _)
                : ItemInventory.TryReplace(_run, replaceSlot, itemId, out _);

        // 인벤토리 API 호출은 이 한 곳. 시그니처가 다르면 여기만 고친다.
        private bool PlaceDice(string diceId, int replaceSlot)
        {
            InventoryError err;
            return replaceSlot < 0
                ? _inventory.TryAdd(diceId, out _, out err)
                : _inventory.TryReplace(replaceSlot, diceId, out err);
        }

        // ───────────────────────── 다시 굴리기 ─────────────────────────

        /// <summary>다음 다시 굴리기 비용 (버튼 문구용).</summary>
        public int RerollCost => ShopGenerator.RerollCost(_run);

        /// <summary>다시 굴릴 수 있는지만 확인 (버튼 활성화용). 아무것도 바꾸지 않는다.</summary>
        public bool CanReroll => _phase == ShopPhase.Browsing && ShopGenerator.CanReroll(_run) == BuyResult.Ok;

        /// <summary>
        /// 진열 전부 다시 뽑기 (비용은 굴릴 때마다 오른다). 교체 선택 중에는 안 된다.
        /// 성공: 저장 → ShopRerolledEvent. 거절: false + error (ShopPurchaseFailedEvent, ItemIndex = RerollIndex).
        /// </summary>
        public bool TryReroll(out ShopError error)
        {
            if (_phase != ShopPhase.Browsing) return Fail(RerollIndex, ShopError.WrongPhase, out error);

            int cost = ShopGenerator.RerollCost(_run);
            BuyResult result = ShopGenerator.TryReroll(_run);
            if (result != BuyResult.Ok) return Fail(RerollIndex, Map(result), out error);

            _persist?.Invoke();   // 새 진열과 굴린 횟수 저장 (껐다 켜서 다시 뽑기 방지)
            error = ShopError.None;
            if (cost != 0) SystemEventBus.Publish(new GoldChangedEvent(_run.Gold, -cost));   // HUD 보유 Dopa 갱신
            SystemEventBus.Publish(new ShopRerolledEvent(cost, _run.Gold, ShopGenerator.RerollCost(_run)));
            return true;
        }

        // ───────────────────────── 퇴장 ─────────────────────────

        /// <summary>상점 나가기. 교체 선택 중에는 나갈 수 없다 (먼저 취소).</summary>
        public bool TryLeave()
        {
            if (_phase != ShopPhase.Browsing) return false;

            _phase = ShopPhase.Closed;
            SystemEventBus.Publish(new ShopClosedEvent(_purchaseCount));

            if (_completeNode != null && !_completeNode())
            {
                // 노드 종료가 거절됨 (정상이라면 없음) → 상점을 다시 연다
                Utils.LogError("[Shop] 노드 종료 실패 → 상점 유지");
                _phase = ShopPhase.Browsing;
                SystemEventBus.Publish(new ShopOpenedEvent(_run.ShopItems.Count));
                return false;
            }
            return true;
        }

        // ───────────────────────── 보조 ─────────────────────────

        private static bool Fail(int index, ShopError error, out ShopError outError)
        {
            outError = error;
            SystemEventBus.Publish(new ShopPurchaseFailedEvent(index, error));
            return false;
        }

        private static ShopError Map(BuyResult r)
        {
            switch (r)
            {
                case BuyResult.Ok: return ShopError.None;
                case BuyResult.SoldOut: return ShopError.SoldOut;
                case BuyResult.NotEnoughGold: return ShopError.NotEnoughGold;
                case BuyResult.NotUseful: return ShopError.NotUseful;
                default: return ShopError.Invalid;
            }
        }
    }
}
