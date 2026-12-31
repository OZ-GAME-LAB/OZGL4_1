using System;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Battle;
using DiceHero.GameSystem.Events;
using DiceHero.UI.Events;
using UnityEngine;
using UnityEngine.Pool;

namespace DiceHero.UI.Battle
{
    /// <summary>
    /// 데미지/회복 숫자 팝업 풀. DamageTextRequestedEvent(BattlePresentationDirector가 발행)를 구독해서
    /// 맞은 쪽(플레이어/몬스터) 머리 위에 숫자를 띄운다. L2_Dynamic/DamagePopup_Pool 오브젝트에 붙인다.
    ///  - 숫자 크기: 기본 크기에서, 큰 수치면 한 단계, 블랙잭이면 한 단계 더 커진다 (둘 다면 두 단계)
    ///  - 뜨는 순간: BattlePresentationDirector가 실제로 맞는(회복하는) 순간에 요청하므로 받는 즉시 띄운다
    /// 작성자: RMS
    /// </summary>

    public sealed class DamagePopupPool : MonoBehaviour
    {
        [SerializeField] private DamagePopup _prefab;

        [Header("표시 위치 (캐릭터 머리 위에 빈 RectTransform을 두고 연결)")]
        [SerializeField] private RectTransform _playerAnchor;
        [SerializeField] private RectTransform _enemyAnchor;
        [SerializeField, Min(0)] private int _randomOffsetX = 6;       // 좌우로 살짝 흩뿌리기(px)
        [SerializeField, Min(0)] private int _stackGap = 2;            // 같은 쪽에 연달아 뜨면 앞 숫자 위로 쌓을 때의 간격(px)
        [SerializeField, Min(0f)] private float _stackResetSeconds = 0.5f;

        [Header("색")]
        [SerializeField] private Color _damageColor = new Color32(0xD1, 0x00, 0x00, 0xFF);   // UI 가이드: 데미지
        [SerializeField] private Color _healColor = new Color32(0x3C, 0xC8, 0x3C, 0xFF);     // 임시 (가이드 HP 색 미정)

        [Tooltip("블랙잭 공격 피해 (양쪽 공통)")]
        [SerializeField] private Color _blackjackDamageColor = new Color32(0xFF, 0xD2, 0x3C, 0xFF);

        [Header("숫자 크기 (모나12라서 12의 배수가 깔끔하다)")]
        [SerializeField, Min(1)] private int _baseFontSize = 24;
        [Tooltip("큰 수치 / 블랙잭일 때 한 단계마다 커지는 크기")]
        [SerializeField, Min(0)] private int _fontSizeStep = 12;
        [Tooltip("이 값 이상이면 큰 수치로 본다")]
        [SerializeField, Min(1)] private int _bigAmount = 20;

        [Header("풀")]
        [SerializeField, Min(0)] private int _prewarmCount = 6;
        [SerializeField, Min(1)] private int _maxPoolSize = 20;

        private ObjectPool<DamagePopup> _pool;
        private Action<DamagePopup> _releaseToPool;

        private TurnResult _turn;                      // 지금 연출 중인 턴의 판정 결과 (블랙잭 여부 확인용)
        private float _playerStackY, _enemyStackY;     // 다음 숫자를 얼마나 위에 띄울지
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

        private void OnEnable()
        {
            SystemEventBus.Subscribe<TurnResolvedEvent>(OnTurnResolved);
            SystemEventBus.Subscribe<BattlePhaseChangedEvent>(OnPhaseChanged);
            UIEventBus.Subscribe<DamageTextRequestedEvent>(OnDamageTextRequested);
        }

        private void OnDisable()
        {
            SystemEventBus.Unsubscribe<TurnResolvedEvent>(OnTurnResolved);
            SystemEventBus.Unsubscribe<BattlePhaseChangedEvent>(OnPhaseChanged);
            UIEventBus.Unsubscribe<DamageTextRequestedEvent>(OnDamageTextRequested);
        }

        private void OnDestroy() => _pool?.Dispose();

        // ================= 이벤트 =================

        private void OnTurnResolved(in TurnResolvedEvent e) => _turn = e.Result;

        // 새 턴: 굴리는 중에 뜨는 희생 피해가 지난 턴의 블랙잭으로 보이지 않게 한다
        private void OnPhaseChanged(in BattlePhaseChangedEvent e)
        {
            if (e.Phase == BattlePhase.Rolling) _turn = default;
        }

        private void OnDamageTextRequested(in DamageTextRequestedEvent e)
        {
            if (e.Amount <= 0) return;

            bool targetIsPlayer = e.TargetIsPlayer, isHeal = e.IsHeal;
            int amount = e.Amount;
            bool isBlackjack = IsBlackjack(targetIsPlayer, isHeal);

            Show(targetIsPlayer, amount, isHeal, isBlackjack);
        }

        // 피해는 때린 쪽, 회복은 회복한 쪽이 블랙잭이었는지. 회복을 고르지 않은 특성 회복(흡혈 등)은 일반으로 본다
        private bool IsBlackjack(bool targetIsPlayer, bool isHeal)
        {
            bool actorIsPlayer = isHeal ? targetIsPlayer : !targetIsPlayer;
            SideResult actor = actorIsPlayer ? _turn.Player : _turn.Enemy;
            if (actor.Outcome != RollOutcome.Blackjack) return false;
            return !isHeal || actor.Action == BattleAction.Heal;
        }

        private void Show(bool targetIsPlayer, int amount, bool isHeal, bool isBlackjack)
        {
            RectTransform anchor = targetIsPlayer ? _playerAnchor : _enemyAnchor;
            if (anchor == null) return;

            int fontSize = _baseFontSize;
            if (amount >= _bigAmount) fontSize += _fontSizeStep;
            if (isBlackjack) fontSize += _fontSizeStep;

            Color color = isHeal ? _healColor : (isBlackjack ? _blackjackDamageColor : _damageColor);

            Vector3 pos = transform.InverseTransformPoint(anchor.position);   // 앵커 위치를 풀 기준 로컬 좌표로
            pos.x += UnityEngine.Random.Range(-_randomOffsetX, _randomOffsetX + 1);
            pos.y += NextStackY(targetIsPlayer, fontSize);

            DamagePopup popup = _pool.Get();
            popup.Play(pos, amount, isHeal, isBlackjack, color, fontSize, _releaseToPool);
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

        /// <summary>짧은 시간 안에 같은 쪽에 여러 번 뜨면 앞 숫자 높이만큼 위로 쌓는다 (예: 회복 + 피격).</summary>
        private float NextStackY(bool isPlayer, int fontSize)
        {
            float now = Time.unscaledTime;
            if (isPlayer) return Stack(ref _playerStackY, ref _playerLastTime, now, fontSize);
            return Stack(ref _enemyStackY, ref _enemyLastTime, now, fontSize);
        }

        private float Stack(ref float nextY, ref float lastTime, float now, int fontSize)
        {
            if (now - lastTime >= _stackResetSeconds) nextY = 0f;
            lastTime = now;
            float y = nextY;
            nextY += fontSize + _stackGap;
            return y;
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

        [ContextMenu("Test/몬스터 피격 8 (작은 수치)")]
        private void TestEnemySmallHit() => Show(false, 8, false, false);

        [ContextMenu("Test/몬스터 블랙잭 피격 48")]
        private void TestEnemyBlackjackHit() => Show(false, 48, false, true);

        [ContextMenu("Test/플레이어 블랙잭 회복 42")]
        private void TestPlayerBlackjackHeal() => Show(true, 42, true, true);
    }
}