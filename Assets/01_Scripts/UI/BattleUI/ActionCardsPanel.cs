using Cysharp.Text;
using Data;
using DG.Tweening;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Battle;
using DiceHero.GameSystem.Events;
using DiceHero.UI.Common;
using DiceHero.UI.Events;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DiceHero.UI.Battle
{
    /// <summary>
    /// 총합 공개 연출이 끝나면 뜨는 공격 / 회복 / 카운터 카드.
    /// - 버스트하면 카드가 나오지 않는다.
    /// - 카운터 카드에는 남은 사용 횟수를 표시하고, 쓸 수 없으면(횟수 없음, 상대 버스트, 아바돈 디버프) 비활성화한다.
    /// 남은 횟수는 전투 시작 때 RunState.CounterCount에서 읽고 매 턴 판정 결과로 갱신한다.
    /// 등장 연출: 카드가 화면 아래에서 왼쪽부터 차례로 올라온다 (RMS). 다 올라오기 전에는 눌러도 무시한다.
    /// 마우스 올림: 쓸 수 있는 카드에 마우스를 올리면 살짝 위로 올라온다 (RMS). 비활성 카드는 움직이지 않는다.
    ///   등장 중에 올려 둔 카드는 등장이 끝나는 순간 올라온다.
    ///   올림 위치는 항상 "프리팹 제자리 + 높이"로 정확히 계산하고 카드가 나올 때마다 제자리로 맞추므로,
    ///   단축키 선택 연출(HotkeyLiftFx)과 잠깐 겹쳐도 다음 마우스 이동이나 다음 턴에 바로 잡힌다.
    /// 선공 마크: 카드를 고르는 동안 먼저 행동할 쪽(플레이어/몬스터)에 마크를 띄우고, 마우스를 올리면 툴팁 (RMS).
    ///   규칙은 전투 로직과 같다: 총합이 낮은 쪽, 동점이면 플레이어. 한쪽이 버스트면 표시하지 않는다.
    /// </summary>
    public sealed class ActionCardsPanel : MonoBehaviour
    {
        [SerializeField] private GameObject _root;
        [SerializeField] private Button _attackCard;
        [SerializeField] private Button _healCard;
        [SerializeField] private Button _counterCard;
        [SerializeField] private TMP_Text _counterCountLabel;

        [Header("등장 연출")]
        [Tooltip("시작 위치: 제자리보다 이만큼 아래에서 올라온다 (640×360 기준 px)")]
        [SerializeField] private float _enterOffset = 220f;
        [SerializeField, Min(0.05f)] private float _enterDuration = 0.35f;
        [Tooltip("카드 사이 시간 차 (초). 클수록 물결이 느리게 퍼진다.")]
        [SerializeField, Min(0f)] private float _enterStagger = 0.08f;
        [Tooltip("도착할 때 튀어 오르는 정도. 0이면 튕김 없이 멈춘다.")]
        [SerializeField, Min(0f)] private float _enterOvershoot = 1.4f;

        [Header("마우스 올림 연출 (쓸 수 있는 카드만)")]
        [Tooltip("올라오는 높이 (640×360 기준 px, 정수 권장)")]
        [SerializeField, Min(0f)] private float _hoverLift = 4f;
        [SerializeField, Min(0.01f)] private float _hoverUpSeconds = 0.12f;
        [SerializeField, Min(0.01f)] private float _hoverDownSeconds = 0.10f;

        [Header("선공 마크 (카드 선택 중에만 표시)")]
        [Tooltip("같은 오브젝트에 TooltipTarget을 붙이면 마우스를 올렸을 때 설명이 뜬다")]
        [SerializeField] private GameObject _playerFirstMark;
        [SerializeField] private GameObject _enemyFirstMark;
        [SerializeField] private string _playerFirstText = "플레이어의 선공입니다.";
        [SerializeField] private string _enemyFirstText = "적의 선공입니다.";
        [SerializeField, Min(0.05f)] private float _markPopSeconds = 0.25f;

        private bool _canAct, _canCounter;
        private int _counterLeft;
        private bool _bothCanAct, _playerFirst;   // 총합 공개 때 정해지는 이번 턴의 선공

        private Button[] _cards;
        private RectTransform[] _cardRects;
        private Vector2[] _basePositions;
        private Tween[] _liftTweens;
        private int _hoverIndex = -1;             // 마우스가 올라가 있는 카드 (-1 = 없음)
        private Sequence _enterSeq;
        private bool _entering;

        private void Awake()
        {
            _attackCard.onClick.AddListener(() => Choose(BattleAction.Attack));
            _healCard.onClick.AddListener(() => Choose(BattleAction.Heal));
            _counterCard.onClick.AddListener(() => Choose(BattleAction.Counter));

            // 프리팹에 놓인 자리를 도착 위치로 기억해 둔다 (왼쪽부터 공격 → 회복 → 카운터 순서로 올라옴)
            _cards = new[] { _attackCard, _healCard, _counterCard };
            _cardRects = new RectTransform[_cards.Length];
            _basePositions = new Vector2[_cards.Length];
            _liftTweens = new Tween[_cards.Length];
            for (int i = 0; i < _cards.Length; i++)
            {
                _cardRects[i] = (RectTransform)_cards[i].transform;
                _basePositions[i] = _cardRects[i].anchoredPosition;

                // 마우스 들어옴/나감 알림 (프리팹에 없으면 여기서 붙인다)
                if (!_cards[i].TryGetComponent(out PointerHoverRelay relay))
                    relay = _cards[i].gameObject.AddComponent<PointerHoverRelay>();
                int index = i;
                relay.HoverChanged += on => OnCardHover(index, on);
            }

            SetupMarkTooltip(_playerFirstMark, () => _playerFirstText);
            SetupMarkTooltip(_enemyFirstMark, () => _enemyFirstText);
            SetMarks(false, false);

            _root.SetActive(false);
        }

        private void OnEnable()
        {
            SystemEventBus.Subscribe<BattleStartedEvent>(OnBattleStarted);
            SystemEventBus.Subscribe<TotalsRevealedEvent>(OnTotalsRevealed);
            SystemEventBus.Subscribe<BattlePhaseChangedEvent>(OnPhaseChanged);
            SystemEventBus.Subscribe<TurnResolvedEvent>(OnTurnResolved);
        }

        private void OnDisable()
        {
            SystemEventBus.Unsubscribe<BattleStartedEvent>(OnBattleStarted);
            SystemEventBus.Unsubscribe<TotalsRevealedEvent>(OnTotalsRevealed);
            SystemEventBus.Unsubscribe<BattlePhaseChangedEvent>(OnPhaseChanged);
            SystemEventBus.Unsubscribe<TurnResolvedEvent>(OnTurnResolved);
        }

        private void OnBattleStarted(in BattleStartedEvent e)
        {
            _counterLeft = Data.Run.HasRun ? Data.Run.Current.CounterCount : 0;
            _canAct = _canCounter = false;
            Hide();
        }

        private void OnTotalsRevealed(in TotalsRevealedEvent e)
        {
            _canAct = e.PlayerCanAct;
            _canCounter = e.PlayerCanCounter;
            _bothCanAct = e.PlayerOutcome != RollOutcome.Burst && e.EnemyOutcome != RollOutcome.Burst;
            _playerFirst = BattleResolver.ClampTotal(e.PlayerTotal) <= BattleResolver.ClampTotal(e.EnemyTotal);
        }

        private void OnPhaseChanged(in BattlePhaseChangedEvent e)
        {
            if (e.Phase == BattlePhase.ChoosingAction && _canAct) Show();
            else Hide();
        }

        private void OnTurnResolved(in TurnResolvedEvent e) => _counterLeft = e.Result.Player.CounterLeftAfter;

        private void Show()
        {
            _attackCard.interactable = true;
            _healCard.interactable = true;
            _counterCard.interactable = _canCounter;
            _counterCountLabel.SetTextFormat("{0}", _counterLeft);
            _root.SetActive(true);
            SetMarks(_bothCanAct && _playerFirst, _bothCanAct && !_playerFirst);
            PlayEnter();
        }

        // ================= 선공 마크 =================

        private static void SetupMarkTooltip(GameObject mark, System.Func<string> text)
        {
            if (mark == null) return;
            TooltipTarget tip = mark.GetComponent<TooltipTarget>();
            if (tip != null) tip.TextProvider = text;
        }

        private void SetMarks(bool player, bool enemy)
        {
            SetMark(_playerFirstMark, player);
            SetMark(_enemyFirstMark, enemy);
        }

        private void SetMark(GameObject mark, bool on)
        {
            if (mark == null) return;
            Transform t = mark.transform;
            t.DOKill(true);
            mark.SetActive(on);
            if (!on) return;
            t.localScale = Vector3.zero;
            t.DOScale(1f, _markPopSeconds).SetEase(Ease.OutBack).SetUpdate(true).SetLink(gameObject);
        }

        // ================= 등장 연출 =================

        private void PlayEnter()
        {
            _enterSeq?.Kill();
            KillLiftTweens();
            _entering = true;

            _enterSeq = DOTween.Sequence().SetUpdate(true).SetLink(gameObject);   // 배속과 상관없이
            for (int i = 0; i < _cardRects.Length; i++)
            {
                _cardRects[i].anchoredPosition = _basePositions[i] + Vector2.down * _enterOffset;
                _enterSeq.Insert(i * _enterStagger,
                    _cardRects[i].DOAnchorPos(_basePositions[i], _enterDuration).SetEase(Ease.OutBack, _enterOvershoot));
            }
            _enterSeq.OnComplete(FinishEnter);
        }

        private void FinishEnter()
        {
            KillLiftTweens();
            for (int i = 0; i < _cardRects.Length; i++) _cardRects[i].anchoredPosition = _basePositions[i];   // 정확히 제자리 (픽셀 맞춤)
            _entering = false;

            // 등장 중에 마우스를 올려 두었던 카드는 지금 올린다
            if (_hoverIndex >= 0) RefreshLift(_hoverIndex);
        }

        // ================= 마우스 올림 연출 =================

        private void OnCardHover(int index, bool entered)
        {
            if (entered) _hoverIndex = index;
            else if (_hoverIndex == index) _hoverIndex = -1;

            if (_entering) return;   // 등장 중에는 위치를 건드리지 않는다 (끝날 때 FinishEnter가 반영)
            RefreshLift(index);
        }

        private void RefreshLift(int index)
        {
            bool up = index == _hoverIndex && _cards[index].IsInteractable();   // 비활성 카드는 올리지 않는다
            Vector2 target = _basePositions[index] + Vector2.up * (up ? _hoverLift : 0f);

            Tween t = _liftTweens[index];
            if (t != null && t.IsActive()) t.Kill();
            _liftTweens[index] = _cardRects[index]
                .DOAnchorPos(target, up ? _hoverUpSeconds : _hoverDownSeconds)
                .SetEase(Ease.OutQuad).SetUpdate(true).SetLink(gameObject);
        }

        private void KillLiftTweens()
        {
            if (_liftTweens == null) return;
            for (int i = 0; i < _liftTweens.Length; i++)
            {
                if (_liftTweens[i] != null && _liftTweens[i].IsActive()) _liftTweens[i].Kill();
                _liftTweens[i] = null;
            }
        }

        // ================= 숨기기 / 선택 =================

        private void Hide()
        {
            _hoverIndex = -1;   // 꺼지는 동안에는 PointerExit가 오지 않을 수 있어 직접 정리
            if (_enterSeq != null && _enterSeq.IsActive()) _enterSeq.Kill();
            if (_cardRects != null) FinishEnter();
            SetMarks(false, false);
            if (TooltipView.Instance != null) TooltipView.Instance.Hide();   // 마크 위에 떠 있던 툴팁도 같이 닫기
            _root.SetActive(false);
        }

        private void Choose(BattleAction action)
        {
            if (_entering) return;   // 다 올라오기 전 클릭은 무시
            Hide();                  // 중복 클릭 방지
            UIEventBus.Publish(new ActionPressedEvent(action));
        }
    }
}
