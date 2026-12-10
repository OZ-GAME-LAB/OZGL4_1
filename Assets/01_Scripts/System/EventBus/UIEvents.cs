using DiceHero.Core.Events;

namespace DiceHero.UI.Events
{
    public readonly struct DamageTextRequestedEvent : IUIEvent
    {
        public readonly bool TargetIsPlayer;
        public readonly int Amount;
        public readonly bool IsHeal;
        public DamageTextRequestedEvent(bool targetIsPlayer, int amount, bool isHeal)
        { TargetIsPlayer = targetIsPlayer; Amount = amount; IsHeal = isHeal; }
    }

    public readonly struct BlackjackEffectRequestedEvent : IUIEvent
    {
        public readonly float Multiplier;
        public BlackjackEffectRequestedEvent(float multiplier) { Multiplier = multiplier; }
    }
}
