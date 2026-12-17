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

        private RectTransform[] _cardRects;
        private Vector2[] _basePositions;
        private Sequence _enterSeq;
        private bool _entering;

        private void Awake()
        {
            _attackCard.onClick.AddListener(() => Choose(BattleAction.Attack));
            _healCard.onClick.AddListener(() => Choose(BattleAction.Heal));
            _counterCard.onClick.AddListener(() => Choose(BattleAction.Counter));

            // 프리팹에 놓인 자리를 도착 위치로 기억해 둔다 (왼쪽부터 공격 → 회복 → 카운터 순서로 올라옴)
            _cardRects = new[]
            {
                (RectTransform)_attackCard.transform,
                (RectTransform)_healCard.transform,
                (RectTransform)_counterCard.transform,
            };
            _basePositions = new Vector2[_cardRects.Length];
            for (int i = 0; i < _cardRects.Length; i++) _basePositions[i] = _cardRects[i].anchoredPosition;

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

        private void PlayEnter()
        {
            _enterSeq?.Kill();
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
            for (int i = 0; i < _cardRects.Length; i++) _cardRects[i].anchoredPosition = _basePositions[i];   // 정확히 제자리 (픽셀 맞춤)
            _entering = false;
        }

        private void Hide()
        {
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
