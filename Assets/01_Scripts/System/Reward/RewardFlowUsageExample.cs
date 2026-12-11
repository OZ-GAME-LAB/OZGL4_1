using Data;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Events;
using DiceHero.GameSystem.Inventory;
using DiceHero.GameSystem.Reward;
using UnityEngine;

namespace DiceHero.Examples
{
    public sealed class RewardFlowExample : MonoBehaviour
    {
        private RewardFlow _reward;
        private DiceInventory _inventory;
        private DropSource _pendingSource;

        public void Init(RewardFlow reward, DiceInventory inventory)
        {
            _reward = reward; _inventory = inventory;
        }

        private void OnEnable()
        {
            SystemEventBus.Subscribe<BattleEndedEvent>(OnBattleEnded);
            SystemEventBus.Subscribe<RewardOffersGeneratedEvent>(OnOffers);
            SystemEventBus.Subscribe<RewardReplaceRequiredEvent>(OnReplaceRequired);
            SystemEventBus.Subscribe<RewardClaimedEvent>(OnClaimed);
        }

        private void OnDisable()
        {
            SystemEventBus.Unsubscribe<BattleEndedEvent>(OnBattleEnded);
            SystemEventBus.Unsubscribe<RewardOffersGeneratedEvent>(OnOffers);
            SystemEventBus.Unsubscribe<RewardReplaceRequiredEvent>(OnReplaceRequired);
            SystemEventBus.Unsubscribe<RewardClaimedEvent>(OnClaimed);
        }

        // 노드를 시작할 때 보상 출처(일반/중간 보스/최종 보스)를 기억해 둔다 (NodeEncounter.RewardSource)
        public void SetSource(DropSource source) => _pendingSource = source;

        // 전투 승리 → (인벤토리 잠금이 풀린 뒤) 보상 시작. 후보를 여는 순간 후보까지 자동 저장된다.
        private void OnBattleEnded(in BattleEndedEvent e)
        {
            if (e.PlayerWon) _reward.Begin(Run.Current, _inventory, _pendingSource);
        }

        // 이어 하기: SaveManager.TryLoadRun(out var pending)에서 pending이 있으면 보상 화면부터
        public void ResumeReward(System.Collections.Generic.List<RewardOffer> pending)
        {
            if (pending.Count > 0) _reward.BeginWithOffers(Run.Current, _inventory, pending);
        }

        private void OnOffers(in RewardOffersGeneratedEvent e)
        {
            // 카드 e.Count장 표시: e.Get(i).Reward → name / type / amount / grade / desc
            //                      e.Get(i).IsDice면 e.Get(i).Dice → 주사위 이름·눈
        }

        // UI 버튼
        public void OnOfferClicked(int index) => _reward.TryChoose(index, out RewardError _);
        public void OnReplaceSlotClicked(int slot) => _reward.TryReplaceSlot(slot, out RewardError _);
        public void OnReplaceCancelClicked() => _reward.TryCancelReplace(out RewardError _);

        private void OnReplaceRequired(in RewardReplaceRequiredEvent e)
        {
            // "교체할 칸을 고르세요" 표시. 취소 버튼도 함께 제공
        }

        private void OnClaimed(in RewardClaimedEvent e)
        {
            // 보상 화면 닫고 다음 노드(맵)로 진행
        }
    }
}
