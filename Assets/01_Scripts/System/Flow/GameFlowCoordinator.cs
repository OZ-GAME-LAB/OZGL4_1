using System;
using System.Collections.Generic;
using Core;
using Cysharp.Text;
using Cysharp.Threading.Tasks;
using Data;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Battle;
using DiceHero.GameSystem.Events;
using DiceHero.GameSystem.Inventory;
using DiceHero.GameSystem.Reward;
using DiceHero.GameSystem.Run;
using DiceHero.GameSystem.Settings;
using DiceHero.GameSystem.Shop;
using DiceHero.GameSystem.Tutorial;
using DiceHero.UI.Tutorial;
using UnityEngine;

namespace DiceHero.GameSystem.Flow
{
    /// <summary>
    /// 게임 씬 한 판의 연결 담당. 각 Flow(런 / 전투 / 보상 / 상점)를 만들고 서로 이어 준다. 화면 코드는 없다.
    ///
    ///   타이틀 ──RunLaunch──▶ 새 런 / 이어 하기
    ///   노드 진입(NodeEnteredEvent) ─ 전투 노드 ▶ BattleSetupFactory ▶ BattleFlow.Begin
    ///                              └ 상점 노드 ▶ ShopNodeHandler가 열고, 나가면 노드 종료 후 자동으로 다음 노드
    ///   전투 승리 ▶ RewardFlow.Begin ▶ 보상 선택(RewardClaimedEvent) ▶ 노드 종료 ▶ NextNodeReadyEvent
    ///   "넘어가기" 버튼 ▶ GoNextNode() ▶ 다음 노드 진입
    ///   전투 패배 ▶ 게임 오버(RunEndedEvent)        루프 클리어 ▶ 엔딩(EndingReachedEvent) ▶ ChooseEndless(true/false)
    ///
    /// 노드 종료(저장 포함)는 보상을 받는 순간 하고, 다음 노드 진입만 버튼을 기다린다
    /// → 보상을 받고 끈 뒤 이어 해도 같은 보상을 또 받거나 같은 전투를 다시 하지 않는다.
    /// 루프는 노드 10개 고정 (일반 + 중간 보스 + 상점 + 최종 보스 1). 개수는 Config 탭 값으로 정해지며, 어긋나면 경고를 남긴다.
    /// </summary>
    public sealed class GameFlowCoordinator : MonoBehaviour
    {
        [SerializeField] private BattleInputController _battleInput;
        [Tooltip("첫 전투 튜토리얼 진행자. 비워 두면 튜토리얼 없이 일반 전투로 시작한다.")]
        [SerializeField] private TutorialController _tutorial;
        [Tooltip("true면 연출 대기를 건너뛴다 (BattlePresentationDirector가 없을 때만).")]
        [SerializeField] private bool _autoAdvancePresentation;
        [SerializeField] private bool _autoStart = true;
        [SerializeField] private string _titleSceneName = "00_TitleScene";

        [Header("테스트 옵션 (실제 플레이에서는 기본값 그대로)")]
        [Tooltip("끄면 RunFlow / RewardFlow가 저장하지 않는다 (에디터 테스트용 세이브를 지우지 않으려면 끈다).")]
        [SerializeField] private bool _autoSave = true;
        [Tooltip("보상 화면이 없을 때: 승리하면 보상 없이 바로 노드를 끝낸다.")]
        [SerializeField] private bool _skipReward;
        [Tooltip("상점 화면이 없을 때: 상점 노드를 열자마자 나간다. 상점 UI가 붙으면 끈다. (이미 씬에 저장된 값은 그대로이니 인스펙터에서 확인)")]
        [SerializeField] private bool _skipShopNodes = true;

        [Header("루프 구성")]
        [SerializeField] private int _expectedNodeCount = 10;

        /// <summary>적 AI 연결. 설정하지 않으면 BattleSetupFactory의 기본(임시 AI)을 쓴다. 첫 전투 전에만 넣으면 된다.</summary>
        public Func<NodeEncounter, IEnemyBrain> BrainFactory { get; set; }

        public RunFlow RunFlow { get; private set; }
        public BattleFlow BattleFlow { get; private set; }
        public RewardFlow RewardFlow { get; private set; }
        public DiceInventory Inventory { get; private set; }
        public BattleSetupFactory SetupFactory { get; private set; }
        public ShopNodeHandler Shop { get; private set; }

        /// <summary>"넘어가기" 버튼을 기다리는 중.</summary>
        public bool IsAwaitingNextNode { get; private set; }

        private bool _initialized;
        private bool _battleDpGranted;
        private bool _advancePending;

        // 튜토리얼 (첫 전투)
        private bool _tutorialActive;
        private NodeEncounter _tutorialEncounter;
        private List<RewardOffer> _tutorialOffers;

        // ───────────────────────── 생성 ─────────────────────────

        private void Awake() => Init();

        private void Start()
        {
            if (_autoStart) StartDelayedAsync().Forget();
        }

        // 같은 씬의 화면 연결 코드(Start에서 Init을 부른다)가 끝난 뒤에 시작해야 첫 이벤트를 놓치지 않는다
        private async UniTaskVoid StartDelayedAsync()
        {
            await UniTask.Yield(PlayerLoopTiming.Update, this.GetCancellationTokenOnDestroy());
            StartFromTitle();
        }

        /// <summary>Flow들을 만든다 (한 번만). 이어 하기가 아니어도 DiceInventory가 RunState를 요구해서 임시 런을 먼저 만든다.</summary>
        public void Init()
        {
            if (_initialized) return;
            if (!GameData.IsReady)
            {
                Utils.LogError("[GameFlow] GameData가 준비되지 않았습니다. 타이틀을 거쳐 들어오거나 GameDataLoader를 먼저 실행하세요.");
                return;
            }
            _initialized = true;

            if (!Data.Run.HasRun) Data.Run.StartNew();

            Inventory = new DiceInventory(Data.Run.Current);
            RunFlow = new RunFlow(Inventory) { AutoSave = _autoSave };
            BattleFlow = new BattleFlow { AutoAdvancePresentation = _autoAdvancePresentation };
            RewardFlow = new RewardFlow { AutoSave = _autoSave };
            SetupFactory = new BattleSetupFactory(Inventory);

            // 몬스터 등급에 따라 AI의 탐색 수준을 지정한다.
            BrainFactory = encounter =>
            {
                AI.EnemyIntelligence intelligence = AI.EnemyIntelligence.Normal;

                MonsterData monster = encounter.Monster;

                if (monster != null)
                {
                    switch (monster.tier)
                    {
                        case MonsterTier.MidBoss:
                            intelligence = AI.EnemyIntelligence.MidBoss;
                            break;

                        case MonsterTier.Boss:
                            intelligence = AI.EnemyIntelligence.FinalBoss;
                            break;
                    }
                }

                return new AI.EnemyBrain(
                    lowHpRatio: GameData.Config.enemyHealHpRatio,
                    intelligence: intelligence);
            };

            Shop = new ShopNodeHandler(RunFlow, Inventory, persist: _autoSave ? (Action)(() => SaveManager.SaveRun()) : null);

            // 인스펙터에서 연결하지 않았으면 씬에서 찾는다 (꺼진 오브젝트 포함). 없으면 ROLL / STOP / 행동 버튼이 전투에 전달되지 않는다.
            if (_battleInput == null)
                _battleInput = FindFirstObjectByType<BattleInputController>(FindObjectsInactive.Include);
            if (_battleInput != null) _battleInput.Init(BattleFlow);
            else Utils.LogError("[GameFlow] 씬에 BattleInputController가 없어 전투 버튼 입력이 전달되지 않습니다. 전투 UI 쪽 오브젝트에 붙여 주세요.");

            GameSpeed.Set(GameSettings.GameSpeedMultiplier);   // 타이틀에서 1배로 돌려놓았을 수 있어 설정한 배속을 다시 적용

            ValidateConfigNodeCount();
        }

        private void OnEnable()
        {
            SystemEventBus.Subscribe<NodeEnteredEvent>(OnNodeEntered);
            SystemEventBus.Subscribe<NodeClearedEvent>(OnNodeCleared);
            SystemEventBus.Subscribe<LoopStartedEvent>(OnLoopStarted);
            SystemEventBus.Subscribe<BattleEndedEvent>(OnBattleEnded);
            SystemEventBus.Subscribe<RewardClaimedEvent>(OnRewardClaimed);
        }

        private void OnDisable()
        {
            SystemEventBus.Unsubscribe<NodeEnteredEvent>(OnNodeEntered);
            SystemEventBus.Unsubscribe<NodeClearedEvent>(OnNodeCleared);
            SystemEventBus.Unsubscribe<LoopStartedEvent>(OnLoopStarted);
            SystemEventBus.Unsubscribe<BattleEndedEvent>(OnBattleEnded);
            SystemEventBus.Unsubscribe<RewardClaimedEvent>(OnRewardClaimed);
        }

        private void OnDestroy()
        {
            if (BattleFlow != null && BattleFlow.IsActive) BattleFlow.Abort();
            Shop?.Dispose();
            Inventory?.Dispose();
        }

        // ───────────────────────── 시작 ─────────────────────────

        /// <summary>타이틀이 남긴 RunLaunch를 읽어 새 런 / 이어 하기를 시작한다. (_autoStart면 Start에서 자동 호출)</summary>
        public void StartFromTitle()
        {
            if (!_initialized) return;

            RunLaunchMode mode = RunLaunch.Consume(out ulong seed, out IReadOnlyList<RewardOffer> pending, out CharacterStartStats? character);

            if (mode == RunLaunchMode.Continue)
            {
                bool inReward = pending != null && pending.Count > 0;   // 전투 승리 직후에 껐으면 같은 보상 후보로
                if (RunFlow.TryResume(inReward))
                {
                    if (inReward) RewardFlow.BeginWithOffers(Data.Run.Current, Inventory, pending);
                    else if (RunFlow.Phase == RunPhase.Map) AnnounceNextNode();   // 맵 상태에서 이어 함 → 넘어가기 버튼
                    return;
                }
                Utils.LogWarning("[GameFlow] 이어 하기에 실패해 새 게임으로 시작합니다.");
            }

            // 새 게임, 이어 하기 실패, 또는 에디터에서 게임 씬만 바로 실행한 경우
            RunFlow.Begin(seed != 0 ? seed : (ulong)DateTime.Now.Ticks, character);
            AdvanceNextFrame();   // 첫 노드는 버튼 없이 바로 들어간다
        }

        // ───────────────────────── 진행 ─────────────────────────

        /// <summary>"넘어가기" 버튼. 맵 상태일 때만 다음 노드로 들어간다.</summary>
        public bool GoNextNode()
        {
            if (!_initialized || RunFlow.Phase != RunPhase.Map) return false;
            IsAwaitingNextNode = false;
            return RunFlow.TryEnterNextNode(out _);
        }

        /// <summary>엔딩 후 선택: true = 엔드리스(바로 다음 루프 첫 노드로), false = 여기서 마무리(RunEndedEvent).</summary>
        public bool ChooseEndless(bool continueEndless)
        {
            if (!_initialized || !RunFlow.TryChooseEndless(continueEndless)) return false;
            if (continueEndless) AdvanceNextFrame();
            return true;
        }

        /// <summary>게임 오버 / 마무리 화면에서 타이틀로. 런 상태를 정리하고 타이틀 씬을 연다.</summary>
        public void ReturnToTitle()
        {
            if (BattleFlow != null && BattleFlow.IsActive) BattleFlow.Abort();
            if (Data.Run.HasRun) Data.Run.End();
            GameSpeed.Set(1f);   // 타이틀 화면이 배속으로 돌지 않게 (설정값은 그대로, 다음 게임 시작 때 다시 적용)
            UnityEngine.SceneManagement.SceneManager.LoadScene(_titleSceneName);
        }

        // ───────────────────────── 이벤트 ─────────────────────────

        private void OnNodeEntered(in NodeEnteredEvent e)
        {
            if (e.Encounter.Type == NodeType.Shop)
            {
                if (_skipShopNodes) SkipShopAsync().Forget();   // 아니면 ShopNodeHandler가 연다
                return;
            }

            if (BrainFactory != null) SetupFactory.CreateBrain = BrainFactory;

            if (ShouldRunTutorial(e.Encounter) && BeginTutorial(e.Encounter)) return;

            BattleSetup setup = SetupFactory.Create(e.Encounter);
            _battleDpGranted = false;
            if (setup == null || !BattleFlow.Begin(setup))
                Utils.LogError("[GameFlow] 전투를 시작하지 못했습니다 (몬스터 / 주사위 / AI 설정 확인). 진행이 멈춥니다.");
        }

        // ───────────────────────── 튜토리얼 ─────────────────────────

        // 새 런의 첫 전투 (루프 1의 첫 노드)이고 "튜토리얼 건너뛰기" 설정이 꺼져 있을 때만.
        private bool ShouldRunTutorial(in NodeEncounter enc)
            => _tutorial != null && !GameSettings.TutorialAutoSkip && Data.Run.HasRun
               && enc.IsBattle && enc.Type != NodeType.Boss && enc.LoopIndex <= 1 && enc.NodeIndex == 0;

        private bool BeginTutorial(NodeEncounter enc)
        {
            BattleSetup setup = TutorialSetup.Build(SetupFactory, enc, Data.Run.Current);
            if (setup == null) return false;   // 설정을 못 만들면 일반 전투로

            _tutorialEncounter = enc;
            _tutorialOffers = TutorialSetup.BuildOffers(Data.Run.Current);   // null이면 일반 보상
            _tutorialActive = true;
            _battleDpGranted = false;

            _tutorial.Finished += OnTutorialFinished;
            _tutorial.Skipped += OnTutorialSkipped;
            _tutorial.Begin();

            if (BattleFlow.Begin(setup)) return true;

            Utils.LogError("[GameFlow] 튜토리얼 전투를 시작하지 못해 일반 전투로 시작합니다.");
            EndTutorial();
            return false;
        }

        private void EndTutorial()
        {
            _tutorialActive = false;
            _tutorialOffers = null;
            if (_tutorial == null) return;
            _tutorial.Finished -= OnTutorialFinished;
            _tutorial.Skipped -= OnTutorialSkipped;
            _tutorial.Stop();
        }

        // 마지막 대사까지 봤다: 체력을 되돌리고 다음부터 안 뜨게 한 뒤 다음 노드로.
        private void OnTutorialFinished()
        {
            EndTutorial();
            GameSettings.SetTutorialAutoSkip(true);
            RestorePlayerAfterTutorial();
            if (RunFlow.Phase == RunPhase.Map) GoNextNode();
        }

        private void OnTutorialSkipped() => SkipTutorialAsync().Forget();

        // 건너뛰기: 진행 중인 판정 연출이 끝나길 기다린 뒤, 같은 첫 전투를 일반 규칙으로 다시 시작한다.
        private async UniTaskVoid SkipTutorialAsync()
        {
            System.Threading.CancellationToken ct = this.GetCancellationTokenOnDestroy();
            float until = Time.unscaledTime + 10f;
            while (BattleFlow.IsActive && Time.unscaledTime < until
                   && (BattleFlow.Phase == BattlePhase.Revealing || BattleFlow.Phase == BattlePhase.Resolving))
                await UniTask.Yield(PlayerLoopTiming.Update, ct);

            NodeEncounter enc = _tutorialEncounter;
            EndTutorial();
            if (BattleFlow.IsActive) BattleFlow.Abort();

            GameSettings.SetTutorialAutoSkip(true);
            RestorePlayerAfterTutorial();

            BattleSetup setup = SetupFactory.Create(enc);
            _battleDpGranted = false;
            if (setup == null || !BattleFlow.Begin(setup))
                Utils.LogError("[GameFlow] 튜토리얼 건너뛰기 뒤 전투를 시작하지 못했습니다.");
        }

        private static void RestorePlayerAfterTutorial()
        {
            RunState run = Data.Run.Current;
            if (run == null) return;
            run.Heal(run.MaxHp);
            run.SetComboFromBattle(0);
        }

        private void OnBattleEnded(in BattleEndedEvent e)
        {
            if (!e.PlayerWon)
            {
                if (_tutorialActive) EndTutorial();
                RunFlow.TryCompleteNode(NodeOutcome.Failed);   // 게임 오버 → RunEndedEvent
                return;
            }

            if (_battleDpGranted || RunFlow.Phase != RunPhase.InNode) return;
            MonsterData monster = RunFlow.CurrentEncounter.Monster;
            if (monster == null) return;

            _battleDpGranted = true;
            MonsterDpDrop.Grant(Data.Run.Current, monster);

            // 보상 화면이 없거나(테스트) 후보를 못 뽑으면 보상 없이 바로 노드를 끝낸다
            bool rewardOpened = _tutorialActive && _tutorialOffers != null
                ? RewardFlow.BeginWithOffers(Data.Run.Current, Inventory, _tutorialOffers)   // 튜토리얼: 고정 후보 3장
                : !_skipReward && RewardFlow.Begin(Data.Run.Current, Inventory, RunFlow.CurrentEncounter.RewardSource);
            if (!rewardOpened)
                CompleteNodeAndAnnounce();   // 후보까지 자동 저장은 Begin이 한다
        }

        private void OnRewardClaimed(in RewardClaimedEvent e)
        {
            // 보상을 받은 순간 노드를 끝내고 저장한다. 다음 노드 진입만 버튼을 기다린다.
            CompleteNodeAndAnnounce();
        }

        private void CompleteNodeAndAnnounce()
        {
            if (!RunFlow.TryCompleteNode(NodeOutcome.Cleared)) return;
            if (RunFlow.Phase == RunPhase.Map) AnnounceNextNode();   // 루프를 마쳤으면 Ending이라 버튼 대신 엔딩 이벤트
        }

        private void OnLoopStarted(in LoopStartedEvent e)
        {
            if (e.MapLength != _expectedNodeCount)
                Utils.LogWarning(ZString.Format("[GameFlow] 루프 {0}의 노드가 {1}개입니다 (기대 {2}개). Config 탭의 일반 전투 / 중간 보스 / 상점 개수를 확인하세요.",
                    e.LoopIndex, e.MapLength, _expectedNodeCount));
        }

        // Config 탭 값만으로 노드 수가 정해지는지 미리 확인 (최소~최대가 모두 기대값이어야 항상 10개)
        private void ValidateConfigNodeCount()
        {
            RunConfig rc = RunConfig.FromGameData();
            if (rc.UseLoopLayouts)
            {
                if (rc.TotalNodes != _expectedNodeCount)
                    Utils.LogWarning(ZString.Format("[GameFlow] 루프 노드 수 {0}개 (기대 {1}개)", rc.TotalNodes, _expectedNodeCount));
                return;
            }
            GameConfig c = GameData.Config;
            int min = c.normalBattleMin + c.midBossMin + c.shopMin + 1;   // +1 = 최종 보스
            int max = c.normalBattleMax + c.midBossMax + c.shopMax + 1;
            if (min != _expectedNodeCount || max != _expectedNodeCount)
                Utils.LogWarning(ZString.Format("[GameFlow] Config 기준 노드 수 {0}~{1}개 (기대 {2}개 고정). 예: 일반 전투 6/6, 중간 보스 1/1, 상점 2/2 (+최종 보스 1).",
                    min, max, _expectedNodeCount));
        }

        // 상점 화면이 없을 때: 열린 상점을 바로 나간다 (나가면 노드 종료 → 자동으로 다음 노드)
        private async UniTaskVoid SkipShopAsync()
        {
            await UniTask.Yield(PlayerLoopTiming.Update, this.GetCancellationTokenOnDestroy());
            if (Shop.Flow != null) Shop.Flow.TryLeave();
            else RunFlow.TryCompleteNode(NodeOutcome.Cleared);
        }

        private void OnNodeCleared(in NodeClearedEvent e)
        {
            // 상점은 나가기 버튼이 곧 넘어가기: 다음 노드로 자동 진입.
            // 이벤트 안에서 바로 들어가면 LoopStartedEvent보다 NodeEnteredEvent가 먼저 나갈 수 있어 다음 프레임에 처리한다.
            if (e.Type == NodeType.Shop) AdvanceNextFrame();
        }

        public void AnnounceNextNode()
        {
            IsAwaitingNextNode = true;
            SystemEventBus.Publish(new NextNodeReadyEvent(RunFlow.NextNodeIndex));
        }

        private void AdvanceNextFrame()
        {
            if (_advancePending) return;
            _advancePending = true;
            AdvanceAsync().Forget();
        }

        private async UniTaskVoid AdvanceAsync()
        {
            await UniTask.Yield(PlayerLoopTiming.Update, this.GetCancellationTokenOnDestroy());
            _advancePending = false;
            if (RunFlow.Phase == RunPhase.Map) GoNextNode();
        }
    }
}
