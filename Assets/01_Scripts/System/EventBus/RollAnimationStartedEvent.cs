using DiceHero.Core.Events;

namespace DiceHero.UI.Events
{
    /// <summary>
    /// 화면 가운데에서 주사위가 구르기 시작했다 (플레이어만). 굴림 소리는 이 이벤트에 맞춘다.
    /// 행운·조율 주사위는 고르기 전에 굴리는 모습을 먼저 보여 주므로 DiceRolledEvent보다 먼저 오고, 행운은 두 번 온다.
    /// 작성자: RMS
    /// </summary>
    public readonly struct RollAnimationStartedEvent : IUIEvent
    {
        public readonly string DiceId;
        public RollAnimationStartedEvent(string diceId) { DiceId = diceId; }
    }
}
