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
    /// 런 진행 관리: 루프/노드 맵, 목표 숫자(11→16→21), 보스 선택(중복 방지·등장 조건), 적 강화 배율,
    /// 점수(클리어한 노드 수), 엔딩/엔드리스, 게임 오버.
    /// 전투·상점·보상 자체는 실행하지 않는다. NodeEnteredEvent를 받은 쪽이 진행하고 TryCompleteNode로 결과를 알린다.
    /// 플레이어 상태(HP·공격력·카운터·콤보·골드·인벤토리)는 Data.RunState(Data.Run.Current)에 있다.
    /// 최고 점수는 Data.SaveManager.Meta에 저장된다. 메인 스레드 전용.
    /// (런 진행 상태를 RunState로 옮기고 저장/이어 하기를 SaveManager로 연결하는 작업은 다음 단계)
    /// </summary>
    public sealed class RunFlow
    {
        private readonly RunConfig _cfg;
        private readonly DiceInventory _inventory;
        private readonly List<int> _usedBossIds = new List<int>(8);

        private DiceRng _rng = new DiceRng(0);
        private NodeType[] _map = Array.Empty<NodeType>();
        private RunPhase _phase = RunPhase.NotStarted;
        private NodeEncounter _current;
        private int _loop;
        private int _nextIndex;
        private int _firstMidIndex = int.MaxValue;   // 1루프에서 첫 중간 보스의 위치 (목표 숫자 11→16 전환점)
        private int _cleared;
        private int _pendingBossId = -1;
        private bool _endingShown;
        private bool _endless;

        public RunFlow(RunConfig config, DiceInventory inventory)
        {
            _cfg = config ?? throw new ArgumentNullException(nameof(config));
            if (!config.IsValid()) throw new ArgumentException("RunConfig 값이 올바르지 않습니다.", nameof(config));
            _inventory = inventory ?? throw new ArgumentNullException(nameof(inventory));
        }

        /// <summary>플레이어 상태 (Data.Run.Current).</summary>
        public RunState Player => Data.Run.Current;

        public RunPhase Phase => _phase;
        public int Loop => _loop;
        public int NextNodeIndex => _nextIndex;
        public int MapLength => _map.Length;
        public int ClearedNodes => _cleared;
        public int Score => _cleared;
        public int HighScore => SaveManager.Meta.bestScore;
        public bool IsEndless => _endless;
        public NodeEncounter CurrentEncounter => _current;
        public NodeType GetNodeType(int index) => _map[index];

        // ================= 시작 =================

        /// <summary>새 런: Data.Run.StartNew()로 플레이어·인벤토리·골드·콤보를 시작 상태(Config)로 만들고 1루프를 시작한다.</summary>
        public void Begin(ulong seed)
        {
            Data.Run.StartNew();
            _inventory.Bind(Data.Run.Current);
            _rng = new DiceRng(seed);
            _usedBossIds.Clear();
            _pendingBossId = -1;
            _cleared = 0;
            _endingShown = false;
            _endless = false;
            _loop = 0;

            PrepareLoop(1);
            SystemEventBus.Publish(new RunStartedEvent(seed));
            PublishPlayerState();
            SystemEventBus.Publish(new LoopStartedEvent(_loop, _map.Length));
        }

        // ================= 진행 =================

        /// <summary>다음 노드로 진입한다(맵에서 노드를 누른 순간). 이 시점에 자동 저장 이벤트가 나간다.</summary>
        public bool TryEnterNextNode(out NodeEncounter encounter)
        {
            encounter = default;
            if (_phase != RunPhase.Map) return false;

            encounter = BuildEncounter(_map[_nextIndex]);
            _current = encounter;
            _phase = RunPhase.InNode;

            SystemEventBus.Publish(new RunSaveRequestedEvent());   // 저장은 "진입 직전" 상태 (노드 결과 반영 전)
            SystemEventBus.Publish(new NodeEnteredEvent(in encounter));
            return true;
        }

        /// <summary>노드 결과 보고. 전투는 보상까지 끝난 뒤 Cleared, 상점은 나갈 때 Cleared, 패배는 Failed.</summary>
        public bool TryCompleteNode(NodeOutcome outcome)
        {
            if (_phase != RunPhase.InNode) return false;

            if (outcome == NodeOutcome.Failed)
            {
                if (_current.Type == NodeType.Shop) return false;   // 상점은 패배할 수 없다
                EndRun(false);
                return true;
            }

            _cleared++;
            _pendingBossId = -1;
            bool loopCleared = _nextIndex == _map.Length - 1;
            _nextIndex++;

            bool toEnding = loopCleared && _loop == _cfg.LoopsForEnding && !_endingShown;
            bool toNextLoop = loopCleared && !toEnding;

            // 상태를 모두 확정한 뒤 이벤트를 발행한다
            if (toEnding) { _endingShown = true; _phase = RunPhase.Ending; }
            else if (toNextLoop) PrepareLoop(_loop + 1);
            else _phase = RunPhase.Map;

            SystemEventBus.Publish(new NodeClearedEvent(_current.Type, _current.NodeIndex, _cleared, loopCleared));
            if (toEnding) SystemEventBus.Publish(new EndingReachedEvent(_cleared));
            else if (toNextLoop) SystemEventBus.Publish(new LoopStartedEvent(_loop, _map.Length));
            return true;
        }

        /// <summary>엔딩 후 선택. true = 엔드리스 계속, false = 여기서 마무리(최고 점수 갱신 후 종료).</summary>
        public bool TryChooseEndless(bool continueEndless)
        {
            if (_phase != RunPhase.Ending) return false;

            if (!continueEndless) { EndRun(true); return true; }

            _endless = true;
            PrepareLoop(_loop + 1);
            SystemEventBus.Publish(new LoopStartedEvent(_loop, _map.Length));
            return true;
        }

        // ================= 내부 =================

        private void PrepareLoop(int loop)
        {
            _loop = loop;
            _map = RunMapGenerator.Generate(_cfg, _rng);
            _nextIndex = 0;
            _firstMidIndex = FindFirstMid(loop, _map);
            _phase = RunPhase.Map;
        }

        private static int FindFirstMid(int loop, NodeType[] map)
        {
            if (loop != 1) return int.MaxValue;   // 목표 숫자 11→16 전환은 1루프에만 있다
            for (int i = 0; i < map.Length; i++) if (map[i] == NodeType.MidBoss) return i;
            return int.MaxValue;
        }

        private NodeEncounter BuildEncounter(NodeType type)
        {
            int index = _nextIndex;
            int scale = 100 + _cfg.EnemyScalePercentPerLoop * (_loop - 1);

            switch (type)
            {
                case NodeType.Shop:
                    return new NodeEncounter(type, _loop, index, 0, 0, scale, -1, DropSource.Normal);

                case NodeType.MidBoss:
                    return new NodeEncounter(type, _loop, index, TargetFor(type, index), 3, scale, -1, DropSource.MidBoss);

                case NodeType.Boss:
                    return new NodeEncounter(type, _loop, index, TargetFor(type, index), 3, scale, ResolveBoss(), DropSource.Boss);

                default:   // 일반 전투: 첫 중간 보스를 만나기 전까지는 적 주사위 2개, 이후 3개
                    int dice = index < _firstMidIndex ? 2 : 3;
                    return new NodeEncounter(type, _loop, index, TargetFor(type, index), dice, scale, -1, DropSource.Normal);
            }
        }

        // 11: 1루프 첫 중간 보스 전 / 16: 첫 중간 보스부터 최종 보스 전 / 21: 1루프 최종 보스부터 엔드리스까지 계속
        private int TargetFor(NodeType type, int index)
        {
            if (_loop >= 2 || type == NodeType.Boss) return _cfg.TargetFinal;
            return index >= _firstMidIndex ? _cfg.TargetMid : _cfg.TargetEarly;
        }

        // 보스는 진입 시점의 소지 주사위 수로 정한다. 이미 정해진 보스(이어하기 포함)는 그대로 쓴다.
        private int ResolveBoss()
        {
            if (_pendingBossId >= 0) return _pendingBossId;

            int diceCount = _inventory.Count;
            int count = CountEligible(diceCount);
            if (count == 0)
            {
                _usedBossIds.Clear();   // 모든 보스를 한 번씩 만났다면 다시 처음부터 (엔드리스)
                count = CountEligible(diceCount);
            }

            int id;
            if (count == 0)
            {
                id = _cfg.Bosses[0].BossId;   // 조건에 맞는 보스가 하나도 없는 설정 오류 대비
            }
            else
            {
                int target = _rng.NextInt(count);
                id = -1;
                for (int i = 0; i < _cfg.Bosses.Length; i++)
                {
                    if (!IsEligible(in _cfg.Bosses[i], diceCount)) continue;
                    if (target-- > 0) continue;
                    id = _cfg.Bosses[i].BossId;
                    break;
                }
            }

            _usedBossIds.Add(id);
            _pendingBossId = id;
            return id;
        }

        private int CountEligible(int diceCount)
        {
            int c = 0;
            for (int i = 0; i < _cfg.Bosses.Length; i++) if (IsEligible(in _cfg.Bosses[i], diceCount)) c++;
            return c;
        }

        private bool IsEligible(in BossEntry boss, int diceCount)
            => !_usedBossIds.Contains(boss.BossId) && _loop >= boss.MinLoop && diceCount >= boss.MinDiceCount;

        private void EndRun(bool completed)
        {
            _phase = completed ? RunPhase.Completed : RunPhase.GameOver;
            bool isNew = SaveManager.RecordScore(_cleared);   // 최고 점수는 메타 저장 (런과 별도)
            SaveManager.DeleteRun();
            SystemEventBus.Publish(new RunEndedEvent(_cleared, HighScore, isNew, completed));
        }

        private void PublishPlayerState()
        {
            RunState p = Player;
            SystemEventBus.Publish(new HpChangedEvent(true, p.Hp, p.MaxHp));
            SystemEventBus.Publish(new PlayerStatsChangedEvent(p.Hp, p.MaxHp, p.Atk, p.CounterCount));
        }

    }
}
