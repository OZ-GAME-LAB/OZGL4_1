using DiceHero.Core.Events;
using DiceHero.GameSystem.Dice;

namespace DiceHero.GameSystem.Events
{
    /// <summary>주사위를 굴렸다. 적의 굴리기(IsPlayer=false)는 스탑 전까지 UI에 공개하지 말 것(기획: 상대가 무엇을 굴리는지 보이지 않음).</summary>
    public readonly struct DiceRolledEvent : ISystemEvent
    {
        public readonly bool IsPlayer;
        public readonly DiceRollBatch Batch;
        public DiceRolledEvent(bool isPlayer, in DiceRollBatch batch) { IsPlayer = isPlayer; Batch = batch; }
    }

    public readonly struct RollStoppedEvent : ISystemEvent
    {
        public readonly bool IsPlayer;
        public readonly int Total;
        public RollStoppedEvent(bool isPlayer, int total) { IsPlayer = isPlayer; Total = total; }
    }

    /// <summary>황금 주사위 등으로 골드 증감이 생겼다. 실제 골드 보정(0 미만 방지)은 골드 소유 시스템이 수행.</summary>
    public readonly struct GoldDeltaEvent : ISystemEvent
    {
        public readonly int Delta;
        public GoldDeltaEvent(int delta) { Delta = delta; }
    }
}
