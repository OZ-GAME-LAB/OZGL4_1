using DiceHero.Core.Events;

namespace DiceHero.UI.Events
{
    /// <summary>타이틀의 [설정] 버튼이 눌렸다. 설정 패널 담당이 구독해서 패널을 연다.</summary>
    public readonly struct SettingsOpenRequestedEvent : IUIEvent { }
}
