using System;
using DiceHero.Core.Events;
using DiceHero.UI.Events;
using UnityEngine;
using UnityEngine.Pool;

namespace DiceHero.UI.Battle
{
    /// <summary>
    /// 데미지/회복 숫자 팝업 풀. DamageTextRequestedEvent(BattlePresentationDirector가 발행)를 구독해서
    /// 맞은 쪽(플레이어/몬스터) 머리 위에 숫자를 띄운다. L2_Dynamic/DamagePopup_Pool 오브젝트에 붙인다.
    /// 작성자: RMS
    /// </summary>

    public sealed class DamagePopupPool : MonoBehaviour
    {
        [SerializeField] private DamagePopup _prefab;

        [Header("표시 위치 (캐릭터 머리 위에 빈 RectTransform을 두고 연결)")]
        [SerializeField] private RectTransform _playerAnchor;
        [SerializeField] private RectTransform _enemyAnchor;
        [SerializeField, Min(0)] private int _randomOffsetX = 6;       // 좌우로 살짝 흩뿌리기(px)
        [SerializeField, Min(0)] private int _stackOffsetY = 12;       // 같은 쪽에 연달아 뜨면 위로 쌓기(px)
        [SerializeField, Min(0f)] private float _stackResetSeconds = 0.5f;

        [Header("색")]
        [SerializeField] private Color _damageColor = new Color32(0xD1, 0x00, 0x00, 0xFF);   // UI 가이드: 데미지
        [SerializeField] private Color _healColor = new Color32(0x3C, 0xC8, 0x3C, 0xFF);     // 임시 (가이드 HP 색 미정)

        [Header("풀")]
        [SerializeField, Min(0)] private int _prewarmCount = 6;
        [SerializeField, Min(1)] private int _maxPoolSize = 20;

        private ObjectPool<DamagePopup> _pool;
        private Action<DamagePopup> _releaseToPool;

        private int _playerStack, _enemyStack;
        private float _playerLastTime = -999f, _enemyLastTime = -999f;

        private void Awake()
        {
            _releaseToPool = ReleasePopup;
            _pool = new ObjectPool<DamagePopup>(
                createFunc: CreatePopup,
                actionOnGet: p => { p.gameObject.SetActive(true); p.transform.SetAsLastSibling(); },  // 새 팝업이 위에 그려지게
                actionOnRelease: p => p.gameObject.SetActive(false),
                actionOnDestroy: p => { if (p != null) Destroy(p.gameObject); },
                collectionCheck: true,
                defaultCapacity: _prewarmCount,
                maxSize: _maxPoolSize);

            Prewarm();
        }

        private void OnEnable() => UIEventBus.Subscribe<DamageTextRequestedEvent>(OnDamageTextRequested);
        private void OnDisable() => UIEventBus.Unsubscribe<DamageTextRequestedEvent>(OnDamageTextRequested);

        private void OnDestroy() => _pool?.Dispose();

        // ================= 이벤트 =================

        private void OnDamageTextRequested(in DamageTextRequestedEvent e)
        {
            if (e.Amount <= 0) return;

            RectTransform anchor = e.TargetIsPlayer ? _playerAnchor : _enemyAnchor;
            if (anchor == null) return;

            Vector3 pos = transform.InverseTransformPoint(anchor.position);   // 앵커 위치를 풀 기준 로컬 좌표로
            pos.x += UnityEngine.Random.Range(-_randomOffsetX, _randomOffsetX + 1);
            pos.y += NextStack(e.TargetIsPlayer) * _stackOffsetY;

            DamagePopup popup = _pool.Get();
            popup.Play(pos, e.Amount, e.IsHeal, e.IsHeal ? _healColor : _damageColor, _releaseToPool);
        }

        // ================= 풀 =================

        private DamagePopup CreatePopup()
        {
            DamagePopup p = Instantiate(_prefab, transform);
            p.gameObject.SetActive(false);
            return p;
        }

        private void ReleasePopup(DamagePopup p) => _pool.Release(p);

        private void Prewarm()
        {
            if (_prewarmCount <= 0) return;
            var temp = new DamagePopup[_prewarmCount];
            for (int i = 0; i < temp.Length; i++) temp[i] = _pool.Get();
            for (int i = 0; i < temp.Length; i++) _pool.Release(temp[i]);
        }

        /// <summary>짧은 시간 안에 같은 쪽에 여러 번 뜨면 한 칸씩 위로 쌓는다 (예: 공격 + 카운터 반사).</summary>
        private int NextStack(bool isPlayer)
        {
            float now = Time.unscaledTime;
            if (isPlayer)
            {
                _playerStack = now - _playerLastTime < _stackResetSeconds ? _playerStack + 1 : 0;
                _playerLastTime = now;
                return _playerStack;
            }

            _enemyStack = now - _enemyLastTime < _stackResetSeconds ? _enemyStack + 1 : 0;
            _enemyLastTime = now;
            return _enemyStack;
        }

        // ================= 테스트 (Play 중 컴포넌트 ⋮ 메뉴에서 실행) =================

        [ContextMenu("Test/플레이어 피격 23")]
        private void TestPlayerHit() => UIEventBus.Publish(new DamageTextRequestedEvent(true, 23, false));

        [ContextMenu("Test/몬스터 피격 110")]
        private void TestEnemyHit() => UIEventBus.Publish(new DamageTextRequestedEvent(false, 110, false));

        [ContextMenu("Test/플레이어 회복 15")]
        private void TestPlayerHeal() => UIEventBus.Publish(new DamageTextRequestedEvent(true, 15, true));

        [ContextMenu("Test/몬스터 회복 30")]
private void TestEnemyHeal() => UIEventBus.Publish(new DamageTextRequestedEvent(false, 30, true));
    }
}