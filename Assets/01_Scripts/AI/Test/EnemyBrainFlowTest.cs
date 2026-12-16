using System;
using System.Collections.Generic;
using AI.BossDebuff;
using Core;
using Data;
using UnityEngine;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Events;
using DiceHero.GameSystem.Inventory;
using DiceHero.GameSystem.Run;
using Team = DiceHero.GameSystem.Battle;
using Dice = DiceHero.GameSystem.Dice;

namespace AI
{
    // 실제 팀 전투 로직을 사용하는 독립 테스트.
    // 저장 파일과 원본 데이터는 변경하지 않는다.
    public sealed class EnemyBrainFlowTest : MonoBehaviour
    {
        [SerializeField] private GameDatabase _database;
        [SerializeField] private string _monsterId = "MON_SLIME";
        [SerializeField] private int _loop = 1;
        [SerializeField] private LoopPhase _phase = LoopPhase.Start;
        [SerializeField] private bool _useTestDiceIds;

        [SerializeField]
        private string[] _testDiceIds =
        {
            "DICE_NORMAL",
            "DICE_NORMAL"
        };

        [SerializeField] private bool _usePlayerDiceIds;
        [SerializeField] private string[] _playerTestDiceIds = { "DICE_NORMAL", "DICE_NORMAL", "DICE_NORMAL" };
        [SerializeField] private int _playerAttackOverride = -1;
        [SerializeField] private bool _fillPlayerSlots;
        [SerializeField] private bool _useFixedPlayerFace;
        [SerializeField] private int _fixedPlayerFace = 1;
        [SerializeField] private bool _allowDisabledMonster = true;
        [SerializeField] private bool _useFixedSeed = true;
        [SerializeField] private int _seed = 1737;
        [SerializeField] private int _lastSeed;

        [SerializeField]
        private DiceRiskProfile _riskProfile = DiceRiskProfile.Balanced;

        [SerializeField, Range(0f, 1f)]
        private float _variety = 0.7f;

        [SerializeField] private float _repeatPenalty = 8f;
        [SerializeField] private float _counterCost = 10f;

        [SerializeField, Range(0f, 1f)]
        private float _counterCap = 0.4f;

        [SerializeField] private int _enemyCounterCount = 1;
        [SerializeField] private int _playerSlot;
        [SerializeField] private int _chosenValue;

        [SerializeField]
        private Team.BattleAction _playerAction = Team.BattleAction.Attack;

        [SerializeField, TextArea] private string _report;

        private Team.BattleFlow _flow;
        private DiceInventory _inventory;
        private EnemyBrain _brain;
        private Team.BattleSetup _setup;
        private Team.RollOutcome _playerOutcome;
        private bool _cleanupReported;
        private bool _enemyBurst;
        private uint _usedMask;
        private int _playerRolls;

        public string Report => _report;
        public int LastSeed => _lastSeed;
        public bool HasBattle => _flow != null;

        public Team.BattlePhase Phase =>
            _flow?.Phase ?? Team.BattlePhase.Idle;

        public int Turn => _flow?.TurnIndex ?? 0;

        public bool CanRoll =>
            Phase == Team.BattlePhase.Rolling &&
            !_flow.IsPlayerStopped;

        public bool CanStop => _flow != null && _flow.CanPlayerStop;

        public bool CanChoose =>
            Phase == Team.BattlePhase.ChoosingAction;

        private void OnEnable()
        {
            SystemEventBus.Subscribe<BattlePhaseChangedEvent>(OnPhase);
            SystemEventBus.Subscribe<TotalsRevealedEvent>(OnRevealed);
            SystemEventBus.Subscribe<TurnResolvedEvent>(OnResolved);
            SystemEventBus.Subscribe<DiceRolledEvent>(OnRolled);
        }

        private void OnDisable()
        {
            SystemEventBus.Unsubscribe<BattlePhaseChangedEvent>(OnPhase);
            SystemEventBus.Unsubscribe<TotalsRevealedEvent>(OnRevealed);
            SystemEventBus.Unsubscribe<TurnResolvedEvent>(OnResolved);
            SystemEventBus.Unsubscribe<DiceRolledEvent>(OnRolled);

            Clear();
        }

        public void BeginTest()
        {
            Run(() =>
            {
                if (!Application.isPlaying)
                    throw new InvalidOperationException(
                        "Play 모드에서 실행하세요.");

                Clear();

                if (_database != null)
                    GameData.Init(_database);

                if (!GameData.IsReady)
                    throw new InvalidOperationException(
                        "데이터베이스를 연결하세요.");

                if (_enemyCounterCount < 0)
                    throw new ArgumentOutOfRangeException(
                        nameof(_enemyCounterCount));

                int nextSeed = _seed;

                if (!_useFixedSeed)
                {
                    do
                    {
                        nextSeed = Guid.NewGuid().GetHashCode();
                    }
                    while (nextSeed == _lastSeed);
                }

                _lastSeed = nextSeed;
                _report = "";

                EnemyBattleData loaded;
                UnityEngine.Random.State previous =
                    UnityEngine.Random.state;

                try
                {
                    UnityEngine.Random.InitState(_lastSeed);

                    loaded = EnemyGameDataAdapter.Load(
                        _monsterId,
                        _loop,
                        _phase,
                        true,
                        _useTestDiceIds
                            ? _testDiceIds ?? Array.Empty<string>()
                            : null,
                        allowDisabledMonster: _allowDisabledMonster);
                }
                finally
                {
                    UnityEngine.Random.state = previous;
                }

                var player = RunState.CreateNew();

                for (int loop = 1; loop < _loop; loop++)
                    player.NextLoop();

                player.EnterPhase(_phase);
                if (_playerAttackOverride < -1) throw new ArgumentException("테스트 공격력은 -1 이상으로 입력하세요.");
                if (_playerAttackOverride >= 0) player.AddAtk(_playerAttackOverride - player.Atk);

                _inventory = new DiceInventory(player,
                    _useFixedPlayerFace ? new FixedFaceLookup(_fixedPlayerFace) : null);
                ConfigurePlayerDice();
                if (_fillPlayerSlots && !_usePlayerDiceIds)
                {
                    while (_inventory.Count < _inventory.Capacity)
                    {
                        if (!_inventory.TryAdd("DICE_NORMAL", out _, out var error))
                            throw new InvalidOperationException($"테스트 주사위 추가 실패: {error}");
                    }
                }

                MonsterData monster =
                    GameData.GetMonster(_monsterId.Trim());

                EnemyIntelligence level =
                    monster.tier == MonsterTier.Boss
                        ? EnemyIntelligence.FinalBoss
                        : monster.tier == MonsterTier.MidBoss
                            ? EnemyIntelligence.MidBoss
                            : EnemyIntelligence.Normal;

                _brain = new EnemyBrain(
                    new EnemyActionSettings(
                        _variety,
                        _repeatPenalty,
                        _counterCost,
                        _counterCap),
                    _riskProfile,
                    GameData.Config.enemyHealHpRatio,
                    seed: _lastSeed,
                    intelligence: level);

                string[] ids = new string[loaded.dice.Count];

                for (int i = 0; i < ids.Length; i++)
                    ids[i] = loaded.dice[i].id;

                var factory = new BattleSetupFactory(
                    _inventory,
                    unchecked((ulong)(uint)_lastSeed));

                factory.PickEnemyDice = _ => ids;
                factory.CreateBrain = _ => _brain;

                NodeType type =
                    monster.tier == MonsterTier.Boss
                        ? NodeType.Boss
                        : monster.tier == MonsterTier.MidBoss
                            ? NodeType.MidBoss
                            : NodeType.Battle;

                DropSource source =
                    monster.tier == MonsterTier.Boss
                        ? DropSource.Boss
                        : monster.tier == MonsterTier.MidBoss
                            ? DropSource.MidBoss
                            : DropSource.Normal;

                var encounter = new NodeEncounter(
                    type,
                    _loop,
                    0,
                    player.TargetNumber,
                    ids.Length,
                    player.IsAfterMidBoss,
                    loaded.monsterId,
                    source);

                Team.BattleSetup setup = factory.Create(encounter);

                if (setup == null)
                    throw new InvalidOperationException(
                        "전투 설정 생성 실패. Console을 확인하세요.");

                setup.Enemy.CounterCapacity = _enemyCounterCount;
                _setup = setup;
                _playerOutcome = Team.RollOutcome.Under;
                _cleanupReported = false;
                _usedMask = 0;
                _playerRolls = 0;

                _enemyBurst = false;

                _flow = new Team.BattleFlow
                {
                    AutoAdvancePresentation = false
                };

                WriteReport(
                    "시작",
                    "#67D5FF",
                    $"실행 Seed: {_lastSeed} · " +
                    $"{(_useFixedSeed ? "고정" : "랜덤")}\n" +
                    loaded.summary +
                    $"\nAI 등급: {level} / 판정: 팀 BattleResolver");

                if (!monster.enabled)
                {
                    WriteReport(
                        "테스트",
                        "#FFD166",
                        "비활성 몬스터를 테스트에서만 사용합니다. " +
                        "원본 데이터와 실제 등장 조건은 변경하지 않습니다.");
                }

                BossDebuffData debuff = setup.BossDebuff;

                WriteReport(
                    "디버프",
                    "#FF9AD5",
                    debuff == null
                        ? "적용할 활성 디버프 없음"
                        : $"{debuff.bossId} · {debuff.desc} · " +
                          BossDebuffController.GetStatus(debuff));

                for (int i = 0; i < PlayerSlotCount; i++)
                {
                    var slot = GetPlayerSlot(i);
                    if (slot != null)
                        WriteReport("플레이어 구성", "#67D5FF", $"{GetPlayerSlotLabel(i)} · 눈금 [{string.Join(", ", GetFaces(slot.Definition))}]");
                }
                if (!_flow.Begin(setup))
                    throw new InvalidOperationException(
                        "전투 시작에 실패했습니다.");

                WriteReport(
                    "적용",
                    "#FF9AD5",
                    $"플레이어 공격력 {player.Atk} → " +
                    $"{Math.Max(0, player.Atk - setup.PlayerAttackPenalty)} " +
                    $"(감소량 {setup.PlayerAttackPenalty}) / " +
                    $"카운터 {(setup.PlayerCounterBanned ? "금지" : "허용")}");
            }, true);
        }

        public void ReuseLastSeed()
        {
            _seed = _lastSeed;
            _useFixedSeed = true;
        }

        public void RunTurn()
        {
            if (!HasBattle || Phase == Team.BattlePhase.Ended)
                return;

            int turn = Turn;

            for (int guard = 0; guard < 8 && Turn == turn; guard++)
            {
                Team.BattlePhase before = Phase;
                int rollsBefore = _playerRolls;

                if (before == Team.BattlePhase.Rolling)
                {
                    if (_playerRolls == 0 || !CanStop)
                        RollAvailable();

                    if (CanStop)
                        StopPlayer();
                }
                else if (before == Team.BattlePhase.Revealing)
                {
                    CompletePresentation();
                }
                else if (before == Team.BattlePhase.ChoosingAction)
                {
                    ChooseAction();
                }
                else
                {
                    return;
                }

                if (Phase == before && _playerRolls == rollsBefore)
                    return;
            }
        }

        public void RollAvailable()
        {
            if (!CanRoll)
                return;

            for (int i = 0; i < _inventory.Capacity && i < 32; i++)
            {
                Dice.DiceSlot slot = _inventory.GetSlot(i);

                if ((_usedMask & (1u << i)) != 0 ||
                    slot == null ||
                    slot.Sealed ||
                    slot.UsageLimitReached)
                {
                    continue;
                }

                _playerSlot = i;

                if (slot.Definition.Mode == Dice.DiceRollMode.Choose)
                {
                    bool valid = false;

                    for (int f = 0; f < slot.Definition.FaceCount; f++)
                    {
                        if (slot.Definition.GetFace(f) == _chosenValue)
                            valid = true;
                    }

                    if (!valid)
                        _chosenValue = slot.Definition.GetFace(0);
                }

                RollPlayer();
                return;
            }

            WriteReport("입력 거절", "#FFD166", "굴릴 수 있는 플레이어 주사위가 없습니다.", LogType.Warning);
        }

        public void RollPlayer() => Run(() =>
        {
            RequireFlow();

            if (!_flow.TryPlayerRoll(
                _playerSlot,
                _chosenValue,
                out var error))
            {
                WriteReport("입력 거절", "#FFD166", $"{GetPlayerSlotLabel(_playerSlot)} · 굴리기 거절: {error}", LogType.Warning);
            }
        });

        public void StopPlayer() => Run(() =>
        {
            RequireFlow();

            if (!_flow.TryPlayerStop(out var error))
                WriteReport("입력 거절", "#FFD166", $"스탑 거절: {error}", LogType.Warning);
        });

        public void CompletePresentation() => Run(() =>
        {
            RequireFlow();
            _flow.CompletePresentation();
        });

        public void ChooseAction() => Run(() =>
        {
            RequireFlow();

            if (!_flow.TryChooseAction(
                _playerAction,
                out var error))
            {
                WriteReport("입력 거절", "#FFD166", $"{_playerAction} 행동 거절: {error}", LogType.Warning);
            }
        });

        public void EndTest() => Clear();

        private void OnPhase(in BattlePhaseChangedEvent e)
        {
            if (_flow == null)
                return;

            if (e.Phase == Team.BattlePhase.Rolling)
            {
                _usedMask = 0;
                _playerRolls = 0;

                if (e.TurnIndex == 1)
                {
                    for (int i = 0; i < _inventory.Capacity; i++)
                    {
                        var slot = _inventory.GetSlot(i);

                        if (slot != null && slot.Sealed)
                        {
                            WriteReport(
                                "봉인",
                                "#FF9AD5",
                                $"플레이어 {slot.Definition.Id} " +
                                $"{(char)('A' + i)} · 전투 동안 사용 불가");
                        }
                    }
                }
            }

            if (e.Phase == Team.BattlePhase.Rolling && _flow.PlayerFacesHidden)
                WriteReport("디버프", "#FF9AD5", "이번 턴은 주사위 눈금을 숨기고 총합만 표시합니다.");

            if (e.Phase == Team.BattlePhase.Rolling) WriteDebuffState($"{e.TurnIndex}턴 시작");
            if (e.Phase == Team.BattlePhase.Ended || e.Phase == Team.BattlePhase.Idle) WriteCleanup();

            string name = e.Phase switch
            {
                Team.BattlePhase.Rolling => "굴리기·스탑",
                Team.BattlePhase.Revealing => "총합 공개 대기",
                Team.BattlePhase.ChoosingAction => _playerOutcome == Team.RollOutcome.Burst ? "적 행동 결정 · 플레이어 버스트로 행동 불가" : "행동 선택",
                Team.BattlePhase.Resolving => "전투 결과 · 다음 턴 대기",
                Team.BattlePhase.Ended => "전투 종료",
                _ => "대기"
            };

            WriteReport("단계", "#FFD166", $"{e.TurnIndex}턴 · {name}");

            if (e.Phase != Team.BattlePhase.ChoosingAction)
                return;

            if (_enemyBurst)
            {
                WriteReport("AI", "#C792EA", "적 버스트 · 행동 없음");
                return;
            }

            EnemyActionDecisionResult result =
                _brain.lastActionResult;

            WriteReport(
                "AI",
                "#C792EA",
                $"적 선택 {ActionName(result.action)} · {result.reason}");

            if (result.analysis == null)
                return;

            foreach (EnemyActionOption option in result.analysis.options)
            {
                WriteReport(
                    "확률",
                    "#C792EA",
                    $"{ActionName(option.action)} · " +
                    $"점수 {option.score:F2} · " +
                    $"확률 {option.probability:P1}");
            }
        }

        private void OnRevealed(in TotalsRevealedEvent e)
        {
            if (_flow == null)
                return;

            _enemyBurst =
                e.EnemyOutcome == Team.RollOutcome.Burst;
            _playerOutcome = e.PlayerOutcome;
            WriteReport("공개 판정", "#FF9AD5", $"플레이어 {OutcomeName(e.PlayerOutcome)} · 행동 가능 {YesNo(e.PlayerCanAct)} · 카운터 가능 {YesNo(e.PlayerCanCounter)} / 적 {OutcomeName(e.EnemyOutcome)}");

            WriteReport(
                "공개",
                "#67D5FF",
                $"플레이어 {e.PlayerTotal} / " +
                $"적 {e.EnemyTotal} / 목표 {e.TargetNumber}");

            for (int i = 0; i < _brain.rollResultCount; i++)
            {
                Dice.DiceFaceResult face = _brain.GetRollResult(i);

                string name =
                    GameData.GetDice(face.DefinitionId)?.name
                    ?? face.DefinitionId;

                WriteReport(
                    "적 굴림",
                    "#DCE3ED",
                    $"{name} {(char)('A' + face.SlotIndex)} · " +
                    $"나온 눈금 {face.Value}");
            }
        }

        private void OnRolled(in DiceRolledEvent e)
        {
            if (_flow == null || !e.IsPlayer)
                return;

            _playerRolls += e.Batch.Count;
            _usedMask |= 1u << e.Batch.R0.SlotIndex;

            WriteReport(
                "굴리기",
                "#DCE3ED",
                $"플레이어 {e.Batch.R0.DefinitionId} · " +
                $"눈금 {(e.HideFace ? "?" : e.Batch.R0.Value.ToString())} · " +
                $"총합 {e.Batch.RunningTotal}");
            WriteReport("굴림 규칙", e.ForceBurst ? "#FF7777" : "#FF9AD5", $"강제 버스트 {YesNo(e.ForceBurst)} · 눈금 숨김 {YesNo(e.HideFace)} · " +
                $"스탑 허용 {YesNo(e.CanStop)} · 이번 턴 {_playerRolls}회 굴림");
        }

        private void OnResolved(in TurnResolvedEvent e)
        {
            if (_flow == null)
                return;

            string outcome =
                e.Result.State == Team.BattleState.PlayerWon
                    ? "플레이어 승리"
                    : e.Result.State == Team.BattleState.PlayerLost
                        ? "적 승리"
                        : "전투 계속";

            WriteReport(
                "전투",
                "#80CBC4",
                $"플레이어 HP {e.Result.Player.HpAfter} / " +
                $"적 HP {e.Result.Enemy.HpAfter} · " +
                $"적 행동 " +
                $"{ActionName((EnemyActionType)(int)e.Result.Enemy.Action)} · " +
                $"적 카운터 잔여 {e.Result.Enemy.CounterLeftAfter} · " +
                outcome);
            WriteSideResult("플레이어", in e.Result.Player);
            WriteSideResult("적", in e.Result.Enemy);
            if (_setup != null && _setup.PlayerAttackPenalty != 0 && e.Result.Player.Outcome != Team.RollOutcome.Burst)
            {
                int attack = Math.Max(0, _setup.Player.Atk - _setup.PlayerAttackPenalty);
                int expected = Team.BattleResolver.ComputePower(e.Result.Player.Total, attack, e.Result.Player.MultiplierPercent);
                WriteReport("감소 계산 확인", "#FF9AD5", $"적용 공격력 {attack} · 예상 위력 {expected} / 실제 위력 {e.Result.Player.Power} · 일치 {YesNo(expected == e.Result.Player.Power)}");
            }
        }

        private static string ActionName(EnemyActionType action) =>
            action switch
            {
                EnemyActionType.Attack => "공격",
                EnemyActionType.Heal => "힐",
                EnemyActionType.Counter => "카운터",
                _ => "없음"
            };

        // 테스트 전용 정의 조회기. 원본 주사위 데이터는 변경하지 않는다.
        private sealed class FixedFaceLookup : IDiceDefinitionLookup
        {
            private readonly int _value;
            private readonly Dictionary<string, Dice.DiceDefinition> _cache = new Dictionary<string, Dice.DiceDefinition>();
            public FixedFaceLookup(int value) => _value = value;
            public Dice.DiceDefinition Get(string id)
            {
                if (_cache.TryGetValue(id, out var cached)) return cached;
                var original = DiceDefinitions.Get(id);
                if (original == null) return null;
                var definition = new Dice.DiceDefinition(original.Id, new[] { _value }, original.Mode, original.Effect, original.MaxUsesPerBattle);
                _cache.Add(id, definition);
                return definition;
            }
        }

        public int PlayerSlotCount => _inventory?.Capacity ?? 0;
        public Dice.DiceSlot GetPlayerSlot(int index) => _inventory != null && _inventory.IsValidSlot(index) ? _inventory.GetSlot(index) : null;

        public string GetPlayerSlotLabel(int index)
        {
            if (index < 0 || index >= PlayerSlotCount) return "유효하지 않은 슬롯";
            var slot = GetPlayerSlot(index);
            if (slot == null) return $"{(char)('A' + index)} · 빈 슬롯";
            string name = GameData.GetDice(slot.Definition.Id)?.name ?? slot.Definition.Id;
            string state = slot.Sealed ? "봉인" : slot.UsageLimitReached ? "전투 사용 횟수 소진"
                : (_usedMask & (1u << index)) != 0 ? "이번 턴 사용함" : "사용 가능";
            return $"{(char)('A' + index)} · {name} [{state}]";
        }

        private void ConfigurePlayerDice()
        {
            if (!_usePlayerDiceIds) return;
            int count = _playerTestDiceIds?.Length ?? 0;
            int min = Math.Max(1, GameData.Config.minDiceInInventory);
            if (count < min || count > GameData.Config.maxSlot)
                throw new ArgumentException($"플레이어 테스트 주사위는 {min}~{GameData.Config.maxSlot}개로 지정하세요.");

            for (int i = 0; i < count; i++)
            {
                string id = _playerTestDiceIds[i]?.Trim();
                if (string.IsNullOrEmpty(id)) throw new ArgumentException("플레이어 주사위 ID가 비어 있습니다.");
                DiceData data = GameData.GetDice(id);
                if (data == null || !data.enabled || data.usableBy == UsableBy.Enemy || data.faces == null || data.faces.Length == 0 || data.perBattleLimit < 0)
                    throw new ArgumentException($"플레이어가 사용할 수 없는 주사위입니다: {id}");
            }

            while (_inventory.Capacity < count)
            {
                if (!_inventory.TryExpand(out var error))
                    throw new InvalidOperationException($"테스트 슬롯 확장 실패: {error}");
            }
            for (int i = 0; i < count; i++)
            {
                string id = _playerTestDiceIds[i].Trim();
                if (_inventory.GetSlot(i) == null)
                {
                    if (!_inventory.TryAdd(id, out _, out var error))
                        throw new InvalidOperationException($"테스트 주사위 추가 실패: {error}");
                }
                else if (!_inventory.TryReplace(i, id, out var error))
                    throw new InvalidOperationException($"테스트 주사위 교체 실패: {error}");
            }
            for (int i = _inventory.Capacity - 1; i >= count; i--)
            {
                if (_inventory.GetSlot(i) != null && !_inventory.TryDiscard(i, out var error))
                    throw new InvalidOperationException($"테스트 주사위 제거 실패: {error}");
            }
        }

        private void WriteDebuffState(string timing)
        {
            if (_setup == null || _flow == null) return;
            int attack = Math.Max(0, _setup.Player.Atk - _setup.PlayerAttackPenalty);
            WriteReport("효과 상태", "#FF9AD5", $"{timing} · 공격력 {_setup.Player.Atk} → {attack} (감소 {_setup.PlayerAttackPenalty}) · " +
                $"카운터 금지 {YesNo(_setup.PlayerCounterBanned)} · 봉인 {CountSealed()}개 · 눈금 숨김 {YesNo(_flow.PlayerFacesHidden)}");
        }

        private int CountSealed()
        {
            int count = 0;
            for (int i = 0; i < PlayerSlotCount; i++)
                if (GetPlayerSlot(i)?.Sealed == true) count++;
            return count;
        }

        private void WriteCleanup()
        {
            if (_cleanupReported || _setup == null) return;
            _cleanupReported = true;
            WriteReport("효과 종료", "#80CBC4", $"공격력 감소 {_setup.PlayerAttackPenalty} · 카운터 금지 {YesNo(_setup.PlayerCounterBanned)} · " +
                $"봉인 {CountSealed()}개 · 눈금 숨김 {YesNo(_flow != null && _flow.PlayerFacesHidden)}");
        }

        private void WriteSideResult(string actor, in Team.SideResult side)
        {
            WriteReport(actor + " 결과", "#80CBC4", $"판정 {OutcomeName(side.Outcome)} · 행동 {ActionName((EnemyActionType)(int)side.Action)} · " +
                $"실행 {YesNo(side.Acted)} · 위력 {side.Power} · 피해 {side.DamageDealt} · 회복 {side.HealedAmount} · 카운터 잔여 {side.CounterLeftAfter}");
        }

        private static string YesNo(bool value) => value ? "예" : "아니오";
        private static string OutcomeName(Team.RollOutcome outcome) => outcome switch
        {
            Team.RollOutcome.Burst => "버스트",
            Team.RollOutcome.Blackjack => "블랙잭",
            _ => "일반"
        };

        private static int[] GetFaces(Dice.DiceDefinition definition)
        {
            var faces = new int[definition.FaceCount];
            for (int i = 0; i < faces.Length; i++) faces[i] = definition.GetFace(i);
            return faces;
        }

        private void RequireFlow()
        {
            if (_flow == null)
                throw new InvalidOperationException(
                    "먼저 새 전투를 시작하세요.");
        }

        private void Clear()
        {
            _flow?.Abort();
            WriteCleanup();
            _inventory?.Dispose();

            _flow = null;
            _inventory = null;
            _brain = null;
            _setup = null;
        }

        private void Run(Action action, bool clearOnError = false)
        {
            try
            {
                action();
            }
            catch (Exception error)
            {
                if (clearOnError)
                    Clear();

                WriteReport("오류", "#FF7777", error.Message, LogType.Error);
            }
        }

        private void WriteReport(string stage, string color, string message, LogType level = LogType.Log)
        {
            _report += $"[{stage}] {message}\n";
            string text = $"<color={color}>[{stage}] {message}</color>";
            if (level == LogType.Error) Utils.LogError(text);
            else if (level == LogType.Warning) Utils.LogWarning(text);
            else Utils.Log(text);
        }
    }
}