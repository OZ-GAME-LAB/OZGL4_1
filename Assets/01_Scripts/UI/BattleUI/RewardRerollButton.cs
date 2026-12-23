using Cysharp.Text;
using DiceHero.GameSystem.Flow;
using DiceHero.GameSystem.Reward;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DiceHero.UI.Battle
{
    /// <summary>
    /// 보상 화면의 [리롤] 버튼. 보상 팝업 안의 버튼에 붙인다 (팝업이 열릴 때 함께 켜지는 오브젝트).
    /// 남은 횟수를 라벨에 보여 주고, 횟수가 없거나 교체 선택 중이면 버튼을 잠근다.
    /// 누르면 RewardFlow.TryReroll → 새 후보가 RewardOffersGeneratedEvent로 오므로 RewardPopupView가 카드를 다시 그린다.
    /// 상태는 켜져 있는 동안 값이 바뀔 때만 갱신한다 (매 프레임 문자열을 만들지 않는다).
    /// </summary>
    public sealed class RewardRerollButton : MonoBehaviour
    {
        [SerializeField] private Button _button;
        [Tooltip("비워 두면 라벨 없이 버튼만 동작")]
        [SerializeField] private TMP_Text _label;
        [Tooltip("{0} = 남은 횟수")]
        [SerializeField] private string _format = "리롤 {0}";
        [Tooltip("비워 두면 씬에서 찾는다")]
        [SerializeField] private GameFlowCoordinator _coordinator;

        private int _shownLeft = -1;
        private bool _shownCan;

        private void OnEnable()
        {
            if (_button != null) _button.onClick.AddListener(OnClick);
            _shownLeft = -1;
            Refresh();
        }

        private void OnDisable()
        {
            if (_button != null) _button.onClick.RemoveListener(OnClick);
        }

        private void Update() => Refresh();

        private RewardFlow GetFlow()
        {
            if (_coordinator == null) _coordinator = FindFirstObjectByType<GameFlowCoordinator>();
            return _coordinator != null ? _coordinator.RewardFlow : null;
        }

        private void Refresh()
        {
            RewardFlow flow = GetFlow();
            int left = flow != null ? flow.RerollLeft : 0;
            bool can = flow != null && flow.CanReroll;
            if (left == _shownLeft && can == _shownCan) return;

            _shownLeft = left;
            _shownCan = can;
            if (_button != null) _button.interactable = can;
            if (_label != null) _label.SetTextFormat(_format, left);
        }

        private void OnClick()
        {
            RewardFlow flow = GetFlow();
            if (flow != null) flow.TryReroll(out _);
            Refresh();
        }
    }
}
