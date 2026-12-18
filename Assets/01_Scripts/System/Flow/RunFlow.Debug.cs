#if UNITY_EDITOR || DEVELOPMENT_BUILD
using Data;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Events;

namespace DiceHero.GameSystem.Run
{
    /// <summary>
    /// 테스트 도구용 진행 건너뛰기 (에디터 / 개발 빌드 전용 → 정식 빌드에는 포함되지 않는다).
    /// 건너뛴 노드는 전투 / 보상 없이 "클리어" 처리되어 점수가 오르고 목표 숫자 단계도 따라간다.
    /// 건너뛰는 동안의 NodeClearedEvent는 진행도 표시 갱신용으로 한 번만 보낸다
    /// (상점 종류로 보내면 GameFlowCoordinator가 자동으로 다음 노드에 들어가 버려서 일부러 Battle 종류로 보낸다).
    /// </summary>
    public sealed partial class RunFlow
    {
        /// <summary>노드 안(InNode)이면 그 노드를 클리어하지 않은 채 맵 상태로 되돌린다. 이미 맵이면 true.</summary>
        public bool DebugReturnToMap()
        {
            if (_phase == RunPhase.Map) return true;
            if (_phase != RunPhase.InNode) return false;
            _current = default;
            _phase = RunPhase.Map;
            return true;
        }

        /// <summary>다음 노드가 targetIndex가 되도록 그 앞 노드를 전부 건너뛴다 (targetIndex는 건너뛰지 않음).</summary>
        public bool DebugSkipToNode(int targetIndex)
        {
            if (!DebugReturnToMap()) return false;

            RunState run = State;
            if (targetIndex < run.NodeIndex || targetIndex >= run.NodeCount) return false;

            int last = run.NodeIndex;
            while (run.NodeIndex < targetIndex)
            {
                last = run.NodeIndex;
                run.ClearNode();
            }

            Save();
            if (last != targetIndex)
                SystemEventBus.Publish(new NodeClearedEvent(NodeType.Battle, last, run.Score, false));
            return true;
        }

        /// <summary>이번 루프의 남은 노드를 전부 건너뛴다 → 다음 루프 시작 (엔딩 루프면 엔딩).</summary>
        public bool DebugSkipLoop()
        {
            if (!DebugReturnToMap()) return false;

            RunState run = State;
            int last = run.NodeCount - 1;
            while (!run.IsLoopFinished) run.ClearNode();

            bool toEnding = run.Loop == _cfg.LoopsForEnding && !run.EndingShown;
            if (toEnding) { run.MarkEndingShown(); _phase = RunPhase.Ending; }
            else { StartNextLoop(run); _phase = RunPhase.Map; }
            Save();

            SystemEventBus.Publish(new NodeClearedEvent(NodeType.Battle, last, run.Score, true));
            if (toEnding) SystemEventBus.Publish(new EndingReachedEvent(run.Score));
            else SystemEventBus.Publish(new LoopStartedEvent(run.Loop, run.NodeCount));
            return true;
        }

        /// <summary>엔딩이 나오는 지점까지 루프를 연달아 건너뛴다. 이미 엔딩을 본 런(엔드리스)이면 false.</summary>
        public bool DebugSkipToEnding()
        {
            if (!DebugReturnToMap()) return false;

            RunState run = State;
            if (run.IsEndless || run.EndingShown || run.Loop > _cfg.LoopsForEnding) return false;

            for (int guard = 0; guard <= _cfg.LoopsForEnding + 1 && _phase == RunPhase.Map; guard++)
                DebugSkipLoop();
            return _phase == RunPhase.Ending;
        }

        /// <summary>
        /// 다음에 들어갈 노드를 지정한 종류 / 몬스터로 바꾼다 (보스·중간 보스 소환용).
        /// 적 주사위는 비워 두어 진입할 때 새로 뽑고, 보스 / 중간 보스면 목표 숫자 단계도 그에 맞춰 올린다.
        /// </summary>
        public bool DebugReplaceNextNode(NodeType type, string monsterId)
        {
            if (!DebugReturnToMap()) return false;

            RunState run = State;
            NodeData node = run.CurrentNode;
            if (node == null) return false;

            node.type = type;
            run.SetNodeMonster(run.NodeIndex, monsterId);
            run.SetNodeEnemyDice(run.NodeIndex, null);

            if (type == NodeType.Boss) run.EnterPhase(LoopPhase.Boss);
            else if (type == NodeType.MidBoss) run.EnterPhase(LoopPhase.MidBoss);
            return true;
        }
    }
}
#endif
