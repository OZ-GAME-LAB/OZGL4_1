using System;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Battle;
using DiceHero.GameSystem.Dice;
using DiceHero.GameSystem.Economy;
using DiceHero.GameSystem.Events;
using DiceHero.GameSystem.Inventory;

namespace DiceHero.GameSystem.Reward
{
    /// <summary>
    /// 전투 보상 흐름: 후보 3개 제시(Offering) → 1개 선택 → (주사위 보상이고 인벤토리가 꽉 찼으면 교체할 칸 선택: AwaitingReplace) → Done.
    /// 전투가 끝나 인벤토리 잠금이 풀린 뒤(BattleEndedEvent 이후)에 Begin을 호출한다. 메인 스레드 전용.
    /// </summary>
    public sealed class RewardFlow
    {
        private readonly RewardTable _table;
        private readonly RewardDicePool _pool;
        private readonly GoldWallet _wallet;
        private readonly DiceRng _rng;
        private readonly RewardOffer[] _offers = new RewardOffer[RewardRules.OfferCount];

        private PlayerStats _player;
        private DiceInventory _inventory;
        private RewardPhase _phase = RewardPhase.Idle;
        private int _pendingIndex = -1;

        public RewardFlow(RewardTable table, RewardDicePool pool, GoldWallet wallet, DiceRng rng)
        {
            _table = table ?? throw new ArgumentNullException(nameof(table));
            _pool = pool ?? throw new ArgumentNullException(nameof(pool));
            _wallet = wallet ?? throw new ArgumentNullException(nameof(wallet));
            _rng = rng ?? throw new ArgumentNullException(nameof(rng));
        }

        public RewardPhase Phase => _phase;
        public bool IsActive => _phase == RewardPhase.Offering || _phase == RewardPhase.AwaitingReplace;
        public RewardOffer GetOffer(int index) => _offers[index];

        /// <summary>등급 확률은 보상 출처(일반/중간 보스/최종 보스)로 결정된다.</summary>
        public bool Begin(PlayerStats player, DiceInventory inventory, RewardSource source)
        {
            if (!CanBegin(player, inventory)) return false;
            RewardDropRates rates = RewardDropRates.For(source);
            RewardGenerator.Generate(_table, _pool, in rates, player, inventory, _rng, _offers);
            Open(player, inventory);
            return true;
        }

        /// <summary>후보를 직접 지정해서 시작 (튜토리얼 고정 보상, 테스트용).</summary>
        public bool BeginWithOffers(PlayerStats player, DiceInventory inventory,
                                    in RewardOffer a, in RewardOffer b, in RewardOffer c)
        {
            if (!CanBegin(player, inventory)) return false;
            _offers[0] = a; _offers[1] = b; _offers[2] = c;
            Open(player, inventory);
            return true;
        }

        public bool TryChoose(int offerIndex, out RewardError error)
        {
            if (_phase != RewardPhase.Offering) { error = RewardError.WrongPhase; return false; }
            if ((uint)offerIndex >= (uint)RewardRules.OfferCount) { error = RewardError.InvalidIndex; return false; }

            RewardOffer offer = _offers[offerIndex];
            switch (RewardApplier.TryApply(in offer, _player, _inventory, _wallet, _pool))
            {
                case RewardApplyResult.Applied:
                    Claim(offerIndex);
                    error = RewardError.None;
                    return true;

                case RewardApplyResult.NeedsReplace:
                    _pendingIndex = offerIndex;
                    _phase = RewardPhase.AwaitingReplace;
                    SystemEventBus.Publish(new RewardReplaceRequiredEvent(in offer, offerIndex));
                    error = RewardError.None;
                    return true;

                default:
                    error = RewardError.Unavailable;
                    return false;
            }
        }

        /// <summary>인벤토리가 꽉 찼을 때 교체할 칸을 골라 주사위 보상을 확정한다.</summary>
        public bool TryReplaceSlot(int slotIndex, out RewardError error)
        {
            if (_phase != RewardPhase.AwaitingReplace) { error = RewardError.WrongPhase; return false; }

            RewardOffer offer = _offers[_pendingIndex];
            if (!_pool.TryGetById(offer.DiceId, out DiceDefinition def)) { error = RewardError.Unavailable; return false; }

            if (!_inventory.TryReplace(slotIndex, def, out InventoryError invError))
            {
                error = invError == InventoryError.InvalidSlot || invError == InventoryError.SlotEmpty
                    ? RewardError.InvalidSlot : RewardError.Unavailable;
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
            _phase = RewardPhase.Offering;
            error = RewardError.None;
            return true;
        }

        // ---------------- 내부 ----------------

        private bool CanBegin(PlayerStats player, DiceInventory inventory)
            => !IsActive && player != null && inventory != null;

        private void Open(PlayerStats player, DiceInventory inventory)
        {
            _player = player;
            _inventory = inventory;
            _pendingIndex = -1;
            _phase = RewardPhase.Offering;   // 단계 전환 후 발행 (핸들러가 바로 선택해도 안전)
            SystemEventBus.Publish(new RewardOffersGeneratedEvent(in _offers[0], in _offers[1], in _offers[2]));
        }

        private void Claim(int index)
        {
            RewardOffer offer = _offers[index];
            _pendingIndex = -1;
            _phase = RewardPhase.Done;
            SystemEventBus.Publish(new RewardClaimedEvent(in offer, index));
        }
    }
}
