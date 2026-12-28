
using DiceHero.Core.Events;
using System.Collections.Generic;
using Data;
using DiceHero.GameSystem.Events;
using DiceHero.GameSystem.Inventory;
using DiceHero.GameSystem.Items;

namespace DiceHero.GameSystem.Reward
{
    /// <summary>
    /// 전투 보상 흐름: 후보 3개 제시(Offering) → 1개 선택 → (주사위 보상이고 인벤토리가 꽉 찼으면 교체할 칸 선택: AwaitingReplace) → Done.
    /// 전투가 끝나 인벤토리 잠금이 풀린 뒤(BattleEndedEvent 이후)에 Begin을 호출한다. 메인 스레드 전용.
    /// 
    /// 후보 추첨과 수치 반영은 Data.RewardRoller(시트 Reward / DropRate 탭)가 하고, 플레이어 상태는 Data.RunState에 반영된다.
    /// 후보를 연 순간 보상 후보까지 자동 저장한다(SaveManager.SaveRun) → 껐다 켜도 같은 후보.
    /// </summary>
    public sealed class RewardFlow
    {
        private readonly List<RewardOffer> _offers = new List<RewardOffer>(RewardRules.OfferCount);

        private RunState _run;
        private DiceInventory _inventory;
        private RewardPhase _phase = RewardPhase.Idle;
        private int _pendingIndex = -1;
        private bool _pendingIsItem;   // 교체 대기 중인 보상이 유물인가 (아니면 주사위)
        private DropSource _source;
        private bool _hasSource;   // 이어 하기(BeginWithOffers)로 열면 없다 → 리롤 때 현재 노드에서 구한다

        /// <summary>후보를 열 때 SaveManager로 자동 저장할지 (테스트에서 끌 수 있다).</summary>
        public bool AutoSave { get; set; } = true;

        public RewardPhase Phase => _phase;
        public int OfferCount => _offers.Count;
        public bool IsActive => _phase == RewardPhase.Offering || _phase == RewardPhase.AwaitingReplace;
        public RewardOffer GetOffer(int index) => _offers[index];

        /// <summary>이번 루프에 남은 보상 리롤 횟수 (보상 화면이 열려 있지 않으면 0).</summary>
        public int RerollLeft => _run != null && IsActive ? _run.RewardRerollLeft : 0;

        /// <summary>지금 리롤할 수 있는지 (후보 선택 단계이고 횟수가 남음).</summary>
        public bool CanReroll => _phase == RewardPhase.Offering && _run != null && _run.RewardRerollLeft > 0;

        /// <summary>노드 종류에 맞는 확률(DropRate 탭)로 후보를 뽑아 시작한다.</summary>
        public bool Begin(RunState run, DiceInventory inventory, DropSource source)
        {
            if (!CanBegin(run, inventory)) return false;
            var offers = RewardRoller.Roll(source, run, RewardRules.OfferCount);
            _source = source;
            _hasSource = true;
            return Open(run, inventory, offers);
        }

        /// <summary>
        /// 후보를 직접 지정해서 시작. 이어 하기(SaveManager.TryLoadRun의 pendingRewards), 튜토리얼 고정 보상, 테스트용.
        /// </summary>
        public bool BeginWithOffers(RunState run, DiceInventory inventory, IReadOnlyList<RewardOffer> offers)
        {
            if (!CanBegin(run, inventory) || offers == null) return false;
            _hasSource = false;
            return Open(run, inventory, offers);
        }

        /// <summary>
        /// 후보를 다시 뽑는다 (루프당 횟수 제한, RunState.RewardRerollLeft). 후보 선택 단계에서만 가능.
        /// 새 후보는 RewardOffersGeneratedEvent로 다시 알린다.
        /// </summary>
        public bool TryReroll(out RewardError error)
        {
            if (_phase != RewardPhase.Offering) { error = RewardError.WrongPhase; return false; }
            if (!_run.TryUseRewardReroll()) { error = RewardError.NoReroll; return false; }

            DropSource source;
            if (_hasSource) source = _source;
            else if (_run.CurrentNode != null) source = _run.CurrentNode.type.ToDropSource();
            else { _run.RefundRewardReroll(); error = RewardError.Unavailable; return false; }

            List<RewardOffer> offers = RewardRoller.Roll(source, _run, RewardRules.OfferCount);
            if (offers.Count == 0) { _run.RefundRewardReroll(); error = RewardError.Unavailable; return false; }

            Open(_run, _inventory, offers);   // 후보 교체 + 저장(사용한 횟수도 같이) + 이벤트
            error = RewardError.None;
            return true;
        }

        public bool TryChoose(int offerIndex, out RewardError error)
        {
            if (_phase != RewardPhase.Offering) { error = RewardError.WrongPhase; return false; }
            if ((uint)offerIndex >= (uint)_offers.Count) { error = RewardError.InvalidIndex; return false; }

            RewardOffer offer = _offers[offerIndex];
            RewardData reward = offer.Reward;
            if (reward == null) { error = RewardError.Unavailable; return false; }

            // 주사위: 인벤토리가 처리 (꽉 차면 교체 단계로)
            if (offer.IsDice)
            {
                if (_inventory.TryAdd(offer.diceId, out _, out InventoryError invError))
                {
                    Claim(offerIndex);
                    error = RewardError.None;
                    return true;
                }
                if (invError == InventoryError.Full)
                {
                    _pendingIndex = offerIndex;
                    _phase = RewardPhase.AwaitingReplace;
                    SystemEventBus.Publish(new RewardReplaceRequiredEvent(offer, offerIndex));
                    error = RewardError.None;
                    return true;
                }
                error = RewardError.Unavailable;
                return false;
            }
            // 유물: 같은 유물이 있으면 그 칸을 교체, 빈칸이 있으면 추가, 열린 칸이 모두 차면 교체할 칸 선택 단계로
            if (offer.IsItem)
            {
                if (offer.Item == null) { error = RewardError.Unavailable; return false; }
                if (ItemInventory.TryAcquire(_run, offer.itemId, out _, out ItemAcquireResult got))
                {
                    Claim(offerIndex);
                    error = RewardError.None;
                    return true;
                }
                if (got == ItemAcquireResult.Full)
                {
                    _pendingIndex = offerIndex;
                    _pendingIsItem = true;
                    _phase = RewardPhase.AwaitingReplace;
                    SystemEventBus.Publish(new RewardItemReplaceRequiredEvent(offer, offerIndex));
                    error = RewardError.None;
                    return true;
                }
                error = RewardError.Unavailable;   // 똑같은 유물을 이미 가짐 등
                return false;
            }
            // 그 외: 지금 효과가 없으면(카운터·슬롯 최대치 등) 고를 수 없음
            if (!RewardRoller.IsUseful(reward, _run)) { error = RewardError.Unavailable; return false; }

            int goldBefore = _run.Gold;
            RewardRoller.Apply(offer, _run);   // RunState 반영 (슬롯 +1이면 DiceInventory가 자동으로 맞춤)
            PublishPlayerChanged(goldBefore);

            Claim(offerIndex);
            error = RewardError.None;
            return true;
        }

        /// <summary>인벤토리가 꽉 찼을 때 교체할 칸을 골라 주사위 보상을 확정한다.</summary>
        public bool TryReplaceSlot(int slotIndex, out RewardError error)
        {
            if (_phase != RewardPhase.AwaitingReplace || _pendingIsItem) { error = RewardError.WrongPhase; return false; }

            RewardOffer offer = _offers[_pendingIndex];
            if (!_inventory.TryReplace(slotIndex, offer.diceId, out InventoryError invError))
            {
                error = invError == InventoryError.InvalidSlot || invError == InventoryError.SlotEmpty
                    ? RewardError.InvalidSlot : RewardError.Unavailable;
                return false;
            }

            Claim(_pendingIndex);
            error = RewardError.None;
            return true;
        }

        /// <summary>유물 칸이 모두 찼을 때 교체할 유물 칸을 골라 유물 보상을 확정한다 (슬롯은 0부터, 열린 칸 중 유물이 있는 칸).</summary>
        public bool TryReplaceItemSlot(int slotIndex, out RewardError error)
        {
            if (_phase != RewardPhase.AwaitingReplace || !_pendingIsItem) { error = RewardError.WrongPhase; return false; }

            RewardOffer offer = _offers[_pendingIndex];
            if (!ItemInventory.TryReplace(_run, slotIndex, offer.itemId, out ItemError itemError))
            {
                error = itemError == ItemError.InvalidSlot ? RewardError.InvalidSlot : RewardError.Unavailable;
                return false;
            }

            Claim(_pendingIndex);
            error = RewardError.None;
            return true;
        }

        /// <summary>교체를 취소하고 후보 선택 화면으로 돌아간다 (다른 보상을 고를 수 있다).</summary>
        public bool TryCancelReplace(out RewardError error)
        {
            if (_phase != RewardPhase.AwaitingReplace) { error = RewardError.WrongPhase; return false; }
            _pendingIndex = -1;
            _pendingIsItem = false;
            _phase = RewardPhase.Offering;
            error = RewardError.None;
            return true;
        }

        // ---------------- 내부 ----------------

        private bool CanBegin(RunState run, DiceInventory inventory)
           => !IsActive && run != null && inventory != null;

        private bool Open(RunState run, DiceInventory inventory, IReadOnlyList<RewardOffer> offers)
        {
            _run = run;
            _inventory = inventory;
            _offers.Clear();
            for (int i = 0; i < offers.Count && i < RewardRules.OfferCount; i++)
                if (offers[i] != null) _offers.Add(offers[i]);
            _pendingIndex = -1;
            _pendingIsItem = false;
            _phase = RewardPhase.Offering;   // 단계 전환 후 발행 (핸들러가 바로 선택해도 안전)
            if (AutoSave && Data.Run.HasRun && Data.Run.Current == run) SaveManager.SaveRun(_offers);

            SystemEventBus.Publish(new RewardOffersGeneratedEvent(_offers));
            return true;
        }

        private void Claim(int index)
        {
            RewardOffer offer = _offers[index];
            _pendingIndex = -1;
            _pendingIsItem = false;
            _phase = RewardPhase.Done;
            SystemEventBus.Publish(new RewardClaimedEvent(offer, index));
        }

        private void PublishPlayerChanged(int goldBefore)
        {
            RunState p = _run;
            SystemEventBus.Publish(new PlayerStatsChangedEvent(p.Hp, p.MaxHp, p.Atk, p.CounterCount));
            SystemEventBus.Publish(new HpChangedEvent(true, p.Hp, p.MaxHp));
            if (p.Gold != goldBefore) SystemEventBus.Publish(new GoldChangedEvent(p.Gold, p.Gold - goldBefore));
        }
    }
}
