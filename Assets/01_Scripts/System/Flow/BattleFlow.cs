using AI.BossDebuff;
using Core;
using Cysharp.Text;
using Data;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Dice;
using DiceHero.GameSystem.Events;
using DiceHero.GameSystem.Items;
using System;

namespace DiceHero.GameSystem.Battle
{
    /// <summary>
    /// 전투 흐름 상태 머신 (명령 구동, 동기식).
    /// Rolling → Revealing → ChoosingAction → Resolving → (다음 턴 Rolling | Ended)
    /// UI/입력은 Try* 명령을 호출하고, 연출이 끝나면 CompletePresentation()을 호출한다.
    /// AutoAdvancePresentation=true면 연출 대기를 건너뛴다(스킵/테스트/자동 스킵 설정용).
    /// 모든 이벤트는 단계 전환 이후에 발행되므로, 핸들러 안에서 명령을 다시 호출해도 안전하다(재진입 보호).
    /// 메인 스레드 전용.
    /// </summary>
    public sealed partial class BattleFlow
    {
        private readonly BossDebuffController _bossDebuffs = new BossDebuffController();
        private readonly BattleItemEngine _items = new BattleItemEngine();

        private BattleSetup _setup;
        private readonly AI.MonsterEffect.MonsterEffectController _monsterEffect = new AI.MonsterEffect.MonsterEffectController();
        private BattlePhase _phase = BattlePhase.Idle;
        private int _turnIndex;

        private DiceTurnState _pTurn;
        private DiceTurnState _eTurn;
        private readonly DiceSelection[] _singleSelection = new DiceSelection[1];
        private readonly DiceSelection[] _enemyBuffer = new DiceSelection[3];   // 여유 크기: 옛 AI가 여러 칸을 채워도 안전, 실제 사용은 buffer[0] 하나

        private int _enemyHp;
        private int _enemyAttackBonus;
        private int _enemyEffectState;
        private int _pCounterLeft;
        private int _eCounterLeft;
        private BattleAction _pAction;
        private BattleAction _eAction;
        private RollOutcome _pOutcome;
        private RollOutcome _eOutcome;
        private bool _pCanCounter;
        private bool _pActionReady;
        private bool _presentationAck;
        private bool _pumping;
        private TurnResult _lastResult;

        public bool AutoAdvancePresentation { get; set; }
        public BattlePhase Phase => _phase;
        public int TurnIndex => _turnIndex;
        public bool IsActive => _phase != BattlePhase.Idle && _phase != BattlePhase.Ended;
        public TurnResult LastResult => _lastResult;
        public int PlayerRunningTotal => _pTurn.Total;
        public bool IsPlayerStopped => _pTurn.Stopped;
        public bool PlayerFacesHidden => _bossDebuffs.HidePlayerFaces;

        public bool CanPlayerStop =>
            _setup != null &&
            _phase == BattlePhase.Rolling &&
            !_pTurn.Stopped &&
            _pTurn.RollCount >= _setup.MinRollsBeforeStop &&
            _bossDebuffs.CanStop(
                in _pTurn,
                HasRollablePlayerDice,
                _setup.TargetNumber);

        private bool HasRollablePlayerDice =>
            _setup != null &&
            DiceRoller.GetRollableMask(
                _setup.Inventory.Slots,
                _setup.Inventory.Capacity,
                in _pTurn) != 0;

        // ================= 시작/중단 =================

        public bool Begin(BattleSetup setup)
        {
            if (setup == null || setup.Player == null || setup.Inventory == null || setup.PlayerRng == null
                || setup.Enemy == null || setup.Enemy.Brain == null || setup.Enemy.Rng == null || setup.Enemy.Slots == null)
            {
                Utils.LogError("[BattleFlow] BattleSetup이 올바르지 않아 전투를 시작할 수 없음");
                return false;
            }
            if (IsActive)
            {
                Utils.LogWarning("[BattleFlow] 이미 진행 중인 전투가 있음");
                return false;
            }

            _setup = setup;
            _turnIndex = 0;
            _items.Begin(setup);   // 적 체력 동기화/특성 제거는 적 체력 확정 전에 적용
            _enemyHp = setup.Enemy.MaxHp;
            _enemyAttackBonus = 0;
            _enemyEffectState = 0;
            _monsterEffect.Begin(setup.Enemy);
            _pCounterLeft = setup.Player.CounterCount;
            _eCounterLeft = setup.Enemy.CounterCapacity;

            setup.Inventory.ResetBattleState();

            // 추가
            _bossDebuffs.Begin(setup);

            setup.Inventory.SetLocked(true);   // 전투 중 인벤토리 변경 차단 (전투 종료/중단 시 자동 해제)

            DiceSlot[] eSlots = setup.Enemy.Slots;
            for (int i = 0; i < eSlots.Length; i++) eSlots[i]?.ResetBattleState();

            if (setup.Enemy.Brain is IEnemyBattleLifecycle lifecycle)
                lifecycle.OnBattleStarted();

            SystemEventBus.Publish(new BattleStartedEvent(setup.Enemy.EnemyId, setup.TargetNumber));
            PublishEnemyDice(setup.Enemy);
            PublishHp();

            StartTurn();
            Pump();
            return true;
        }

        /// <summary>타이틀로 나가기 등. 결과 없이 전투를 끝내고 잠금을 푼다.</summary>
        public void Abort()
        {
            if (!IsActive) return;

            // 추가
            _bossDebuffs.End();
            _monsterEffect.End();
            _enemyAttackBonus = 0;
            _enemyEffectState = 0;
            _items.End();

            _setup.Inventory.SetLocked(false);
            _setup = null;
            SetPhase(BattlePhase.Idle);
        }

        // ================= 플레이어 명령 =================

        /// <summary>주사위 1개를 골라 굴린다 (UI 버튼용, 할당 없음). Choose 주사위만 chosenValue를 지정한다.</summary>
        public bool TryPlayerRoll(int slotIndex, int chosenValue, out DiceRollError error)
        {
            _singleSelection[0] = new DiceSelection(slotIndex, chosenValue);
            return TryPlayerRoll(new ReadOnlySpan<DiceSelection>(_singleSelection, 0, 1), out error);
        }

        /// <param name="error">단계가 맞지 않거나 이미 스탑했으면 Stopped를 반환한다.</param>
        public bool TryPlayerRoll(ReadOnlySpan<DiceSelection> selection, out DiceRollError error)
        {
            if (_phase != BattlePhase.Rolling || _pTurn.Stopped)
            {
                error = DiceRollError.Stopped;
                return false;
            }

            var inv = _setup.Inventory;
            if (!DiceRoller.TryRoll(inv.Slots, inv.Capacity, selection, ref _pTurn, _setup.PlayerRng,
                                    out DiceRollBatch batch, out error, _setup.TargetNumber))
                return false;

            // 보스 디버프 추가: 실제 굴림 결과를 전달한 뒤 표시·스탑 정보를 발행한다.
            _items.OnPlayerRolled(ref _pTurn, ref batch);   // 첫 굴림 2배 등: 이벤트 발행 전에 batch를 고친다
            _bossDebuffs.OnPlayerRolled(in batch, _setup.TargetNumber);
            if (_setup.BossDebuff != null)
                SystemEventBus.Publish(new DiceRolledEvent(true, in batch,
                    _bossDebuffs.HidePlayerFaces, CanPlayerStop, _bossDebuffs.ForcePlayerBurst));
            else
                SystemEventBus.Publish(new DiceRolledEvent(true, in batch));
            if (batch.GoldDelta != 0)
            {
                // 황금 주사위: 골드는 RunState에 바로 반영 (0 미만 보정 포함)
                RunState p = _setup.Player;
                int before = p.Gold;
                int goldDelta = ItemInventory.ScaleGoldGain(p, batch.GoldDelta);   // DP 획득량 증가 (양수만)
                p.AddGold(goldDelta);
                SystemEventBus.Publish(new GoldDeltaEvent(goldDelta));
                if (p.Gold != before) SystemEventBus.Publish(new GoldChangedEvent(p.Gold, p.Gold - before));
            }

            // 보스 디버프 추가: 강제 버스트는 총합과 관계없이 즉시 턴 굴림을 종료한다.
            if (_bossDebuffs.ForcePlayerBurst && !_pTurn.Stopped)
            {
                StopPlayer();
                Pump();
                return true;
            }

            if (DiceRoller.IsOutOfDice(inv.Slots, inv.Capacity, in _pTurn))
                StopPlayer();   // 더 굴릴 주사위가 없으면 자동 스탑

            Pump();
            return true;
        }

        public bool TryPlayerStop(out BattleFlowError error)
        {
            if (_phase != BattlePhase.Rolling || _pTurn.Stopped) { error = BattleFlowError.WrongPhase; return false; }
            if (_pTurn.RollCount < _setup.MinRollsBeforeStop) { error = BattleFlowError.MustRollFirst; return false; }

            // 보스 디버프 추가: 루시퍼 등 스탑 제한을 같은 규칙으로 검사한다.
            if (!_bossDebuffs.CanStop(in _pTurn, HasRollablePlayerDice, _setup.TargetNumber))
            {
                error = BattleFlowError.StopBlockedByDebuff;
                return false;
            }

            StopPlayer();
            error = BattleFlowError.None;
            Pump();
            return true;
        }

        public bool TryChooseAction(BattleAction action, out BattleFlowError error)
        {
            if (_phase != BattlePhase.ChoosingAction || _pActionReady) { error = BattleFlowError.WrongPhase; return false; }

            bool allowed = action == BattleAction.Attack || action == BattleAction.Heal
                           || (action == BattleAction.Counter && _pCanCounter);
            if (!allowed) { error = BattleFlowError.ActionNotAllowed; return false; }

            _pAction = action;
            _pActionReady = true;
            error = BattleFlowError.None;
            Pump();
            return true;
        }

        /// <summary>공개 연출 / 결과 연출이 끝났음을 알린다. 해당 단계가 아니면 무시.</summary>
        public void CompletePresentation()
        {
            if (_phase != BattlePhase.Revealing && _phase != BattlePhase.Resolving) return;
            _presentationAck = true;
            Pump();
        }

        // ================= 진행 엔진 =================

        // 대기 조건이 없는 구간을 연속으로 진행한다. 재진입 시에는 바깥 루프가 변경된 상태를 이어서 처리.
        private void Pump()
        {
            if (_pumping) return;
            _pumping = true;
            try
            {
                while (true)
                {
                    switch (_phase)
                    {
                        case BattlePhase.Rolling:
                            if (_pTurn.Stopped && _eTurn.Stopped) { Reveal(); continue; }
                            return;

                        case BattlePhase.Revealing:
                            if (AutoAdvancePresentation || _presentationAck) { _presentationAck = false; EnterChoosing(); continue; }
                            return;

                        case BattlePhase.ChoosingAction:
                            if (_pActionReady) { Resolve(); continue; }
                            return;

                        case BattlePhase.Resolving:
                            if (AutoAdvancePresentation || _presentationAck) { _presentationAck = false; FinishResolving(); continue; }
                            return;

                        default:
                            return;
                    }
                }
            }
            finally { _pumping = false; }
        }

        private void StartTurn()
        {
            _turnIndex++;
            _pTurn.Reset();
            _eTurn.Reset();
            _pAction = BattleAction.None;
            _eAction = BattleAction.None;
            _pActionReady = false;
            _presentationAck = false;
            _items.BeginTurn();

            // 보스 디버프 추가: 턴별 버스트·눈금 숨김 상태 갱신.
            _bossDebuffs.BeginTurn(_turnIndex);
            int? turnBonus = _setup.Enemy.Effect?.GetTurnAttackBonus(_turnIndex);
            if (turnBonus.HasValue) _enemyAttackBonus = turnBonus.Value;
            _monsterEffect.BeginTurn(_turnIndex, _enemyAttackBonus);
            SetPhase(BattlePhase.Rolling);

            RunEnemyRolls();

            var inv = _setup.Inventory;
            if (DiceRoller.IsOutOfDice(inv.Slots, inv.Capacity, in _pTurn))
                StopPlayer();   // 전부 봉인되는 등 굴릴 수 있는 주사위가 없는 경우
        }

        private void StopPlayer()
        {
            _pTurn.Stop();
            SystemEventBus.Publish(new RollStoppedEvent(true, _pTurn.Total));
        }

        // 적은 플레이어와 독립적으로 굴린다. 값은 공개 전까지 이벤트로 내보내지 않는다.
        private void RunEnemyRolls()
        {
            EnemyBattleData e = _setup.Enemy;
            RunState p = _setup.Player;

            for (int guard = 0; guard < DiceRoller.MaxRollsPerTurn && !_eTurn.Stopped; guard++)
            {
                uint mask = DiceRoller.GetRollableMask(e.Slots, e.SlotCount, in _eTurn);
                if (mask == 0) break;

                var ctx = new EnemyRollContext
                {
                    TargetNumber = _setup.TargetNumber,
                    RawTotal = _eTurn.RawTotal,
                    RollCount = _eTurn.RollCount,
                    RollableMask = mask,
                    Slots = e.Slots,
                    SlotCount = e.SlotCount,
                    SelfHp = _enemyHp,
                    SelfMaxHp = e.MaxHp,
                    OpponentHp = p.Hp,
                    OpponentMaxHp = p.MaxHp
                };

                int n = e.Brain.DecideRoll(in ctx, _enemyBuffer);
                if (n <= 0) break;
                if (n > DiceRoller.MaxDicePerRoll) n = DiceRoller.MaxDicePerRoll;

                if (!DiceRoller.TryRoll(e.Slots, e.SlotCount, new ReadOnlySpan<DiceSelection>(_enemyBuffer, 0, n),
                                        ref _eTurn, e.Rng, out DiceRollBatch batch, out DiceRollError error, _setup.TargetNumber))
                {
                    Utils.LogWarning(ZString.Format("[BattleFlow] 적 굴리기 실패(AI 선택 오류): {0}", error));
                    break;
                }

                if (e.Brain is IEnemyBattleLifecycle lifecycle)
                    lifecycle.OnRollResolved(in batch);
            }

            _eTurn.Stop();
            SystemEventBus.Publish(new RollStoppedEvent(false, -1));   // 총합은 공개 전이라 -1
        }

        private void Reveal()
        {
            int target = _setup.TargetNumber;
            _items.OnReveal(ref _pTurn, target, _bossDebuffs.ForcePlayerBurst);   // 버스트 방어
            int pTotal = _pTurn.Total;
            int eTotal = _eTurn.Total;
            _pOutcome = BattleResolver.Judge(pTotal, target);
            _eOutcome = BattleResolver.Judge(eTotal, target);
            if (_bossDebuffs.ForcePlayerBurst) _pOutcome = RollOutcome.Burst;

            SideInput pInput = PlayerInput(BattleAction.None);
            _pCanCounter = BattleResolver.CanChooseCounter(in pInput, _pOutcome, _eOutcome);

            SetPhase(BattlePhase.Revealing);   // 단계 전환 후 발행: 핸들러가 바로 CompletePresentation을 호출해도 안전
            // 판정은 0 보정 값, 화면 표시는 보정 전 값(음수 가능)을 함께 보낸다 (RMS)
            SystemEventBus.Publish(new TotalsRevealedEvent(pTotal, eTotal, target, _pOutcome, _eOutcome,
                                                           _pOutcome != RollOutcome.Burst, _pCanCounter,
                                                           _pTurn.RawTotal, _eTurn.RawTotal));
        }

        private void EnterChoosing()
        {
            // 상태를 모두 준비한 뒤 마지막에 단계를 전환한다 (전환 이벤트 핸들러가 바로 행동을 선택해도 안전)
            _pActionReady = _pOutcome == RollOutcome.Burst;   // 버스트면 플레이어 선택 불필요

            // 적은 플레이어의 선택을 모른 채 총합만 보고 결정한다
            if (_eOutcome != RollOutcome.Burst)
            {
                SideInput eInput = EnemyInput(BattleAction.Attack);
                SideInput pInput = PlayerInput(BattleAction.None);
                RunState p = _setup.Player;

                int pPercent = _pOutcome == RollOutcome.Blackjack ? _setup.Rules.PlayerBlackjackPercent(p.Combo + 1) : 100;
                int ePercent = _eOutcome == RollOutcome.Blackjack ? _setup.Rules.EnemyBlackjackPercent : 100;

                var ctx = new EnemyActionContext
                {
                    TargetNumber = _setup.TargetNumber,
                    SelfTotal = _eTurn.Total,
                    OpponentTotal = _pTurn.Total,
                    SelfOutcome = _eOutcome,
                    OpponentOutcome = _pOutcome,
                    SelfHp = _enemyHp,
                    SelfMaxHp = _setup.Enemy.MaxHp,
                    OpponentHp = p.Hp,
                    OpponentMaxHp = p.MaxHp,
                    SelfPower = BattleResolver.ComputeActionPower(in eInput, _enemyHp, ePercent),
                    OpponentPower = BattleResolver.ComputePower(_pTurn.Total, pInput.Attack, pPercent),
                    CanCounter = BattleResolver.CanChooseCounter(in eInput, _eOutcome, _pOutcome),
                    SelfCounterLeft = _eCounterLeft,
                    SelfAttack = eInput.Attack,
                    SelfEffect = eInput.Effect,
                    SelfAttackBonus = eInput.AttackBonus,
                    SelfEffectState = eInput.EffectState,
                    OpponentAttack = pInput.Attack,
                    OpponentCounterLeft = _pCounterLeft,
                    SelfCounterBanned = eInput.CounterBanned,
                    OpponentCounterBanned = pInput.CounterBanned,
                    PlayerComboCount = p.Combo,
                    Rules = _setup.Rules,
                    HasAiState = true
                };
                // 강제 버스트로 행동할 수 없는 상대의 위력은 0으로 전달한다.
                if (_pOutcome == RollOutcome.Burst) ctx.OpponentPower = 0;
                _eAction = _setup.Enemy.Brain.DecideAction(in ctx);
            }

            SetPhase(BattlePhase.ChoosingAction);
        }

        private void Resolve()
        {
            var input = new TurnInput(PlayerInput(_pAction), EnemyInput(_eAction), _setup.TargetNumber, _setup.Player.Combo);
            TurnResult r = BattleResolver.Resolve(in input, in _setup.Rules);
            _items.OnResolved(ref r, in input, _turnIndex);   // 아이템 효과로 결과 보정 (State 재계산)

            _monsterEffect.OnTurnResolved(in input, in r);

            int prevCombo = _setup.Player.Combo;
            _setup.Player.SetHpFromBattle(r.Player.HpAfter);
            _setup.Player.SetComboFromBattle(r.ComboCountAfter); ;
            _enemyHp = r.Enemy.HpAfter;
            _enemyAttackBonus = r.Enemy.NextTurnAttackBonus;
            _enemyEffectState = r.Enemy.EffectState;
            _pCounterLeft = r.Player.CounterLeftAfter;
            _eCounterLeft = r.Enemy.CounterLeftAfter;
            _lastResult = r;

            if (_setup.Enemy.Brain is IEnemyBattleLifecycle lifecycle)
                lifecycle.OnTurnResolved(in r);

            SetPhase(BattlePhase.Resolving);

            SystemEventBus.Publish(new TurnResolvedEvent(in r));
            PublishHp();
            if (prevCombo != r.ComboCountAfter)
                SystemEventBus.Publish(new ComboChangedEvent(r.ComboCountAfter,
                    r.ComboCountAfter > 0 ? r.Player.MultiplierPercent / 100f : 1f));
        }

        private void FinishResolving()
        {
            BattleState state = _lastResult.State;
            if (state == BattleState.Ongoing)
            {
                StartTurn();
                return;
            }

            // 추가: 승리·패배로 전투가 끝날 때 정리한다.
            _bossDebuffs.End();
            _monsterEffect.End();
            _enemyAttackBonus = 0;
            _enemyEffectState = 0;

            _setup.Inventory.SetLocked(false);
            if (state == BattleState.PlayerWon) _items.OnBattleWon();   // 잠금이 풀린 뒤 (주사위 약탈)
            _items.End();
            _setup = null;
            SetPhase(BattlePhase.Ended);
            SystemEventBus.Publish(new BattleEndedEvent(state == BattleState.PlayerWon));
        }

        // ================= 보조 =================

        private SideInput PlayerInput(BattleAction action)
        {
            RunState p = _setup.Player;
            int attack = p.Atk - _setup.PlayerAttackPenalty;
            if (attack < 0) attack = 0;
            int pT = _pTurn.Total, eT = _eTurn.Total;
            attack += _items.StatBonus(action, pT, eT);               // 아이템: 공격력 증가
            int dmgBonus = _items.DamageBonus(action, pT, eT);        // 아이템: 공격 피해 증가
            return new SideInput(_pTurn.RawTotal, p.Hp, p.MaxHp, attack, _pCounterLeft,
                _setup.PlayerCounterBanned, action, _bossDebuffs.ForcePlayerBurst, null, dmgBonus, 0);
        }

        private SideInput EnemyInput(BattleAction action)
        {
            EnemyBattleData e = _setup.Enemy;
            return new SideInput(_eTurn.RawTotal, _enemyHp, e.MaxHp, e.Attack, _eCounterLeft, false, action, false, e.Effect, _enemyAttackBonus, _enemyEffectState);
        }

        private void PublishEnemyDice(EnemyBattleData e)
        {
            int count = 0;
            for (int i = 0; i < e.Slots.Length && i < e.SlotCount; i++) if (e.Slots[i] != null) count++;

            var ids = new string[count];  // 전투당 1회 할당, 이벤트와 공유
            int n = 0;
            for (int i = 0; i < e.Slots.Length && i < e.SlotCount; i++)
                if (e.Slots[i] != null) ids[n++] = e.Slots[i].Definition.Id;

            SystemEventBus.Publish(new EnemyDiceInfoEvent(e.EnemyId, count, ids));
        }

        private void PublishHp()
        {
            SystemEventBus.Publish(new HpChangedEvent(true, _setup.Player.Hp, _setup.Player.MaxHp));
            SystemEventBus.Publish(new HpChangedEvent(false, _enemyHp, _setup.Enemy.MaxHp));
        }

        private void SetPhase(BattlePhase phase)
        {
            _phase = phase;
            SystemEventBus.Publish(new BattlePhaseChangedEvent(phase, _turnIndex));
        }
    }
}