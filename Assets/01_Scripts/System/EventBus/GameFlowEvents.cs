using DiceHero.Core.Events;

namespace DiceHero.GameSystem.Events
{
    /// <summary>
    /// 다음 노드로 갈 수 있는 상태가 됐다 (보상을 받아 노드가 끝났거나, 새 루프가 시작됐거나, 이어 하기로 맵 상태에서 시작).
    /// UI는 "넘어가기" 버튼을 보여 주고, 누르면 GameFlowCoordinator.GoNextNode()를 호출한다.
    /// </summary>
    public readonly struct NextNodeReadyEvent : ISystemEvent
    {
        public readonly int NodeIndex;   // 들어갈 노드의 루프 안 위치 (0부터)
        public NextNodeReadyEvent(int nodeIndex) { NodeIndex = nodeIndex; }
    }
}
