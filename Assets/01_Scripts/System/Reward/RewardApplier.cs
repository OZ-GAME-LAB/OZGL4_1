using Core;
using Cysharp.Text;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Battle;
using DiceHero.GameSystem.Economy;
using DiceHero.GameSystem.Events;
using DiceHero.GameSystem.Inventory;

namespace DiceHero.GameSystem.Reward
{
    /// <summary>보상 1개를 플레이어 상태에 반영한다. 반영 후 해당 변경 이벤트를 발행한다.</summary>
    internal static class RewardApplier
    {
        internal static RewardApplyResult TryApply(in RewardOffer offer, PlayerStats player, DiceInventory inventory,
                                                   GoldWallet wallet, RewardDicePool pool)
        {
            switch (offer.Kind)
            {
                case RewardKind.Gold:
                    wallet.Add(offer.Amount);
                    return RewardApplyResult.Applied;

                case RewardKind.AttackUp:
                    player.Attack += offer.Amount;
                    PublishStats(player);
                    return RewardApplyResult.Applied;

                case RewardKind.MaxHpUp:
                    player.MaxHp += offer.Amount;
                    player.Hp += offer.Amount;   // 체력 스탯 증가: 최대 HP와 현재 HP가 함께 오른다
                    PublishStats(player);
                    PublishHp(player);
                    return RewardApplyResult.Applied;

                case RewardKind.Heal:
                    player.Hp = player.Hp + offer.Amount > player.MaxHp ? player.MaxHp : player.Hp + offer.Amount;
                    PublishStats(player);
                    PublishHp(player);
                    return RewardApplyResult.Applied;

                case RewardKind.CounterUp:
                    if (player.CounterCapacity >= RewardRules.MaxCounterCapacity) return Unavailable(offer.Kind);
                    player.CounterCapacity = player.CounterCapacity + offer.Amount > RewardRules.MaxCounterCapacity
                        ? RewardRules.MaxCounterCapacity : player.CounterCapacity + offer.Amount;
                    PublishStats(player);
                    return RewardApplyResult.Applied;

                case RewardKind.SlotUp:
                    return inventory.TryExpand(out _) ? RewardApplyResult.Applied : Unavailable(offer.Kind);

                case RewardKind.Dice:
                    if (pool == null || !pool.TryGetById(offer.DiceId, out var def)) return Unavailable(offer.Kind);
                    if (inventory.TryAdd(def, out _, out InventoryError error)) return RewardApplyResult.Applied;
                    return error == InventoryError.Full ? RewardApplyResult.NeedsReplace : Unavailable(offer.Kind);

                default:
                    return Unavailable(offer.Kind);
            }
        }

        private static RewardApplyResult Unavailable(RewardKind kind)
        {
            Utils.LogWarning(ZString.Format("[Reward] 적용 불가: {0}", kind));
            return RewardApplyResult.Unavailable;
        }

        private static void PublishStats(PlayerStats p)
            => SystemEventBus.Publish(new PlayerStatsChangedEvent(p.Hp, p.MaxHp, p.Attack, p.CounterCapacity));

        private static void PublishHp(PlayerStats p)
            => SystemEventBus.Publish(new HpChangedEvent(true, p.Hp, p.MaxHp));
    }
}
