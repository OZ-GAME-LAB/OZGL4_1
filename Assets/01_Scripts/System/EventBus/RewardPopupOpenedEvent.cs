using DiceHero.Core.Events;

namespace DiceHero.UI.Events
{
    /// <summary>
    /// 보상 화면이 실제로 열렸다 (다시 뽑기 포함). 처치 DP 연출이 끝난 뒤에 열리므로
    /// 보상 후보가 정해진 순간(RewardOffersGeneratedEvent)보다 늦을 수 있다. 여는 효과음은 이 신호에 맞춘다.
    /// 작성자: RMS
    /// </summary>
    public readonly struct RewardPopupOpenedEvent : IUIEvent { }
}
