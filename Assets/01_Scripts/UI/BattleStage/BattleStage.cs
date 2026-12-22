using System.Collections.Generic;
using DG.Tweening;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Battle;
using DiceHero.GameSystem.Events;
using DiceHero.GameSystem.Run;
using DiceHero.UI.Events;
using UnityEngine;
using UnityEngine.Rendering;

namespace DiceHero.UI.Battle
{
    /// <summary>
    /// 전투 화면에 플레이어와 몬스터 캐릭터를 세우고, 판정 결과에 맞춰 움직인다 (월드 공간, UI 캔버스 뒤).
    ///  - 플레이어: _playerPrefab 하나 (직업 선택이 확정되면 캐릭터 ID별로 바꿀 예정).
    ///  - 몬스터: 노드에 들어올 때(NodeEnteredEvent) 몬스터 ID로 MonsterCharacterLibrary에서 찾아 세운다.
    ///            상점 노드에서는 숨긴다. 한 번 만든 몬스터는 꺼 두었다가 다시 쓴다 (매번 새로 만들지 않음).
    ///  - 캐릭터마다 바깥 오브젝트(자리·크기·좌우, SortingGroup)를 만들고 그 안에 프리팹 본체를 넣는다.
    ///    동작(CharacterMotion)은 본체만 움직이므로 자리 맞추기 값과 섞이지 않는다.
    ///  - 동작 타이밍: 판정 결과(TurnResolvedEvent)를 받아 두었다가, 연출이 피해/회복 숫자를 띄우는 순간
    ///    (DamageTextRequestedEvent, 그 턴의 첫 번째)에 한 번에 재생한다. 효과음도 같은 순간에 난다.
    ///      피해를 준 쪽(공격·카운터 반사) → 공격 모션 + 돌진,  맞은 쪽 → 피격 모션 + 밀림 + 빨간 깜빡임
    ///      회복한 쪽 → 초록 깜빡임,  체력 0 → 사망 모션 후 사라짐
    ///      선공 쪽이 먼저, 후공 쪽은 _secondActorDelay 뒤에. 맞는 순간은 공격자의 AttackImpactSeconds에 맞춘다.
    ///    피해도 회복도 없는 턴(둘 다 카운터, 둘 다 버스트 등)은 숫자가 안 떠서 신호가 없다.
    ///    그때는 BattlePresentationDirector와 같은 시간을 직접 재서 같은 순간에 이펙트만 띄운다 (QuietTurnDelay).
    ///  - 이펙트: 맞는 순간 맞은 쪽 위에 타격 이펙트, 회복 순간 회복한 쪽 위에 회복 이펙트 (BattleEffectPool).
    ///    체력이 가득 차서 회복량이 0이어도 회복 이펙트는 나온다. 아무 일도 못 한 쪽 위에는 빗나감 이펙트.
    ///    블랙잭으로 회복하면 큰 회복 이펙트.
    ///    피해 이펙트는 하나만: 카운터 반사 > 블랙잭 공격 > 일반 피격 순서로 고른다.
    ///  - 에디터에서 플레이 중에 크기·위치 값을 고치면 바로 반영된다 (자리 맞추기용).
    /// 작성자: RMS
    /// </summary>
    public sealed class BattleStage : MonoBehaviour
    {
        [Header("자리 (씬에 빈 오브젝트를 만들어 연결)")]
        [SerializeField] private Transform _playerAnchor;
        [SerializeField] private Transform _enemyAnchor;

        [Header("플레이어")]
        [SerializeField] private GameObject _playerPrefab;
        [SerializeField, Min(0.01f)] private float _playerScale = 1f;
        [SerializeField] private Vector2 _playerOffset;
        [Tooltip("캐릭터가 왼쪽을 보고 있으면 켠다 (플레이어는 오른쪽, 몬스터 쪽을 봐야 함)")]
        [SerializeField] private bool _playerFlipX;
        [Tooltip("Pixem 공격 트리거: AttackSlash(검) / AttackPrick(찌르기) / AttackShoot(활) / AttackMagic(마법)")]
        [SerializeField] private string _playerAttackTrigger = "AttackSlash";

        [Header("몬스터")]
        [SerializeField] private MonsterCharacterLibrary _library;
        [Tooltip("모든 몬스터에 공통으로 곱하는 크기 (몬스터별 배율은 라이브러리에서)")]
        [SerializeField, Min(0.01f)] private float _enemyBaseScale = 1f;

        [Header("그리기 순서")]
        [Tooltip("배경(0)보다 크게. 몬스터는 이 값, 플레이어는 +1")]
        [SerializeField] private int _sortingOrder = 10;

        [Header("동작")]
        [SerializeField] private CharacterMotion.Settings _motion = new CharacterMotion.Settings();
        [Tooltip("후공 쪽이 움직이기 시작할 때까지 (초)")]
        [SerializeField, Min(0f)] private float _secondActorDelay = 0.15f;

        [Header("이펙트 (선택)")]
        [Tooltip("비워 두면 이펙트 없이 동작만 나온다")]
        [SerializeField] private BattleEffectPool _effects;
        [Tooltip("플레이어 위에 뜨는 모든 이펙트를 옮긴다 (월드 단위, 0.01 = 화면 1픽셀)")]
        [SerializeField] private Vector2 _playerEffectOffset;
        [Tooltip("몬스터 위에 뜨는 모든 이펙트를 옮긴다 (월드 단위, 0.01 = 화면 1픽셀)")]
        [SerializeField] private Vector2 _enemyEffectOffset;

        [Header("숫자가 안 뜨는 턴의 박자 (Canvas의 BattlePresentationDirector와 같은 값으로)")]
        [SerializeField, Min(0f)] private float _actionRevealSeconds = 0.8f;
        [SerializeField, Min(0f)] private float _clampSeconds = 0.35f;
        [SerializeField, Min(0f)] private float _calcStepSeconds = 0.6f;

        private Transform _player;          // 바깥 오브젝트
        private CharacterMotion _playerMotion;
        private Transform _enemy;
        private CharacterMotion _enemyMotion;
        private MonsterCharacterLibrary.Entry _enemyEntry;
        private readonly Dictionary<GameObject, Transform> _enemyCache = new Dictionary<GameObject, Transform>();   // 프리팹 → 만들어 둔 캐릭터

        private TurnResult _pendingTurn;
        private bool _hasPendingTurn;
        private Tween _quietTurnTween;          // 숫자가 안 뜨는 턴: 결과 순간까지 기다리는 중
        private int _playerRawTotal, _enemyRawTotal;   // 0 보정 전 총합 (음수면 연출이 그만큼 길어진다)

        /// <summary>지금 서 있는 플레이어 캐릭터 (없으면 null).</summary>
        public GameObject Player => _player != null ? _player.gameObject : null;
        /// <summary>지금 서 있는 몬스터 캐릭터 (상점이거나 없으면 null).</summary>
        public GameObject Enemy => _enemy != null && _enemy.gameObject.activeSelf ? _enemy.gameObject : null;

        /// <summary>지금 씬에 켜져 있는 BattleStage (없으면 null). 데미지 숫자가 맞는 순간을 물어볼 때 쓴다.</summary>
        public static BattleStage Current { get; private set; }

        private void Awake()
        {
            if (_playerAnchor == null || _enemyAnchor == null)
            {
                Debug.LogError("[BattleStage] Player Anchor / Enemy Anchor를 연결해 주세요.", this);
                enabled = false;
                return;
            }
            SpawnPlayer();
        }

        private void OnEnable()
        {
            Current = this;
            SystemEventBus.Subscribe<NodeEnteredEvent>(OnNodeEntered);
            SystemEventBus.Subscribe<TotalsRevealedEvent>(OnTotalsRevealed);
            SystemEventBus.Subscribe<TurnResolvedEvent>(OnTurnResolved);
            UIEventBus.Subscribe<DamageTextRequestedEvent>(OnDamageText);
        }

        private void OnDisable()
        {
            if (Current == this) Current = null;
            SystemEventBus.Unsubscribe<NodeEnteredEvent>(OnNodeEntered);
            SystemEventBus.Unsubscribe<TotalsRevealedEvent>(OnTotalsRevealed);
            SystemEventBus.Unsubscribe<TurnResolvedEvent>(OnTurnResolved);
            UIEventBus.Unsubscribe<DamageTextRequestedEvent>(OnDamageText);
            _quietTurnTween?.Kill();
        }

        // ================= 플레이어 =================

        private void SpawnPlayer()
        {
            if (_playerPrefab == null) return;
            _player = Spawn(_playerPrefab, _playerAnchor, "Player_", _sortingOrder + 1, _playerAttackTrigger, out _playerMotion);
            ApplyPlayer();
        }

        private void ApplyPlayer()
        {
            if (_player == null) return;
            Place(_player, _playerOffset, _playerScale, _playerFlipX);
        }

        // ================= 몬스터 =================

        private void OnNodeEntered(in NodeEnteredEvent e)
        {
            NodeEncounter enc = e.Encounter;
            _hasPendingTurn = false;
            _quietTurnTween?.Kill();
            if (_enemy != null) _enemy.gameObject.SetActive(false);
            _enemy = null;
            _enemyMotion = null;
            _enemyEntry = null;

            if (!enc.IsBattle || _library == null) return;

            MonsterCharacterLibrary.Entry entry = _library.Find(enc.MonsterId);
            if (entry == null)
            {
                Debug.LogWarning("[BattleStage] 라이브러리에 없는 몬스터: " + enc.MonsterId, this);
                return;
            }

            // 같은 프리팹이면 만들어 둔 것을 다시 켠다 (대체 항목도 하나만 만든다)
            if (!_enemyCache.TryGetValue(entry.prefab, out Transform holder) || holder == null)
            {
                holder = Spawn(entry.prefab, _enemyAnchor, "Enemy_", _sortingOrder, null, out _);
                _enemyCache[entry.prefab] = holder;
            }

            _enemy = holder;
            _enemyMotion = holder.GetComponent<CharacterMotion>();
            _enemyEntry = entry;
            ApplyEnemy();
            _enemy.gameObject.SetActive(true);
            _enemyMotion.ResetPose();
        }

        private void ApplyEnemy()
        {
            if (_enemy == null || _enemyEntry == null) return;
            Place(_enemy, _enemyEntry.offset, _enemyBaseScale * _enemyEntry.scale, _enemyEntry.flipX);
        }

        // ================= 전투 동작 =================

        private void OnTotalsRevealed(in TotalsRevealedEvent e)
        {
            _playerRawTotal = e.PlayerRawTotal;
            _enemyRawTotal = e.EnemyRawTotal;
        }

        private void OnTurnResolved(in TurnResolvedEvent e)
        {
            _pendingTurn = e.Result;
            _hasPendingTurn = true;

            // 숫자가 안 뜨는 턴은 DamageTextRequestedEvent가 안 오므로 시간을 재서 재생한다 (연출 시간처럼 게임 속도와 무관)
            _quietTurnTween?.Kill();
            if (!ShowsNumber(_pendingTurn))
                _quietTurnTween = DOVirtual.DelayedCall(QuietTurnDelay(_pendingTurn), PlayPendingTurn, true).SetLink(gameObject);
        }

        private static bool ShowsNumber(in TurnResult r)
            => r.Player.DamageDealt > 0 || r.Enemy.DamageDealt > 0 || r.Player.HealedAmount > 0 || r.Enemy.HealedAmount > 0;

        // BattlePresentationDirector.ResolveAsync가 결과(③)를 보여 줄 때까지 기다리는 시간
        private float QuietTurnDelay(in TurnResult r)
        {
            float seconds = _actionRevealSeconds;
            if ((r.Player.Acted && _playerRawTotal < 0) || (r.Enemy.Acted && _enemyRawTotal < 0)) seconds += _clampSeconds;
            if (HasCombo(r.Player) || HasCombo(r.Enemy)) seconds += _calcStepSeconds;
            return seconds;
        }

        private static bool HasCombo(in SideResult s) => s.Acted && s.MultiplierPercent > 0 && s.MultiplierPercent != 100;

        // 연출이 피해/회복 숫자를 띄우는 순간. 한 턴에 여러 번 오므로 첫 번째에만 재생한다
        private void OnDamageText(in DamageTextRequestedEvent e) => PlayPendingTurn();

        private void PlayPendingTurn()
        {
            if (!_hasPendingTurn) return;
            _hasPendingTurn = false;
            PlayTurn(_pendingTurn);
        }

        private void PlayTurn(TurnResult r)
        {
            if (_playerMotion == null || _enemyMotion == null) return;

            bool playerFirst = r.PlayerActedFirst;
            PlaySide(playerFirst, r, 0f);
            PlaySide(!playerFirst, r, _secondActorDelay);

            // 사망은 마지막 동작 뒤에
            float impact = Mathf.Max(_playerMotion.AttackImpactSeconds, _enemyMotion.AttackImpactSeconds);
            float deathDelay = _secondActorDelay + impact + _motion.knockbackSeconds;
            if (r.Enemy.HpAfter <= 0) Later(deathDelay, _enemyMotion.PlayDeath);
            if (r.Player.HpAfter <= 0) Later(deathDelay, _playerMotion.PlayDeath);
        }

        /// <summary>
        /// 이번 턴의 피해/회복 숫자를 얼마나 늦게 띄워야 캐릭터가 맞는(회복하는) 순간과 맞는지 (초).
        /// PlaySide와 같은 계산: 후공이면 _secondActorDelay, 피해면 공격이 닿는 시간을 더한다.
        /// </summary>
        public float GetPopupDelay(bool targetIsPlayer, bool isHeal)
        {
            if (_playerMotion == null || _enemyMotion == null) return 0f;
            bool actorIsPlayer = isHeal ? targetIsPlayer : !targetIsPlayer;
            float delay = actorIsPlayer == _pendingTurn.PlayerActedFirst ? 0f : _secondActorDelay;
            if (!isHeal) delay += (actorIsPlayer ? _playerMotion : _enemyMotion).AttackImpactSeconds;
            return delay;
        }

        private void PlaySide(bool isPlayer, in TurnResult r, float delay)
        {
            SideResult me = isPlayer ? r.Player : r.Enemy;
            CharacterMotion meMotion = isPlayer ? _playerMotion : _enemyMotion;
            CharacterMotion other = isPlayer ? _enemyMotion : _playerMotion;
            Vector3 toOther = (other.transform.position - meMotion.transform.position);
            toOther.y = 0f;
            if (toOther.sqrMagnitude < 0.0001f) toOther = isPlayer ? Vector3.right : Vector3.left;

            if (me.DamageDealt > 0)
            {
                Later(delay, () => meMotion.PlayAttack(toOther));
                // 맞는 건 공격이 닿는 순간 (돌진 / 슬라임 점프는 착지 순간)
                BattleEffectKind effect = PickHitEffect(isPlayer, me);
                Later(delay + meMotion.AttackImpactSeconds, () =>
                {
                    other.PlayHit(toOther);
                    PlayEffect(effect, other);
                });
            }
            // 체력이 가득 차 있으면 회복량이 0이지만, 회복을 골랐으니 이펙트는 보여 준다
            if (me.HealedAmount > 0 || (me.Acted && me.Action == BattleAction.Heal))
            {
                // 블랙잭으로 회복을 골랐으면 큰 회복 이펙트 (흡혈 같은 특성 회복은 일반)
                bool big = me.Action == BattleAction.Heal && me.Outcome == RollOutcome.Blackjack;
                BattleEffectKind effect = big ? BattleEffectKind.BlackjackHeal : BattleEffectKind.Heal;
                Later(delay, () =>
                {
                    meMotion.PlayHeal();
                    PlayEffect(effect, meMotion);
                });
            }
            if (DidNothing(me, isPlayer ? r.Enemy : r.Player))
                Later(delay, () => PlayEffect(BattleEffectKind.Miss, meMotion));
        }

        // 카운터가 빗나갔거나, 공격했는데 피해가 0이거나, 둘 다 버스트라 아무도 행동하지 못했을 때
        private static bool DidNothing(in SideResult me, in SideResult other)
        {
            switch (me.Action)
            {
                case BattleAction.Counter: return me.Acted && !me.CounterTriggered;
                case BattleAction.Attack: return me.Acted && me.DamageDealt <= 0 && !me.WasBlocked && !me.EffectReversed;
                case BattleAction.None: return other.Action == BattleAction.None;
                default: return false;
            }
        }

        // 피해를 준 쪽(attacker)의 결과를 보고 맞은 쪽 위에 띄울 이펙트를 고른다
        private static BattleEffectKind PickHitEffect(bool attackerIsPlayer, in SideResult attacker)
        {
            if (attacker.CounterTriggered) return BattleEffectKind.CounterReflect;
            if (attacker.Outcome == RollOutcome.Blackjack)
                return attackerIsPlayer ? BattleEffectKind.PlayerBlackjack : BattleEffectKind.EnemyBlackjack;
            return attackerIsPlayer ? BattleEffectKind.EnemyHit : BattleEffectKind.PlayerHit;
        }

        private void PlayEffect(BattleEffectKind kind, CharacterMotion target)
        {
            if (_effects == null) return;
            Vector3 offset = target == _playerMotion ? _playerEffectOffset : _enemyEffectOffset;
            _effects.Play(kind, target.CenterWorld + offset);
        }

        private void Later(float seconds, TweenCallback action)
        {
            if (seconds <= 0f) { action(); return; }
            DOVirtual.DelayedCall(seconds, action, false).SetLink(gameObject);
        }

        // ================= 공통 =================

        // 바깥 오브젝트(자리·크기·좌우·SortingGroup·동작) + 그 안의 프리팹 본체
        private Transform Spawn(GameObject prefab, Transform anchor, string prefix, int order, string attackTrigger, out CharacterMotion motion)
        {
            var holder = new GameObject(prefix + prefab.name);
            holder.transform.SetParent(anchor, false);
            holder.AddComponent<SortingGroup>().sortingOrder = order;

            GameObject body = Instantiate(prefab, holder.transform);
            body.transform.localPosition = Vector3.zero;

            motion = holder.AddComponent<CharacterMotion>();
            motion.Init(body.transform, _motion, attackTrigger);
            return holder.transform;
        }

        private static void Place(Transform t, Vector2 offset, float scale, bool flipX)
        {
            t.localPosition = new Vector3(offset.x, offset.y, 0f);
            t.localRotation = Quaternion.identity;
            t.localScale = new Vector3(flipX ? -scale : scale, scale, 1f);
        }

#if UNITY_EDITOR
        // 플레이 중에 인스펙터(또는 라이브러리 에셋) 값을 고치면 바로 보이게 한다. 빌드에는 들어가지 않는다.
        private void LateUpdate()
        {
            ApplyPlayer();
            ApplyEnemy();
        }
#endif
    }
}