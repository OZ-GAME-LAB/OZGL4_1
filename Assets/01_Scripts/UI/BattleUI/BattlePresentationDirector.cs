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
    ///  2) 결과(Resolving), 양쪽 같은 박자로 (RMS):
    ///     ① 행동 배지 + "+ATK!" 동시에, 총합에 공격력 더함 → ② "x배율", 최종 수치로 → ③ 카운터 결과 문구 + 피해/회복 숫자
    ///  (행동 공개 단계와 배지: RMS. 선공 표시는 ActionCardsPanel이 카드 선택 중에 보여 준다)
    ///  데미지 계산의 공격력은 양쪽 모두 판정 결과에서 거꾸로 구한다 (RMS)
    /// 플레이어 총합은 굴림 연출이 끝날 때마다 갱신하고, 몬스터 총합은 공개 전까지 "?"로 숨긴다.
    /// 화면의 총합은 음수도 그대로 보여 주고(-3), 행동할 때만 0으로 보정된다 (데미지 계산 시작 때 -3 → 0 튕김, RMS).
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
        [Tooltip("① 행동 배지 + 공격력 단계를 보여 주는 시간")]
        [SerializeField] private float _actionRevealSeconds = 0.8f;

        [Header("시간(초)")]
        [SerializeField] private float _revealSeconds = 0.8f;
        [SerializeField] private float _bannerSeconds = 0.9f;
        [Tooltip("① 안에서, 음수 총합이 0으로 바뀌는 걸 보여 주는 시간 (음수가 없으면 건너뜀)")]
        [SerializeField] private float _clampSeconds = 0.35f;
        [Tooltip("② 콤보 배율 단계를 보여 주는 시간 (배율이 없으면 건너뜀)")]
        [SerializeField] private float _calcStepSeconds = 0.6f;
        [Tooltip("③ 결과(막음!/빗나감, 피해 숫자)를 보여 준 뒤 배지를 닫기까지의 시간")]
        [SerializeField] private float _afterResolveSeconds = 0.5f;

        private int _attackPenalty;   // 이번 전투의 플레이어 공격력 감소량 (마몬 디버프, 없으면 0) (RMS)

        private void Awake() => _banner.gameObject.SetActive(false);

        private void OnEnable()
        {
            SystemEventBus.Subscribe<NodeEnteredEvent>(OnNodeEntered);
            SystemEventBus.Subscribe<BattleStartedEvent>(OnBattleStarted);
            SystemEventBus.Subscribe<BattlePhaseChangedEvent>(OnPhaseChanged);
            SystemEventBus.Subscribe<TotalsRevealedEvent>(OnTotalsRevealed);
            SystemEventBus.Subscribe<TurnResolvedEvent>(OnTurnResolved);
            UIEventBus.Subscribe<RollAnimationFinishedEvent>(OnRollAnimationFinished);
        }

        private void OnDisable()
        {
            SystemEventBus.Unsubscribe<NodeEnteredEvent>(OnNodeEntered);
            SystemEventBus.Unsubscribe<BattleStartedEvent>(OnBattleStarted);
            SystemEventBus.Unsubscribe<BattlePhaseChangedEvent>(OnPhaseChanged);
            SystemEventBus.Unsubscribe<TotalsRevealedEvent>(OnTotalsRevealed);
            SystemEventBus.Unsubscribe<TurnResolvedEvent>(OnTurnResolved);
            UIEventBus.Unsubscribe<RollAnimationFinishedEvent>(OnRollAnimationFinished);
        }

        // ================= 이벤트 =================

        private void OnNodeEntered(in NodeEnteredEvent e) => _attackPenalty = PlayerAttackPenalty.From(e.Encounter);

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

            // 공개 때는 보정 전 총합(음수 가능)을 그대로 보여 준다. 0 보정은 데미지 계산이 시작될 때 (RMS)
            _playerTotal.ShowValue(e.PlayerRawTotal);   // 목표를 넘으면 TotalView가 회색(버스트)으로 표시
            _enemyTotal.ShowValue(e.EnemyRawTotal);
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
            bool pActed = r.Player.Acted, eActed = r.Enemy.Acted;

            // 1) 행동 공개 + 공격력: 양쪽 배지와 "+ATK!"가 동시에 뜨고 총합에 공격력이 더해진다 (6 → 8)
            if (_playerBadge != null) _playerBadge.Show(r.Player.Action);
            if (_enemyBadge != null) _enemyBadge.Show(r.Enemy.Action);

            // 음수 총합은 여기서 0으로 바뀌며 튕긴다 → 잠깐 보여 준 뒤 공격력을 더한다 (RMS)
            bool clamped = false;
            if (pActed) clamped |= _playerTotal.BeginCalculation(r.Player.Total);
            if (eActed) clamped |= _enemyTotal.BeginCalculation(r.Enemy.Total);
            if (clamped) await Wait(_clampSeconds, ct);

            if (pActed) _playerTotal.PlayAttackStep(r.Player.Total, AttackFromResult(r.Player), ReducedAttack());
            if (eActed) _enemyTotal.PlayAttackStep(r.Enemy.Total, AttackFromResult(r.Enemy));
            await Wait(_actionRevealSeconds, ct);

            // 2) 콤보 배율: "x2"가 뜨고 최종 수치로 바뀐다 (8 → 16). 어느 쪽도 배율이 없으면 기다리지 않는다
            bool combo = false;
            if (pActed) combo |= _playerTotal.PlayComboStep(r.Player.MultiplierPercent, r.Player.Power);
            if (eActed) combo |= _enemyTotal.PlayComboStep(r.Enemy.MultiplierPercent, r.Enemy.Power);
            if (combo) await Wait(_calcStepSeconds, ct);

            // 3) 결과: 카운터 결과 문구("막음!" / "빗나감")와 피해/회복 숫자가 함께 나온다
            if (_playerBadge != null && r.Player.Action == BattleAction.Counter) _playerBadge.ShowCounterResult(r.Player.CounterTriggered);
            if (_enemyBadge != null && r.Enemy.Action == BattleAction.Counter) _enemyBadge.ShowCounterResult(r.Enemy.CounterTriggered);

            // 피해/회복 숫자와 블랙잭 이펙트는 연출 담당(VFX)이 구독하는 UI 이벤트로 요청한다
            if (r.Player.DamageDealt > 0) UIEventBus.Publish(new DamageTextRequestedEvent(false, r.Player.DamageDealt, false));
            if (r.Enemy.DamageDealt > 0) UIEventBus.Publish(new DamageTextRequestedEvent(true, r.Enemy.DamageDealt, false));
            if (r.Player.HealedAmount > 0) UIEventBus.Publish(new DamageTextRequestedEvent(true, r.Player.HealedAmount, true));
            if (r.Enemy.HealedAmount > 0) UIEventBus.Publish(new DamageTextRequestedEvent(false, r.Enemy.HealedAmount, true));
            if (r.Player.Outcome == RollOutcome.Blackjack && r.Player.Acted)
                UIEventBus.Publish(new BlackjackEffectRequestedEvent(r.Player.MultiplierPercent / 100f));

            await Wait(_afterResolveSeconds, ct);

            HideBadges();
            UIEventBus.Publish(new PresentationFinishedEvent());
        }

        private void HideBadges()
        {
            if (_playerBadge != null) _playerBadge.Hide();
            if (_enemyBadge != null) _enemyBadge.Hide();
        }

        // 판정 결과에는 공격력이 따로 없어서 수치에서 거꾸로 구한다: Power = (총합 + 공격력) × 배율
        // 플레이어도 같은 방식: Run.Current.Atk를 그대로 쓰면 마몬 디버프(공격력 감소)가 빠진다 (RMS)
        private static int AttackFromResult(in SideResult s)
        {
            if (s.MultiplierPercent <= 0) return 0;
            int baseValue = (int)Math.Round(s.Power * 100.0 / s.MultiplierPercent);
            return Math.Max(0, baseValue - s.Total);
        }

        // 마몬 디버프로 실제로 깎인 공격력 (RMS)
        private int ReducedAttack()
            => Data.Run.HasRun ? PlayerAttackPenalty.Applied(Data.Run.Current.Atk, _attackPenalty) : 0;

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
