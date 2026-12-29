using Core;
using Cysharp.Text;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Dice;
using DiceHero.GameSystem.Tutorial;
using DiceHero.UI.Events;
using UnityEngine;

namespace DiceHero.GameSystem.Battle
{
    /// <summary>전투 입력 연결. BattleFlow를 가진 쪽(전투 시작 코드)이 Init으로 넘겨준다.</summary>
    public sealed class BattleInputController : MonoBehaviour
    {
        private BattleFlow _flow;

        public void Init(BattleFlow flow) => _flow = flow;

        private void OnEnable()
        {
            UIEventBus.Subscribe<RollPressedEvent>(OnRoll);
            UIEventBus.Subscribe<StopPressedEvent>(OnStop);
            UIEventBus.Subscribe<ActionPressedEvent>(OnAction);
            UIEventBus.Subscribe<PresentationFinishedEvent>(OnPresentationFinished);
            UIEventBus.Subscribe<DiceSlotsSwappedEvent>(OnSlotsSwapped);
        }

        private void OnDisable()
        {
            UIEventBus.Unsubscribe<RollPressedEvent>(OnRoll);
            UIEventBus.Unsubscribe<StopPressedEvent>(OnStop);
            UIEventBus.Unsubscribe<ActionPressedEvent>(OnAction);
            UIEventBus.Unsubscribe<PresentationFinishedEvent>(OnPresentationFinished);
            UIEventBus.Unsubscribe<DiceSlotsSwappedEvent>(OnSlotsSwapped);
        }

        private void OnSlotsSwapped(in DiceSlotsSwappedEvent e) => _flow?.SwapRolledSlots(e.A, e.B);

        private void OnRoll(in RollPressedEvent e)
        {
            if (_flow == null || !TutorialGate.CanRoll) return;
            if (!_flow.TryPlayerRoll(e.SlotIndex, e.ChosenValue, out DiceRollError err))
                Utils.LogWarning(ZString.Format("[Input] 굴리기 거절: {0}", err));
        }

        private void OnStop(in StopPressedEvent e)
        {
            if (_flow == null || !TutorialGate.CanStop) return;
            if (!_flow.TryPlayerStop(out BattleFlowError err))
                Utils.LogWarning(ZString.Format("[Input] 스탑 거절: {0}", err));
        }

        private void OnAction(in ActionPressedEvent e)
        {
            if (_flow == null || !TutorialGate.CanAct(e.Action)) return;
            if (!_flow.TryChooseAction(e.Action, out BattleFlowError err))
                Utils.LogWarning(ZString.Format("[Input] 행동 거절: {0}", err));
        }

        private void OnPresentationFinished(in PresentationFinishedEvent e) => _flow?.CompletePresentation();
    }
}
