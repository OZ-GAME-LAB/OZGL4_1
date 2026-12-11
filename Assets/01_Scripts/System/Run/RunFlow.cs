using System;
using System.Collections.Generic;
using Core;
using Cysharp.Text;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Battle;
using DiceHero.GameSystem.Dice;
using DiceHero.GameSystem.Economy;
using DiceHero.GameSystem.Events;
using DiceHero.GameSystem.Inventory;
using DiceHero.GameSystem.Reward;

namespace DiceHero.GameSystem.Run
{
    /// <summary>
    /// 런 진행 관리: 루프/노드 맵, 목표 숫자(11→16→21), 보스 선택(중복 방지·등장 조건), 적 강화 배율,
    /// 점수(클리어한 노드 수), 엔딩/엔드리스, 게임 오버, 저장/복원.
    /// 전투·상점·보상 자체는 실행하지 않는다. NodeEnteredEvent를 받은 쪽이 진행하고 TryCompleteNode로 결과를 알린다.
    /// 메인 스레드 전용.
    /// </summary>
    public sealed class RunFlow
    {
        private const int SaveVersion = 1;

        private readonly RunConfig _cfg;
        private readonly PlayerStats _player;
        private readonly DiceInventory _inventory;
        private readonly GoldWallet _wallet;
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
        private int _highScore;
        private bool _endingShown;
        private bool _endless;

        public RunFlow(RunConfig config, PlayerStats player, DiceInventory inventory, GoldWallet wallet)
        {
            _cfg = config ?? throw new ArgumentNullException(nameof(config));
            if (!config.IsValid()) throw new ArgumentException("RunConfig 값이 올바르지 않습니다.", nameof(config));
            _player = player ?? throw new ArgumentNullException(nameof(player));
            _inventory = inventory ?? throw new ArgumentNullException(nameof(inventory));
            _wallet = wallet ?? throw new ArgumentNullException(nameof(wallet));
        }

        public RunPhase Phase => _phase;
        public int Loop => _loop;
        public int NextNodeIndex => _nextIndex;
        public int MapLength => _map.Length;
        public int ClearedNodes => _cleared;
        public int Score => _cleared;
        public int HighScore => _highScore;
        public bool IsEndless => _endless;
        public NodeEncounter CurrentEncounter => _current;
        public NodeType GetNodeType(int index) => _map[index];

        /// <summary>메타 저장(런과 별도)에서 불러온 최고 점수를 넣는다.</summary>
        public void SetHighScore(int highScore) => _highScore = highScore < 0 ? 0 : highScore;

        // ================= 시작/복원 =================

        /// <summary>새 런: 플레이어·인벤토리·골드·콤보를 시작 상태로 되돌리고 1루프를 시작한다.</summary>
        public void Begin(ulong seed)
        {
            _rng = new DiceRng(seed);
            _usedBossIds.Clear();
            _pendingBossId = -1;
            _cleared = 0;
            _endingShown = false;
            _endless = false;
            _loop = 0;

            _player.Hp = _cfg.StartHp;
            _player.MaxHp = _cfg.StartHp;
            _player.Attack = _cfg.StartAttack;
            _player.CounterCapacity = _cfg.StartCounterCapacity;
            _player.ComboCount = 0;
            _inventory.ResetToStart();
            _wallet.Reset(0);

            PrepareLoop(1);
            SystemEventBus.Publish(new RunStartedEvent(seed));
            PublishPlayerState();
            SystemEventBus.Publish(new LoopStartedEvent(_loop, _map.Length));
        }

        /// <summary>저장 데이터로 이어하기. 모든 검증을 통과해야만 적용한다(실패 시 현재 상태 유지).</summary>
        public bool TryRestore(in RunSaveData data, IDiceDefinitionLookup lookup)
        {
            if (!ValidateSave(in data, lookup, out DiceRng rng)) return false;

            // 인벤토리 복원도 원자적이므로, 실패하면 아무것도 바뀌지 않는다
            if (!_inventory.TryRestore(in data.Inventory, lookup, out _)) return Reject("인벤토리 데이터");

            _rng = rng;
            _map = new NodeType[data.MapNodes.Length];
            for (int i = 0; i < _map.Length; i++) _map[i] = (NodeType)data.MapNodes[i];

            _usedBossIds.Clear();
            _usedBossIds.AddRange(data.UsedBossIds);
            _pendingBossId = data.PendingBossId;
            _loop = data.Loop;
            _nextIndex = data.NextIndex;
            _cleared = data.ClearedNodes;
            _endingShown = data.EndingShown;
            _endless = data.Endless;
            _firstMidIndex = FindFirstMid(_loop, _map);
            _phase = data.AtEnding ? RunPhase.Ending : RunPhase.Map;

            _player.Hp = data.Hp; _player.MaxHp = data.MaxHp; _player.Attack = data.Attack;
            _player.CounterCapacity = data.CounterCapacity; _player.ComboCount = data.ComboCount;
            _wallet.Reset(data.Gold);

            SystemEventBus.Publish(new RunStartedEvent(0));
            PublishPlayerState();
            SystemEventBus.Publish(new LoopStartedEvent(_loop, _map.Length));
            if (_phase == RunPhase.Ending) SystemEventBus.Publish(new EndingReachedEvent(_cleared));
            return true;
        }

        /// <summary>현재 상태 스냅샷. 노드 진행 중이어도 "그 노드에 들어가기 직전" 상태로 저장된다.</summary>
        public bool TryCreateSaveData(out RunSaveData data)
        {
            data = default;
            if (_phase != RunPhase.Map && _phase != RunPhase.InNode && _phase != RunPhase.Ending) return false;

            _rng.GetState(out ulong state, out ulong inc);
            var nodes = new int[_map.Length];
            for (int i = 0; i < nodes.Length; i++) nodes[i] = (int)_map[i];

            data = new RunSaveData
            {
                Version = SaveVersion,
                RngState = state.ToString(),
                RngInc = inc.ToString(),
                Loop = _loop,
                NextIndex = _nextIndex,
                ClearedNodes = _cleared,
                AtEnding = _phase == RunPhase.Ending,
                EndingShown = _endingShown,
                Endless = _endless,
                MapNodes = nodes,
                UsedBossIds = _usedBossIds.ToArray(),
                PendingBossId = _pendingBossId,
                Hp = _player.Hp, MaxHp = _player.MaxHp, Attack = _player.Attack,
                CounterCapacity = _player.CounterCapacity, ComboCount = _player.ComboCount,
                Gold = _wallet.Gold,
                Inventory = _inventory.ToSaveData()
            };
            return true;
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
                    return new NodeEncounter(type, _loop, index, 0, 0, scale, -1, RewardSource.NormalBattle);

                case NodeType.MidBoss:
                    return new NodeEncounter(type, _loop, index, TargetFor(type, index), 3, scale, -1, RewardSource.MidBoss);

                case NodeType.Boss:
                    return new NodeEncounter(type, _loop, index, TargetFor(type, index), 3, scale, ResolveBoss(), RewardSource.FinalBoss);

                default:   // 일반 전투: 첫 중간 보스를 만나기 전까지는 적 주사위 2개, 이후 3개
                    int dice = index < _firstMidIndex ? 2 : 3;
                    return new NodeEncounter(type, _loop, index, TargetFor(type, index), dice, scale, -1, RewardSource.NormalBattle);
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
            bool isNew = _cleared > _highScore;
            if (isNew) _highScore = _cleared;
            SystemEventBus.Publish(new RunEndedEvent(_cleared, _highScore, isNew, completed));
        }

        private void PublishPlayerState()
        {
            SystemEventBus.Publish(new HpChangedEvent(true, _player.Hp, _player.MaxHp));
            SystemEventBus.Publish(new PlayerStatsChangedEvent(_player.Hp, _player.MaxHp, _player.Attack, _player.CounterCapacity));
        }

        private bool ValidateSave(in RunSaveData d, IDiceDefinitionLookup lookup, out DiceRng rng)
        {
            rng = null;
            if (lookup == null || d.Version != SaveVersion) return Reject("버전");
            if (d.Loop < 1 || d.ClearedNodes < 0 || d.MapNodes == null || d.MapNodes.Length < 2 || d.UsedBossIds == null)
                return Reject("루프/맵");
            if ((NodeType)d.MapNodes[d.MapNodes.Length - 1] != NodeType.Boss) return Reject("맵 마지막 노드");
            for (int i = 0; i < d.MapNodes.Length; i++)
                if (d.MapNodes[i] < 0 || d.MapNodes[i] > (int)NodeType.Shop) return Reject("맵 노드 종류");

            int maxNext = d.AtEnding ? d.MapNodes.Length : d.MapNodes.Length - 1;
            if (d.NextIndex < 0 || d.NextIndex > maxNext || (d.AtEnding && d.NextIndex != d.MapNodes.Length))
                return Reject("노드 위치");

            if (d.Hp < 1 || d.MaxHp < d.Hp || d.Attack < 0 || d.ComboCount < 0 || d.Gold < 0
                || d.CounterCapacity < 1 || d.CounterCapacity > RewardRules.MaxCounterCapacity)
                return Reject("플레이어 수치");

            if (!ulong.TryParse(d.RngState, out ulong state) || !ulong.TryParse(d.RngInc, out ulong inc)) return Reject("난수 상태");
            rng = new DiceRng(0);
            rng.SetState(state, inc);
            return true;
        }

        private static bool Reject(string reason)
        {
            Utils.LogWarning(ZString.Format("[RunFlow] 저장 데이터 복원 실패: {0}", reason));
            return false;
        }
    }
}
