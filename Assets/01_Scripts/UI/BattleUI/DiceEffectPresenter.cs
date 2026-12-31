using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Data;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Battle;
using DiceHero.GameSystem.Dice;
using DiceHero.GameSystem.Events;
using DiceHero.UI.Events;
using UnityEngine;

namespace DiceHero.UI.Battle
{
    /// <summary>
    /// 특수 주사위 연출. BattlePresentationDirector가 만들어 쓰므로 씬에 따로 붙이지 않는다.
    ///  - 교환·강탈: 총합 공개 뒤에 두 숫자가 자리를 바꾸거나, 빼앗은 만큼 날아간다 (판정도 이때 계산된다)
    ///  - 치유·파괴: 총합 옆 문구 + 스탯 숫자 강조. 쓸 때까지 남는다
    ///  - 희생: 데미지 숫자 + 맞는 동작 + HP 바. 플레이어는 굴림이 끝난 순간, 몬스터는 총합 공개 때
    ///    (판정은 몬스터가 굴리는 턴 시작에 바로 깎으므로, 화면에서는 공개 때까지 기다린다)
    ///  - 폭군: 조건을 달성했는지만 알려 준다. 문구는 Director의 데미지 계산에서
    /// 몬스터 쪽과 교환·강탈은 BattleFlow의 DiceTurnsRevealedEvent가 있어야 나온다.
    /// 작성자: RMS
    /// </summary>
    public sealed class DiceEffectPresenter
    {
        [Serializable]
        public sealed class Settings
        {
            [Tooltip("\"SWAP!\" 문구를 보여 준 뒤 숫자가 움직일 때까지")]
            [Min(0f)] public float swapLeadSeconds = 0.35f;
            [Tooltip("두 총합이 자리를 바꾸는 시간")]
            [Min(0.05f)] public float swapSeconds = 0.55f;
            [Tooltip("자리를 바꿀 때 위아래로 휘는 높이 (px)")]
            public float swapArc = 34f;
            [Tooltip("빼앗은 숫자가 날아가는 시간")]
            [Min(0.05f)] public float stealSeconds = 0.5f;
            [Tooltip("교환·강탈이 끝난 총합을 보여 주는 시간")]
            [Min(0f)] public float holdSeconds = 0.5f;
            [Tooltip("희생 주사위로 쓰러진 뒤 게임 오버 화면이 뜰 때까지")]
            [Min(0f)] public float deathSeconds = 0.9f;
        }

        private readonly TotalView _playerTotal, _enemyTotal;
        private readonly DiceRollPopup _rollPopup;
        private readonly Settings _s;
        private readonly CancellationToken _ct;

        private BattlePhase _phase;
        private DiceTurnState _playerTurn, _enemyTurn;       // 이번 턴의 굴림 (공개 직전 상태)
        private DiceActionBoost _playerBoost, _enemyBoost;   // 아직 안 쓴 강화 (BattleFlow와 같은 규칙으로 센다)
        private int _rolledAttack, _rolledHeal;              // 이번 턴에 굴려서 화면에 먼저 더해 둔 플레이어 강화
        private int _playerHp = -1, _enemyHp = -1;
        private int _playerSelfDamage, _enemySelfDamage;     // 깎였지만 아직 안 보여 준 희생 피해

        private DiceEffectType _rolledEffect;   // 지금 굴러가는 주사위
        private int _rolledValue;
        private bool _rolledHidden;

        // 희생 주사위로 쓰러지면 판정이 바로 끝나 버린다 → 게임 오버 화면은 연출이 끝나길 기다린다
        private static bool s_dying;
        private static Action s_afterDeath;

        public DiceEffectPresenter(TotalView playerTotal, TotalView enemyTotal, DiceRollPopup rollPopup, Settings settings, CancellationToken ct)
        {
            _playerTotal = playerTotal;
            _enemyTotal = enemyTotal;
            _rollPopup = rollPopup;
            _s = settings;
            _ct = ct;
        }

        /// <summary>희생 주사위로 쓰러지는 연출이 끝나면 실행한다. 연출 중이 아니면 바로 실행한다.</summary>
        public static void WhenDeathShown(Action action)
        {
            if (s_dying) s_afterDeath += action;
            else action();
        }

        public void Enable()
        {
            s_dying = false;
            s_afterDeath = null;
            SystemEventBus.Subscribe<BattleStartedEvent>(OnBattleStarted);
            SystemEventBus.Subscribe<BattlePhaseChangedEvent>(OnPhaseChanged);
            SystemEventBus.Subscribe<HpChangedEvent>(OnHpChanged);
            SystemEventBus.Subscribe<DiceRolledEvent>(OnDiceRolled);
            SystemEventBus.Subscribe<DiceTurnsRevealedEvent>(OnTurnsRevealed);
            SystemEventBus.Subscribe<TurnResolvedEvent>(OnTurnResolved);
        }

        public void Disable()
        {
            s_dying = false;
            s_afterDeath = null;
            SystemEventBus.Unsubscribe<BattleStartedEvent>(OnBattleStarted);
            SystemEventBus.Unsubscribe<BattlePhaseChangedEvent>(OnPhaseChanged);
            SystemEventBus.Unsubscribe<HpChangedEvent>(OnHpChanged);
            SystemEventBus.Unsubscribe<DiceRolledEvent>(OnDiceRolled);
            SystemEventBus.Unsubscribe<DiceTurnsRevealedEvent>(OnTurnsRevealed);
            SystemEventBus.Unsubscribe<TurnResolvedEvent>(OnTurnResolved);
        }

        // ================= 이벤트 =================

        private void OnBattleStarted(in BattleStartedEvent e)
        {
            _phase = BattlePhase.Idle;
            _playerHp = _enemyHp = -1;
            _playerSelfDamage = _enemySelfDamage = 0;
            ResetBoosts();
        }

        private void OnPhaseChanged(in BattlePhaseChangedEvent e)
        {
            _phase = e.Phase;
            switch (e.Phase)
            {
                case BattlePhase.Rolling:
                    _playerTurn = _enemyTurn = default;
                    PublishBoost(true);    // 지난 턴에 쓴 강화는 결과 연출이 끝난 지금 숫자에서 뺀다
                    PublishBoost(false);
                    break;

                case BattlePhase.Ended:
                case BattlePhase.Idle:
                    ResetBoosts();
                    // 굴리다가 희생 피해로 쓰러졌으면 공개 단계 없이 여기로 온다
                    if (_enemySelfDamage > 0 && _enemyHp <= 0) ShowEnemyDeathAsync().Forget();
                    if (_playerSelfDamage > 0 && _playerHp <= 0) ShowPlayerDeathAsync().Forget();
                    break;
            }
        }

        // 굴리는 단계에서 체력이 줄었다 = 희생 주사위. 화면에는 알맞은 순간에 보여 준다
        private void OnHpChanged(in HpChangedEvent e)
        {
            int before = e.IsPlayer ? _playerHp : _enemyHp;
            if (e.IsPlayer) _playerHp = e.Current;
            else _enemyHp = e.Current;

            if (_phase != BattlePhase.Rolling || before <= e.Current) return;
            if (e.IsPlayer) _playerSelfDamage += before - e.Current;
            else _enemySelfDamage += before - e.Current;
        }

        private void OnDiceRolled(in DiceRolledEvent e)
        {
            if (!e.IsPlayer) return;
            DiceData dice = GameData.GetDice(e.Batch.R0.DefinitionId);
            _rolledEffect = dice != null ? dice.effectType : DiceEffectType.None;
            _rolledValue = e.Batch.R0.Value;
            _rolledHidden = e.HideFace;
        }

        private void OnTurnsRevealed(in DiceTurnsRevealedEvent e)
        {
            _playerTurn = e.Player;
            _enemyTurn = e.Enemy;
        }

        private void OnTurnResolved(in TurnResolvedEvent e)
        {
            TurnResult result = e.Result;
            _playerBoost.Consume(in result.Player);
            _enemyBoost.Consume(in result.Enemy);
        }

        // ================= 굴림이 끝난 순간 (플레이어) =================

        /// <summary>플레이어의 굴림 연출이 끝났다. 총합 숫자를 바꾼 뒤에 부른다.</summary>
        public void PlayAfterRoll()
        {
            DiceEffectType effect = _rolledEffect;
            _rolledEffect = DiceEffectType.None;
            ShowSelfDamage(true);
            if (_rolledHidden) return;   // 벨페고르: 나온 눈을 알 수 있는 연출은 공개 때까지 미룬다

            switch (effect)
            {
                case DiceEffectType.AttackPowerBoost:
                    _rolledAttack += _rolledValue;
                    _playerTotal.PlayBoost(_rolledValue, 0);
                    PublishBoost(true);
                    break;
                case DiceEffectType.HealPowerBoost:
                    _rolledHeal += _rolledValue;
                    _playerTotal.PlayBoost(0, _rolledValue);
                    PublishBoost(true);
                    break;
                case DiceEffectType.SwapTotals: _playerTotal.PlaySwapNotice(); break;
                case DiceEffectType.StealTotal: _playerTotal.PlayStealReady(_rolledValue); break;
            }
        }

        // ================= 총합 공개 =================

        /// <summary>이번 턴에 교환·강탈이 있어서 공개 뒤에 총합이 바뀌는지.</summary>
        public bool ChangesTotals => _playerTurn.SwapTotals || _enemyTurn.SwapTotals || _playerTurn.StealAmount > 0 || _enemyTurn.StealAmount > 0;

        /// <summary>교환·강탈이 적용되기 전 총합 (음수 가능).</summary>
        public int RawTotalBefore(bool isPlayer) => isPlayer ? _playerTurn.RawTotal : _enemyTurn.RawTotal;

        /// <summary>폭군의 주사위로 마무리해 블랙잭을 만들었는지.</summary>
        public bool IsTyrant(bool isPlayer) => isPlayer ? _playerTurn.TyrantBlackjack : _enemyTurn.TyrantBlackjack;

        /// <summary>총합이 공개된 순간 함께 보여 줄 것: 몬스터의 희생 피해와 강화, 가려져 있던 플레이어의 강화.</summary>
        public void PlayOnReveal()
        {
            ShowSelfDamage(true);    // 보통은 굴림이 끝났을 때 이미 보여 줬다
            ShowSelfDamage(false);

            int attack = _playerTurn.AttackBoost - _rolledAttack, heal = _playerTurn.HealBoost - _rolledHeal;
            _rolledAttack = _rolledHeal = 0;

            // BattleFlow.BankDiceBoost와 같은 규칙
            _playerBoost.Attack += _playerTurn.AttackBoost;
            _playerBoost.Heal += _playerTurn.HealBoost;
            _enemyBoost.Attack += _enemyTurn.AttackBoost;
            _enemyBoost.Heal += _enemyTurn.HealBoost;

            if (attack > 0 || heal > 0) _playerTotal.PlayBoost(attack, heal);
            if (_enemyTurn.AttackBoost > 0 || _enemyTurn.HealBoost > 0) _enemyTotal.PlayBoost(_enemyTurn.AttackBoost, _enemyTurn.HealBoost);
            PublishBoost(true);
            PublishBoost(false);
        }

        /// <summary>교환 → 강탈 순서 (DiceRoller.ResolveTotalEffects와 같은 순서). 끝나면 판정에 쓰는 최종 총합을 보여 준다.</summary>
        public async UniTask PlayTotalChanges(int finalPlayer, int finalEnemy, CancellationToken ct)
        {
            int player = _playerTurn.RawTotal, enemy = _enemyTurn.RawTotal;

            // 둘 다 교환을 굴렸으면 두 번 바뀌어 제자리로 돌아온다
            if (_playerTurn.SwapTotals)
            {
                (player, enemy) = (enemy, player);
                await Swap(_playerTotal, player, enemy, ct);
            }
            if (_enemyTurn.SwapTotals)
            {
                (player, enemy) = (enemy, player);
                await Swap(_enemyTotal, player, enemy, ct);
            }

            if (_playerTurn.StealAmount > 0)
            {
                int amount = _playerTurn.StealAmount;
                await Steal(_playerTotal, player += amount, _enemyTotal, enemy -= amount, amount, ct);
            }
            if (_enemyTurn.StealAmount > 0)
            {
                int amount = _enemyTurn.StealAmount;
                await Steal(_enemyTotal, enemy += amount, _playerTotal, player -= amount, amount, ct);
            }

            // 버스트 방어 유물 등으로 더 바뀐 값
            if (player != finalPlayer) { _playerTotal.ShowValue(finalPlayer); _playerTotal.Punch(); }
            if (enemy != finalEnemy) { _enemyTotal.ShowValue(finalEnemy); _enemyTotal.Punch(); }
        }

        private async UniTask Swap(TotalView roller, int player, int enemy, CancellationToken ct)
        {
            roller.PlaySwapNotice();
            await Wait(_s.swapLeadSeconds, ct);

            _playerTotal.PlayMoveTo(_enemyTotal, _s.swapSeconds, _s.swapArc);     // 위로 돌아서
            _enemyTotal.PlayMoveTo(_playerTotal, _s.swapSeconds, -_s.swapArc);    // 아래로 돌아서
            await Wait(_s.swapSeconds, ct);

            _playerTotal.ShowValue(player, true);   // 도착한 순간 숫자를 바꾸고 제자리로
            _enemyTotal.ShowValue(enemy, true);
            _playerTotal.Punch();
            _enemyTotal.Punch();
            await Wait(_s.holdSeconds, ct);
        }

        private async UniTask Steal(TotalView thief, int thiefValue, TotalView victim, int victimValue, int amount, CancellationToken ct)
        {
            victim.ShowValue(victimValue, true);
            victim.Punch();
            victim.PlayStealNotice(-amount);
            thief.PlayStealFlight(victim, amount, _s.stealSeconds);
            await Wait(_s.stealSeconds, ct);

            thief.ShowValue(thiefValue, true);
            thief.Punch();
            thief.PlayStealNotice(amount);
            await Wait(_s.holdSeconds, ct);
        }

        // ================= 희생 =================

        // 숫자를 요청하면 HP 바(BattleHud)와 효과음(AudioEventBinder)도 이 순간에 같이 움직인다
        private bool ShowSelfDamage(bool isPlayer)
        {
            int amount = isPlayer ? _playerSelfDamage : _enemySelfDamage;
            if (amount <= 0) return false;
            if (isPlayer) _playerSelfDamage = 0;
            else _enemySelfDamage = 0;

            UIEventBus.Publish(new DamageTextRequestedEvent(isPlayer, amount, false));
            if (BattleStage.Current != null) BattleStage.Current.PlaySelfDamage(isPlayer);
            return true;
        }

        private async UniTaskVoid ShowEnemyDeathAsync()
        {
            ShowSelfDamage(false);
            await Wait(BattleStage.Current != null ? BattleStage.Current.KnockbackSeconds : 0.18f, _ct);
            PlayDeath(false);
        }

        private async UniTaskVoid ShowPlayerDeathAsync()
        {
            s_dying = true;
            while (_rollPopup != null && _rollPopup.IsPlaying) await UniTask.Yield(_ct);
            ShowSelfDamage(true);
            await Wait(BattleStage.Current != null ? BattleStage.Current.KnockbackSeconds : 0.18f, _ct);
            PlayDeath(true);
            await Wait(_s.deathSeconds, _ct);

            s_dying = false;
            Action after = s_afterDeath;
            s_afterDeath = null;
            after?.Invoke();
        }

        private static void PlayDeath(bool isPlayer)
        {
            if (BattleStage.Current != null) BattleStage.Current.PlayDeath(isPlayer);
            UIEventBus.Publish(new BattleStepEvent(BattleStep.Death, isPlayer, BattleAction.None, false, 0));
        }

        // ================= 강화 숫자 =================

        private void ResetBoosts()
        {
            _playerBoost = _enemyBoost = default;
            _rolledAttack = _rolledHeal = 0;
            PublishBoost(true);
            PublishBoost(false);
        }

        private void PublishBoost(bool isPlayer)
        {
            UIEventBus.Publish(isPlayer
                ? new DiceBoostChangedEvent(true, _playerBoost.Attack + _rolledAttack, _playerBoost.Heal + _rolledHeal)
                : new DiceBoostChangedEvent(false, _enemyBoost.Attack, _enemyBoost.Heal));
        }

        private static UniTask Wait(float seconds, CancellationToken ct)
            => seconds <= 0f ? UniTask.CompletedTask : UniTask.Delay(TimeSpan.FromSeconds(seconds), DelayType.UnscaledDeltaTime, cancellationToken: ct);
    }
}
