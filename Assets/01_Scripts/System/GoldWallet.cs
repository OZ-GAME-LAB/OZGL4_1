using DiceHero.Core.Events;
using DiceHero.GameSystem.Events;

namespace DiceHero.GameSystem.Economy
{
    /// <summary>골드 보관소. 소지 골드는 0 미만으로 내려가지 않는다. 보상/상점/황금 주사위가 공유한다.</summary>
    public sealed class GoldWallet
    {
        public int Gold { get; private set; }

        public GoldWallet(int initialGold = 0) { Gold = initialGold < 0 ? 0 : initialGold; }

        /// <returns>실제로 반영된 증감량 (0 미만 보정 후)</returns>
        public int Add(int delta)
        {
            int before = Gold;
            int next = before + delta;
            Gold = next < 0 ? 0 : next;
            int applied = Gold - before;
            if (applied != 0) SystemEventBus.Publish(new GoldChangedEvent(Gold, applied));
            return applied;
        }

        public bool TrySpend(int cost)
        {
            if (cost < 0 || cost > Gold) return false;
            Gold -= cost;
            if (cost != 0) SystemEventBus.Publish(new GoldChangedEvent(Gold, -cost));
            return true;
        }

        public void Reset(int gold = 0)
        {
            Gold = gold < 0 ? 0 : gold;
            SystemEventBus.Publish(new GoldChangedEvent(Gold, 0));
        }

        /// <summary>황금 주사위 등이 발행하는 GoldDeltaEvent를 이 지갑에 연결한다. 해제는 Unbind.</summary>
        public void Bind() => SystemEventBus.Subscribe<GoldDeltaEvent>(OnGoldDelta);
        public void Unbind() => SystemEventBus.Unsubscribe<GoldDeltaEvent>(OnGoldDelta);

        private void OnGoldDelta(in GoldDeltaEvent e) => Add(e.Delta);
    }
}
