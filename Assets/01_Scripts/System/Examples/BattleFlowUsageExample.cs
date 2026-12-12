using System;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Battle;
using DiceHero.GameSystem.Dice;
using DiceHero.GameSystem.Events;
using UnityEngine;

namespace DiceHero.Examples
{
    /// <summary>전투 흐름 연결 예시. 실제로는 입력/UI/연출 담당 코드가 각자 이 역할을 나눠 가진다.</summary>
    public sealed class BattleFlowExample : MonoBehaviour
    {
        private readonly BattleFlow _flow = new BattleFlow();

        public void StartBattle(BattleSetup setup)
        {
            _flow.AutoAdvancePresentation = false;   // 연출을 기다린다. 스킵/자동 스킵 설정이면 true
            _flow.Begin(setup);
        }

        // ---- 입력 (버튼) ----
        // 주사위를 하나씩 골라 굴린다 (턴당 최대 3번, 3번째 후 자동 스탑). Choose 주사위는 chosenValue 지정.
        public void OnRollButton(int slot, int chosenValue = 0)
            => _flow.TryPlayerRoll(slot, chosenValue, out DiceRollError _);

        public void OnStopButton()    => _flow.TryPlayerStop(out BattleFlowError _);
        public void OnAttackButton()  => _flow.TryChooseAction(BattleAction.Attack, out BattleFlowError _);
        public void OnHealButton()    => _flow.TryChooseAction(BattleAction.Heal, out BattleFlowError _);
        public void OnCounterButton() => _flow.TryChooseAction(BattleAction.Counter, out BattleFlowError _);

        // ---- 연출 담당: 이벤트 구독 후 연출이 끝나면 CompletePresentation ----
        private void OnEnable()
        {
            SystemEventBus.Subscribe<TotalsRevealedEvent>(OnRevealed);
            SystemEventBus.Subscribe<TurnResolvedEvent>(OnResolved);
            SystemEventBus.Subscribe<EnemyDiceInfoEvent>(OnEnemyDice);
        }

        private void OnDisable()
        {
            SystemEventBus.Unsubscribe<TotalsRevealedEvent>(OnRevealed);
            SystemEventBus.Unsubscribe<TurnResolvedEvent>(OnResolved);
            SystemEventBus.Unsubscribe<EnemyDiceInfoEvent>(OnEnemyDice);
        }

        // 몬스터 옆 주사위 표시: 개수 = e.Count, 종류 = e.DiceIds[i]로 아이콘 조회 (배열은 읽기 전용)
        private void OnEnemyDice(in EnemyDiceInfoEvent e)
        {
            for (int i = 0; i < e.Count; i++) { /* icon[i].sprite = lookup(e.DiceIds[i]); */ }
        }

        private void OnRevealed(in TotalsRevealedEvent e)
        {
            // e.PlayerCanAct / e.PlayerCanCounter로 버튼 활성화, 공개 애니메이션 재생 후:
            _flow.CompletePresentation();
        }

        private void OnResolved(in TurnResolvedEvent e)
        {
            // e.Result로 공격/힐/막힘/반사 연출 재생 후:
            _flow.CompletePresentation();
        }
    }
}
