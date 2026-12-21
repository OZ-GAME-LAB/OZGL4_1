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
    ///    피해도 회복도 없는 턴(둘 다 버스트, 카운터 빗나감 등)은 숫자가 안 뜨므로 움직이지 않는다.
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

        private Transform _player;          // 바깥 오브젝트
        private CharacterMotion _playerMotion;
        private Transform _enemy;
        private CharacterMotion _enemyMotion;
        private MonsterCharacterLibrary.Entry _enemyEntry;
        private readonly Dictionary<GameObject, Transform> _enemyCache = new Dictionary<GameObject, Transform>();   // 프리팹 → 만들어 둔 캐릭터

        private TurnResult _pendingTurn;
        private bool _hasPendingTurn;

        /// <summary>지금 서 있는 플레이어 캐릭터 (없으면 null).</summary>
        public GameObject Player => _player != null ? _player.gameObject : null;
        /// <summary>지금 서 있는 몬스터 캐릭터 (상점이거나 없으면 null).</summary>
        public GameObject Enemy => _enemy != null && _enemy.gameObject.activeSelf ? _enemy.gameObject : null;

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
            SystemEventBus.Subscribe<NodeEnteredEvent>(OnNodeEntered);
            SystemEventBus.Subscribe<TurnResolvedEvent>(OnTurnResolved);
            UIEventBus.Subscribe<DamageTextRequestedEvent>(OnDamageText);
        }

        private void OnDisable()
        {
            SystemEventBus.Unsubscribe<NodeEnteredEvent>(OnNodeEntered);
            SystemEventBus.Unsubscribe<TurnResolvedEvent>(OnTurnResolved);
            UIEventBus.Unsubscribe<DamageTextRequestedEvent>(OnDamageText);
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

        private void OnTurnResolved(in TurnResolvedEvent e)
        {
            _pendingTurn = e.Result;
            _hasPendingTurn = true;
        }

        // 연출이 피해/회복 숫자를 띄우는 순간. 한 턴에 여러 번 오므로 첫 번째에만 재생한다
        private void OnDamageText(in DamageTextRequestedEvent e)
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
                Later(delay + meMotion.AttackImpactSeconds, () => other.PlayHit(toOther));
            }
            if (me.HealedAmount > 0) Later(delay, meMotion.PlayHeal);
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
