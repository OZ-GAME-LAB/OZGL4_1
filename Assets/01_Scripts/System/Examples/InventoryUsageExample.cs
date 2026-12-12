using Core;
using Cysharp.Text;
using Data;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Dice;
using DiceHero.GameSystem.Events;
using DiceHero.GameSystem.Inventory;
using System;
using UnityEngine;

namespace DiceHero.Examples
{
    public sealed class InventoryFlowExample : MonoBehaviour
    {
        private DiceInventory _inventory;
        private readonly DiceSelection[] _selection = new DiceSelection[DiceRoller.MaxDicePerRoll];
        private DiceTurnState _turn;
        private DiceRng _rng = new DiceRng(1234);
        private string _pendingRewardDiceId;   // 인벤토리가 꽉 차서 교체할 칸을 고르는 중인 보상 주사위

        private void Awake()
        {
            if (!Run.HasRun) Run.StartNew();
            _inventory = new DiceInventory(Run.Current);   // 칸 구성은 RunState에 저장된다
        }

        private void OnDestroy() => _inventory?.Dispose();

        // 보상 / 상점에서 주사위를 얻었을 때 (RewardRoller.Apply, ShopGenerator.TryBuy가 돌려준 diceId)
        public void OnRewardDiceSelected(string diceId)
        {
            if (_inventory.TryAdd(diceId, out _, out InventoryError error)) return;

            if (error == InventoryError.Full) _pendingRewardDiceId = diceId;   // UI: "교체할 칸을 고르세요" 표시
            else Utils.LogWarning(ZString.Format("[Reward] 주사위 추가 실패: {0}", error));
        }

        // 교체할 칸을 골랐을 때 (거절하려면 _pendingRewardDiceId = null)
        public void OnReplaceSlotChosen(int slotIndex)
        {
            if (_pendingRewardDiceId == null) return;
            if (_inventory.TryReplace(slotIndex, _pendingRewardDiceId, out _)) _pendingRewardDiceId = null;
        }

        // 전투 시작/종료
        public void BeginBattle()
        {
            _inventory.ResetBattleState();
            _inventory.SetLocked(true);
        }

        public void EndBattle() => _inventory.SetLocked(false);

        // 굴리기: 인벤토리의 칸 배열과 칸 수를 그대로 전달
        public void RollFirstSlot()
        {
            _selection[0] = new DiceSelection(0);
            DiceRoller.TryRoll(_inventory.Slots, _inventory.Capacity, new ReadOnlySpan<DiceSelection>(_selection, 0, 1),
                               ref _turn, _rng, out DiceRollBatch batch, out DiceRollError error);
        }

        // UI 구독: 변경 종류에 따라 부분 갱신
        private void OnEnable()  => SystemEventBus.Subscribe<InventoryChangedEvent>(OnInventoryChanged);
        private void OnDisable() => SystemEventBus.Unsubscribe<InventoryChangedEvent>(OnInventoryChanged);

        private void OnInventoryChanged(in InventoryChangedEvent e)
        {
            // Reset이면 전체 다시 그리기, 그 외에는 e.SlotIndex 칸만 갱신 (e.DiceId로 GameData.GetDice → 이름/아이콘)
        }
    }
}
