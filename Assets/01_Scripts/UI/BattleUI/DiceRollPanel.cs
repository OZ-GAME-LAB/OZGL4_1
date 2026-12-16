using DiceHero.Core.Events;
using DiceHero.GameSystem.Battle;
using DiceHero.GameSystem.Dice;
using DiceHero.GameSystem.Events;
using DiceHero.GameSystem.Inventory;
using DiceHero.UI.Common;
using DiceHero.UI.Events;
using UnityEngine;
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
    /// </summary>
    public sealed class DiceRollPanel : MonoBehaviour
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
        private bool _stopped, _animating;
        private float _animatingUntil;
        private int _selected = -1;
        private uint _usedMask;

        /// <summary>전투 화면을 여는 쪽이 현재 런의 인벤토리를 넘겨 준다.</summary>
        public void Init(DiceInventory inventory)
        {
            _inventory = inventory;
            Refresh();
        }

        private void Awake()
        {
            for (int i = 0; i < _slotViews.Length; i++) _slotViews[i].Init(i, OnSlotClicked);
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
            }
        }

        // ================= 시스템 이벤트 =================

        private void OnBattleStarted(in BattleStartedEvent e)
        {
            _phase = BattlePhase.Idle;
            ResetTurn();
            Refresh();
        }

        private void OnPhaseChanged(in BattlePhaseChangedEvent e)
        {
            _phase = e.Phase;
            if (e.Phase == BattlePhase.Rolling) ResetTurn();   // 새 턴: 굴린 횟수·사용한 주사위 초기화
            Refresh();
        }

        private void OnDiceRolled(in DiceRolledEvent e)
        {
            if (!e.IsPlayer) return;

            _rollCount++;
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
        }

        // ================= 입력 =================

        private void OnSlotClicked(int index)
        {
            if (!CanPick(index)) return;
            _selected = _selected == index ? -1 : index;   // 한 번 더 누르면 선택 해제
            Refresh();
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

        // ================= 상태 =================

        private void ResetTurn()
        {
            _rollCount = 0;
            _usedMask = 0;
            _stopped = false;
            _animating = false;
            _selected = -1;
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
                _slotViews[i].Set(locked, slot, _icons, used, i == _selected, CanPick(i));
            }

            _rollButton.interactable = CanPick(_selected);
            _stopButton.interactable = CanStop();
        }
    }
}