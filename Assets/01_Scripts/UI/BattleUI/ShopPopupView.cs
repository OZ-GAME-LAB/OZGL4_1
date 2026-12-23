using System;
using System.Collections.Generic;
using System.Threading;
using Core;
using Cysharp.Text;
using Cysharp.Threading.Tasks;
using Data;
using DG.Tweening;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Events;
using DiceHero.GameSystem.Shop;
using DiceHero.UI.Common;
using TMPro;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;

namespace DiceHero.UI.Battle
{
    /// <summary>
    /// 상점 화면.
    ///  1) ShopOpenedEvent → Data.Run.Current.ShopItems로 카드 6장을 그리고 Root를 켠다 (이어 하기도 같은 진열)
    ///  2) 카드 클릭 → (구매 확인 팝업 [예] →) ShopFlow.TryBuy. 결과는 ShopPurchasedEvent(갱신) / ShopPurchaseFailedEvent(안내)로 온다
    ///  3) 주사위인데 슬롯이 꽉 참 → ShopReplaceRequiredEvent → 보상 화면과 같은 버리기 팝업(DiscardPopupView)
    ///     [예] = TryConfirmReplace(칸), [다시 고르기] = TryCancelReplace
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
        [Tooltip("다시 굴리기 비용 표시. 예: \"25DP\"")]
        [SerializeField] private TMP_Text _rerollCostLabel;
        [SerializeField] private string _rerollPriceFormat = "{0} DP";
        [Tooltip("DP가 모자랄 때 비용 글자 색 (카드 가격과 같은 빨간색)")]
        [SerializeField] private Color _notEnoughCostColor = new Color32(0xE0, 0x4A, 0x4A, 0xFF);

        [Header("보유 Dopa (선택 사항)")]
        [SerializeField] private TMP_Text _dopaLabel;
        [SerializeField] private string _dopaFormat = "{0} DP";

        [Header("체력 (선택 사항)")]
        [Tooltip("현재 HP 글자. 구매(회복·최대 HP)하면 바로 갱신된다.")]
        [SerializeField] private TMP_Text _hpLabel;
        [SerializeField] private string _currentHpFormat = "{0}";
        [Tooltip("최대 HP 글자")]
        [SerializeField] private TMP_Text _maxHpLabel;
        [SerializeField] private string _maxHpFormat = "{0}";

        [Header("상점 주인 대사 (안내 문구도 여기에 나온다)")]
        [Tooltip("Merchant/Chat/Chat_Text. 대사는 다음 대사가 나올 때까지 그대로 둔다.")]
        [FormerlySerializedAs("_noticeLabel")]
        [SerializeField] private TMP_Text _merchantLabel;
        [Tooltip("대사가 바뀔 때 톡 튀게 할 말풍선 (Merchant/Chat). 비우면 글자만 튄다.")]
        [SerializeField] private RectTransform _merchantBubble;
        [Tooltip("켜면 대사가 한 글자씩 나온다 (타자 효과). 끄면 한 번에 나온다.")]
        [SerializeField] private bool _typewriter = true;
        [Tooltip("타자 효과 속도 (초당 글자 수). 배속과 상관없이 같은 속도.")]
        [SerializeField, Min(1f)] private float _charsPerSecond = 30f;
        // 대사 문장은 구글 시트 Story 탭 (Type = ShopEnter / ShopBuy / ShopNotEnough / ShopSoldOut / ShopNotUseful / ShopReroll)
        // 같은 Type이 여러 줄이면 무작위 한 줄 (바로 전 대사는 피함). 빠지면 Import 때 DataValidator가 경고

        [Header("구매 확인 팝업 (선택 사항, 비우면 누르는 즉시 구매)")]
        [SerializeField] private GameObject _buyConfirmPanel;
        [SerializeField] private TMP_Text _buyConfirmLabel;
        [Tooltip("{0} = 품목 이름 + 을/를 (받침 보고 자동), {1} = 가격. Enter로 줄바꿈 (\\n이라고 적어도 줄바꿈).")]
        [SerializeField, TextArea(2, 4)] private string _buyConfirmFormat = "{0} {1}DP에\n구매하시겠습니까?";
        [SerializeField] private Button _buyYesButton;
        [SerializeField] private Button _buyNoButton;

        [Header("버리기 팝업 (주사위를 샀는데 슬롯이 꽉 찼을 때)")]
        [Tooltip("보상 화면과 같은 Canvas/L3_Popup/Discard_Confirm. 비워 두면 구매를 취소하고 안내만 한다.")]
        [SerializeField] private DiscardPopupView _discard;

        [Header("상점이 열려 있는 동안 숨길 HUD (선택 사항)")]
        [Tooltip("끄지 않고 투명하게 + 클릭 막기만 한다 (HUD 스크립트가 이벤트를 계속 받도록). 위쪽 HUD(설정 버튼 등)는 넣지 않는다.")]
        [SerializeField] private GameObject[] _hideWhileOpen;

        // 연출 기본값은 전투 화면(민서님 ActionCardsPanel·선공 마크·TotalView)과 같게 맞춰 둠 → 통일감
        [Header("카드 등장 연출 (상점 열림·다시 굴리기, 행동 카드와 같은 값)")]
        [Tooltip("시작 위치: 제자리보다 이만큼 아래에서 올라온다 (640×360 기준 px)")]
        [SerializeField] private float _enterOffset = 220f;
        [SerializeField, Min(0.05f)] private float _enterDuration = 0.35f;
        [Tooltip("카드 사이 시간 차 (초). 클수록 물결이 느리게 퍼진다.")]
        [SerializeField, Min(0f)] private float _enterStagger = 0.08f;
        [Tooltip("도착할 때 튀어 오르는 정도. 0이면 튕김 없이 멈춘다.")]
        [SerializeField, Min(0f)] private float _enterOvershoot = 1.4f;

        [Header("마우스 올림 연출 (살 수 있는 카드만)")]
        [Tooltip("올라오는 높이 (640×360 기준 px, 정수 권장)")]
        [SerializeField, Min(0f)] private float _hoverLift = 4f;
        [SerializeField, Min(0.01f)] private float _hoverUpSeconds = 0.12f;
        [SerializeField, Min(0.01f)] private float _hoverDownSeconds = 0.10f;

        [Header("팝 / 강조 연출")]
        [Tooltip("구매 확인 팝업에서 튀어나오게 할 창 (배경 Blocker 말고 가운데 상자). 비우면 연출 없이 켠다.")]
        [SerializeField] private RectTransform _buyConfirmWindow;
        [SerializeField, Min(0.05f)] private float _popSeconds = 0.25f;
        [Tooltip("구매한 카드와 DP 글자가 커졌다 돌아오는 정도")]
        [SerializeField, Min(0f)] private float _punchScale = 0.25f;
        [SerializeField, Min(0.05f)] private float _punchSeconds = 0.25f;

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
        private string _lastLine;                 // 같은 대사가 연달아 나오지 않게
        private CancellationTokenSource _typeCts; // 타자 효과 진행 중 (새 대사·닫기 때 취소)
        private const int AllCharacters = 99999;  // TMP maxVisibleCharacters 기본값 (전부 보임)
        private static readonly StoryType[] SheetLineTypes =
        {
            StoryType.ShopEnter, StoryType.ShopBuy, StoryType.ShopNotEnough, StoryType.ShopSoldOut, StoryType.ShopNotUseful,
            StoryType.ShopReroll,
        };
        private readonly Dictionary<StoryType, string[]> _sheetLines = new Dictionary<StoryType, string[]>();
        private Color _costColor = Color.white;   // 비용 글자의 원래 색 (Inspector에서 정한 색)
        private int _pendingBuyIndex = -1;        // 구매 확인 팝업에서 묻고 있는 카드

        private Vector2[] _basePositions;         // 그리드가 정한 카드 자리 (등장·들어 올림의 기준)
        private Tween[] _liftTweens;
        private int _hoverIndex = -1;             // 마우스가 올라가 있는 카드 (-1 = 없음)
        private Sequence _enterSeq;
        private bool _entering;                   // 등장 중에는 클릭·들어 올림을 받지 않는다
        private LayoutGroup _grid;                // 카드 그리드 (상점이 열려 있는 동안 끈다)

        private ButtonLift _rerollLift;           // [다시 굴리기] 마우스 올림 (카드와 같은 값)
        private ButtonLift _leaveLift;            // [나가기] 마우스 올림
        private bool _rerollEntering;             // [다시 굴리기]도 등장 연출 중 (등장 트윈이 위치를 맡음)

        /// <summary>
        /// 그리드 밖 버튼(Root 바로 아래)의 마우스 올림. 프리팹에 놓인 자리를 기준으로 위아래로만 움직인다.
        /// 올릴지 말지는 ShopPopupView.RefreshButtonLifts가 정한다.
        /// </summary>
        private sealed class ButtonLift
        {
            public readonly Button Button;
            public readonly RectTransform Rect;
            public readonly Vector2 Base;
            public bool Hover;
            private Tween _tween;

            public ButtonLift(Button button, Action onHoverChanged)
            {
                Button = button;
                Rect = (RectTransform)button.transform;
                Base = Rect.anchoredPosition;
                if (!button.TryGetComponent(out PointerHoverRelay relay))
                    relay = button.gameObject.AddComponent<PointerHoverRelay>();
                relay.HoverChanged += on => { Hover = on; onHoverChanged(); };
            }

            public void MoveTo(bool up, float lift, float upSeconds, float downSeconds, GameObject link)
            {
                Vector2 target = Base + Vector2.up * (up ? lift : 0f);
                if (Rect.anchoredPosition == target && (_tween == null || !_tween.IsActive())) return;
                KillTween();
                SetHoverPadding(Rect, up ? lift : 0f);
                _tween = Rect.DOAnchorPos(target, up ? upSeconds : downSeconds)
                    .SetEase(Ease.OutQuad).SetUpdate(true).SetLink(link);
            }

            public void KillTween()
            {
                if (_tween != null && _tween.IsActive()) _tween.Kill();
                _tween = null;
                SetHoverPadding(Rect, 0f);
            }

            /// <summary>상점을 닫을 때: 마우스 상태를 지우고 제자리로 (꺼지는 동안에는 PointerExit가 오지 않을 수 있다).</summary>
            public void Reset()
            {
                Hover = false;
                KillTween();
                Rect.anchoredPosition = Base;
            }
        }

        private ShopFlow Flow => _shop != null ? _shop.Flow : null;
        private bool IsReplacing => Flow != null && Flow.Phase == ShopPhase.ChoosingReplace;
        private bool IsConfirmingBuy => _pendingBuyIndex >= 0;
        private bool IsBusy => IsReplacing || IsConfirmingBuy;   // 팝업이 떠 있어 카드·버튼을 막아야 하는 상태

        /// <summary>상점 노드 처리기(ShopNodeHandler)를 가진 쪽(BattleUIBinder)이 넘겨 준다.</summary>
        public void Init(ShopNodeHandler shop) => _shop = shop;

        private void Awake()
        {
            _basePositions = new Vector2[_cards.Length];
            _liftTweens = new Tween[_cards.Length];
            for (int i = 0; i < _cards.Length; i++)
            {
                _cards[i].Init(i, OnCardClicked);

                // 마우스 들어옴/나감 알림 (프리팹에 없으면 여기서 붙인다, 행동 카드와 같은 방식)
                if (!_cards[i].TryGetComponent(out PointerHoverRelay relay))
                    relay = _cards[i].gameObject.AddComponent<PointerHoverRelay>();
                int index = i;
                relay.HoverChanged += on => OnCardHover(index, on);
            }
            if (_leaveButton == null || _rerollButton == null)
                Utils.LogError("[ShopPopup] [상점 떠나기] / [운명을 다시 굴리기] 버튼 연결이 비어 있습니다.");

            // ?. 는 Unity의 null 검사를 건너뛰므로 쓰지 않는다
            if (_leaveButton != null)
            {
                _leaveButton.onClick.AddListener(OnLeave);
                _leaveLift = new ButtonLift(_leaveButton, RefreshButtonLifts);
            }
            if (_rerollButton != null)
            {
                _rerollButton.onClick.AddListener(OnReroll);
                _rerollLift = new ButtonLift(_rerollButton, RefreshButtonLifts);
            }
            if (_rerollCostLabel != null) _costColor = _rerollCostLabel.color;
            if (_buyYesButton != null) _buyYesButton.onClick.AddListener(OnBuyYes);
            if (_buyNoButton != null) _buyNoButton.onClick.AddListener(OnBuyNo);

            _root.SetActive(false);
            if (_buyConfirmPanel != null) _buyConfirmPanel.SetActive(false);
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

        // ================= 이벤트 =================

        private void OnOpened(in ShopOpenedEvent e)
        {
            if (_shop == null) Utils.LogWarning("[ShopPopup] ShopNodeHandler가 연결되지 않았습니다 (BattleUIBinder의 상점 칸에서 Init 연결 필요).");
            CloseDiscard();
            CloseBuyConfirm();
            Refresh();
            _root.SetActive(true);
            SetHudHidden(true);
            SetPlayerVisible(false);
            PlayEnter(withReroll: true);   // [다시 굴리기]도 마지막 순번으로 올라온다
            LoadSheetLines();   // 상점에 들어올 때마다 시트 대사를 다시 읽는다 (에디터에서 Import한 내용 바로 반영)
            Say(PickLine(StoryType.ShopEnter));
        }

        private void OnPurchased(in ShopPurchasedEvent e)
        {
            Refresh();
            Say(PickLine(StoryType.ShopBuy));
            if (e.ItemIndex >= 0 && e.ItemIndex < _cards.Length) _cards[e.ItemIndex].PlayPunch(_punchScale, _punchSeconds);
            Punch(_dopaLabel);   // 줄어든 DP 강조 (TotalView 합계 강조와 같은 방식)
        }

        private void OnRerolled(in ShopRerolledEvent e)
        {
            Refresh();
            Punch(_dopaLabel);
            PlayEnter(withReroll: true);   // 새 진열과 [다시 굴리기]가 처음 열릴 때처럼 올라온다
            Say(PickLine(StoryType.ShopReroll));   // 시트에 없으면 말풍선은 그대로
        }

        private void OnPurchaseFailed(in ShopPurchaseFailedEvent e)
        {
            // DP 부족·품절·효과 없음은 시트 Story 탭 대사 (시트에 없으면 코드 문구), 그 밖의 드문 오류는 코드 문구
            string message;
            switch (e.Error)
            {
                case ShopError.NotEnoughGold: message = PickLine(StoryType.ShopNotEnough) ?? MessageFor(e.Error); break;
                case ShopError.SoldOut: message = PickLine(StoryType.ShopSoldOut) ?? MessageFor(e.Error); break;
                case ShopError.NotUseful: message = PickLine(StoryType.ShopNotUseful) ?? MessageFor(e.Error); break;
                default: message = MessageFor(e.Error); break;
            }
            if (message != null) Say(message);
            Refresh();
        }

        private void OnReplaceRequired(in ShopReplaceRequiredEvent e)
        {
            if (_discard == null || _shop == null || _shop.Inventory == null)
            {
                // 버리기 팝업이 연결되지 않았으면 취소하고 안내만
                Utils.LogWarning("[ShopPopup] 버리기 팝업(Discard) 연결이 비어 있어 구매를 취소합니다.");
                Flow?.TryCancelReplace();
                Say("주사위 칸이 가득 찼구먼.");
                return;
            }
            Refresh();   // 카드·버튼 잠금
            _discard.Open(_shop.Inventory, TryReplace, OnDiscardCancelled);
        }

        // 교체가 끝나거나 취소되면 ShopFlow가 보낸다 → 팝업 닫기
        private void OnReplaceClosed(in ShopReplaceClosedEvent e)
        {
            CloseDiscard();
            Refresh();
        }

        private void OnClosed(in ShopClosedEvent e)
        {
            CloseDiscard();
            CloseBuyConfirm();
            StopCardFx();
            StopTyping();
            _root.SetActive(false);
            SetHudHidden(false);
            SetPlayerVisible(true);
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

        /// <summary>전투 무대의 플레이어 캐릭터를 켜고 끈다. 몬스터는 BattleStage가 상점 노드에 들어올 때 스스로 숨긴다.</summary>
        private static void SetPlayerVisible(bool visible)
        {
            BattleStage stage = BattleStage.Current;   // 씬에 없으면 null
            if (stage != null && stage.Player != null) stage.Player.SetActive(visible);
        }

        // ================= 입력 =================

        private void OnCardClicked(int index)
        {
            if (Flow == null || IsBusy || _entering) return;   // 올라오는 중인 카드는 잘못 누르기 쉬워서 막는다

            // 확인 팝업이 없거나, 어차피 살 수 없는 품목(DP 부족·품절·효과 없음)이면 묻지 않고 바로 시도 → 실패 안내
            RunState run = Data.Run.HasRun ? Data.Run.Current : null;
            if (_buyConfirmPanel == null || run == null || ShopGenerator.CanBuy(run, index) != BuyResult.Ok)
            {
                Flow.TryBuy(index, out _);   // 결과는 이벤트로 온다
                return;
            }
            OpenBuyConfirm(run, index);
        }

        private void OpenBuyConfirm(RunState run, int index)
        {
            _pendingBuyIndex = index;
            if (_buyConfirmLabel != null)
            {
                ShopItem item = run.ShopItems[index];
                // Inspector에 \n을 글자로 적은 경우도 줄바꿈으로 (Windows에서 Enter로 들어간 \r은 빼서 빈 줄이 안 생기게)
                string format = _buyConfirmFormat.Replace("\\n", "\n").Replace("\r", "");
                _buyConfirmLabel.SetTextFormat(format, WithObjectParticle(ItemName(item)), item.Price);
            }
            _buyConfirmPanel.SetActive(true);
            if (_buyConfirmWindow != null)
            {
                // 선공 마크·배너와 같은 팝 등장
                _buyConfirmWindow.DOKill(true);
                _buyConfirmWindow.localScale = Vector3.zero;
                _buyConfirmWindow.DOScale(1f, _popSeconds).SetEase(Ease.OutBack).SetUpdate(true).SetLink(gameObject);
            }
            // 카드·버튼은 잠그지 않는다 (흐려지지 않게). 클릭은 팝업의 Blocker가 막고, 입력 처리도 IsBusy로 한 번 더 막는다
        }

        private void OnBuyYes()
        {
            int index = _pendingBuyIndex;
            CloseBuyConfirm();
            if (index >= 0 && Flow != null) Flow.TryBuy(index, out _);   // 슬롯이 꽉 찬 주사위면 이어서 버리기 팝업
            Refresh();
        }

        private void OnBuyNo()
        {
            CloseBuyConfirm();
            Refresh();
        }

        private void CloseBuyConfirm()
        {
            _pendingBuyIndex = -1;
            if (_buyConfirmWindow != null)
            {
                _buyConfirmWindow.DOKill();
                _buyConfirmWindow.localScale = Vector3.one;
            }
            if (_buyConfirmPanel != null) _buyConfirmPanel.SetActive(false);
        }

        private static string ItemName(ShopItem item)
        {
            if (item == null) return "?";
            if (item.Dice != null) return item.Dice.name;
            return item.Reward != null ? item.Reward.name : "?";
        }

        /// <summary>이름 끝 글자 받침을 보고 "을"/"를"을 붙인다. 한글이 아니면 "을(를)".</summary>
        private static string WithObjectParticle(string name)
        {
            if (string.IsNullOrEmpty(name)) return name;
            char last = name[name.Length - 1];
            if (last < '가' || last > '힣') return name + "을(를)";
            bool hasFinal = (last - '가') % 28 != 0;
            return name + (hasFinal ? "을" : "를");
        }

        private void OnReroll()
        {
            // 품목이 올라오는 중에는 누르지 못하게 (버튼은 흐리게 만들지 않고 입력만 막는다)
            if (Flow == null || IsBusy || _entering) return;
            Flow.TryReroll(out _);
        }

        private void OnLeave()
        {
            if (Flow == null || IsBusy) return;
            if (_leaveButton != null) _leaveButton.interactable = false;   // 연타 방지 (닫히지 않으면 Refresh가 되돌림)
            if (!Flow.TryLeave()) Refresh();
        }

        /// <summary>버리기 팝업에서 [예]. 성공하면 ShopReplaceClosedEvent로 팝업이 닫힌다. 실패하면 팝업이 다시 고르게 한다.</summary>
        private bool TryReplace(int slot)
        {
            if (Flow == null) return false;
            if (Flow.TryConfirmReplace(slot, out ShopError error)) return true;
            Utils.LogWarning($"[ShopPopup] 교체 실패: {error}");   // 실패 안내는 ShopPurchaseFailedEvent로
            return false;
        }

        /// <summary>버리기 팝업에서 [다시 고르기]. 팝업은 스스로 닫혔고, 구매를 취소해 상점으로 돌아간다.</summary>
        private void OnDiscardCancelled() => Flow?.TryCancelReplace();

        private void CloseDiscard()
        {
            if (_discard != null && _discard.IsOpen) _discard.Close();
        }

        // ================= 그리기 =================

        private void Refresh()
        {
            RunState run = Data.Run.HasRun ? Data.Run.Current : null;
            int count = run != null ? run.ShopItems.Count : 0;
            bool locked = IsReplacing;   // 버리기 팝업 중에만 잠근다. 구매 확인 중에는 그대로 둔다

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
            if (_hpLabel != null) _hpLabel.SetTextFormat(_currentHpFormat, run != null ? run.Hp : 0);
            if (_maxHpLabel != null) _maxHpLabel.SetTextFormat(_maxHpFormat, run != null ? run.MaxHp : 0);

            int cost = run != null ? ShopGenerator.RerollCost(run) : 0;
            if (_rerollCostLabel != null)
            {
                _rerollCostLabel.SetTextFormat(_rerollPriceFormat, cost);
                bool notEnough = run != null && run.Gold < cost;   // 모자라면 비용 글자만 빨갛게 (버튼은 눌러서 안내를 볼 수 있게 둔다)
                _rerollCostLabel.color = notEnough ? _notEnoughCostColor : _costColor;
            }
            // Dopa 부족이어도 눌러 볼 수 있게 둔다 (누르면 안내). 교체 중에는 잠근다
            if (_rerollButton != null) _rerollButton.interactable = Flow != null && !locked && run != null && run.HasShopItems;
            if (_leaveButton != null) _leaveButton.interactable = Flow != null && !locked;

            // 산 카드(품절)·잠긴 카드는 들어 올린 채로 두지 않는다
            if (!_entering && _hoverIndex >= 0) RefreshLift(_hoverIndex);
            RefreshButtonLifts();
        }

        // ================= 연출 =================

        /// <summary>
        /// 보이는 카드가 아래에서 물결처럼 올라온다 (ActionCardsPanel.PlayEnter와 같은 방식).
        /// withReroll = true면 [다시 굴리기]도 마지막 순번으로 같이 올라온다.
        /// (지금은 상점이 열릴 때와 다시 굴린 직후 모두 true)
        /// </summary>
        private void PlayEnter(bool withReroll)
        {
            KillEnter();
            KillLiftTweens();

            // 카드는 그리드(Layout Group) 안에 있어서, 방금 켠 화면은 아직 자리가 계산되지 않았을 수 있다 → 먼저 계산
            if (_cards.Length > 0 && _cards[0].Rect.parent is RectTransform gridRect)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(gridRect);
                // 자리 계산이 끝나면 그리드를 끈다: 켜 두면 스크립트가 카드를 움직일 때마다 레이아웃이 제자리로 되돌려
                // 등장·들어 올림이 보이지 않는다. 상점이 열려 있는 동안 꺼 두고, 닫을 때·다음 등장 때 KillEnter에서 다시 켠다
                _grid = gridRect.GetComponent<LayoutGroup>();
                if (_grid != null) _grid.enabled = false;
            }

            _entering = true;
            _rerollEntering = withReroll && _rerollLift != null;
            if (_rerollEntering) _rerollLift.KillTween();   // 등장 트윈이 위치를 맡는다
            RefreshButtonLifts();                            // 올라오는 동안 [다시 굴리기]는 내려 둔다 (누를 수 없음)
            _enterSeq = DOTween.Sequence().SetUpdate(true).SetLink(gameObject)   // 배속과 상관없이
                .Pause();   // 시작은 다음 프레임에 (PlayEnterNextFrameAsync)
            int order = 0;
            for (int i = 0; i < _cards.Length; i++)
            {
                _cards[i].StopPunch();
                if (!_cards[i].gameObject.activeSelf) continue;

                RectTransform rect = _cards[i].Rect;
                _basePositions[i] = rect.anchoredPosition;
                rect.anchoredPosition = _basePositions[i] + Vector2.down * _enterOffset;
                _enterSeq.Insert(order++ * _enterStagger,
                    rect.DOAnchorPos(_basePositions[i], _enterDuration).SetEase(Ease.OutBack, _enterOvershoot));
            }
            if (_rerollEntering)
            {
                // 마지막 카드 다음 순번으로 같은 방식으로 올라온다
                _rerollLift.Rect.anchoredPosition = _rerollLift.Base + Vector2.down * _enterOffset;
                _enterSeq.Insert(order * _enterStagger,
                    _rerollLift.Rect.DOAnchorPos(_rerollLift.Base, _enterDuration).SetEase(Ease.OutBack, _enterOvershoot));
            }
            _enterSeq.OnComplete(FinishEnter);
            PlayEnterNextFrameAsync(_enterSeq).Forget();
        }

        /// <summary>
        /// 상점이 열리는 프레임은 저장·배경 교체·카드 생성으로 무겁다. 실제 시간 기준 트윈은 그 프레임 시간을
        /// 한 번에 진행시켜 등장이 순식간에 끝나 버리므로, 다음 프레임이 끝날 때 재생을 시작한다.
        /// </summary>
        private async UniTaskVoid PlayEnterNextFrameAsync(Sequence seq)
        {
            bool canceled = await UniTask.NextFrame(PlayerLoopTiming.PostLateUpdate, this.GetCancellationTokenOnDestroy())
                                         .SuppressCancellationThrow();
            // 기다리는 동안 닫히거나 다시 굴려 새 등장이 시작됐으면 이 시퀀스는 버린다
            if (canceled || seq != _enterSeq || !seq.IsActive()) return;
            seq.Play();
        }

        private void FinishEnter()
        {
            KillLiftTweens();
            for (int i = 0; i < _cards.Length; i++)
                if (_cards[i].gameObject.activeSelf) _cards[i].Rect.anchoredPosition = _basePositions[i];   // 정확히 제자리 (픽셀 맞춤)
            if (_rerollEntering) _rerollLift.Rect.anchoredPosition = _rerollLift.Base;
            _rerollEntering = false;
            _enterSeq = null;
            _entering = false;
            // 그리드는 다시 켜지 않는다: 켜 두면 들어 올림 트윈으로 카드를 움직일 때마다 레이아웃이 제자리로 되돌린다
            // (상점을 닫을 때·다음 등장 때 KillEnter가 다시 켠다)

            // 등장 중에 마우스를 올려 두었던 카드·[다시 굴리기]는 지금 올린다
            if (_hoverIndex >= 0) RefreshLift(_hoverIndex);
            RefreshButtonLifts();
        }

        /// <summary>
        /// [다시 굴리기]·[나가기] 들어 올림. 카드와 같은 높이·시간. 팝업 중·잠김이면 내린다.
        /// [다시 굴리기]는 품목이 올라오는 동안 누를 수 없으니 내려 두고, 자기 등장 중에는 등장 트윈에 맡긴다.
        /// </summary>
        private void RefreshButtonLifts()
        {
            bool canLift = !IsBusy && _root.activeSelf;
            if (_rerollLift != null && !_rerollEntering)
                _rerollLift.MoveTo(_rerollLift.Hover && canLift && !_entering && _rerollButton.interactable,
                                   _hoverLift, _hoverUpSeconds, _hoverDownSeconds, gameObject);
            if (_leaveLift != null)
                _leaveLift.MoveTo(_leaveLift.Hover && canLift && _leaveButton.interactable,
                                  _hoverLift, _hoverUpSeconds, _hoverDownSeconds, gameObject);
        }

        private void OnCardHover(int index, bool entered)
        {
            if (entered) _hoverIndex = index;
            else if (_hoverIndex == index) _hoverIndex = -1;

            if (_entering || !_root.activeSelf) return;   // 등장 중에는 위치를 건드리지 않는다 (끝날 때 FinishEnter가 반영)
            RefreshLift(index);
        }

        private void RefreshLift(int index)
        {
            if (index < 0 || index >= _cards.Length || !_cards[index].gameObject.activeSelf) return;
            bool up = index == _hoverIndex && _cards[index].CanHover;   // 품절·효과 없음·잠김이면 올리지 않는다
            Vector2 target = _basePositions[index] + Vector2.up * (up ? _hoverLift : 0f);

            Tween t = _liftTweens[index];
            if (t != null && t.IsActive()) t.Kill();
            SetHoverPadding(_cards[index].Rect, up ? _hoverLift : 0f);
            _liftTweens[index] = _cards[index].Rect
                .DOAnchorPos(target, up ? _hoverUpSeconds : _hoverDownSeconds)
                .SetEase(Ease.OutQuad).SetUpdate(true).SetLink(gameObject);
        }

        /// <summary>
        /// 올라가 있는 동안 마우스 인식 범위를 올라간 만큼 아래로 늘린다 (Raycast Padding은 음수가 넓힘, y = 아래쪽).
        /// 늘리지 않으면 아래쪽 끝에 커서를 뒀을 때 올라감 → 벗어남 → 내려옴이 반복돼 떨린다.
        /// </summary>
        private static void SetHoverPadding(RectTransform rect, float lift)
        {
            if (rect.TryGetComponent(out Graphic graphic)) graphic.raycastPadding = new Vector4(0f, -lift, 0f, 0f);
        }

        private void KillLiftTweens()
        {
            if (_liftTweens == null) return;
            for (int i = 0; i < _liftTweens.Length; i++)
            {
                if (_liftTweens[i] != null && _liftTweens[i].IsActive()) _liftTweens[i].Kill();
                _liftTweens[i] = null;
                SetHoverPadding(_cards[i].Rect, 0f);
            }
        }

        private void KillEnter()
        {
            if (_enterSeq != null && _enterSeq.IsActive()) _enterSeq.Kill();
            _enterSeq = null;
            _entering = false;
            if (_rerollEntering && _rerollLift != null) _rerollLift.Rect.anchoredPosition = _rerollLift.Base;   // 등장 도중 끊기면 제자리로
            _rerollEntering = false;
            RestoreGrid();   // 닫을 때 / 다음 등장에서 자리를 다시 계산하기 전에 그리드를 켠다
        }

        private void RestoreGrid()
        {
            if (_grid != null) _grid.enabled = true;
        }

        /// <summary>상점을 닫을 때: 연출을 멈추고 카드를 제자리·원래 크기로 (다음에 열 때 그리드가 다시 자리를 잡는다).</summary>
        private void StopCardFx()
        {
            _hoverIndex = -1;   // 꺼지는 동안에는 PointerExit가 오지 않을 수 있어 직접 정리
            KillEnter();
            KillLiftTweens();
            for (int i = 0; i < _cards.Length; i++) _cards[i].StopPunch();
            // 위치는 되돌리지 않아도 된다: 다음에 열 때 PlayEnter가 그리드를 다시 계산한다
            _rerollLift?.Reset();   // 버튼은 그리드 밖이라 직접 제자리로
            _leaveLift?.Reset();
            if (_dopaLabel != null) { _dopaLabel.transform.DOKill(); _dopaLabel.transform.localScale = Vector3.one; }
        }

        private void Punch(TMP_Text label)
        {
            if (label == null) return;
            label.transform.DOKill(true);
            label.transform.DOPunchScale(Vector3.one * _punchScale, _punchSeconds).SetUpdate(true).SetLink(gameObject);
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

        // ================= 상점 주인 대사 / 안내 =================

        /// <summary>시트 Story 탭에 대사가 없을 때 쓰는 실패 안내 (상점 주인 말투).</summary>
        private static string MessageFor(ShopError error)
        {
            switch (error)
            {
                case ShopError.NotEnoughGold: return "DP가 모자라군.";
                case ShopError.SoldOut: return "그건 이미 팔린 물건이라네.";
                case ShopError.NotUseful: return "지금 자네한텐 쓸모없는 물건일세.";
                case ShopError.InventoryLocked: return "지금은 주사위를 바꿀 수 없다네.";
                case ShopError.InvalidReplaceSlot: return "버릴 주사위를 골라 주게.";
                case ShopError.WrongPhase: return null;   // 연타 등. 안내하지 않음
                default: return "그건 팔 수 없다네.";
            }
        }

        /// <summary>시트 Story 탭의 상점 대사를 종류별로 읽어 둔다. 탭이 없거나 GameData가 준비 전이면 비워 둔다 (입장·구매 대사 없음, 실패 안내는 코드 문구).</summary>
        private void LoadSheetLines()
        {
            _sheetLines.Clear();
            if (!GameData.IsReady) return;
            try
            {
                foreach (StoryType type in SheetLineTypes)
                {
                    List<StoryData> rows = GameData.GetStories(type);
                    if (rows == null || rows.Count == 0) continue;
                    var lines = new string[rows.Count];
                    for (int i = 0; i < rows.Count; i++) lines[i] = rows[i].text;
                    _sheetLines[type] = lines;
                }
            }
            catch (InvalidOperationException)
            {
                // Story 탭이 임포트되지 않음 → 시트 대사 없이 진행
            }
        }

        /// <summary>시트 Story 탭에서 그 종류의 대사 한 줄. 없으면 null (말풍선을 바꾸지 않는다).</summary>
        private string PickLine(StoryType type)
            => _sheetLines.TryGetValue(type, out string[] lines) ? PickLine(lines) : null;

        /// <summary>목록에서 무작위 한 줄 (빈 줄 제외, 바로 전 대사는 가능하면 피함). 목록이 비면 null.</summary>
        private string PickLine(string[] lines)
        {
            if (lines == null || lines.Length == 0) return null;
            int valid = 0;
            for (int i = 0; i < lines.Length; i++) if (!string.IsNullOrWhiteSpace(lines[i])) valid++;
            if (valid == 0) return null;

            string pick = null;
            for (int tries = 0; tries < 8; tries++)
            {
                string s = lines[UnityEngine.Random.Range(0, lines.Length)];
                if (string.IsNullOrWhiteSpace(s)) continue;
                pick = s;
                if (valid == 1 || s != _lastLine) break;
            }
            return pick;
        }

        /// <summary>상점 주인 말풍선에 대사를 띄우고 톡 튀게 한다. 다음 대사가 올 때까지 그대로 둔다.</summary>
        private void Say(string line)
        {
            if (_merchantLabel == null || string.IsNullOrEmpty(line)) return;
            _lastLine = line;
            _merchantLabel.text = line.Replace("\\n", "\n").Replace("\r", "");
            if (!_merchantLabel.gameObject.activeSelf) _merchantLabel.gameObject.SetActive(true);

            // 구매 강조와 같은 펀치 연출
            Transform t = _merchantBubble != null ? _merchantBubble : _merchantLabel.transform;
            t.DOKill(true);
            t.DOPunchScale(Vector3.one * (_punchScale * 0.5f), _punchSeconds).SetUpdate(true).SetLink(gameObject);

            StopTyping();
            if (_typewriter) StartTyping();
        }

        // ================= 타자 효과 (상점 주인 대사) =================

        private void StartTyping()
        {
            _typeCts = CancellationTokenSource.CreateLinkedTokenSource(this.GetCancellationTokenOnDestroy());
            TypeAsync(_typeCts.Token).Forget();
        }

        /// <summary>타자 중이면 멈추고 글자를 전부 보이게 한다 (새 대사·상점 닫기).</summary>
        private void StopTyping()
        {
            if (_typeCts != null)
            {
                _typeCts.Cancel();
                _typeCts.Dispose();
                _typeCts = null;
            }
            if (_merchantLabel != null) _merchantLabel.maxVisibleCharacters = AllCharacters;
        }

        private async UniTaskVoid TypeAsync(CancellationToken ct)
        {
            // 글자 수는 메시를 한 번 만들어야 정확하다 (태그·줄바꿈 제외한 보이는 글자 기준)
            _merchantLabel.maxVisibleCharacters = 0;
            _merchantLabel.ForceMeshUpdate();
            int total = _merchantLabel.textInfo.characterCount;
            if (total <= 0) { _merchantLabel.maxVisibleCharacters = AllCharacters; return; }

            float shown = 0f;
            while (shown < total)
            {
                if (await UniTask.Yield(PlayerLoopTiming.Update, ct).SuppressCancellationThrow()) return;
                // 배속과 상관없이 같은 속도. 상점이 열리는 무거운 프레임에 한 번에 다 나오지 않게 한 프레임 최대 0.05초만 진행
                shown += Mathf.Min(Time.unscaledDeltaTime, 0.05f) * _charsPerSecond;
                _merchantLabel.maxVisibleCharacters = Mathf.Min(total, Mathf.FloorToInt(shown));
            }
            _merchantLabel.maxVisibleCharacters = AllCharacters;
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
