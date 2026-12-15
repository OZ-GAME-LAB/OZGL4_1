using System;
using Core;
using Cysharp.Threading.Tasks;
using Data;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Battle;
using DiceHero.GameSystem.Events;
using DiceHero.GameSystem.Inventory;
using DiceHero.GameSystem.Reward;
using DiceHero.GameSystem.Run;
using UnityEngine;

namespace DiceHero.UI.Battle
{
    /// <summary>
    /// [테스트 전용] 화면 연결 확인용 부트스트랩. Play를 누르면 새 런을 만들고 첫 전투를 바로 시작한다.
    /// 전투 승리 → 보상 화면 → 보상 확정 → 다음 노드(상점은 건너뜀) → … , 패배 → 런 종료(RunEndedEvent).
    /// 시스템 담당의 실제 흐름 관리 코드가 들어오면 이 오브젝트는 씬에서 지운다.
    ///
    /// 필요: 같은 씬에 GameDataLoader 프리팹(데이터 로드), EventSystem.
    /// 주의: RunFlow.Begin이 저장된 런을 지운다(에디터 테스트용 세이브도 삭제됨).
    /// 작성자: RMS
    /// </summary>
    public sealed class BattleUITestBootstrap : MonoBehaviour
    {
        [Header("연결 (씬의 UI 오브젝트)")]
        [SerializeField] private BattleInputController _input;
        [SerializeField] private DiceRollPanel _dicePanel;
        [SerializeField] private RewardPopupView _rewardPopup;   // 비워 두면 보상 없이 다음 노드로

        [Header("옵션")]
        [SerializeField] private ulong _seed;                         // 0이면 매번 다른 판
        [SerializeField] private bool _autoAdvancePresentation;      // 켜면 연출을 기다리지 않음 (UI 없이 로직만 볼 때)
        [SerializeField] private bool _skipShopNodes = true;         // 상점 UI가 아직 없으므로 건너뜀

        private readonly BattleFlow _battle = new BattleFlow();
        private DiceInventory _inventory;
        private RunFlow _run;
        private RewardFlow _reward;
        private BattleSetupFactory _factory;
        private DropSource _rewardSource;

        private void OnEnable()
        {
            SystemEventBus.Subscribe<BattleEndedEvent>(OnBattleEnded);
            SystemEventBus.Subscribe<RewardClaimedEvent>(OnRewardClaimed);
        }

        private void OnDisable()
        {
            SystemEventBus.Unsubscribe<BattleEndedEvent>(OnBattleEnded);
            SystemEventBus.Unsubscribe<RewardClaimedEvent>(OnRewardClaimed);
        }

        private void Start()
        {
            if (!GameData.IsReady)
            {
                Utils.LogError("[TestBootstrap] GameData가 준비되지 않았습니다. 씬에 GameDataLoader 프리팹을 넣으세요.");
                return;
            }

            if (!Data.Run.HasRun) Data.Run.StartNew();   // DiceInventory 생성용 임시 런 (Begin이 새 런으로 다시 연결)
            _inventory = new DiceInventory(Data.Run.Current);
            _run = new RunFlow(_inventory) { AutoSave = false };
            _reward = new RewardFlow { AutoSave = false };
            _factory = new BattleSetupFactory(_inventory);
            _battle.AutoAdvancePresentation = _autoAdvancePresentation;

            if (_input != null) _input.Init(_battle);
            else Utils.LogWarning("[TestBootstrap] BattleInputController가 비어 있어 버튼 입력이 전달되지 않습니다.");
            if (_dicePanel != null) _dicePanel.Init(_inventory);
            if (_rewardPopup != null) _rewardPopup.Init(_reward);

            _run.Begin(_seed != 0 ? _seed : (ulong)DateTime.Now.Ticks);
            EnterNextNode();
        }

        private void OnDestroy() => _battle.Abort();

        // ================= 진행 =================

        private void EnterNextNode()
        {
            for (int guard = 0; guard < 32; guard++)
            {
                if (!_run.TryEnterNextNode(out NodeEncounter enc))
                {
                    Utils.Log($"[TestBootstrap] 다음 노드로 갈 수 없음 (Phase: {_run.Phase})");
                    return;
                }

                if (!enc.IsBattle)
                {
                    if (_skipShopNodes) { _run.TryCompleteNode(NodeOutcome.Cleared); continue; }
                    Utils.Log("[TestBootstrap] 상점 노드: 상점 UI가 없어 여기서 멈춥니다.");
                    return;
                }

                BattleSetup setup = _factory.Create(enc);
                if (setup == null) return;   // Factory가 원인을 로그로 남김

                _rewardSource = enc.RewardSource;
                Utils.Log($"[TestBootstrap] 전투 시작: 루프 {enc.LoopIndex} / 노드 {enc.NodeIndex} / {enc.Type} / 몬스터 {enc.MonsterId} / 목표 {enc.TargetNumber}");
                _battle.Begin(setup);
                return;
            }
        }

        private void OnBattleEnded(in BattleEndedEvent e)
        {
            if (!e.PlayerWon)
            {
                _run.TryCompleteNode(NodeOutcome.Failed);   // → RunEndedEvent (게임 오버 화면이 구독)
                return;
            }

            if (_rewardPopup == null || !_reward.Begin(Data.Run.Current, _inventory, _rewardSource))
                CompleteAndContinueAsync().Forget();   // 보상 화면이 없거나 후보가 없으면 바로 다음 노드
        }

        private void OnRewardClaimed(in RewardClaimedEvent e) => CompleteAndContinueAsync().Forget();

        private async UniTaskVoid CompleteAndContinueAsync()
        {
            // 이벤트 발행 도중에 다음 전투를 시작하지 않도록 한 프레임 뒤로 미룬다
            await UniTask.Yield(PlayerLoopTiming.Update, this.GetCancellationTokenOnDestroy());
            if (_run.TryCompleteNode(NodeOutcome.Cleared) && _run.Phase == RunPhase.Map) EnterNextNode();
        }
    }
}