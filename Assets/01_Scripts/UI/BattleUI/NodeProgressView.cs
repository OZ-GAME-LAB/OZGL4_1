using Data;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Events;
using UnityEngine;
using UnityEngine.UI;

namespace DiceHero.UI.Battle
{
    /// <summary>
    /// 상단 가운데 "루프 노드 진행 상황". 미리 배치한 아이콘(최대 노드 수만큼, 기본 설정 기준 12개)에
    /// 노드 종류별 스프라이트를 넣고, 지나간 노드 / 지금 노드 / 남은 노드를 색으로 구분한다.
    /// </summary>
    public sealed class NodeProgressView : MonoBehaviour
    {
        [SerializeField] private Image[] _icons;
        [Header("노드 종류별 아이콘")]
        [SerializeField] private Sprite _battle;
        [SerializeField] private Sprite _midBoss;
        [SerializeField] private Sprite _shop;
        [SerializeField] private Sprite _boss;
        [Header("상태 색")]
        [SerializeField] private Color _cleared = new Color(1f, 1f, 1f, 0.35f);
        [SerializeField] private Color _current = Color.white;
        [SerializeField] private Color _upcoming = new Color(1f, 1f, 1f, 0.7f);

        private void OnEnable()
        {
            SystemEventBus.Subscribe<LoopStartedEvent>(OnLoopStarted);
            SystemEventBus.Subscribe<NodeEnteredEvent>(OnNodeEntered);
            SystemEventBus.Subscribe<NodeClearedEvent>(OnNodeCleared);
            Refresh();
        }

        private void OnDisable()
        {
            SystemEventBus.Unsubscribe<LoopStartedEvent>(OnLoopStarted);
            SystemEventBus.Unsubscribe<NodeEnteredEvent>(OnNodeEntered);
            SystemEventBus.Unsubscribe<NodeClearedEvent>(OnNodeCleared);
        }

        private void OnLoopStarted(in LoopStartedEvent e) => Refresh();
        private void OnNodeEntered(in NodeEnteredEvent e) => Refresh();
        private void OnNodeCleared(in NodeClearedEvent e) => Refresh();

        private void Refresh()
        {
            int count = 0, index = 0;
            System.Collections.Generic.IReadOnlyList<NodeData> nodes = null;
            if (Data.Run.HasRun)
            {
                RunState run = Data.Run.Current;
                nodes = run.Nodes;
                count = run.NodeCount;
                index = run.NodeIndex;
            }

            for (int i = 0; i < _icons.Length; i++)
            {
                bool on = i < count;
                _icons[i].gameObject.SetActive(on);
                if (!on) continue;

                _icons[i].sprite = SpriteFor(nodes[i].type);
                _icons[i].color = i < index ? _cleared : (i == index ? _current : _upcoming);
            }
        }

        private Sprite SpriteFor(NodeType type)
        {
            switch (type)
            {
                case NodeType.MidBoss: return _midBoss;
                case NodeType.Shop:    return _shop;
                case NodeType.Boss:    return _boss;
                default:               return _battle;
            }
        }
    }
}
