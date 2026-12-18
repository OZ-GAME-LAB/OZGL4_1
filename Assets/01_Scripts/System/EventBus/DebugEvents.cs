using DiceHero.Core.Events;

namespace DiceHero.GameSystem.Events
{
    /// <summary>
    /// 진행 중인 전투의 목표 숫자(블랙잭 숫자)가 도중에 바뀌었다 (테스트 도구 전용).
    /// 목표 숫자를 표시하는 HUD가 구독해 라벨을 갱신한다. 정식 빌드에서는 나가지 않는다.
    /// </summary>
    public readonly struct TargetNumberChangedEvent : ISystemEvent
    {
        public readonly int TargetNumber;
        public TargetNumberChangedEvent(int targetNumber) { TargetNumber = targetNumber; }
    }
}
