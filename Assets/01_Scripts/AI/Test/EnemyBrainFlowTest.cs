using System;
using Data;
using UnityEngine;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Events;
using DiceHero.GameSystem.Inventory;
using DiceHero.GameSystem.Run;
using Team = DiceHero.GameSystem.Battle;

namespace AI
{
    // 실제 BattleFlow·DiceRoller·BattleResolver 연결 확인용.
    // 저장 파일은 쓰지 않는다.
    public sealed class EnemyBrainFlowTest : MonoBehaviour
    {
        [Header("데이터")]

        [SerializeField]
        private GameDatabase _database;

        [SerializeField]
        private string _monsterId = "MON_SLIME";

        [SerializeField]
        private int _loop = 1;

        [SerializeField]
        private LoopPhase _phase = LoopPhase.Start;

        [SerializeField]
        private bool _useTestDiceIds;

        [SerializeField]
        private string[] _testDiceIds =
        {
            "DICE_NORMAL",
            "DICE_NORMAL"
        };

        [Header("AI")]

        [SerializeField]
        private int _seed = 1737;

        [SerializeField]
        private DiceRiskProfile _riskProfile =
            DiceRiskProfile.Balanced;

        [SerializeField, Range(0f, 1f)]
        private float _variety = 0.7f;

        [SerializeField]
        private float _repeatPenalty = 8f;

        [SerializeField]
        private float _counterCost = 10f;

        [SerializeField, Range(0f, 1f)]
        private float _counterCap = 0.4f;

        [SerializeField]
        private int _enemyCounterCount = 1;

        [Header("플레이어 명령")]

        [SerializeField]
        private int _playerSlot;

        [SerializeField]
        private int _chosenValue;

        [SerializeField]
        private Team.BattleAction _playerAction =
            Team.BattleAction.Attack;

        [SerializeField, TextArea]
        private string _report;

        private Team.BattleFlow _flow;
        private DiceInventory _inventory;
        private EnemyBrain _brain;
        private bool _enemyBurst;

        private void OnEnable()
        {
            SystemEventBus.Subscribe<BattlePhaseChangedEvent>(
                OnPhase);

            SystemEventBus.Subscribe<TotalsRevealedEvent>(
                OnRevealed);

            SystemEventBus.Subscribe<TurnResolvedEvent>(
                OnResolved);

            SystemEventBus.Subscribe<DiceRolledEvent>(
                OnRolled);
        }

        private void OnDisable()
        {
            SystemEventBus.Unsubscribe<BattlePhaseChangedEvent>(
                OnPhase);

            SystemEventBus.Unsubscribe<TotalsRevealedEvent>(
                OnRevealed);

            SystemEventBus.Unsubscribe<TurnResolvedEvent>(
                OnResolved);

            SystemEventBus.Unsubscribe<DiceRolledEvent>(
                OnRolled);

            Clear();
        }

        [ContextMenu("1. 연결 전투 시작")]
        public void BeginTest()
        {
            Run(() =>
            {
                if (!Application.isPlaying)
                {
                    throw new InvalidOperationException(
                        "Play 모드에서 실행하세요.");
                }

                Clear();

                if (_database != null)
                    GameData.Init(_database);

                if (!GameData.IsReady)
                {
                    throw new InvalidOperationException(
                        "Database를 연결하세요.");
                }

                if (_enemyCounterCount < 0)
                {
                    throw new ArgumentOutOfRangeException(
                        nameof(_enemyCounterCount));
                }

                EnemyBattleData loaded =
                    EnemyGameDataAdapter.Load(
                        _monsterId,
                        _loop,
                        _phase,
                        true,
                        _useTestDiceIds
                            ? _testDiceIds ?? Array.Empty<string>()
                            : null);

                var player = RunState.CreateNew();

                for (int loop = 1; loop < _loop; loop++)
                    player.NextLoop();

                player.EnterPhase(_phase);

                _inventory = new DiceInventory(player);

                MonsterData monster =
                    GameData.GetMonster(_monsterId.Trim());

                _brain = new EnemyBrain(
                    new EnemyActionSettings(
                        _variety,
                        _repeatPenalty,
                        _counterCost,
                        _counterCap),
                    _riskProfile,
                    GameData.Config.enemyHealHpRatio,
                    seed: _seed,
                    intelligence:
                        monster.tier == MonsterTier.Boss
                            ? EnemyIntelligence.FinalBoss
                            : monster.tier == MonsterTier.MidBoss
                                ? EnemyIntelligence.MidBoss
                                : EnemyIntelligence.Normal);

                string[] ids = new string[loaded.dice.Count];

                for (int i = 0; i < ids.Length; i++)
                    ids[i] = loaded.dice[i].id;

                var factory = new BattleSetupFactory(
                    _inventory,
                    unchecked((ulong)(uint)_seed));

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
                {
                    throw new InvalidOperationException(
                        "전투 설정 생성 실패. Console을 확인하세요.");
                }

                setup.Enemy.CounterCapacity = _enemyCounterCount;

                _report = "";
                _enemyBurst = false;

                _flow = new Team.BattleFlow
                {
                    AutoAdvancePresentation = false
                };

                Log(
                    "시작",
                    "#67D5FF",
                    loaded.summary +
                    "\nAI: EnemyBrain / 등급: " +
                    _brain.Intelligence +
                    " / 판정: 팀 BattleResolver");

                if (!_flow.Begin(setup))
                {
                    throw new InvalidOperationException(
                        "전투 시작에 실패했습니다.");
                }
            });
        }

        [ContextMenu("2. 플레이어 주사위 1개 굴리기")]
        public void RollPlayer()
        {
            Run(() =>
            {
                RequireFlow();

                if (!_flow.TryPlayerRoll(
                    _playerSlot,
                    _chosenValue,
                    out var error))
                {
                    throw new InvalidOperationException(
                        $"굴리기 거절: {error}");
                }
            });
        }

        [ContextMenu("3. 플레이어 스탑")]
        public void StopPlayer()
        {
            Run(() =>
            {
                RequireFlow();

                if (!_flow.TryPlayerStop(out var error))
                {
                    throw new InvalidOperationException(
                        $"스탑 거절: {error}");
                }
            });
        }

        [ContextMenu("4. 연출 완료 / 다음 단계")]
        public void CompletePresentation()
        {
            Run(() =>
            {
                RequireFlow();
                _flow.CompletePresentation();
            });
        }

        [ContextMenu("5. 플레이어 행동 확정")]
        public void ChooseAction()
        {
            Run(() =>
            {
                RequireFlow();

                if (!_flow.TryChooseAction(
                    _playerAction,
                    out var error))
                {
                    throw new InvalidOperationException(
                        $"행동 거절: {error}");
                }
            });
        }

        [ContextMenu("6. 테스트 종료")]
        public void EndTest() => Clear();

        private void OnPhase(in BattlePhaseChangedEvent e)
        {
            if (_flow == null)
                return;

            string phase = e.Phase switch
            {
                Team.BattlePhase.Rolling =>
                    "굴리기·스탑",

                Team.BattlePhase.Revealing =>
                    "총합 공개 연출 대기",

                Team.BattlePhase.ChoosingAction =>
                    "행동 선택",

                Team.BattlePhase.Resolving =>
                    "전투 결과 확인",

                Team.BattlePhase.Ended =>
                    "전투 종료",

                _ => "대기"
            };

            Log(
                "단계",
                "#FFD166",
                $"{e.TurnIndex}턴 · {phase}");

            if (e.Phase != Team.BattlePhase.ChoosingAction)
                return;

            if (_enemyBurst)
            {
                Log(
                    "AI",
                    "#C792EA",
                    "적 버스트 · 행동 없음");

                return;
            }

            EnemyActionDecisionResult result =
                _brain.lastActionResult;

            Log(
                "AI",
                "#C792EA",
                $"적 선택 {ActionName(result.action)} · " +
                result.reason);

            if (result.analysis == null)
                return;

            foreach (
                EnemyActionOption option in result.analysis.options)
            {
                Log(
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

            Log(
                "공개",
                "#67D5FF",
                $"플레이어 {e.PlayerTotal} / " +
                $"적 {e.EnemyTotal} / " +
                $"목표 {e.TargetNumber}");

            for (int i = 0; i < _brain.rollResultCount; i++)
            {
                var face = _brain.GetRollResult(i);

                string name =
                    GameData.GetDice(face.DefinitionId)?.name
                    ?? face.DefinitionId;

                Log(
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

            Log(
                "굴리기",
                "#DCE3ED",
                $"플레이어 {e.Batch.R0.DefinitionId} · " +
                $"눈금 {e.Batch.R0.Value} · " +
                $"총합 {e.Batch.RunningTotal}");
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

            Log(
                "전투",
                "#80CBC4",
                $"플레이어 HP {e.Result.Player.HpAfter} / " +
                $"적 HP {e.Result.Enemy.HpAfter} · " +
                $"적 행동 " +
                $"{ActionName((EnemyActionType)(int)e.Result.Enemy.Action)} · " +
                $"적 카운터 잔여 {e.Result.Enemy.CounterLeftAfter} · " +
                outcome);
        }

        private static string ActionName(EnemyActionType action)
        {
            return action == EnemyActionType.Attack
                ? "공격"
                : action == EnemyActionType.Heal
                    ? "힐"
                    : action == EnemyActionType.Counter
                        ? "카운터"
                        : "없음";
        }

        private void RequireFlow()
        {
            if (_flow == null)
            {
                throw new InvalidOperationException(
                    "먼저 연결 전투를 시작하세요.");
            }
        }

        private void Clear()
        {
            _flow?.Abort();
            _inventory?.Dispose();

            _flow = null;
            _inventory = null;
            _brain = null;
        }

        private void Run(Action action)
        {
            try
            {
                action();
            }
            catch (Exception error)
            {
                Debug.LogError(error.Message);
            }
        }

        private void Log(
            string stage,
            string color,
            string message)
        {
            _report += $"[{stage}] {message}\n";

            Debug.Log(
                $"<color={color}>[{stage}] {message}</color>");
        }
    }
}