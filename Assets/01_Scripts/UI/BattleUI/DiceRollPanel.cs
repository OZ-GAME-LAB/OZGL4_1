using DiceHero.Core.Events;
using DiceHero.GameSystem.Battle;
using DiceHero.GameSystem.Dice;
using DiceHero.GameSystem.Events;
using DiceHero.GameSystem.Hotkey;
using DiceHero.GameSystem.Inventory;
using DiceHero.UI.Common;
using DiceHero.UI.Events;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DiceHero.UI.Battle
{
    /// <summary>
    /// 아래쪽 조작부: 주사위 슬롯 5칸 + ROLL / STOP 버튼. 턴 규칙(기획서 "턴 진행")을 화면 상태로 옮긴다.
    /// - 슬롯에서 주사위를 하나 고르면 ROLL이 켜진다. 주사위는 하나씩, 한 턴에 최대 3번 굴린다 (3번 뒤에는 남은 주사위와 ROLL 비활성화).
    /// - STOP은 한 번 이상 굴린 뒤에만 켜진다.
    /// - 굴림 연출이 끝날 때까지 ROLL/STOP/슬롯은 잠긴다.
    /// - "내 맘대로" 주사위는 ROLL을 누르면 눈 선택 팝업을 먼저 띄운다.
    /// 입력은 UIEventBus 명령 이벤트로만 내보낸다 (BattleFlow를 직접 알지 못함).
    /// - 주사위를 끌어 다른 칸에 놓으면 두 칸의 위치가 바뀐다 (빈칸이면 옮겨진다). 전투 중에는 그 턴에 아직 굴리지 않았을 때만 가능.
    /// - 단축키 선택은 주사위를 고르면 [굴리기]로, 굴림이 끝나면 다음에 쓸 수 있는 주사위(없으면 [멈추기])로 저절로 넘어간다.
    /// </summary>
    public sealed class DiceRollPanel : MonoBehaviour, IDiceSlotDragHandler
    {
        private const int MinRollsBeforeStop = 1;       // 기획서: STOP은 한 번 이상 굴린 뒤에만
        private const float AnimationFailsafe = 4f;     // 굴림 연출 오브젝트가 없을 때를 대비한 안전장치(초)

        [SerializeField] private DiceSlotView[] _slotViews;   // 5칸 (최대 슬롯 수)
        [SerializeField] private Button _rollButton;
        [SerializeField] private Button _stopButton;
        [SerializeField] private ChooseValuePopup _choosePopup;
        [SerializeField] private DiceIconLibrary _icons;

        private DiceInventory _inventory;

        /// <summary>지금 연결된 인벤토리 (보상·상점의 주사위 교체 팝업이 칸 목록을 읽는다). Init 전에는 null.</summary>
        public DiceInventory Inventory => _inventory;
        private BattlePhase _phase = BattlePhase.Idle;
        private int _rollCount;
        private int _lastClickIndex = -1;    // 더블클릭 판정
        private float _lastClickTime;
        private const float DoubleClickSeconds = 0.35f;
        private bool _stopped, _animating;
        private float _animatingUntil;
        private int _selected = -1;
        private bool _focusPending;     // 앞에 뜬 창(스테이지 안내 등) 때문에 미뤄 둔 선택. 창이 닫히면 잡는다
        private bool _showFocus;        // 전투의 첫 선택: 키를 누르지 않았어도 테두리를 보여 준다
        private int _lastRolled = -1;   // 이번 턴에 마지막으로 굴린 칸 (다음 선택을 그 옆에서 찾는다)
        private uint _usedMask;

        // 드래그 앤 드롭: 끄는 동안 마우스를 따라다니는 그림은 처음 끌 때 한 번만 만든다
        private int _dragFrom = -1;
        private RectTransform _ghost;
        private Image _ghostImage;
        private RectTransform _ghostRoot;
        private Camera _ghostCam;

        /// <summary>전투 화면을 여는 쪽이 현재 런의 인벤토리를 넘겨 준다.</summary>
        public void Init(DiceInventory inventory)
        {
            _inventory = inventory;
            Refresh();
            if (_phase == BattlePhase.Rolling) FocusNext();
        }

        private void Awake()
        {
            for (int i = 0; i < _slotViews.Length; i++)
            {
                _slotViews[i].Init(i, OnSlotClicked);
                _slotViews[i].SetDragHandler(this);
            }
            _rollButton.onClick.AddListener(OnRollClicked);
            _stopButton.onClick.AddListener(OnStopClicked);
        }

        private void OnEnable()
        {
            SystemEventBus.Subscribe<BattleStartedEvent>(OnBattleStarted);
            SystemEventBus.Subscribe<BattlePhaseChangedEvent>(OnPhaseChanged);
            SystemEventBus.Subscribe<DiceRolledEvent>(OnDiceRolled);
            SystemEventBus.Subscribe<RollStoppedEvent>(OnRollStopped);
            SystemEventBus.Subscribe<InventoryChangedEvent>(OnInventoryChanged);
            UIEventBus.Subscribe<RollAnimationFinishedEvent>(OnRollAnimationFinished);
            Refresh();
        }

        private void OnDisable()
        {
            CancelDrag();
            SystemEventBus.Unsubscribe<BattleStartedEvent>(OnBattleStarted);
            SystemEventBus.Unsubscribe<BattlePhaseChangedEvent>(OnPhaseChanged);
            SystemEventBus.Unsubscribe<DiceRolledEvent>(OnDiceRolled);
            SystemEventBus.Unsubscribe<RollStoppedEvent>(OnRollStopped);
            SystemEventBus.Unsubscribe<InventoryChangedEvent>(OnInventoryChanged);
            UIEventBus.Unsubscribe<RollAnimationFinishedEvent>(OnRollAnimationFinished);
        }

        private void Update()
        {
            if (_animating && Time.unscaledTime >= _animatingUntil)   // 굴림 연출 완료 이벤트가 오지 않아도 영원히 잠기지 않게
            {
                _animating = false;
                Refresh();
                FocusNext();
            }
            else if (_focusPending) FocusNext();
        }

        // ================= 시스템 이벤트 =================

        private void OnBattleStarted(in BattleStartedEvent e)
        {
            _phase = BattlePhase.Idle;
            ResetTurn();
            _showFocus = true;
            Refresh();
        }

        private void OnPhaseChanged(in BattlePhaseChangedEvent e)
        {
            _phase = e.Phase;
            if (e.Phase is BattlePhase.Rolling or BattlePhase.Ended) ResetTurn();   // 새 턴·전투 끝: 굴린 횟수·사용한 주사위 초기화 (상점에서 주사위 칸이 어둡게 남지 않게)
            Refresh();
            if (e.Phase == BattlePhase.Rolling) FocusNext();
        }

        private void OnDiceRolled(in DiceRolledEvent e)
        {
            if (!e.IsPlayer) return;

            if (!e.Batch.IsBonusRoll) _rollCount++;   // 무한 주사위의 추가 굴림은 횟수에 넣지 않는다 (RMS)
            _lastRolled = e.Batch.R0.SlotIndex;
            _usedMask |= 1u << e.Batch.R0.SlotIndex;   // 한 번에 주사위 1개
            _selected = -1;
            _animating = true;
            _animatingUntil = Time.unscaledTime + AnimationFailsafe;
            Refresh();
        }

        private void OnRollStopped(in RollStoppedEvent e)
        {
            if (!e.IsPlayer) return;
            _stopped = true;
            Refresh();
        }

        private void OnInventoryChanged(in InventoryChangedEvent e) => Refresh();

        private void OnRollAnimationFinished(in RollAnimationFinishedEvent e)
        {
            _animating = false;
            Refresh();
            FocusNext();
        }

        // ================= 입력 =================

        private void OnSlotClicked(int index)
        {
            if (!CanPick(index)) return;

            // 같은 주사위를 빠르게 두 번 누르면 바로 굴린다
            float now = Time.unscaledTime;
            bool doubleClick = index == _lastClickIndex && now - _lastClickTime <= DoubleClickSeconds;
            _lastClickIndex = index;
            _lastClickTime = now;
            if (doubleClick)
            {
                _lastClickIndex = -1;
                _selected = index;
                OnRollClicked();
                Refresh();
                return;
            }
            _selected = _selected == index ? -1 : index;   // 한 번 더 누르면 선택 해제
            Refresh();
            if (_selected >= 0)
            {
                Focus(_rollButton);
                UIEventBus.Publish(new DiceSlotSelectedEvent(_selected));
            }
        }

        private void OnRollClicked()
        {
            if (!CanPick(_selected)) return;

            int slotIndex = _selected;
            DiceDefinition definition = _inventory.Slots[slotIndex].Definition;

            if (definition.Mode == DiceRollMode.Choose && _choosePopup != null)
                _choosePopup.Open(definition, value => PublishRoll(slotIndex, value));
            else
                PublishRoll(slotIndex, 0);
        }

        private void OnStopClicked()
        {
            if (!CanStop()) return;
            UIEventBus.Publish(new StopPressedEvent());
        }

        private void PublishRoll(int slotIndex, int chosenValue)
        {
            if (!CanPick(slotIndex)) return;   // 팝업이 떠 있는 사이 상태가 바뀐 경우
            UIEventBus.Publish(new RollPressedEvent(slotIndex, chosenValue));   // 결과는 DiceRolledEvent로 돌아온다
        }

        // ================= 단축키 선택 =================

        // 다음에 쓸 수 있는 주사위로, 없으면 [멈추기]로 선택을 옮긴다. 내 차례가 아니면 아무것도 하지 않는다
        private void FocusNext()
        {
            _focusPending = false;
            for (int n = 1; n <= _slotViews.Length; n++)
            {
                int i = (_lastRolled + n) % _slotViews.Length;
                if (CanPick(i) && _slotViews[i].TryGetComponent(out Selectable slot)) { Focus(slot); return; }
            }
            if (CanStop()) Focus(_stopButton);
        }

        private void Focus(Selectable target)
        {
            EventSystem es = EventSystem.current;
            if (es == null || !target.IsInteractable()) return;
            if (_choosePopup != null && _choosePopup.IsOpen) return;

            // 설정창처럼 앞에 뜬 창이나, 플레이어가 직접 옮겨 둔 다른 버튼에서는 선택을 빼앗지 않는다
            HotkeyFocusScope scope = HotkeyFocusScope.Active;
            if (scope != null && scope.Modal && !scope.Contains(target.gameObject))
            {
                _focusPending = true;
                return;
            }
            GameObject now = es.currentSelectedGameObject;
            if (now != null && now.activeInHierarchy && !IsMine(now)
                && now.TryGetComponent(out Selectable other) && other.IsInteractable()) return;

            es.SetSelectedGameObject(target.gameObject);
            if (_showFocus) HotkeyManager.ShowSelection();
            _showFocus = false;
        }

        private bool IsMine(GameObject go)
        {
            if (go == _rollButton.gameObject || go == _stopButton.gameObject) return true;
            for (int i = 0; i < _slotViews.Length; i++)
                if (go == _slotViews[i].gameObject) return true;
            return false;
        }

        // ================= 드래그 앤 드롭 (주사위 자리 바꾸기) =================

        // 전투 밖에서는 언제든, 전투 중에는 내 턴에 굴리는 중이 아닐 때 (굴린 주사위의 사용 표시는 칸과 함께 옮긴다)
        private bool CanReorder()
        {
            if (_inventory == null) return false;
            if (!_inventory.IsLocked) return true;
            return _phase == BattlePhase.Rolling && !_stopped && !_animating
                   && (_choosePopup == null || !_choosePopup.IsOpen);
        }

        public bool CanBeginDrag(int index) => CanReorder() && _inventory.GetSlot(index) != null;

        public void BeginDrag(int index, DiceSlotView view, PointerEventData e)
        {
            _dragFrom = index;
            view.SetDragSource(true);
            if (TooltipView.Instance != null) TooltipView.Instance.Hide();   // 끄는 동안 설명 말풍선은 숨긴다

            if (!EnsureGhost()) return;
            _ghostImage.sprite = view.IconSprite;
            RectTransform icon = view.IconRect != null ? view.IconRect : (RectTransform)view.transform;
            float scale = _ghostRoot.lossyScale.x > 0f ? icon.lossyScale.x / _ghostRoot.lossyScale.x : 1f;
            _ghost.sizeDelta = icon.rect.size * scale;
            _ghost.SetAsLastSibling();
            _ghost.gameObject.SetActive(true);
            MoveGhost(e);
        }

        public void Drag(PointerEventData e) => MoveGhost(e);

        public void EndDrag(PointerEventData e) => CancelDrag();

        public void Drop(int toIndex)
        {
            int from = _dragFrom;
            if (from < 0 || from == toIndex || !CanReorder()) return;

            if (!_inventory.TrySwap(from, toIndex, out _, allowWhileLocked: true)) return;

            // 굴린 칸 표시도 주사위를 따라간다 (패널 + 전투 흐름)
            bool usedFrom = (_usedMask & (1u << from)) != 0, usedTo = (_usedMask & (1u << toIndex)) != 0;
            if (usedFrom != usedTo) _usedMask ^= (1u << from) | (1u << toIndex);
            UIEventBus.Publish(new DiceSlotsSwappedEvent(from, toIndex));

            // 고른 주사위도 자리를 따라간다
            if (_selected == from) _selected = toIndex;
            else if (_selected == toIndex) _selected = from;
            Refresh();
        }

        private void CancelDrag()
        {
            if (_dragFrom >= 0 && _dragFrom < _slotViews.Length) _slotViews[_dragFrom].SetDragSource(false);
            _dragFrom = -1;
            if (_ghost != null) _ghost.gameObject.SetActive(false);
        }

        private bool EnsureGhost()
        {
            if (_ghost != null) return true;

            Canvas canvas = GetComponentInParent<Canvas>();
            if (canvas == null) return false;
            canvas = canvas.rootCanvas;

            var go = new GameObject("DiceDragGhost", typeof(RectTransform), typeof(CanvasGroup), typeof(Image));
            _ghost = (RectTransform)go.transform;
            _ghost.SetParent(canvas.transform, false);
            _ghost.pivot = new Vector2(0.5f, 0.5f);

            var group = go.GetComponent<CanvasGroup>();
            group.blocksRaycasts = false;   // 끄는 그림이 놓을 칸을 가리지 않게
            group.interactable = false;
            group.alpha = 0.9f;

            _ghostImage = go.GetComponent<Image>();
            _ghostImage.raycastTarget = false;
            _ghostImage.preserveAspect = true;

            _ghostRoot = (RectTransform)canvas.transform;
            _ghostCam = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            go.SetActive(false);
            return true;
        }

        private void MoveGhost(PointerEventData e)
        {
            if (_ghost == null) return;
            if (RectTransformUtility.ScreenPointToWorldPointInRectangle(_ghostRoot, e.position, _ghostCam, out Vector3 world))
                _ghost.position = world;
        }

        // ================= 상태 =================

        private void ResetTurn()
        {
            _rollCount = 0;
            _usedMask = 0;
            _stopped = false;
            _animating = false;
            _selected = -1;
            _lastRolled = -1;
            if (_choosePopup != null && _choosePopup.IsOpen) _choosePopup.Close();
        }

        private bool TurnOpen => _phase == BattlePhase.Rolling && !_stopped && !_animating;

        private bool CanStop() => TurnOpen && _rollCount >= MinRollsBeforeStop;

        private bool CanPick(int index)
        {
            if (_inventory == null || !TurnOpen || _rollCount >= DiceRoller.MaxRollsPerTurn) return false;
            if (!_inventory.IsValidSlot(index) || index >= _inventory.Slots.Length) return false;
            if ((_usedMask & (1u << index)) != 0) return false;

            DiceSlot slot = _inventory.Slots[index];
            return slot != null && !slot.Sealed && !slot.UsageLimitReached;
        }

        private void Refresh()
        {
            if (_inventory == null)
            {
                _rollButton.interactable = false;
                _stopButton.interactable = false;
                return;
            }

            for (int i = 0; i < _slotViews.Length; i++)
            {
                bool locked = !_inventory.IsValidSlot(i);
                DiceSlot slot = !locked && i < _inventory.Slots.Length ? _inventory.Slots[i] : null;
                bool used = (_usedMask & (1u << i)) != 0;
                // 전투당 사용 횟수를 다 쓴 주사위도 전투가 끝날 때까지 어둡게 (RMS)
                if (slot != null && slot.UsageLimitReached && _phase != BattlePhase.Idle && _phase != BattlePhase.Ended) used = true;
                _slotViews[i].Set(locked, slot, _icons, used, i == _selected, CanPick(i));
            }

            _rollButton.interactable = CanPick(_selected);
            _stopButton.interactable = CanStop();
        }
    }
}