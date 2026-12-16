using System;
using System.Collections.Generic;
using Core;
using Data;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Battle;
using DiceHero.GameSystem.Dice;
using DiceHero.GameSystem.Events;
using DiceHero.GameSystem.Inventory;


namespace DiceHero.GameSystem.Run
{
    /// <summary>
    /// 런 진행 관리: 루프/노드 맵 생성, 노드 진입·클리어, 보스 선택(중복 방지·등장 조건), 엔딩/엔드리스, 게임 오버, 이어 하기.
    /// 전투·상점·보상 자체는 실행하지 않는다. NodeEnteredEvent를 받은 쪽이 진행하고 TryCompleteNode로 결과를 알린다.
    ///
    /// 상태는 전부 Data.RunState(Data.Run.Current)에 있다: 맵(Nodes), 루프·노드 번호, 점수, 사용한 보스, 엔딩/엔드리스, 난수 상태.
    /// 목표 숫자는 RunState.TargetNumber(TargetStage 탭), 적 주사위 수는 EnemyDiceRate 탭.
    /// 자동 저장(SaveManager.SaveRun): 새 런 시작, 노드 진입(몬스터 확정 후), 노드 클리어, 엔드리스 선택.
    /// 메인 스레드 전용.
    /// </summary>
    public sealed class RunFlow
    {
      

        private readonly RunConfig _cfg;
     
        private readonly DiceInventory _inventory;
       
        

        private DiceRng _rng = new DiceRng(0);
      
        private RunPhase _phase = RunPhase.NotStarted;
        private NodeEncounter _current;

        /// <param name="config">null이면 시트 Config 탭 값 (RunConfig.FromGameData).</param>
        public RunFlow(DiceInventory inventory, RunConfig config = null)
        {
            _inventory = inventory ?? throw new ArgumentNullException(nameof(inventory));
            _cfg = config ?? RunConfig.FromGameData();
            if (!_cfg.IsValid()) throw new ArgumentException("RunConfig 값이 올바르지 않습니다.", nameof(config));

        }
        /// <summary>진행 시점마다 SaveManager로 자동 저장할지 (테스트에서 끌 수 있다).</summary>
        public bool AutoSave { get; set; } = true;

        /// <summary>런 상태 (Data.Run.Current).</summary>
        public RunState State => Data.Run.Current;

        public RunPhase Phase => _phase;
        public int Loop => State.Loop;
        public int NextNodeIndex => State.NodeIndex;
        public int MapLength => State.NodeCount;
        public int Score => State.Score;
        public int HighScore => SaveManager.Meta.bestScore;
        public bool IsEndless => State.IsEndless;
        public NodeEncounter CurrentEncounter => _current;
        public NodeType GetNodeType(int index) => State.Nodes[index].type;



        // ================= 시작/이어하기 =================

        /// <summary>
        /// 새 런: 이전 런 저장을 지우고 Data.Run.StartNew()로 시작 상태(Config)를 만든 뒤 1루프 맵을 생성한다.
        /// </summary>
        public void Begin(ulong seed)
        {
            SaveManager.DeleteRun();
            RunState run = Data.Run.StartNew();
            _inventory.Bind(run);
            _rng = new DiceRng(seed);
            GenerateLoop(run);
            _phase = RunPhase.Map;
            Save();
            SystemEventBus.Publish(new RunStartedEvent(seed));
            PublishPlayerState();
            SystemEventBus.Publish(new LoopStartedEvent(run.Loop, run.NodeCount));
        }

        /// <summary>
        /// 이어 하기. SaveManager.TryLoadRun이 성공한 뒤(Data.Run.Current가 불러온 런) 호출한다.
        /// resumeInReward: 불러온 보상 후보가 있으면 true → 그 노드 안(InNode)에서 시작하므로
        ///                 RewardFlow.BeginWithOffers로 보상 화면을 열고, 받으면 평소처럼 TryCompleteNode.
        /// 그 외에는 맵(다음에 들어갈 노드) 또는 엔딩 선택 화면에서 시작한다.
        /// </summary>
        public bool TryResume(bool resumeInReward = false)
        {
            if (!Data.Run.HasRun) return false;
            RunState run = State;
            _inventory.Bind(run);

            if (run.TryGetRngState(out ulong state, out ulong inc)) _rng.SetState(state, inc);
            else _rng = new DiceRng((ulong)DateTime.Now.Ticks);

            if (run.NodeCount == 0) GenerateLoop(run);   // 맵 없이 저장된 런 (예전 저장 등)

            if (run.IsLoopFinished)
            {
                if (run.EndingShown && !run.IsEndless) _phase = RunPhase.Ending;
                else { StartNextLoop(run); _phase = RunPhase.Map; }
            }
            else if (resumeInReward && run.CurrentNode.IsBattle)
            {
                _current = BuildEncounter(run);
                _phase = RunPhase.InNode;
            }
            else
            {
                _phase = RunPhase.Map;
            }

            SystemEventBus.Publish(new RunStartedEvent(0, resumed: true));
            PublishPlayerState();
            SystemEventBus.Publish(new LoopStartedEvent(run.Loop, run.NodeCount));
            if (_phase == RunPhase.Ending) SystemEventBus.Publish(new EndingReachedEvent(run.Score));
            return true;
        }

        // ================= 진행 =================

        /// <summary>
        /// 다음 노드로 진입한다(맵에서 노드를 누른 순간). 보스·상점 품목을 이 시점에 확정하고 저장한다
        /// → 전투/상점 중에 꺼도 다시 들어가면 같은 적, 같은 품목.
        /// </summary>
        public bool TryEnterNextNode(out NodeEncounter encounter)
        {
            encounter = default;
            if (_phase != RunPhase.Map) return false;

            RunState run = State;
            NodeData node = run.CurrentNode;
            if (node == null) return false;

            // 최종 보스는 진입 시점의 소지 주사위 수·루프로 정한다 (BossDebuff 탭 등장 조건)
            if (node.type == NodeType.Boss && !node.HasMonster)
                run.SetNodeMonster(run.NodeIndex, PickBoss(run));
            if (node.type == NodeType.Shop)
                ShopGenerator.GetOrCreate(run);
            if (node.IsBattle)
                EnemyDiceGenerator.GetOrCreate(run);   // 적 주사위도 진입 때 확정 → 아래 Save()로 저장

            encounter = BuildEncounter(run);
            _current = encounter;
            _phase = RunPhase.InNode;
            Save();   // "진입 직후" 상태 (전투 결과 반영 전)

           
            SystemEventBus.Publish(new NodeEnteredEvent(in encounter));
            return true;
        }

        /// <summary>노드 결과 보고. 전투는 보상까지 끝난 뒤 Cleared, 상점은 나갈 때 Cleared, 패배는 Failed.</summary>
        public bool TryCompleteNode(NodeOutcome outcome)
        {
            if (_phase != RunPhase.InNode) return false;
            RunState run = State;

            if (outcome == NodeOutcome.Failed)
            {
                if (_current.Type == NodeType.Shop) return false;   // 상점은 패배할 수 없다
                EndRun(false);
                return true;
            }

            run.ClearNode();   // 점수 +1, 다음 노드 (중간 보스/보스면 목표 숫자 단계도 자동)
            bool loopCleared = run.IsLoopFinished;
            bool toEnding = loopCleared && run.Loop == _cfg.LoopsForEnding && !run.EndingShown;

            // 상태를 모두 확정한 뒤 저장하고 이벤트를 발행한다
            if (toEnding) { run.MarkEndingShown(); _phase = RunPhase.Ending; }
            else if (loopCleared) { StartNextLoop(run); _phase = RunPhase.Map; }
            else _phase = RunPhase.Map;
            Save();

            SystemEventBus.Publish(new NodeClearedEvent(_current.Type, _current.NodeIndex, run.Score, loopCleared));
            if (toEnding) SystemEventBus.Publish(new EndingReachedEvent(run.Score));
            else if (loopCleared) SystemEventBus.Publish(new LoopStartedEvent(run.Loop, run.NodeCount));
            return true;
        }

        /// <summary>엔딩 후 선택. true = 엔드리스 계속, false = 여기서 마무리(최고 점수 갱신 후 종료).</summary>
        public bool TryChooseEndless(bool continueEndless)
        {
            if (_phase != RunPhase.Ending) return false;
            if (!continueEndless) { EndRun(true); return true; }

            RunState run = State;
            run.StartEndless();          // 엔드리스 기록 (이어 하기 시 엔딩 화면으로 돌아가지 않음)
            StartNextLoop(run);          // NextLoop + 새 맵 생성
            _phase = RunPhase.Map;
            Save();

            SystemEventBus.Publish(new LoopStartedEvent(run.Loop, run.NodeCount));
            return true;
        }

        // ================= 맵 =================

        private void StartNextLoop(RunState run)
        {
            run.NextLoop();
            GenerateLoop(run);
        }

        // 노드 종류 배치 + 일반/중간 보스 몬스터는 생성 때 정한다 (맵에 표시 가능). 최종 보스는 진입 때.
        private void GenerateLoop(RunState run)
        {
            NodeType[] types = RunMapGenerator.Generate(_cfg, _rng, run.Loop);
            var nodes = new List<NodeData>(types.Length);
            foreach (NodeType type in types) 
            {
                string monster = type == NodeType.Battle || type == NodeType.MidBoss
                    ? PickMonster(type.ToMonsterTier())
                    : "";
                nodes.Add(new NodeData(type, monster));
            }
            run.SetNodes(nodes);
        }

        private string PickMonster(MonsterTier tier)
        {
            List<MonsterData> list = GameData.GetMonsters(tier);
            if (list.Count == 0)
            {
                Utils.LogError($"[RunFlow] 사용 중인 {tier} 몬스터가 없습니다 (Monster 탭 확인).");
                return "";
            }
            return list[_rng.NextInt(list.Count)].id;
        }

        // 아직 안 만난 보스 중 등장 조건을 만족하는 보스. 다 만났으면 기록을 비우고 다시 (엔드리스).
        private string PickBoss(RunState run)
        {
            List<MonsterData> bosses = GameData.GetMonsters(MonsterTier.Boss);
            if (bosses.Count == 0)
            {
                Utils.LogError("[RunFlow] 사용 중인 보스가 없습니다 (Monster 탭 확인).");
                return "";
            }

            List<MonsterData> pool = bosses.FindAll(b => !run.IsBossUsed(b.id) && MeetsCondition(b, run));
            if (pool.Count == 0)
            {
                run.ClearUsedBosses();
                pool = bosses.FindAll(b => MeetsCondition(b, run));
            }
            if (pool.Count == 0)
            {
                Utils.LogWarning("[RunFlow] 등장 조건을 만족하는 보스가 없어 조건 없이 고릅니다.");
                pool = bosses;
            }

            string id = pool[_rng.NextInt(pool.Count)].id;
            run.MarkBossUsed(id);
            return id;
        }

        private static bool MeetsCondition(MonsterData boss, RunState run)
        {
            if(boss.id == "BOSS_SATAN" && run.Loop != 3) return false;

            BossDebuffData debuff = GameData.GetBossDebuff(boss.id);
            if (debuff == null) return true;
            switch (debuff.conditionType)
            {
                case SpawnConditionType.MinDiceCount: return run.DiceCount >= debuff.conditionValue;
                case SpawnConditionType.MinLoop:      return run.Loop >= debuff.conditionValue;
                default:                              return true;
            }
        }

        // ================= 노드 정보 =================

        private static NodeEncounter BuildEncounter(RunState run)
        {
            NodeData node = run.CurrentNode;
            int index = run.NodeIndex;

            if (node.type == NodeType.Shop)
                return new NodeEncounter(NodeType.Shop, run.Loop, index, 0, 0, false, "", DropSource.Normal);

            bool after = run.IsAfterMidBoss;
            return new NodeEncounter(node.type, run.Loop, index, run.TargetNumber, EnemyDiceCount(node, after), after,
                                     node.monsterId, node.type.ToDropSource());
        }

        // 몬스터에 고정 주사위가 있으면 그 개수, 없으면 EnemyDiceRate 탭 (일반: 중간 보스 전 2개 → 이후 3개)
        private static int EnemyDiceCount(NodeData node, bool afterMidBoss)
        {
            MonsterData monster = node.HasMonster ? GameData.Monsters.Get(node.monsterId) : null;
            if (monster?.diceIds != null && monster.diceIds.Length > 0) return monster.diceIds.Length;

            EnemyDiceRateData rate = GameData.GetEnemyDiceRate(node.type.ToMonsterTier());
            if (rate == null) return afterMidBoss ? 3 : 2;
            return afterMidBoss ? rate.diceCountAfterMidBoss : rate.diceCount;
        }

        // ================= 종료 / 저장 =================

        private void EndRun(bool completed)
        {
            _phase = completed ? RunPhase.Completed : RunPhase.GameOver;
            int score = State.Score;
            bool isNew = SaveManager.OnGameOver();   // 최고 점수(메타 저장) 갱신 + 런 저장 삭제
            SystemEventBus.Publish(new RunEndedEvent(score, HighScore, isNew, completed));
        }

        private void Save()
        {
            _rng.GetState(out ulong state, out ulong inc);
            State.SetRngState(state, inc);
            if (AutoSave) SaveManager.SaveRun();
        }

        private void PublishPlayerState()
        {
            RunState p = State;
            SystemEventBus.Publish(new HpChangedEvent(true, p.Hp, p.MaxHp));
            SystemEventBus.Publish(new PlayerStatsChangedEvent(p.Hp, p.MaxHp, p.Atk, p.CounterCount));
            SystemEventBus.Publish(new GoldChangedEvent(p.Gold, 0));
        }
    }
}
