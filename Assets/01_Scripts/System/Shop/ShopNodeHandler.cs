using System;
using Data;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Events;
using DiceHero.GameSystem.Inventory;
using DiceHero.GameSystem.Run;

namespace DiceHero.GameSystem.Shop
{
    /// <summary>
    /// 상점 노드 연결 . 상점 노드에 들어가면 ShopFlow를 만들어 열고, 나가면 비운다.
    /// UI 담당은 Flow를 받아 TryBuy / TryConfirmReplace / TryCancelReplace / TryLeave를 직접 호출하고,
    /// 화면은 ShopEvents(ShopOpened / Purchased / PurchaseFailed / ReplaceRequired / ReplaceClosed / Closed)를 구독해 갱신한다.
    ///
    ///   _shop = new ShopNodeHandler(runFlow, inventory, persist: SaveNow);   // 런 시작 시 한 번
    ///   ...
    ///   _shop.Flow?.TryBuy(index, out var error);
    ///   _shop.Dispose();                                                     // 런 종료 시
    /// </summary>
    public sealed class ShopNodeHandler : IDisposable
    {
        private readonly RunFlow _runFlow;
        private readonly DiceInventory _inventory;
        private readonly Action _persist;
        private bool _disposed;

        /// <summary>지금 열려 있는 상점. 상점 노드가 아니면 null.</summary>
        public ShopFlow Flow { get; private set; }

        /// <summary>상점이 쓰는 주사위 인벤토리. 버리기 팝업(DiscardPopupView)에 지금 가진 주사위를 보여 줄 때 쓴다.</summary>
        public DiceInventory Inventory => _inventory;

        public ShopNodeHandler(RunFlow runFlow, DiceInventory inventory, Action persist = null)
        {
            _runFlow = runFlow;
            _inventory = inventory;
            _persist = persist;
            SystemEventBus.Subscribe<NodeEnteredEvent>(OnNodeEntered);
            SystemEventBus.Subscribe<ShopClosedEvent>(OnShopClosed);
        }

        /// <summary>NodeEnteredEvent 없이 상점에 있게 된 경우(이어 하기 등) 직접 연다.</summary>
        public bool OpenNow()
        {
            if (_disposed || !Data.Run.HasRun) return false;
            Flow = new ShopFlow(Data.Run.Current, _inventory, CompleteNode, _persist);
            return Flow.TryOpen();
        }

        private bool CompleteNode() => _runFlow.TryCompleteNode(NodeOutcome.Cleared);

        private void OnNodeEntered(in NodeEnteredEvent e)
        {
            if (e.Encounter.Type == Data.NodeType.Shop) OpenNow();
        }

        // ShopFlow.TryLeave가 노드 종료를 부르기 전에 이 이벤트를 먼저 내보낸다.
        // 노드 종료가 거절돼 상점이 다시 열리면 같은 Flow를 계속 쓰므로, 여기서 비우지 않고 Phase로 판단한다.
        private void OnShopClosed(in ShopClosedEvent e)
        {
            if (Flow != null && Flow.Phase == ShopPhase.Closed) Flow = null;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            SystemEventBus.Unsubscribe<NodeEnteredEvent>(OnNodeEntered);
            SystemEventBus.Unsubscribe<ShopClosedEvent>(OnShopClosed);
            Flow = null;
        }
    }
}
