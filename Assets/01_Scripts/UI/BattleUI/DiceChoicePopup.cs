using Core;
using Cysharp.Text;
using Cysharp.Threading.Tasks;
using Data;
using DG.Tweening;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Battle;
using DiceHero.GameSystem.Events;
using DiceHero.GameSystem.Flow;
using DiceHero.UI.Common;
using DiceHero.UI.Events;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DiceHero.UI.Battle
{
    /// <summary>
    /// 굴림 도중 둘 중 하나를 고르는 팝업. BattleFlow가 DiceChoiceRequestedEvent를 보내면 뜨고, 고르면 TryChooseDiceOption으로 답한다.
    ///  - 행운의 주사위: 굴림 연출 두 번 → 나온 눈 중 하나를 고름 → 총합에 반영
    ///  - 조율 주사위: 굴림 연출 한 번 → 나온 눈 그대로 / 1 낮춘 눈을 고름 → 총합에 반영
    ///  - 무한 주사위: 6이 나온 굴림 연출이 끝난 뒤 끝내기 / 한 번 더
    /// 행운·조율은 고른 뒤에야 굴림이 확정되므로, 굴리는 모습을 먼저 보여 주고(DiceRollPopup.PreviewAsync) 확정된 뒤에는 다시 굴리지 않는다.
    /// 답할 때까지 굴리기와 멈추기가 막혀 있으므로 취소 버튼은 없다.
    /// 이 스크립트는 항상 켜져 있는 껍데기에 붙이고, 보이는 부분은 _root로 켜고 끈다.
    /// 작성자: RMS
    /// </summary>
    public sealed class DiceChoicePopup : MonoBehaviour
    {
        private const float AnimationFailsafe = 4f;   // 굴림 연출 완료 이벤트가 오지 않아도 멈추지 않게 (DiceRollPanel과 같은 값)

        [SerializeField] private GameObject _root;
        [Tooltip("뜰 때 커지는 부분")]
        [SerializeField] private RectTransform _frame;
        [SerializeField] private TMP_Text _titleLabel;     // 주사위 이름
        [SerializeField] private TMP_Text _messageLabel;

        [Header("선택지 (0 = 왼쪽, 1 = 오른쪽)")]
        [SerializeField] private Button[] _optionButtons = new Button[2];
        [SerializeField] private Image[] _optionFaces = new Image[2];
        [SerializeField] private TMP_Text[] _optionLabels = new TMP_Text[2];

        [Header("주사위 그림")]
        [SerializeField] private DiceFaceLibrary _faces;
        [Tooltip("무한 주사위의 '한 번 더'에 보여 줄 ? 주사위 (Dice_Hidden)")]
        [SerializeField] private Sprite _unknownFace;
        [Tooltip("굴림 연출과 등급 색을 빌려 온다. 비워 두면 연출 없이 바로 뜨고, 색은 하늘색")]
        [SerializeField] private DiceRollPopup _rollPopup;

        [Header("문구")]
        [SerializeField] private string _luckyMessage = "원하는 결과를 고르세요";
        [SerializeField] private string _tuningMessage = "1 낮춰서 사용할까요?";
        [SerializeField] private string _bonusMessage = "6이 나왔어요!\n한 번 더 굴릴까요?";
        [SerializeField] private string _bonusStopText = "그만하기";
        [SerializeField] private string _bonusRollText = "한 번 더!";
        [Tooltip("{0} = 고른 뒤의 총합")]
        [SerializeField] private string _totalFormat = "총합 {0}";

        [Header("고른 뒤의 총합 색")]
        [SerializeField] private Color _normalColor = Color.white;
        [Tooltip("목표 숫자와 같을 때")]
        [SerializeField] private Color _targetColor = new Color32(0xFF, 0xD2, 0x3F, 0xFF);
        [Tooltip("목표 숫자를 넘을 때 (버스트)")]
        [SerializeField] private Color _bustColor = new Color32(0xFF, 0x5A, 0x5A, 0xFF);

        [SerializeField, Min(0.01f)] private float _openSeconds = 0.15f;

        private GameFlowCoordinator _coordinator;
        private DiceChoiceRequestedEvent _choice;
        private int _target;
        private bool _waiting;       // 굴림 연출이 끝나면 열기로 함 (무한 주사위)
        private float _waitUntil;
        private int _version;        // 전투가 끝나는 등 상황이 바뀌면 기다리던 연출을 버린다

        private void Awake()
        {
            for (int i = 0; i < _optionButtons.Length; i++)
            {
                int option = i;
                _optionButtons[i].onClick.AddListener(() => Choose(option));
            }
            _root.SetActive(false);
        }

        private void OnEnable()
        {
            SystemEventBus.Subscribe<BattleStartedEvent>(OnBattleStarted);
            SystemEventBus.Subscribe<BattlePhaseChangedEvent>(OnPhaseChanged);
            SystemEventBus.Subscribe<DiceChoiceRequestedEvent>(OnChoiceRequested);
            UIEventBus.Subscribe<RollAnimationFinishedEvent>(OnRollAnimationFinished);
        }

        private void OnDisable()
        {
            SystemEventBus.Unsubscribe<BattleStartedEvent>(OnBattleStarted);
            SystemEventBus.Unsubscribe<BattlePhaseChangedEvent>(OnPhaseChanged);
            SystemEventBus.Unsubscribe<DiceChoiceRequestedEvent>(OnChoiceRequested);
            UIEventBus.Unsubscribe<RollAnimationFinishedEvent>(OnRollAnimationFinished);
            Close();
        }

        private void Update()
        {
            if (_waiting && Time.unscaledTime >= _waitUntil) Open();
        }

        // ================= 이벤트 =================

        private void OnBattleStarted(in BattleStartedEvent e) => _target = e.TargetNumber;

        // 전투가 끝나거나 중단되면 닫는다
        private void OnPhaseChanged(in BattlePhaseChangedEvent e)
        {
            if (e.Phase != BattlePhase.Rolling) Close();
        }

        private void OnChoiceRequested(in DiceChoiceRequestedEvent e)
        {
            _choice = e;
            if (!e.IsBonusRoll)
            {
                RollThenOpenAsync(_version).Forget();
                return;
            }

            // 무한: 6이 나온 굴림 연출이 지금 막 시작됐다. 끝날 때까지 기다린다
            _waiting = true;
            _waitUntil = Time.unscaledTime + AnimationFailsafe;
        }

        private async UniTaskVoid RollThenOpenAsync(int version)
        {
            if (_rollPopup != null)
            {
                // 굴리는 동안 Enter로 [굴리기]가 다시 눌리지 않게 선택을 비운다 (마우스는 굴림 팝업의 Blocker가 막는다)
                if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);

                DiceChoiceRequestedEvent choice = _choice;
                await _rollPopup.PreviewAsync(choice.DiceId, choice.FirstValue);
                if (version != _version) return;

                if (!IsTuning(GameData.GetDice(choice.DiceId)))   // 행운: 두 번째 눈도 굴려서 보여 준다
                {
                    await _rollPopup.PreviewAsync(choice.DiceId, choice.SecondValue);
                    if (version != _version) return;
                }
            }
            Open();
        }

        private static bool IsTuning(DiceData dice) => dice != null && dice.effectType == DiceEffectType.AdjustFaceDownOne;

        private void OnRollAnimationFinished(in RollAnimationFinishedEvent e)
        {
            if (_waiting) Open();
        }

        // ================= 열기 =================

        private void Open()
        {
            _waiting = false;

            BattleFlow flow = GetFlow();
            DiceData dice = GameData.GetDice(_choice.DiceId);
            _titleLabel.text = dice != null ? dice.name : _choice.DiceId;

            Material gradeColor = _rollPopup != null ? _rollPopup.GetGradeMaterial(_choice.DiceId) : null;
            for (int i = 0; i < _optionFaces.Length; i++) _optionFaces[i].material = gradeColor;

            if (_choice.IsBonusRoll)
            {
                _messageLabel.text = _bonusMessage;
                SetFace(0, 6);
                SetFace(1, null);
                SetText(0, _bonusStopText);
                SetText(1, _bonusRollText);
            }
            else
            {
                _messageLabel.text = IsTuning(dice) ? _tuningMessage : _luckyMessage;
                SetFace(0, _choice.FirstValue);
                SetFace(1, _choice.SecondValue);
                SetTotal(0, _choice.FirstValue, flow);
                SetTotal(1, _choice.SecondValue, flow);
            }

            _root.SetActive(true);
            _frame.DOKill();
            _frame.localScale = Vector3.one * 0.8f;
            _frame.DOScale(1f, _openSeconds).SetEase(Ease.OutBack).SetUpdate(true).SetLink(gameObject);
        }

        private void SetFace(int option, int? value)
        {
            Image face = _optionFaces[option];
            Sprite sprite = _unknownFace;
            if (value.HasValue && _faces != null && _faces.TryGet(value.Value, out Sprite found)) sprite = found;
            face.sprite = sprite;
            face.enabled = sprite != null;
        }

        private void SetText(int option, string text)
        {
            _optionLabels[option].text = text;
            _optionLabels[option].color = _normalColor;
        }

        // 고르면 총합이 얼마가 되는지. 벨페고르처럼 총합을 가리는 턴에는 보여 주지 않는다
        private void SetTotal(int option, int value, BattleFlow flow)
        {
            TMP_Text label = _optionLabels[option];
            if (flow == null || flow.PlayerFacesHidden)
            {
                SetText(option, value.ToString());
                return;
            }

            int total = flow.PlayerRunningTotal + value;
            label.SetTextFormat(_totalFormat, total);
            label.color = total == _target ? _targetColor : total > _target ? _bustColor : _normalColor;
        }

        // ================= 고르기 =================

        private void Choose(int option)
        {
            if (!_root.activeSelf) return;

            // 먼저 닫는다. 무한 주사위로 또 6이 나오면 아래 호출 안에서 다음 선택 이벤트가 바로 온다
            Close();

            BattleFlow flow = GetFlow();
            if (flow == null)
            {
                Utils.LogWarning("[DiceChoicePopup] GameFlowCoordinator를 찾지 못해 선택을 전달할 수 없습니다.");
                return;
            }

            bool alreadyRolled = !_choice.IsBonusRoll && _rollPopup != null;
            if (alreadyRolled) _rollPopup.SkipNextRoll = true;   // 이미 굴리는 모습을 봤으니 바로 총합에 반영
            if (!flow.TryChooseDiceOption(option, out var error))
                Utils.LogWarning($"[DiceChoicePopup] 선택이 거부됐습니다: {error}");
            if (alreadyRolled) _rollPopup.SkipNextRoll = false;   // 굴림이 거부됐을 때 다음 굴림의 연출이 빠지지 않게
        }

        private void Close()
        {
            _version++;
            _waiting = false;
            _frame.DOKill();
            _root.SetActive(false);
        }

        private BattleFlow GetFlow()
        {
            if (_coordinator == null) _coordinator = FindFirstObjectByType<GameFlowCoordinator>();
            return _coordinator != null ? _coordinator.BattleFlow : null;
        }
    }
}
