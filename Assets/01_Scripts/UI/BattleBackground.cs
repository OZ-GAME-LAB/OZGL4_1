using UnityEngine;
using Data;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Events;
using DiceHero.GameSystem.Run;


namespace DiceHero.UI
{
    /// <summary>루프 진행도에 따라 전투 배경을 바꾼다. 평지 → (절반 지점) 성 외곽 → (최종 보스) 성 내부</summary>
    public sealed class BattleBackground : MonoBehaviour
    {
        [SerializeField] private SpriteRenderer _renderer;
        [SerializeField] private Sprite _plain;
        [SerializeField] private Sprite _outskirts;
        [SerializeField] private Sprite _castle;

        private int _mapLength;

        private void OnEnable()
        {
            SystemEventBus.Subscribe<LoopStartedEvent>(OnLoopStarted);
            SystemEventBus.Subscribe<NodeEnteredEvent>(OnNodeEntered);
        }

        private void OnDisable()
        {
            SystemEventBus.Unsubscribe<LoopStartedEvent>(OnLoopStarted);
            SystemEventBus.Unsubscribe<NodeEnteredEvent>(OnNodeEntered);
        }

        private void OnLoopStarted(in LoopStartedEvent e)
        {
            _mapLength = e.MapLength;
            SetSprite(_plain);
        }

        private void OnNodeEntered(in NodeEnteredEvent e)
        {
            SetSprite(PickSprite(e.Encounter));
        }

        private Sprite PickSprite(in NodeEncounter node)
        {
            if (node.Type == NodeType.Boss) return _castle;
            if (_mapLength > 0 && node.NodeIndex >= _mapLength / 2) return _outskirts;
            return _plain;
        }

        private void SetSprite(Sprite next)
        {
            if (_renderer.sprite == next) return;   // 같은 배경이면 건너뜀 (나중에 페이드 연출 넣을 자리)
            _renderer.sprite = next;
        }

#if UNITY_EDITOR
        [ContextMenu("Test/루프 시작 (10칸)")]
        private void TestLoop() => SystemEventBus.Publish(new LoopStartedEvent(1, 10));

        [ContextMenu("Test/6번째 노드 진입 (외곽)")]
        private void TestHalf() => SystemEventBus.Publish(new NodeEnteredEvent(
            new NodeEncounter(NodeType.Battle, 1, 5, 21, 1, false, "", DropSource.Normal)));

        [ContextMenu("Test/최종 보스 진입 (내부)")]
        private void TestBoss() => SystemEventBus.Publish(new NodeEnteredEvent(
            new NodeEncounter(NodeType.Boss, 1, 9, 21, 3, true, "", DropSource.Boss)));
#endif
    }
}

