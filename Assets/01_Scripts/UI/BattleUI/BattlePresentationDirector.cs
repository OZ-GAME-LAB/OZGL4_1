using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Data;
using DG.Tweening;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Battle;
using DiceHero.GameSystem.Events;
using DiceHero.GameSystem.Tutorial;
using DiceHero.UI.Events;
using TMPro;
using UnityEngine;

namespace DiceHero.UI.Battle
{
    /// <summary>
    /// 전투 연출 진행자. BattleFlow는 연출이 끝났다는 신호(PresentationFinishedEvent)를 받을 때까지 기다리므로,
    /// 이 클래스가 두 구간의 연출을 재생하고 끝나면 신호를 보낸다.
    ///  1) 총합 공개(Revealing): 굴림 연출이 끝나길 기다린 뒤 몬스터 총합 공개 → BLACK JACK!! / BUST!! 문구
    ///  2) 결과(Resolving): 선공이 끝난 뒤 후공, 순서대로 하나씩 (RMS)
    ///     한쪽의 차례 = 행동 배지 + "+ATK!" → 총합 변화 → "x배율" → 총합 변화 → 공격/회복 동작 → 상대가 맞음 (숫자, 이펙트, HP 바)
    ///     카운터는 공격이 들어올 때 발동한다: 상대가 공격하는 차례에 "막음!" → 반격. 끝까지 공격이 없으면 마지막에 "빗나감"
    ///     선공에 쓰러진 쪽은 차례가 오지 않는다
    ///  매 순간 BattleStepEvent를 발행한다 (효과음은 이걸 구독하면 화면과 딱 맞는다). 캐릭터 동작과 이펙트는 BattleStage에 직접 시킨다.
    ///  데미지 계산의 공격력은 양쪽 모두 판정 결과에서 거꾸로 구한다 (RMS)
    /// 플레이어 총합은 굴림 연출이 끝날 때마다 갱신하고, 몬스터 총합은 공개 전까지 "?"로 숨긴다.
    /// 벨페고르가 눈금을 숨긴 턴에는 플레이어 총합도 공개 전까지 "?"로 숨긴다.
    /// 화면의 총합은 음수도 그대로 보여 주고(-3), 행동할 때만 0으로 보정된다 (데미지 계산 시작 때 -3 → 0 튕김, RMS).
    /// 특수 주사위(교환·강탈·치유·파괴·희생)는 DiceEffectPresenter가 맡고, 여기서는 알맞은 순간에 부른다 (RMS).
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
        [Tooltip("문구 연출 (Result_Text). 비워 두면 문구만 커지며 나온다 (RMS)")]
        [SerializeField] private OutcomeBannerView _outcomeBanner;
        [Tooltip("플레이어 블랙잭 때 총합 숫자가 물드는 색. 몬스터는 문구와 같은 색 (RMS)")]
        [SerializeField] private Color _playerBlackjackTotalColor = new Color(1f, 0.82f, 0.25f);

        [Header("굴림 연출 (대기용, 선택)")]
        [SerializeField] private DiceRollPopup _rollPopup;

        [Header("행동 공개 (선택)")]
        [SerializeField] private ActionBadgeView _playerBadge;
        [SerializeField] private ActionBadgeView _enemyBadge;
        [Tooltip("한쪽 차례에서 행동 배지 + 공격력 단계를 보여 주는 시간")]
        [SerializeField] private float _actionRevealSeconds = 0.8f;

        [Header("시간(초)")]
        [SerializeField] private float _revealSeconds = 0.8f;
        [SerializeField] private float _bannerSeconds = 0.9f;
        [Tooltip("음수 총합이 0으로 바뀌는 걸 보여 주는 시간 (음수가 없으면 건너뜀)")]
        [SerializeField] private float _clampSeconds = 0.35f;
        [Tooltip("콤보 배율 단계를 보여 주는 시간 (배율이 없으면 건너뜀)")]
        [SerializeField] private float _calcStepSeconds = 0.6f;
        [Tooltip("\"+13 ATK!\", \"x2.25\" 문구가 뜬 뒤 총합 숫자가 바뀔 때까지의 시간 (RMS)")]
        [SerializeField, Min(0f)] private float _numberDelaySeconds = 0.35f;
        [Tooltip("총합 숫자가 바뀐 뒤 다음 단계로 넘어가기 전에 최소한 보여 주는 시간 (RMS)")]
        [SerializeField, Min(0f)] private float _numberHoldSeconds = 0.4f;
        [Tooltip("후공까지 모두 끝난 뒤 배지를 닫기까지의 시간")]
        [SerializeField] private float _afterResolveSeconds = 0.5f;

        [Tooltip("선공의 결과를 보여 준 뒤 후공이 시작될 때까지")]
        [SerializeField, Min(0f)] private float _betweenSeconds = 0.5f;
        [Tooltip("카운터 \"막음!\" 뒤 반격이 나갈 때까지")]
        [SerializeField, Min(0f)] private float _counterGapSeconds = 0.3f;
        [Tooltip("버스트로 행동하지 못한 쪽의 배지를 보여 주는 시간")]
        [SerializeField, Min(0f)] private float _noActionSeconds = 0.6f;

        [Header("특수 주사위 (RMS)")]
        [SerializeField] private DiceEffectPresenter.Settings _diceEffects = new DiceEffectPresenter.Settings();

        private DiceEffectPresenter _dice;
        private bool _hidePlayerTotal;
        private int _attackPenalty;   // 이번 전투의 플레이어 공격력 감소량 (마몬 디버프, 없으면 0) (RMS)

        private void Awake()
        {
            _banner.gameObject.SetActive(false);
            _dice = new DiceEffectPresenter(_playerTotal, _enemyTotal, _rollPopup, _diceEffects, this.GetCancellationTokenOnDestroy());
        }

        private void OnEnable()
        {
            SystemEventBus.Subscribe<NodeEnteredEvent>(OnNodeEntered);
            SystemEventBus.Subscribe<BattleStartedEvent>(OnBattleStarted);
            SystemEventBus.Subscribe<BattlePhaseChangedEvent>(OnPhaseChanged);
            SystemEventBus.Subscribe<TotalsRevealedEvent>(OnTotalsRevealed);
            SystemEventBus.Subscribe<TurnResolvedEvent>(OnTurnResolved);
            UIEventBus.Subscribe<RollAnimationFinishedEvent>(OnRollAnimationFinished);
            _dice.Enable();
        }

        private void OnDisable()
        {
            SystemEventBus.Unsubscribe<NodeEnteredEvent>(OnNodeEntered);
            SystemEventBus.Unsubscribe<BattleStartedEvent>(OnBattleStarted);
            SystemEventBus.Unsubscribe<BattlePhaseChangedEvent>(OnPhaseChanged);
            SystemEventBus.Unsubscribe<TotalsRevealedEvent>(OnTotalsRevealed);
            SystemEventBus.Unsubscribe<TurnResolvedEvent>(OnTurnResolved);
            UIEventBus.Unsubscribe<RollAnimationFinishedEvent>(OnRollAnimationFinished);
            _dice.Disable();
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
            _hidePlayerTotal = e.HidePlayerTotal;
            if (_hidePlayerTotal) _playerTotal.ShowHidden();
            else _playerTotal.ShowValue(0);     // 새 턴: 내 총합 0, 몬스터는 숨김
            _enemyTotal.ShowHidden();
            HideBadges();
        }

        private void OnRollAnimationFinished(in RollAnimationFinishedEvent e)
        {
            if (!_hidePlayerTotal)
            {
                _playerTotal.ShowValue(e.RunningTotal);   // 일반 턴에는 굴리는 동안 내 총합을 계속 표시한다
                _playerTotal.Punch();
            }
            _dice.PlayAfterRoll();   // 희생 피해, 강화 문구 등 (RMS)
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
            // 교환·강탈이 있으면 적용되기 전 총합부터 보여 주고, 바뀌는 모습을 이어서 보여 준다 (RMS)
            bool changes = _dice.ChangesTotals;
            _playerTotal.ShowValue(changes ? _dice.RawTotalBefore(true) : e.PlayerRawTotal, true);   // 목표를 넘으면 TotalView가 회색(버스트)으로 표시
            _enemyTotal.ShowValue(changes ? _dice.RawTotalBefore(false) : e.EnemyRawTotal);
            _playerTotal.Punch();
            _enemyTotal.Punch();
            _dice.PlayOnReveal();
            await Wait(_revealSeconds, ct);
            if (changes) await _dice.PlayTotalChanges(e.PlayerRawTotal, e.EnemyRawTotal, ct);

            await PlayOutcomeBanner(true, e.PlayerOutcome, _playerBlackjackColor, ct);
            await PlayOutcomeBanner(false, e.EnemyOutcome, _enemyBlackjackColor, ct);

            await TutorialGate.Hold(TutorialHoldPoint.AfterReveal);   // 튜토리얼 설명 (튜토리얼이 아니면 즉시 통과)
            UIEventBus.Publish(new PresentationFinishedEvent());
        }

        private async UniTaskVoid ResolveAsync(TurnResult r)
        {
            CancellationToken ct = this.GetCancellationTokenOnDestroy();
            bool first = r.PlayerActedFirst;   // true = 플레이어가 선공
            HideBadges();

            // 1) 선공 차례 → 2) 후공 차례
            await PlayTurnOf(first, r, ct);
            if (HasOwnTurn(!first, r))
            {
                BattleAction firstAction = Side(first, r).Action;
                if (firstAction == BattleAction.Attack || firstAction == BattleAction.Heal) await Wait(_betweenSeconds, ct);
                await PlayTurnOf(!first, r, ct);
            }

            // 3) 공격이 들어오지 않아 헛돈 카운터 (둘 다 카운터면 선공부터)
            if (IsCounterMissed(first, r) && Side(!first, r).Action == BattleAction.Heal) await Wait(_betweenSeconds, ct);   // 상대 회복을 본 뒤에
            if (PlayCounterMiss(first, r) && IsCounterMissed(!first, r)) await Wait(_counterGapSeconds, ct);
            PlayCounterMiss(!first, r);

            // 4) 턴이 끝날 때 발동하는 특성 회복 (좀비, 재생술사)
            int playerHeal = IsHealedByOwnHit(true, r) ? 0 : TraitHeal(true, r);
            int enemyHeal = IsHealedByOwnHit(false, r) ? 0 : TraitHeal(false, r);
            if (playerHeal > 0 || enemyHeal > 0)
            {
                await Wait(_betweenSeconds, ct);
                if (playerHeal > 0) PlayHeal(true, r, playerHeal);
                if (enemyHeal > 0) PlayHeal(false, r, enemyHeal);
            }

            // 5) 아이템 효과 (회복 공유, 역류, 격턴 재생, 흡혈 등): 판정 뒤에 숫자로 보여 준다
            int itemHeal = r.Player.ItemHeal;
            int itemDamage = r.Enemy.ItemDamage;
            if (itemHeal > 0 || itemDamage > 0)
            {
                await Wait(_betweenSeconds, ct);
                if (itemDamage > 0) UIEventBus.Publish(new DamageTextRequestedEvent(false, itemDamage, false));
                if (itemHeal > 0) PlayHeal(true, r, itemHeal);
            }

            await Wait(_afterResolveSeconds, ct);

            HideBadges();
            await TutorialGate.Hold(TutorialHoldPoint.AfterResolve);
            UIEventBus.Publish(new PresentationFinishedEvent());
        }

        // ----- 한쪽의 차례 -----

        private async UniTask PlayTurnOf(bool isPlayer, TurnResult r, CancellationToken ct)
        {
            SideResult me = Side(isPlayer, r);
            await RevealAction(isPlayer, r, false, ct);

            switch (me.Action)
            {
                case BattleAction.Attack: await PlayAttackTurn(isPlayer, r, ct); break;

                case BattleAction.Heal:
                    if (Impact != null) await Wait(Impact.PrepareHeal(isPlayer, r), ct);   // 블랙잭 회복이면 먼저 다가간다 (RMS)
                    PlayHeal(isPlayer, r, me.HealedAmount);
                    if (me.DamageDealt > 0)   // 회복 반전 특성: 회복이 상대에게 피해로도 들어간다
                    {
                        await Wait(_counterGapSeconds, ct);
                        await Swing(isPlayer, r, ct);
                        await PlayHit(isPlayer, r, ct);
                    }
                    break;

                case BattleAction.None:   // 버스트: 행동하지 못함. 둘 다 못 하면 빗나감 이펙트도
                    PublishStep(BattleStep.NoEffect, isPlayer, r);
                    if (Side(!isPlayer, r).Action == BattleAction.None && Stage != null) Stage.PlayMiss(isPlayer);
                    await Wait(_noActionSeconds, ct);
                    break;

                // 카운터: 여기서는 배지만. 결과는 상대가 공격할 때(막음!) 또는 맨 끝(빗나감)에 나온다
            }
        }

        private async UniTask PlayAttackTurn(bool isPlayer, TurnResult r, CancellationToken ct)
        {
            SideResult me = Side(isPlayer, r);

            if (me.WasBlocked)
            {
                // 상대가 카운터: 후공이라 아직 안 보여 줬으면 공격이 닿기 전에 먼저 공개한다
                if (isPlayer == r.PlayerActedFirst) await RevealAction(!isPlayer, r, true, ct);

                await Swing(isPlayer, r, ct);
                ActionBadgeView badge = Badge(!isPlayer);
                if (badge != null) badge.ShowCounterResult(true);
                PublishStep(BattleStep.CounterBlock, !isPlayer, r);
                await Wait(_counterGapSeconds, ct);

                await Swing(!isPlayer, r, ct);   // 반격
                await PlayHit(!isPlayer, r, ct);
                return;
            }

            await Swing(isPlayer, r, ct);

            if (me.EffectReversed)   // 공격 반전 특성: 공격이 상대를 회복시킨다
            {
                PlayHeal(!isPlayer, r, Side(!isPlayer, r).HealedAmount);
                return;
            }

            if (me.DamageDealt <= 0)
            {
                if (Stage != null) Stage.PlayMiss(isPlayer);
                PublishStep(BattleStep.NoEffect, isPlayer, r);
                return;
            }

            await PlayHit(isPlayer, r, ct);

            if (IsHealedByOwnHit(isPlayer, r))   // 약탈자: 때린 직후 회복
            {
                await Wait(_counterGapSeconds, ct);
                PlayHeal(isPlayer, r, TraitHeal(isPlayer, r));
            }
        }

        // 행동 배지 + 데미지 계산: 음수 보정 → "+ATK!" → 총합 변화 → "x배율" → 총합 변화
        private async UniTask RevealAction(bool isPlayer, TurnResult r, bool keepOtherBadge, CancellationToken ct)
        {
            SideResult me = Side(isPlayer, r);

            // 끝난 쪽 배지는 치운다. 카운터는 결과가 나올 때까지 남겨 둔다
            ActionBadgeView other = Badge(!isPlayer);
            if (!keepOtherBadge && other != null && Side(!isPlayer, r).Action != BattleAction.Counter) other.Hide();

            ActionBadgeView badge = Badge(isPlayer);
            if (badge != null) badge.Show(me.Action);
            PublishStep(BattleStep.ActionReveal, isPlayer, r);
            if (me.Action == BattleAction.None) return;

            TotalView total = isPlayer ? _playerTotal : _enemyTotal;
            if (total.BeginCalculation(me.Total)) await Wait(_clampSeconds, ct);   // 음수 총합이 0으로 바뀌며 튕긴다

            // 회복에는 공격력 대신 회복력이 더해진다 (RMS)
            int bonus = BonusFromResult(me);
            bool adds = me.Action == BattleAction.Heal
                ? total.PlayHealStep(bonus)
                : total.PlayAttackStep(bonus, isPlayer ? ReducedAttack() : 0);
            if (adds)
            {
                await Wait(_numberDelaySeconds, ct);   // 문구를 먼저 읽게 하고 숫자를 바꾼다 (RMS)
                total.ApplyNumber(me.Total + bonus);
                await Wait(HoldAfterNumber(_actionRevealSeconds), ct);
            }
            else await Wait(_actionRevealSeconds, ct);   // 더할 값이 없으면 배지만 보여 준다

            if (total.PlayComboStep(me.MultiplierPercent))
            {
                await Wait(_numberDelaySeconds, ct);
                total.ApplyNumber(me.Power);
                PublishStep(BattleStep.ComboApply, isPlayer, r);   // 효과음은 숫자가 바뀌는 순간에
                await Wait(HoldAfterNumber(_calcStepSeconds), ct);
            }
            else total.ApplyNumber(me.Power, false);   // 배율이 없으면 숫자만 맞춘다

            // 폭군의 주사위: 판정이 피해에만 따로 2배를 곱하므로(Power에는 없음) 여기서 한 단계 더 보여 준다 (RMS)
            if (!IsTyrantHit(isPlayer, me)) return;
            total.PlayTyrantStep();
            await Wait(_numberDelaySeconds, ct);
            total.ApplyNumber((int)Math.Min(int.MaxValue, me.Power * 2L));
            PublishStep(BattleStep.ComboApply, isPlayer, r);
            await Wait(HoldAfterNumber(_calcStepSeconds), ct);
        }

        // BattleResolver.Execute와 같은 조건: 카운터에 막히거나 특성으로 바뀐 공격에는 2배가 붙지 않는다 (RMS)
        private bool IsTyrantHit(bool isPlayer, in SideResult me)
            => _dice.IsTyrant(isPlayer) && me.Action == BattleAction.Attack && me.Outcome == RollOutcome.Blackjack
               && !me.WasBlocked && !me.EffectReversed && !me.EffectReduced;

        // 단계 시간에서 문구가 먼저 쓴 시간을 뺀다. 숫자가 바뀐 모습은 적어도 _numberHoldSeconds만큼 보여 준다 (RMS)
        private float HoldAfterNumber(float stepSeconds) => Mathf.Max(_numberHoldSeconds, stepSeconds - _numberDelaySeconds);

        // ----- 한 순간씩 (동작 + 숫자 + 신호) -----

        /// <summary>공격 동작을 시작하고 상대에게 닿을 때까지 기다린다.</summary>
        private async UniTask Swing(bool isPlayer, TurnResult r, CancellationToken ct)
        {
            if (Impact != null) await Wait(Impact.PrepareHit(isPlayer, r), ct);   // 블랙잭 타격이면 먼저 다가간다 (RMS)
            if (Stage != null) Stage.PlayAttack(isPlayer);
            PublishStep(BattleStep.AttackStart, isPlayer, r);
            // 캐릭터 동작이 게임 속도를 따르므로 여기도 게임 속도로 기다린다
            await WaitGameTime(Stage != null ? Stage.GetAttackImpactSeconds(isPlayer) : 0.1f, ct);
        }

        /// <summary>attacker의 공격이 닿은 순간. 상대가 쓰러졌으면 사망까지 이어서.</summary>
        private async UniTask PlayHit(bool attackerIsPlayer, TurnResult r, CancellationToken ct)
        {
            SideResult attacker = Side(attackerIsPlayer, r);
            if (Stage != null) Stage.PlayHit(attackerIsPlayer, attacker);
            if (attacker.DamageDealt > 0)
                UIEventBus.Publish(new DamageTextRequestedEvent(!attackerIsPlayer, attacker.DamageDealt, false));
            PublishStep(BattleStep.Hit, attackerIsPlayer, r, attacker.DamageDealt);
            if (attackerIsPlayer && attacker.Outcome == RollOutcome.Blackjack)
                UIEventBus.Publish(new BlackjackEffectRequestedEvent(attacker.MultiplierPercent / 100f));

            if (Side(!attackerIsPlayer, r).HpAfter > 0) return;
            await WaitGameTime(Stage != null ? Stage.KnockbackSeconds : 0.18f, ct);
            if (Stage != null) Stage.PlayDeath(!attackerIsPlayer);
            PublishStep(BattleStep.Death, !attackerIsPlayer, r);
        }

        private void PlayHeal(bool isPlayer, TurnResult r, int amount)
        {
            SideResult me = Side(isPlayer, r);
            if (Stage != null) Stage.PlayHeal(isPlayer, me);
            if (amount > 0) UIEventBus.Publish(new DamageTextRequestedEvent(isPlayer, amount, true));
            PublishStep(BattleStep.Heal, isPlayer, r, amount);
        }

        private bool PlayCounterMiss(bool isPlayer, TurnResult r)
        {
            if (!IsCounterMissed(isPlayer, r)) return false;
            ActionBadgeView badge = Badge(isPlayer);
            if (badge != null) badge.ShowCounterResult(false);
            if (Stage != null) Stage.PlayMiss(isPlayer);
            PublishStep(BattleStep.CounterMiss, isPlayer, r);
            return true;
        }

        private static void PublishStep(BattleStep step, bool isPlayer, in TurnResult r, int amount = 0)
        {
            SideResult s = Side(isPlayer, r);
            UIEventBus.Publish(new BattleStepEvent(step, isPlayer, s.Action, s.Outcome == RollOutcome.Blackjack, amount));
        }

        // ----- 판정 결과 읽기 -----

        private static BattleStage Stage => BattleStage.Current;   // 씬에 없으면 null (동작 없이 숫자와 배지만)
        private static BattleImpact Impact => BattleImpact.Current;   // 씬에 없으면 null (RMS)
        private static SideResult Side(bool isPlayer, in TurnResult r) => isPlayer ? r.Player : r.Enemy;
        private ActionBadgeView Badge(bool isPlayer) => isPlayer ? _playerBadge : _enemyBadge;

        // 후공에게 따로 보여 줄 차례가 있는지. 이미 쓰러졌거나, 카운터가 선공 차례에 발동했으면 없다
        private static bool HasOwnTurn(bool isPlayer, in TurnResult r)
        {
            SideResult me = Side(isPlayer, r);
            if (me.HpAfter <= 0 && !me.Acted) return false;
            if (me.Action == BattleAction.None) return true;
            return me.Acted && !me.CounterTriggered;
        }

        private static bool IsCounterMissed(bool isPlayer, in TurnResult r)
        {
            SideResult me = Side(isPlayer, r);
            return me.Action == BattleAction.Counter && me.Acted && !me.CounterTriggered;
        }

        // 회복 행동이 아닌데 회복한 양 (몬스터 특성). 상대의 반전 공격으로 회복한 건 그 차례에 이미 보여 줬으므로 뺀다.
        // 회복을 고른 턴에는 판정 결과가 합쳐져 있어서 회복 행동에 함께 나온다
        private static int TraitHeal(bool isPlayer, in TurnResult r)
        {
            SideResult me = Side(isPlayer, r), other = Side(!isPlayer, r);
            if (me.Action == BattleAction.Heal) return 0;
            if (other.Action == BattleAction.Attack && other.EffectReversed) return 0;
            return me.HealedAmount;
        }

        // 때린 직후 회복하는 특성(약탈자)인지. 턴 끝 회복(좀비, 재생술사)은 EffectAmount에 회복량이 들어 있다
        private static bool IsHealedByOwnHit(bool isPlayer, in TurnResult r)
        {
            SideResult me = Side(isPlayer, r);
            return me.Action == BattleAction.Attack && me.DamageDealt > 0 && me.EffectAmount == 0 && TraitHeal(isPlayer, r) > 0;
        }

        private void HideBadges()
        {
            if (_playerBadge != null) _playerBadge.Hide();
            if (_enemyBadge != null) _enemyBadge.Hide();
        }

        // 공격이면 더해진 공격력, 회복이면 더해진 회복력 (RMS)
        // 판정 결과에는 공격력이 따로 없어서 수치에서 거꾸로 구한다: Power = (총합 + 공격력) × 배율
        // 플레이어도 같은 방식: Run.Current.Atk를 그대로 쓰면 마몬 디버프(공격력 감소)가 빠진다 (RMS)
        private static int BonusFromResult(in SideResult s)
        {
            if (s.MultiplierPercent <= 0) return 0;
            int baseValue = (int)Math.Round(s.Power * 100.0 / s.MultiplierPercent);
            return Math.Max(0, baseValue - s.Total);
        }

        // 마몬 디버프로 실제로 깎인 공격력 (RMS)
        private int ReducedAttack()
            => Data.Run.HasRun ? PlayerAttackPenalty.Applied(Data.Run.Current.Atk, _attackPenalty) : 0;

        private async UniTask PlayOutcomeBanner(bool isPlayer, RollOutcome outcome, Color blackjackColor, CancellationToken ct)
        {
            if (outcome == RollOutcome.Under) return;
            bool bust = outcome == RollOutcome.Burst;
            UIEventBus.Publish(new OutcomeShownEvent(isPlayer, outcome));   // 문구가 나오는 순간 (효과음용, RMS)
            Color color = bust ? _bustColor : blackjackColor;
            if (_outcomeBanner == null)
            {
                await ShowBanner(bust ? "BUST!!" : "BLACK JACK!!", color, ct);
                return;
            }

            // 숫자와 문구를 같이 움직인다. 걸리는 시간은 그대로라 효과음 박자도 그대로다 (RMS)
            TotalView total = isPlayer ? _playerTotal : _enemyTotal;
            if (bust) total.PlayBust();
            else total.PlayBlackjack(isPlayer ? _playerBlackjackTotalColor : color);
            _outcomeBanner.Play(isPlayer, bust, color, _bannerSeconds);
            await Wait(_bannerSeconds, ct);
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

        private static UniTask WaitGameTime(float seconds, CancellationToken ct)
            => UniTask.Delay(TimeSpan.FromSeconds(seconds), DelayType.DeltaTime, cancellationToken: ct);

        private static UniTask Wait(float seconds, CancellationToken ct)
            => seconds <= 0f ? UniTask.CompletedTask : UniTask.Delay(TimeSpan.FromSeconds(seconds), DelayType.UnscaledDeltaTime, cancellationToken: ct);
    }
}
