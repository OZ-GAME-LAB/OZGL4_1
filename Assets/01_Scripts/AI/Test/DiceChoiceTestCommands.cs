#if UNITY_EDITOR
using Core;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Events;
using DiceHero.GameSystem.Flow;
using UnityEngine;

namespace AI
{
    /// <summary>선택 UI 연결 전 실제 게임 흐름에서 0번·1번 입력을 시험한다.</summary>
    public sealed class DiceChoiceTestCommands : MonoBehaviour
    {
        [SerializeField] private GameFlowCoordinator _coordinator;

        private void OnEnable() => SystemEventBus.Subscribe<DiceChoiceRequestedEvent>(OnChoiceRequested);
        private void OnDisable() => SystemEventBus.Unsubscribe<DiceChoiceRequestedEvent>(OnChoiceRequested);

        private void OnChoiceRequested(in DiceChoiceRequestedEvent choice)
        {
            string options = choice.IsBonusRoll ? "0: 끝내기, 1: 추가 굴림" : $"0: {choice.FirstValue}, 1: {choice.SecondValue}";
            Utils.Log($"[주사위 선택 테스트] {choice.DiceId} · {options}");
        }

        [ContextMenu("선택 0번 입력")]
        private void ChooseFirst() => Choose(0);

        [ContextMenu("선택 1번 입력")]
        private void ChooseSecond() => Choose(1);

        private void Choose(int option)
        {
            if (_coordinator == null || _coordinator.BattleFlow == null)
            {
                Utils.LogWarning("[주사위 선택 테스트] GameFlowCoordinator를 연결하세요.");
                return;
            }

            if (!_coordinator.BattleFlow.TryChooseDiceOption(option, out var error))
                Utils.LogWarning($"[주사위 선택 테스트] 입력 실패 · {error}");
        }
    }
}
#endif
