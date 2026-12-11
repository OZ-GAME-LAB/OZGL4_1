using System;
using Core;
using Cysharp.Text;
using Data;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Battle;
using DiceHero.GameSystem.Dice;
using DiceHero.GameSystem.Events;
using UnityEngine;

namespace DiceHero.Examples
{
    public sealed class PlayerRollExample : MonoBehaviour
    {
        private readonly DiceSlot[] _slots = new DiceSlot[5];   // 인벤토리 최대 5칸 (null = 빈칸)
        private readonly DiceSelection[] _selection = new DiceSelection[DiceRoller.MaxDicePerRoll];   // 재사용 버퍼
        private DiceTurnState _turn;
        private DiceRng _rng;
        private int _gold;

        private void Awake()
        {
            _rng = new DiceRng((ulong)Environment.TickCount);   // 런 시드를 쓸 땐 저장된 시드로
            // 실제 게임에서는 DiceInventory.Slots를 쓴다. 정의는 데이터에서 변환해 얻는다.
            _slots[0] = new DiceSlot(DiceDefinitions.Get("DICE_NORMAL"));
            _slots[1] = new DiceSlot(DiceDefinitions.Get("DICE_NORMAL"));
            _turn.Reset();
        }

        /// <summary>슬롯 0, 1번을 함께 굴린다. 같은 슬롯은 이번 턴에 다시 못 굴린다.</summary>
        public void RollSlots0And1()
        {
            _selection[0] = new DiceSelection(0);
            _selection[1] = new DiceSelection(1);

            if (!DiceRoller.TryRoll(_slots, _slots.Length, new ReadOnlySpan<DiceSelection>(_selection, 0, 2),
                                    ref _turn, _rng, out DiceRollBatch batch, out DiceRollError error))
            {
                Utils.LogWarning(ZString.Format("[Dice] 굴리기 실패: {0}", error));
                return;
            }

            SystemEventBus.Publish(new DiceRolledEvent(true, in batch));

            if (batch.GoldDelta != 0)
            {
                _gold = DiceRoller.ApplyGold(_gold, batch.GoldDelta);
                SystemEventBus.Publish(new GoldDeltaEvent(batch.GoldDelta));
            }

            if (DiceRoller.IsOutOfDice(_slots, _slots.Length, in _turn))   // 더 굴릴 게 없으면 자동 스탑
                Stop();
        }

        public void Stop()
        {
            _turn.Stop();
            SystemEventBus.Publish(new RollStoppedEvent(true, _turn.Total));
            // 스탑한 총합은 BattleResolver의 SideInput.Total(= _turn.RawTotal, 판정기가 0 보정)로 전달
        }

        public void OnNewTurn() => _turn.Reset();
    }
}
