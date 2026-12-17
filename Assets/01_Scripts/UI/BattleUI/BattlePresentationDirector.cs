using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Data;
using DG.Tweening;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Battle;
using DiceHero.GameSystem.Events;
using DiceHero.UI.Events;
using TMPro;
using UnityEngine;

namespace DiceHero.UI.Battle
{
    /// <summary>
    /// 전투 연출 진행자. BattleFlow는 연출이 끝났다는 신호(PresentationFinishedEvent)를 받을 때까지 기다리므로,
    /// 이 클래스가 두 구간의 연출을 재생하고 끝나면 신호를 보낸다.
    ///  1) 총합 공개(Revealing): 굴림 연출이 끝나길 기다린 뒤 몬스터 총합 공개 → BLACK JACK!! / BUST!! 문구
    ///  2) 결과(Resolving): 행동 공개(양쪽 배지) → 카운터 결과 → 데미지 계산 과정(총합 → +공격력 → ×콤보 배율) → 피해/회복 숫자 요청
    ///  (행동 공개 단계와 배지: RMS. 선공 표시는 ActionCardsPanel이 카드 선택 중에 보여 준다)
    /// 플레이어 총합은 굴림 연출이 끝날 때마다 갱신하고, 몬스터 총합은 공개 전까지 "?"로 숨긴다.
    /// 이 오브젝트가 없으면 전투가 연출 대기에서 멈추므로, UI 없이 테스트할 땐 BattleFlow.AutoAdvancePresentation = true.
    /// </summary>
    public sealed class BattlePresentationDirector : MonoBehaviour
    {
        [Header("총합")]
        [SerializeField] private TotalView _playerTotal;
        [SerializeField] private TotalView _enemyTotal;

        [Header("문구 (BLACK JACK!! / BUST!!)")]
        [SerializeField] private TMP_Text _banner;
        [SerializeField] private Color _playerBlackjackColor = new Color(0.2f, 0.45f, 1f);
        [SerializeField] private Color _enemyBlackjackColor = new Color(1f, 0.25f, 0.25f);
        [SerializeField] private Color _bustColor = new Color(0.6f, 0.6f, 0.6f);

        [Header("굴림 연출 (대기용, 선택)")]
        [SerializeField] private DiceRollPopup _rollPopup;

        [Header("행동 공개 (선택)")]
        [SerializeField] private ActionBadgeView _playerBadge;
        [SerializeField] private ActionBadgeView _enemyBadge;
        [Tooltip("배지를 보여 준 뒤 데미지 계산을 시작하기까지 기다리는 시간")]
        [SerializeField] private float _actionRevealSeconds = 0.8f;

        [Header("시간(초)")]
        [SerializeField] private float _revealSeconds = 0.8f;
        [SerializeField] private float _bannerSeconds = 0.9f;
        [SerializeField] private float _calcStepSeconds = 0.6f;
        [SerializeField] private float _afterResolveSeconds = 0.5f;

        private void Awake() => _banner.gameObject.SetActive(false);

        private void OnEnable()
        {
            SystemEventBus.Subscribe<BattleStartedEvent>(OnBattleStarted);
            SystemEventBus.Subscribe<BattlePhaseChangedEvent>(OnPhaseChanged);
            SystemEventBus.Subscribe<TotalsRevealedEvent>(OnTotalsRevealed);
            SystemEventBus.Subscribe<TurnResolvedEvent>(OnTurnResolved);
            UIEventBus.Subscribe<RollAnimationFinishedEvent>(OnRollAnimationFinished);
        }

        private void OnDisable()
        {
            SystemEventBus.Unsubscribe<BattleStartedEvent>(OnBattleStarted);
            SystemEventBus.Unsubscribe<BattlePhaseChangedEvent>(OnPhaseChanged);
            SystemEventBus.Unsubscribe<TotalsRevealedEvent>(OnTotalsRevealed);
            SystemEventBus.Unsubscribe<TurnResolvedEvent>(OnTurnResolved);
            UIEventBus.Unsubscribe<RollAnimationFinishedEvent>(OnRollAnimationFinished);
        }

        // ================= 이벤트 =================

        private void OnBattleStarted(in BattleStartedEvent e)
        {
            _playerTotal.SetTarget(e.TargetNumber);
            _enemyTotal.SetTarget(e.TargetNumber);
        }

        private void OnPhaseChanged(in BattlePhaseChangedEvent e)
        {
            if (e.Phase != BattlePhase.Rolling) return;
            _playerTotal.ShowValue(0);     // 새 턴: 내 총합 0, 몬스터는 숨김
            _enemyTotal.ShowHidden();
            HideBadges();
        }

        private void OnRollAnimationFinished(in RollAnimationFinishedEvent e)
        {
            _playerTotal.ShowValue(e.RunningTotal);   // 굴리는 동안 내 총합은 계속 보인다
            _playerTotal.Punch();
        }

        private void OnTotalsRevealed(in TotalsRevealedEvent e) => RevealAsync(e).Forget();
        private void OnTurnResolved(in TurnResolvedEvent e) => ResolveAsync(e.Result).Forget();

        // ================= 연출 =================

        private async UniTaskVoid RevealAsync(TotalsRevealedEvent e)
        {
            CancellationToken ct = this.GetCancellationTokenOnDestroy();

            // 마지막 굴림 직후 자동으로 스탑되면 공개 이벤트가 굴림 연출보다 먼저 온다 → 연출이 끝나길 기다린다
            while (_rollPopup != null && _rollPopup.IsPlaying) await UniTask.Yield(ct);

            _playerTotal.ShowValue(e.PlayerTotal);   // 목표를 넘으면 TotalView가 회색(버스트)으로 표시
            _enemyTotal.ShowValue(e.EnemyTotal);
            _playerTotal.Punch();
            _enemyTotal.Punch();
            await Wait(_revealSeconds, ct);

            await PlayOutcomeBanner(e.PlayerOutcome, _playerBlackjackColor, ct);
            await PlayOutcomeBanner(e.EnemyOutcome, _enemyBlackjackColor, ct);

            UIEventBus.Publish(new PresentationFinishedEvent());
        }

        private async UniTaskVoid ResolveAsync(TurnResult r)
        {
            CancellationToken ct = this.GetCancellationTokenOnDestroy();

            // 0) 행동 공개: 서로 무엇을 골랐는지 먼저 보여 준다
            if (_playerBadge != null || _enemyBadge != null)
            {
                if (_playerBadge != null) _playerBadge.Show(r.Player.Action);
                if (_enemyBadge != null) _enemyBadge.Show(r.Enemy.Action);
                await Wait(_actionRevealSeconds, ct);

                if (_playerBadge != null && r.Player.Action == BattleAction.Counter) _playerBadge.ShowCounterResult(r.Player.CounterTriggered);
                if (_enemyBadge != null && r.Enemy.Action == BattleAction.Counter) _enemyBadge.ShowCounterResult(r.Enemy.CounterTriggered);
            }

            int playerAttack = Data.Run.HasRun ? Data.Run.Current.Atk : 0;
            UniTask playerCalc = r.Player.Acted
                ? _playerTotal.PlayCalculationAsync(r.Player.Total, playerAttack, r.Player.MultiplierPercent, r.Player.Power, _calcStepSeconds, ct)
                : UniTask.CompletedTask;
            UniTask enemyCalc = r.Enemy.Acted
                ? _enemyTotal.PlayCalculationAsync(r.Enemy.Total, EnemyAttack(r.Enemy), r.Enemy.MultiplierPercent, r.Enemy.Power, _calcStepSeconds, ct)
                : UniTask.CompletedTask;

            // 피해/회복 숫자와 블랙잭 이펙트는 연출 담당(VFX)이 구독하는 UI 이벤트로 요청한다
            if (r.Player.DamageDealt > 0) UIEventBus.Publish(new DamageTextRequestedEvent(false, r.Player.DamageDealt, false));
            if (r.Enemy.DamageDealt > 0) UIEventBus.Publish(new DamageTextRequestedEvent(true, r.Enemy.DamageDealt, false));
            if (r.Player.HealedAmount > 0) UIEventBus.Publish(new DamageTextRequestedEvent(true, r.Player.HealedAmount, true));
            if (r.Enemy.HealedAmount > 0) UIEventBus.Publish(new DamageTextRequestedEvent(false, r.Enemy.HealedAmount, true));
            if (r.Player.Outcome == RollOutcome.Blackjack && r.Player.Acted)
                UIEventBus.Publish(new BlackjackEffectRequestedEvent(r.Player.MultiplierPercent / 100f));

            await UniTask.WhenAll(playerCalc, enemyCalc);
            await Wait(_afterResolveSeconds, ct);

            HideBadges();
            UIEventBus.Publish(new PresentationFinishedEvent());
        }

        private void HideBadges()
        {
            if (_playerBadge != null) _playerBadge.Hide();
            if (_enemyBadge != null) _enemyBadge.Hide();
        }

        // 몬스터의 공격력은 판정 결과에 따로 없어서 수치에서 거꾸로 구한다: Power = (총합 + 공격력) × 배율
        private static int EnemyAttack(in SideResult s)
        {
            if (s.MultiplierPercent <= 0) return 0;
            int baseValue = (int)Math.Round(s.Power * 100.0 / s.MultiplierPercent);
            return Math.Max(0, baseValue - s.Total);
        }

        private async UniTask PlayOutcomeBanner(RollOutcome outcome, Color blackjackColor, CancellationToken ct)
        {
            if (outcome == RollOutcome.Under) return;
            bool bust = outcome == RollOutcome.Burst;
            await ShowBanner(bust ? "BUST!!" : "BLACK JACK!!", bust ? _bustColor : blackjackColor, ct);
        }

        private async UniTask ShowBanner(string text, Color color, CancellationToken ct)
        {
            _banner.text = text;
            _banner.color = color;
            _banner.gameObject.SetActive(true);

            Transform t = _banner.transform;
            t.DOKill(true);
            t.localScale = Vector3.zero;
            t.DOScale(1f, 0.25f).SetEase(Ease.OutBack).SetLink(gameObject);

            await Wait(_bannerSeconds, ct);
            _banner.gameObject.SetActive(false);
        }

        private static UniTask Wait(float seconds, CancellationToken ct)
            => UniTask.Delay(TimeSpan.FromSeconds(seconds), DelayType.UnscaledDeltaTime, cancellationToken: ct);
    }
}
