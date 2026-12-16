using System;
using Core;
using Cysharp.Threading.Tasks;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Events;
using DiceHero.GameSystem.Flow;
using DiceHero.GameSystem.Reward;
using DiceHero.GameSystem.Shop;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace DiceHero.UI.Battle
{
    /// <summary>
    /// 전투 화면 연결: GameFlowCoordinator가 만든 Flow를 화면 스크립트에 넘겨 주고, "넘어가기" 버튼을 보였다 숨겼다 한다.
    /// (BattleUITestBootstrap을 대신한다. 흐름 진행은 GameFlowCoordinator가 하므로 여기에는 화면 연결만 있다.)
    /// </summary>
    public sealed class BattleUIBinder : MonoBehaviour
    {
        [SerializeField] private GameFlowCoordinator _coordinator;
        [SerializeField] private DiceRollPanel _dicePanel;
        [Tooltip("보상 화면(UI 담당 스크립트)에 RewardFlow를 넘겨 줄 곳. 인스펙터에서 보상 화면의 Init(RewardFlow)를 연결한다. " +
                 "코드에서 그 클래스를 직접 참조하지 않으므로, 클래스 이름이 바뀌거나 아직 없어도 컴파일 오류가 나지 않는다.")]
        [SerializeField] private UnityEvent<RewardFlow> _onRewardFlowReady;
        [Tooltip("상점 화면에 ShopNodeHandler를 넘겨 줄 곳. 인스펙터에서 상점 화면(ShopPopupView)의 Init(ShopNodeHandler)를 연결한다.")]
        [SerializeField] private UnityEvent<ShopNodeHandler> _onShopReady;
        [Tooltip("보상을 받은 뒤 / 상점 이후 다음 노드로 가는 버튼. 비워 두면 버튼 없이 NextNodeReadyEvent만 나간다.")]
        [SerializeField] private Button _nextNodeButton;
        [Tooltip("버튼이 비어 있을 때 자동으로 다음 노드로 가기 전 기다리는 시간(초). 0이면 한 프레임만 기다린다.")]
        [SerializeField] private float _autoAdvanceDelay;

        private void Start()
        {
            // 코디네이터는 Awake에서 Flow를 만들고, 첫 진행은 모든 Start가 끝난 뒤에 시작한다
            if (_coordinator == null || _coordinator.Inventory == null)
            {
                Utils.LogError("[BattleUIBinder] GameFlowCoordinator가 없거나 초기화되지 않았습니다 (GameData 준비 여부 확인).");
                return;
            }

            if (_dicePanel != null) _dicePanel.Init(_coordinator.Inventory);
            _onRewardFlowReady?.Invoke(_coordinator.RewardFlow);
            _onShopReady?.Invoke(_coordinator.Shop);

            if (_nextNodeButton != null)
            {
                _nextNodeButton.onClick.AddListener(OnNextClicked);
                _nextNodeButton.gameObject.SetActive(_coordinator.IsAwaitingNextNode);
            }
        }

        private void OnEnable()
        {
            SystemEventBus.Subscribe<NextNodeReadyEvent>(OnNextNodeReady);
            SystemEventBus.Subscribe<NodeEnteredEvent>(OnNodeEntered);
        }

        private void OnDisable()
        {
            SystemEventBus.Unsubscribe<NextNodeReadyEvent>(OnNextNodeReady);
            SystemEventBus.Unsubscribe<NodeEnteredEvent>(OnNodeEntered);
        }

        private void OnNextNodeReady(in NextNodeReadyEvent e)
        {
            if (_nextNodeButton != null) { _nextNodeButton.gameObject.SetActive(true); return; }
            AutoAdvanceAsync().Forget();   // 버튼이 없으면 자동 진행 (시연 / 테스트)
        }

        // 이벤트 안에서 바로 들어가면 보상 화면이 닫히기 전에 전투가 시작될 수 있어 한 프레임 이상 뒤로 미룬다
        private async UniTaskVoid AutoAdvanceAsync()
        {
            if (_coordinator == null) return;
            var token = this.GetCancellationTokenOnDestroy();
            if (_autoAdvanceDelay > 0f) await UniTask.Delay(TimeSpan.FromSeconds(_autoAdvanceDelay), cancellationToken: token);
            else await UniTask.Yield(PlayerLoopTiming.Update, token);

            if (_coordinator.IsAwaitingNextNode) _coordinator.GoNextNode();
        }

        private void OnNodeEntered(in NodeEnteredEvent e)
        {
            if (_nextNodeButton != null) _nextNodeButton.gameObject.SetActive(false);
        }

        private void OnNextClicked()
        {
            _nextNodeButton.gameObject.SetActive(false);   // 연타 방지
            if (!_coordinator.GoNextNode()) _nextNodeButton.gameObject.SetActive(_coordinator.IsAwaitingNextNode);
        }
    }
}
