using System;
using UnityEngine;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Battle;
using DiceHero.GameSystem.Events;
using DiceHero.GameSystem.Inventory;
using DiceHero.GameSystem.Reward;
using DiceHero.GameSystem.Run;

namespace DiceHero.Examples
{
    /// <summary>
    /// 런 진행 조립 예시 (실제로는 Core/씬 매니저 쪽 코드). RunFlow는 "무엇을 할지"만 알려 주고,
    /// 전투·보상·상점은 각 시스템이 진행한 뒤 TryCompleteNode로 결과를 돌려준다.
    /// 플레이어 상태는 Data.Run.Current(RunState), 저장은 Data.SaveManager.
    /// </summary>
    public sealed class RunOrchestratorExample : MonoBehaviour
    {
        private RunFlow _run;
        private BattleFlow _battle;
        private RewardFlow _reward;
        private DiceInventory _inventory;
        private Func<NodeEncounter, BattleSetup> _createBattleSetup;   // 적 AI/데이터 담당이 제공 (enc.ScaleStat으로 HP/공격력 강화)

        public void Init(RunFlow run, BattleFlow battle, RewardFlow reward, DiceInventory inventory,
                         Func<NodeEncounter, BattleSetup> createBattleSetup)
        {
            _run = run; _battle = battle; _reward = reward; _inventory = inventory;
            _createBattleSetup = createBattleSetup;
        }

        private void OnEnable()
        {
            SystemEventBus.Subscribe<NodeEnteredEvent>(OnNodeEntered);
            SystemEventBus.Subscribe<BattleEndedEvent>(OnBattleEnded);
            SystemEventBus.Subscribe<RewardClaimedEvent>(OnRewardClaimed);
            SystemEventBus.Subscribe<RunSaveRequestedEvent>(OnSaveRequested);
            SystemEventBus.Subscribe<EndingReachedEvent>(OnEnding);
            SystemEventBus.Subscribe<RunEndedEvent>(OnRunEnded);
        }

        private void OnDisable()
        {
            SystemEventBus.Unsubscribe<NodeEnteredEvent>(OnNodeEntered);
            SystemEventBus.Unsubscribe<BattleEndedEvent>(OnBattleEnded);
            SystemEventBus.Unsubscribe<RewardClaimedEvent>(OnRewardClaimed);
            SystemEventBus.Unsubscribe<RunSaveRequestedEvent>(OnSaveRequested);
            SystemEventBus.Unsubscribe<EndingReachedEvent>(OnEnding);
            SystemEventBus.Unsubscribe<RunEndedEvent>(OnRunEnded);
        }

        // 맵 UI: 노드 버튼
        public void OnMapNodeClicked() => _run.TryEnterNextNode(out NodeEncounter _);

        private void OnNodeEntered(in NodeEnteredEvent e)
        {
            if (e.Encounter.Type == NodeType.Shop)
            {
                // 상점 UI 열기: Data.ShopGenerator.GetOrCreate(Data.Run.Current) → 구매는 ShopGenerator.TryBuy
                // 닫을 때 _run.TryCompleteNode(NodeOutcome.Cleared)
                return;
            }
            _battle.Begin(_createBattleSetup(e.Encounter));   // 목표 숫자, 적 주사위 수, 보스 디버프는 enc에 들어 있다
        }

        private void OnBattleEnded(in BattleEndedEvent e)
        {
            if (e.PlayerWon) _reward.Begin(Data.Run.Current, _inventory, _run.CurrentEncounter.RewardSource);
            else _run.TryCompleteNode(NodeOutcome.Failed);
        }

        private void OnRewardClaimed(in RewardClaimedEvent e) => _run.TryCompleteNode(NodeOutcome.Cleared);

        // 저장은 Data.SaveManager (RunState 전체 + 보상 후보). 보상 화면에서는 RewardFlow가 후보까지 자동 저장한다.
        private void OnSaveRequested(in RunSaveRequestedEvent e) => Data.SaveManager.SaveRun();

        private void OnEnding(in EndingReachedEvent e)
        {
            // 엔딩 텍스트 연출 후 "마왕 성에 쳐들어가겠습니까? Yes/No" 버튼 → _run.TryChooseEndless(true / false)
        }

        private void OnRunEnded(in RunEndedEvent e)
        {
            // 게임 오버/마무리 화면: e.Score, e.HighScore, e.IsNewHighScore
            // 최고 점수 기록과 런 저장 삭제는 RunFlow가 SaveManager로 처리한다.
        }
    }
}
