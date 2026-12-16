using System;
using System.Threading;
using Core;
using Cysharp.Text;
using Cysharp.Threading.Tasks;
using Data;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Events;
using DiceHero.GameSystem.Shop;
using DiceHero.UI.Common;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DiceHero.UI.Battle
{
    /// <summary>
    /// 상점 화면.
    ///  1) ShopOpenedEvent → Data.Run.Current.ShopItems로 카드 6장을 그리고 Root를 켠다 (이어 하기도 같은 진열)
    ///  2) 카드 클릭 → ShopFlow.TryBuy. 결과는 ShopPurchasedEvent(갱신) / ShopPurchaseFailedEvent(안내)로 온다
    ///  3) 주사위인데 슬롯이 꽉 참 → ShopReplaceRequiredEvent → 교체 창: 칸 클릭 → "○○ 주사위를 버리시겠습니까?"
    ///     Yes = TryConfirmReplace(칸), No = 다시 고르기, [돌아가기] = TryCancelReplace
    ///  4) [운명을 다시 굴리기] → ShopFlow.TryReroll → ShopRerolledEvent(진열 전부 다시 그림, 다음 비용 표시)
    ///  5) [상점 떠나기] → ShopFlow.TryLeave → ShopClosedEvent(Root 끔). 다음 노드 진행은 GameFlowCoordinator
    ///
    /// 설정
    ///  - 이 스크립트는 항상 켜져 있는 Shop_Popup(껍데기)에 붙인다. 껍데기를 끄면 이벤트를 못 받아 상점이 안 뜬다.
    ///  - 보이는 부분은 _root만 켜고 끈다. Root 첫 자식 Blocker는 지우지 않는다.
    ///  - ShopNodeHandler는 씬의 BattleUIBinder가 Init으로 넘겨 준다 (프리팹은 씬 오브젝트를 직접 연결할 수 없음).
    /// </summary>
    public sealed class ShopPopupView : MonoBehaviour
    {
        [SerializeField] private GameObject _root;
        [SerializeField] private ShopItemCardView[] _cards;   // 6장 (일반 3 / 희귀 2 / 전설 1 순서로 채워진다)

        [Header("버튼")]
        [SerializeField] private Button _leaveButton;    // [상점 떠나기]
        [SerializeField] private Button _rerollButton;   // [운명을 다시 굴리기]
        [Tooltip("다시 굴리기 비용 표시. 예: \"(25 Dopa)\"")]
        [SerializeField] private TMP_Text _rerollCostLabel;
        [SerializeField] private string _rerollCostFormat = "({0} Dopa)";

        [Header("보유 Dopa (선택 사항)")]
        [SerializeField] private TMP_Text _dopaLabel;
        [SerializeField] private string _dopaFormat = "{0} Dopa";

        [Header("안내 문구 (선택 사항)")]
        [SerializeField] private TMP_Text _noticeLabel;
        [SerializeField, Min(0.1f)] private float _noticeSeconds = 1.5f;

        [Header("교체 창 (주사위를 샀는데 슬롯이 꽉 찼을 때)")]
        [SerializeField] private GameObject _replacePanel;
        [Tooltip("슬롯 칸 버튼. 지금 가진 칸 수만큼만 켜진다 (최대 5).")]
        [SerializeField] private Button[] _replaceSlotButtons;
        [SerializeField] private Image[] _replaceSlotIcons;   // 각 칸의 주사위 아이콘 (버튼과 같은 순서)
        [SerializeField] private Button _replaceBackButton;    // [돌아가기] = 교체 취소
        [Tooltip("버릴 칸 확인 팝업. 비워 두면 칸을 누르는 즉시 교체한다.")]
        [SerializeField] private GameObject _discardConfirmPanel;
        [SerializeField] private TMP_Text _discardConfirmLabel;
        [SerializeField] private string _discardConfirmFormat = "{0}를 버리시겠습니까?";
        [SerializeField] private Button _discardYesButton;
        [SerializeField] private Button _discardNoButton;

        [Header("상점이 열려 있는 동안 숨길 HUD (선택 사항)")]
        [Tooltip("끄지 않고 투명하게 + 클릭 막기만 한다 (HUD 스크립트가 이벤트를 계속 받도록). 위쪽 HUD(설정 버튼 등)는 넣지 않는다.")]
        [SerializeField] private GameObject[] _hideWhileOpen;

        /// <summary>보상 종류 하나의 등급별 아이콘. 비어 있는 등급은 Common 아이콘을 쓴다.</summary>
        [Serializable]
        private struct GradeIcons
        {
            public string label;   // 자동으로 채워짐. 인스펙터에서 Element 대신 종류 이름이 보이게
            public Sprite common;
            public Sprite rare;
            public Sprite legend;

            public Sprite Get(Grade grade)
            {
                Sprite s = grade == Grade.Legend ? legend : grade == Grade.Rare ? rare : common;
                return s != null ? s : common;
            }
        }

        [Header("아이콘 (보상 화면과 같은 에셋을 쓰면 된다)")]
        [SerializeField] private DiceIconLibrary _diceIcons;
        [Tooltip("RewardType 순서: Dice(비워 둠), SlotUp, AtkUp, MaxHpUp, Gold, CounterUp, Heal. 종류마다 일반/희귀/전설 아이콘.")]
        [SerializeField] private GradeIcons[] _typeIcons = new GradeIcons[7];

        private ShopNodeHandler _shop;
        private int _pendingDiscardSlot = -1;
        private CancellationTokenSource _noticeCts;

        private ShopFlow Flow => _shop != null ? _shop.Flow : null;
        private bool IsReplacing => Flow != null && Flow.Phase == ShopPhase.ChoosingReplace;

        /// <summary>상점 노드 처리기(ShopNodeHandler)를 가진 쪽(BattleUIBinder)이 넘겨 준다.</summary>
        public void Init(ShopNodeHandler shop) => _shop = shop;

        private void Awake()
        {
            for (int i = 0; i < _cards.Length; i++) _cards[i].Init(i, OnCardClicked);
            if (_leaveButton == null || _rerollButton == null)
                Utils.LogError("[ShopPopup] [상점 떠나기] / [운명을 다시 굴리기] 버튼 연결이 비어 있습니다.");

            // ?. 는 Unity의 null 검사를 건너뛰므로 쓰지 않는다
            if (_leaveButton != null) _leaveButton.onClick.AddListener(OnLeave);
            if (_rerollButton != null) _rerollButton.onClick.AddListener(OnReroll);
            if (_replaceBackButton != null) _replaceBackButton.onClick.AddListener(OnReplaceBack);
            if (_discardYesButton != null) _discardYesButton.onClick.AddListener(OnDiscardYes);
            if (_discardNoButton != null) _discardNoButton.onClick.AddListener(OnDiscardNo);
            if (_replaceSlotButtons != null)
                for (int i = 0; i < _replaceSlotButtons.Length; i++)
                {
                    int slot = i;
                    if (_replaceSlotButtons[i] != null) _replaceSlotButtons[i].onClick.AddListener(() => OnReplaceSlotClicked(slot));
                }

            _root.SetActive(false);
            SetReplaceVisible(false);
            if (_noticeLabel != null) _noticeLabel.gameObject.SetActive(false);
        }

        private void OnEnable()
        {
            SystemEventBus.Subscribe<ShopOpenedEvent>(OnOpened);
            SystemEventBus.Subscribe<ShopPurchasedEvent>(OnPurchased);
            SystemEventBus.Subscribe<ShopPurchaseFailedEvent>(OnPurchaseFailed);
            SystemEventBus.Subscribe<ShopReplaceRequiredEvent>(OnReplaceRequired);
            SystemEventBus.Subscribe<ShopReplaceClosedEvent>(OnReplaceClosed);
            SystemEventBus.Subscribe<ShopRerolledEvent>(OnRerolled);
            SystemEventBus.Subscribe<ShopClosedEvent>(OnClosed);
        }

        private void OnDisable()
        {
            SystemEventBus.Unsubscribe<ShopOpenedEvent>(OnOpened);
            SystemEventBus.Unsubscribe<ShopPurchasedEvent>(OnPurchased);
            SystemEventBus.Unsubscribe<ShopPurchaseFailedEvent>(OnPurchaseFailed);
            SystemEventBus.Unsubscribe<ShopReplaceRequiredEvent>(OnReplaceRequired);
            SystemEventBus.Unsubscribe<ShopReplaceClosedEvent>(OnReplaceClosed);
            SystemEventBus.Unsubscribe<ShopRerolledEvent>(OnRerolled);
            SystemEventBus.Unsubscribe<ShopClosedEvent>(OnClosed);
        }

        private void OnDestroy()
        {
            _noticeCts?.Cancel();
            _noticeCts?.Dispose();
        }

        // ================= 이벤트 =================

        private void OnOpened(in ShopOpenedEvent e)
        {
            if (_shop == null) Utils.LogWarning("[ShopPopup] ShopNodeHandler가 연결되지 않았습니다 (BattleUIBinder의 상점 칸에서 Init 연결 필요).");
            SetReplaceVisible(false);
            Refresh();
            _root.SetActive(true);
            SetHudHidden(true);
        }

        private void OnPurchased(in ShopPurchasedEvent e) => Refresh();

        private void OnRerolled(in ShopRerolledEvent e) => Refresh();   // 굴림 연출이 생기면 여기서

        private void OnPurchaseFailed(in ShopPurchaseFailedEvent e)
        {
            string message = MessageFor(e.Error);
            if (message != null) ShowNotice(message);
            Refresh();
        }

        private void OnReplaceRequired(in ShopReplaceRequiredEvent e)
        {
            if (_replacePanel == null)
            {
                // 교체 창이 아직 없으면 취소하고 안내만
                Utils.LogWarning("[ShopPopup] 교체 창이 연결되지 않아 구매를 취소합니다.");
                Flow?.TryCancelReplace();
                ShowNotice("주사위 칸이 가득 찼습니다.");
                return;
            }
            BindReplaceSlots();
            SetReplaceVisible(true);
            Refresh();
        }

        private void OnReplaceClosed(in ShopReplaceClosedEvent e)
        {
            SetReplaceVisible(false);
            Refresh();
        }

        private void OnClosed(in ShopClosedEvent e)
        {
            SetReplaceVisible(false);
            _root.SetActive(false);
            SetHudHidden(false);
        }

        /// <summary>
        /// HUD를 SetActive로 끄면 HUD 스크립트가 구독을 풀어 상점에서 바뀐 Dopa·HP를 놓친다.
        /// 그래서 CanvasGroup으로 투명하게 하고 클릭만 막는다 (없으면 붙인다).
        /// </summary>
        private void SetHudHidden(bool hidden)
        {
            if (_hideWhileOpen == null) return;
            foreach (GameObject hud in _hideWhileOpen)
            {
                if (hud == null) continue;
                CanvasGroup group = hud.GetComponent<CanvasGroup>();
                if (group == null)
                {
                    if (!hidden) continue;   // 숨긴 적이 없으면 붙일 필요도 없다
                    group = hud.AddComponent<CanvasGroup>();
                }
                group.alpha = hidden ? 0f : 1f;
                group.blocksRaycasts = !hidden;
                group.interactable = !hidden;
            }
        }

        // ================= 입력 =================

        private void OnCardClicked(int index)
        {
            if (Flow == null || IsReplacing) return;
            Flow.TryBuy(index, out _);   // 결과는 이벤트로 온다
        }

        private void OnReroll()
        {
            if (Flow == null || IsReplacing) return;
            Flow.TryReroll(out _);
        }

        private void OnLeave()
        {
            if (Flow == null || IsReplacing) return;
            if (_leaveButton != null) _leaveButton.interactable = false;   // 연타 방지 (닫히지 않으면 Refresh가 되돌림)
            if (!Flow.TryLeave()) Refresh();
        }

        private void OnReplaceSlotClicked(int slot)
        {
            if (!IsReplacing) return;
            if (_discardConfirmPanel == null) { ConfirmReplace(slot); return; }

            _pendingDiscardSlot = slot;
            if (_discardConfirmLabel != null)
            {
                DiceData dice = Data.Run.HasRun ? GameData.GetDice(Data.Run.Current.GetDiceId(slot)) : null;
                _discardConfirmLabel.SetTextFormat(_discardConfirmFormat, dice != null ? dice.name : "주사위");
            }
            _discardConfirmPanel.SetActive(true);
        }

        private void OnDiscardYes()
        {
            int slot = _pendingDiscardSlot;
            CloseDiscardConfirm();
            if (slot >= 0) ConfirmReplace(slot);
        }

        private void OnDiscardNo() => CloseDiscardConfirm();

        private void OnReplaceBack()
        {
            CloseDiscardConfirm();
            Flow?.TryCancelReplace();   // → ShopReplaceClosedEvent → 창 닫힘
        }

        private void ConfirmReplace(int slot)
        {
            if (Flow == null) return;
            if (!Flow.TryConfirmReplace(slot, out ShopError error))
                Utils.LogWarning($"[ShopPopup] 교체 실패: {error}");   // 실패 안내는 ShopPurchaseFailedEvent로
        }

        // ================= 그리기 =================

        private void Refresh()
        {
            RunState run = Data.Run.HasRun ? Data.Run.Current : null;
            int count = run != null ? run.ShopItems.Count : 0;
            bool locked = IsReplacing;

            for (int i = 0; i < _cards.Length; i++)
            {
                bool used = i < count;
                _cards[i].gameObject.SetActive(used);
                if (!used) continue;

                ShopItem item = run.ShopItems[i];
                BuyResult state = ShopGenerator.CanBuy(run, i);
                _cards[i].Bind(item, IconFor(item), state);
                _cards[i].SetLocked(locked, state);
            }

            if (_dopaLabel != null) _dopaLabel.SetTextFormat(_dopaFormat, run != null ? run.Gold : 0);

            int cost = run != null ? ShopGenerator.RerollCost(run) : 0;
            if (_rerollCostLabel != null) _rerollCostLabel.SetTextFormat(_rerollCostFormat, cost);
            // Dopa 부족이어도 눌러 볼 수 있게 둔다 (누르면 안내). 교체 중에는 잠근다
            if (_rerollButton != null) _rerollButton.interactable = Flow != null && !locked && run != null && run.HasShopItems;
            if (_leaveButton != null) _leaveButton.interactable = Flow != null && !locked;
        }

        private void BindReplaceSlots()
        {
            RunState run = Data.Run.HasRun ? Data.Run.Current : null;
            if (_replaceSlotButtons == null) return;

            for (int i = 0; i < _replaceSlotButtons.Length; i++)
            {
                Button button = _replaceSlotButtons[i];
                if (button == null) continue;

                bool open = run != null && i < run.SlotCount;
                button.gameObject.SetActive(open);
                if (!open) continue;

                bool filled = !run.IsSlotEmpty(i);
                button.interactable = filled;
                Image icon = _replaceSlotIcons != null && i < _replaceSlotIcons.Length ? _replaceSlotIcons[i] : null;
                if (icon != null)
                {
                    icon.sprite = filled && _diceIcons != null ? _diceIcons.Get(run.GetDiceId(i)) : null;
                    icon.enabled = icon.sprite != null;
                }
            }
        }

        private void SetReplaceVisible(bool visible)
        {
            if (_replacePanel != null) _replacePanel.SetActive(visible);
            CloseDiscardConfirm();
        }

        private void CloseDiscardConfirm()
        {
            _pendingDiscardSlot = -1;
            if (_discardConfirmPanel != null) _discardConfirmPanel.SetActive(false);
        }

        private Sprite IconFor(ShopItem item)
        {
            if (item == null) return null;
            if (item.IsDice) return _diceIcons != null ? _diceIcons.Get(item.Offer.diceId) : null;
            RewardData reward = item.Reward;
            if (reward == null || _typeIcons == null) return null;
            int t = (int)reward.type;
            return t >= 0 && t < _typeIcons.Length ? _typeIcons[t].Get(reward.grade) : null;
        }

        // ================= 안내 =================

        private static string MessageFor(ShopError error)
        {
            switch (error)
            {
                case ShopError.NotEnoughGold: return "Dopa가 부족합니다.";
                case ShopError.SoldOut: return "이미 구매한 물건입니다.";
                case ShopError.NotUseful: return "지금은 효과가 없습니다.";
                case ShopError.InventoryLocked: return "지금은 주사위를 바꿀 수 없습니다.";
                case ShopError.InvalidReplaceSlot: return "버릴 주사위를 골라 주세요.";
                case ShopError.WrongPhase: return null;   // 연타 등. 안내하지 않음
                default: return "구매할 수 없습니다.";
            }
        }

        private void ShowNotice(string message)
        {
            if (_noticeLabel == null) return;
            _noticeCts?.Cancel();
            _noticeCts?.Dispose();
            _noticeCts = CancellationTokenSource.CreateLinkedTokenSource(this.GetCancellationTokenOnDestroy());
            HideNoticeLaterAsync(message, _noticeCts.Token).Forget();
        }

        private async UniTaskVoid HideNoticeLaterAsync(string message, CancellationToken ct)
        {
            _noticeLabel.text = message;
            _noticeLabel.gameObject.SetActive(true);
            // 배속과 상관없이 같은 시간 보이게 (실제 시간 기준)
            bool canceled = await UniTask.Delay(TimeSpan.FromSeconds(_noticeSeconds), DelayType.Realtime, cancellationToken: ct)
                                         .SuppressCancellationThrow();
            if (!canceled && _noticeLabel != null) _noticeLabel.gameObject.SetActive(false);
        }

#if UNITY_EDITOR
        // 인스펙터에서 각 칸에 종류 이름이 보이도록 (Element 0 → "Dice (비워 둠)")
        private void OnValidate()
        {
            if (_typeIcons == null) return;
            string[] names = Enum.GetNames(typeof(RewardType));
            for (int i = 0; i < _typeIcons.Length; i++)
                _typeIcons[i].label = i < names.Length ? (i == 0 ? names[i] + " (비워 둠)" : names[i]) : "(안 씀)";
        }
#endif
    }
}
