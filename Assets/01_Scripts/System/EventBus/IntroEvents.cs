using Data;
using DiceHero.Core.Events;

namespace DiceHero.UI.Events
{
    /// <summary>스토리(인트로 / 엔딩) 재생이 끝났다 (끝까지 봤거나 스킵).</summary>
    public readonly struct IntroFinishedEvent : IUIEvent
    {
        public readonly StoryType Type;
        public readonly bool Skipped;
        public IntroFinishedEvent(StoryType type, bool skipped) { Type = type; Skipped = skipped; }
    }
}
