using System;
using UnityEngine;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Battle;
using DiceHero.GameSystem.Events;
using DiceHero.GameSystem.Inventory;
using DiceHero.GameSystem.Reward;
using DiceHero.GameSystem.Run;
using Data;

namespace DiceHero.Examples
{
    /// <summary>
    /// 런 진행 조립 예시 (실제로는 Core/씬 매니저 쪽 코드). RunFlow는 "무엇을 할지"만 알려 주고,
    /// 전투·보상·상점은 각 시스템이 진행한 뒤 TryCompleteNode로 결과를 돌려준다.
    /// 상태는 Data.Run.Current(RunState), 저장은 RunFlow·RewardFlow가 Data.SaveManager로 자동으로 한다.
    /// </summary>
    public sealed class RunOrchestratorExample : MonoBehaviour
    {
        private RunFlow _run;
        private BattleFlow _battle;
        private RewardFlow _reward;
        private DiceInventory _inventory;
        private Func<NodeEncounter, BattleSetup> _createBattleSetup;   // 적 생성: enc.Monster(HP·공격력), enc.EnemyDiceCount, enc.BossDebuff

        public void Init(RunFlow run, BattleFlow battle, RewardFlow reward, DiceInventory inventory,
                         Func<NodeEncounter, BattleSetup> createBattleSetup)
        {
            _run = run; _battle = battle; _reward = reward; _inventory = inventory;
            _createBattleSetup = createBattleSetup;
        }

        // ---- 타이틀 ----
        public bool CanContinue => SaveManager.HasRunSave;

        public void OnNewGameClicked() => _run.Begin((ulong)DateTime.Now.Ticks);

        public void OnContinueClicked()
        {
            if (!SaveManager.TryLoadRun(out var pending)) { OnNewGameClicked(); return; }   // 깨진 저장 → 새로 하기 안내
            bool inReward = pending.Count > 0;
            _run.TryResume(inReward);
            if (inReward) _reward.BeginWithOffers(Run.Current, _inventory, pending);   // 전투 승리 직후에 껐으면 같은 후보로
        }

        private void OnEnable()
        {
            SystemEventBus.Subscribe<NodeEnteredEvent>(OnNodeEntered);
            SystemEventBus.Subscribe<BattleEndedEvent>(OnBattleEnded);
            SystemEventBus.Subscribe<RewardClaimedEvent>(OnRewardClaimed);
            SystemEventBus.Subscribe<EndingReachedEvent>(OnEnding);
            SystemEventBus.Subscribe<RunEndedEvent>(OnRunEnded);
        }

        private void OnDisable()
        {
            SystemEventBus.Unsubscribe<NodeEnteredEvent>(OnNodeEntered);
            SystemEventBus.Unsubscribe<BattleEndedEvent>(OnBattleEnded);
            SystemEventBus.Unsubscribe<RewardClaimedEvent>(OnRewardClaimed);
            SystemEventBus.Unsubscribe<EndingReachedEvent>(OnEnding);
            SystemEventBus.Unsubscribe<RunEndedEvent>(OnRunEnded);
        }

        // 맵 UI: Run.Current.Nodes로 노드 표시 (종류·몬스터 ID, 최종 보스는 들어가기 전까지 빈칸), 현재 위치는 Run.Current.NodeIndex
        public void OnMapNodeClicked() => _run.TryEnterNextNode(out NodeEncounter _);

        private void OnNodeEntered(in NodeEnteredEvent e)
        {
            if (e.Encounter.Type == NodeType.Shop)
            {
                // 상점 UI 열기:품목은 이미 만들어져 있다 (Run.Current.ShopItems). → 구매는 ShopGenerator.TryBuy
                // 닫을 때 _run.TryCompleteNode(NodeOutcome.Cleared)
                return;
            }
            _battle.Begin(_createBattleSetup(e.Encounter));   // 목표 숫자, 몬스터, 적 주사위 수, 보스 디버프는 enc에 들어 있다
        }

        private void OnBattleEnded(in BattleEndedEvent e)
        {
            if (e.PlayerWon) _reward.Begin(Run.Current, _inventory, _run.CurrentEncounter.RewardSource);   // 후보까지 자동 저장
            else _run.TryCompleteNode(NodeOutcome.Failed);
        }

        private void OnRewardClaimed(in RewardClaimedEvent e) => _run.TryCompleteNode(NodeOutcome.Cleared);

      

        private void OnEnding(in EndingReachedEvent e)
        {
            // 엔딩 텍스트 연출 후 "마왕 성에 쳐들어가겠습니까? Yes/No" 버튼 → _run.TryChooseEndless(true / false)
        }

        private void OnRunEnded(in RunEndedEvent e)
        {
            // 게임 오버/마무리 화면: e.Score, e.HighScore, e.IsNewHighScore
            // 최고 점수 기록과 런 저장 삭제는 RunFlow가 이미 처리했다. 타이틀로 갈 때 Run.End().
        }
    }
}
