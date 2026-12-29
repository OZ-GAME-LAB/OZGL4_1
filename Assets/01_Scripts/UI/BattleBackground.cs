using UnityEngine;
using Data;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Events;
using DiceHero.GameSystem.Run;


namespace DiceHero.UI
{
    /// <summary>루프 진행도에 따라 전투 배경을 바꾼다. 평지 → (절반 지점) 성 외곽 → (최종 보스) 성 내부, 상점이 열려 있는 동안은 상점 배경</summary>
    public sealed class BattleBackground : MonoBehaviour
    {
        [SerializeField] private SpriteRenderer _renderer;
        [SerializeField] private Sprite _plain;
        [SerializeField] private Sprite _outskirts;
        [SerializeField] private Sprite _castle;
        [Tooltip("상점이 열려 있는 동안 쓸 배경 (비우면 상점에서도 배경을 바꾸지 않음)")]
        [SerializeField] private Sprite _shop;
        [Tooltip("움직이는 상점 배경. 재생할 순서대로 넣는다 (비우면 위의 _shop 그림을 그대로 씀)")]
        [SerializeField] private Sprite[] _shopFrames;
        [Tooltip("움직이는 상점 배경의 초당 장수. 게임 배속과 상관없이 일정하고, 일시정지하면 같이 멈춘다.")]
        [SerializeField, Min(1f)] private float _shopFps = 10f;

        private int _mapLength;
        private bool _inShop;
        private Sprite _beforeShop;   // 상점을 나가면 돌아갈 배경
        private float _shopTime;

        private bool HasShopFrames => _shopFrames != null && _shopFrames.Length > 0;

        private void OnEnable()
        {
            SystemEventBus.Subscribe<LoopStartedEvent>(OnLoopStarted);
            SystemEventBus.Subscribe<NodeEnteredEvent>(OnNodeEntered);
            SystemEventBus.Subscribe<ShopOpenedEvent>(OnShopOpened);
            SystemEventBus.Subscribe<ShopClosedEvent>(OnShopClosed);
        }

        private void OnDisable()
        {
            SystemEventBus.Unsubscribe<LoopStartedEvent>(OnLoopStarted);
            SystemEventBus.Unsubscribe<NodeEnteredEvent>(OnNodeEntered);
            SystemEventBus.Unsubscribe<ShopOpenedEvent>(OnShopOpened);
            SystemEventBus.Unsubscribe<ShopClosedEvent>(OnShopClosed);
        }

        // 노드 진입 이벤트 없이 열리는 경우(이어 하기)도 있어서 NodeType.Shop이 아니라 상점 이벤트로 바꾼다.
        private void OnShopOpened(in ShopOpenedEvent e)
        {
            if (_shop == null && !HasShopFrames) return;
            if (!_inShop)
            {
                _beforeShop = _renderer.sprite;
                _shopTime = 0f;
            }
            _inShop = true;
            ShowShop();
        }

        private void Update()
        {
            if (!_inShop || !HasShopFrames || Time.timeScale <= 0f) return;
            _shopTime += Time.unscaledDeltaTime;
            ShowShop();
        }

        private void ShowShop()
        {
            Sprite next = HasShopFrames ? _shopFrames[(int)(_shopTime * _shopFps) % _shopFrames.Length] : _shop;
            if (next != null) SetSprite(next);   // 빈 칸이 섞여 있으면 앞 그림을 유지
        }

        private void OnShopClosed(in ShopClosedEvent e)
        {
            if (!_inShop) return;
            _inShop = false;
            if (_beforeShop != null) SetSprite(_beforeShop);
            _beforeShop = null;
        }

        private void OnLoopStarted(in LoopStartedEvent e)
        {
            _mapLength = e.MapLength;
            SetSprite(_plain);
        }

        private void OnNodeEntered(in NodeEnteredEvent e)
        {
            Sprite next = PickSprite(e.Encounter);
            if (_inShop)   // 상점이 이 이벤트보다 먼저 열렸으면 상점 배경을 유지하고, 나간 뒤 배경만 바꿔 둔다
            {
                _beforeShop = next;
                return;
            }
            SetSprite(next);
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

