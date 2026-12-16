using DiceHero.Core.Events;

namespace DiceHero.UI.Events
{
    /// <summary>인트로가 끝났다 (끝까지 봤거나 스킵). 다른 시스템이 알아야 할 때만 구독하면 된다.</summary>
    public readonly struct IntroFinishedEvent : IUIEvent
    {
        public readonly bool Skipped;
        public IntroFinishedEvent(bool skipped) { Skipped = skipped; }
    }
}
