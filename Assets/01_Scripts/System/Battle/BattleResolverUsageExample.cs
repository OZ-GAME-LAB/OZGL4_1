using DiceHero.Core;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Battle;
using DiceHero.GameSystem.Events;
using DiceHero.UI.Events;
using UnityEngine;

namespace DiceHero.Examples
{
    public sealed class BattleTurnExample : MonoBehaviour
    {
        private int _comboCount;                       // 전투가 끝나도 유지, 게임 오버 시 0으로 초기화
        private BattleRuleSet _rules = BattleRuleSet.Default;   // 콤보 없이 항상 2배: BattleRuleSet.FlatDouble

        public void ResolveTurn(in SideInput player, in SideInput enemy, int targetNumber)
        {
            var input = new TurnInput(in player, in enemy, targetNumber, _comboCount);
            TurnResult r = BattleResolver.Resolve(in input, in _rules);

            if (r.ComboCountAfter != _comboCount)
            {
                _comboCount = r.ComboCountAfter;
                SystemEventBus.Publish(new ComboChangedEvent(_comboCount, r.Player.MultiplierPercent / 100f));
            }

            SystemEventBus.Publish(new TurnResolvedEvent(in r));
            SystemEventBus.Publish(new HpChangedEvent(true,  r.Player.HpAfter, r.Player.MaxHp));
            SystemEventBus.Publish(new HpChangedEvent(false, r.Enemy.HpAfter,  r.Enemy.MaxHp));

            if (r.Player.Outcome == RollOutcome.Blackjack)
                UIEventBus.Publish(new BlackjackEffectRequestedEvent(r.Player.MultiplierPercent / 100f));

            if (r.State != BattleState.Ongoing)
                SystemEventBus.Publish(new BattleEndedEvent(r.State == BattleState.PlayerWon));
        }

        // 버튼 활성화: 두 총합이 공개된 뒤 호출
        public bool IsCounterButtonEnabled(in SideInput player, int enemyTotal, int target)
        {
            var pOut = BattleResolver.Judge(BattleResolver.ClampTotal(player.Total), target);
            var eOut = BattleResolver.Judge(BattleResolver.ClampTotal(enemyTotal), target);
            return BattleResolver.CanChooseCounter(in player, pOut, eOut);
        }
    }
}
