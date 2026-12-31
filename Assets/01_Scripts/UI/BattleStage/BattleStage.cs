using System.Collections.Generic;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Battle;
using DiceHero.GameSystem.Events;
using DiceHero.GameSystem.Run;
using UnityEngine;
using UnityEngine.Rendering;

namespace DiceHero.UI.Battle
{
    /// <summary>
    /// 전투 화면에 플레이어와 몬스터 캐릭터를 세우고, 판정 결과에 맞춰 움직인다 (월드 공간, UI 캔버스 뒤).
    ///  - 플레이어: _playerPrefab 하나 (직업 선택이 확정되면 캐릭터 ID별로 바꿀 예정).
    ///  - 몬스터: 노드에 들어올 때(NodeEnteredEvent) 몬스터 ID로 MonsterCharacterLibrary에서 찾아 세운다.
    ///            상점 노드에서는 플레이어와 몬스터를 모두 숨긴다. 한 번 만든 몬스터는 꺼 두었다가 다시 쓴다 (매번 새로 만들지 않음).
    ///  - 캐릭터마다 바깥 오브젝트(자리·크기·좌우, SortingGroup)를 만들고 그 안에 프리팹 본체를 넣는다.
    ///    동작(CharacterMotion)은 본체만 움직이므로 자리 맞추기 값과 섞이지 않는다.
    ///  - 동작 타이밍: 스스로 정하지 않는다. BattlePresentationDirector가 선공 → 후공 순서로
    ///    PlayAttack / PlayHit / PlayHeal / PlayMiss / PlayDeath를 하나씩 부른다.
    ///      공격 모션 + 돌진 → GetAttackImpactSeconds 뒤 맞은 쪽 피격 모션 + 밀림 + 빨간 깜빡임, 회복은 초록 깜빡임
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

        [Header("스테이지 시작 (화면 밖에서 달려오기)")]
        [Tooltip("제자리에서 이만큼 떨어진 화면 밖에서 출발한다 (월드 단위). 화면 가장자리에 몸이 보이면 늘린다")]
        [SerializeField, Min(0f)] private float _entranceDistance = 2.4f;
        [Tooltip("화면 밖에서 제자리까지 달려오는 시간 (초)")]
        [SerializeField, Min(0.05f)] private float _entranceSeconds = 0.8f;

        [Header("이펙트 (선택)")]
        [Tooltip("비워 두면 이펙트 없이 동작만 나온다")]
        [SerializeField] private BattleEffectPool _effects;
        [Tooltip("플레이어 위에 뜨는 모든 이펙트를 옮긴다 (월드 단위, 0.01 = 화면 1픽셀)")]
        [SerializeField] private Vector2 _playerEffectOffset;
        [Tooltip("몬스터 위에 뜨는 모든 이펙트를 옮긴다 (월드 단위, 0.01 = 화면 1픽셀)")]
        [SerializeField] private Vector2 _enemyEffectOffset;

        private Transform _player;          // 바깥 오브젝트
        private CharacterMotion _playerMotion;
        private Transform _enemy;
        private CharacterMotion _enemyMotion;
        private MonsterCharacterLibrary.Entry _enemyEntry;
        private readonly Dictionary<GameObject, Transform> _enemyCache = new Dictionary<GameObject, Transform>();   // 프리팹 → 만들어 둔 캐릭터

        /// <summary>지금 서 있는 플레이어 캐릭터 (없으면 null).</summary>
        public GameObject Player => _player != null ? _player.gameObject : null;
        /// <summary>지금 서 있는 몬스터 캐릭터 (상점이거나 없으면 null).</summary>
        public GameObject Enemy => _enemy != null && _enemy.gameObject.activeSelf ? _enemy.gameObject : null;

        /// <summary>지금 씬에 켜져 있는 BattleStage (없으면 null). BattlePresentationDirector가 동작을 시킬 때 쓴다.</summary>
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
        }

        private void OnDisable()
        {
            if (Current == this) Current = null;
            SystemEventBus.Unsubscribe<NodeEnteredEvent>(OnNodeEntered);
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
            if (_enemy != null) _enemy.gameObject.SetActive(false);
            _enemy = null;
            _enemyMotion = null;
            _enemyEntry = null;

            // 상점에서는 플레이어도 숨긴다. 다음 전투에 들어갈 때 다시 켠다 (상점을 닫는 순간 잠깐 보이지 않게)
            if (_player != null) _player.gameObject.SetActive(enc.IsBattle);
            if (!enc.IsBattle) return;

            if (_playerMotion != null) _playerMotion.PlayEnter(Vector3.left * _entranceDistance, _entranceSeconds);

            if (_library == null) return;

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
            _enemyMotion.PlayEnter(Vector3.right * _entranceDistance, _entranceSeconds);
        }

        /// <summary>양쪽이 제자리에 설 때까지 걸리는 시간 (초, 게임 속도 기준). StageIntroView가 이만큼 입력을 막는다.</summary>
        public float EntranceSeconds => _entranceSeconds;

        private void ApplyEnemy()
        {
            if (_enemy == null || _enemyEntry == null) return;
            Place(_enemy, _enemyEntry.offset, _enemyBaseScale * _enemyEntry.scale, _enemyEntry.flipX);
        }

        // ================= 전투 동작 (BattlePresentationDirector가 순서대로 부른다) =================
        // 여기서는 시킨 동작 하나만 바로 재생한다. 언제 무엇을 할지는 Director가 정한다.

        /// <summary>공격 동작을 시작한 뒤 상대에게 닿을 때까지 걸리는 시간 (초, 게임 속도 기준).</summary>
        public float GetAttackImpactSeconds(bool attackerIsPlayer)
        {
            CharacterMotion attacker = Motion(attackerIsPlayer);
            return attacker != null ? attacker.AttackImpactSeconds : 0.1f;
        }

        /// <summary>맞고 밀려나는 시간. 쓰러지는 동작은 이만큼 뒤에 이어진다.</summary>
        public float KnockbackSeconds => _motion.knockbackSeconds;

        public void PlayAttack(bool attackerIsPlayer)
        {
            if (Motion(attackerIsPlayer) != null) Motion(attackerIsPlayer).PlayAttack(Direction(attackerIsPlayer));
        }

        /// <summary>attacker의 공격(또는 카운터 반격)이 닿은 순간: 상대가 밀려나고 그 위에 타격 이펙트.</summary>
        public void PlayHit(bool attackerIsPlayer, in SideResult attacker)
        {
            CharacterMotion target = Motion(!attackerIsPlayer);
            if (target == null) return;
            target.PlayHit(Direction(attackerIsPlayer));
            PlayEffect(PickHitEffect(attackerIsPlayer, attacker), target);
        }

        /// <summary>희생 주사위처럼 스스로 받는 피해: 뒤로 밀려나고 일반 타격 이펙트.</summary>
        public void PlaySelfDamage(bool isPlayer)
        {
            CharacterMotion target = Motion(isPlayer);
            if (target == null) return;
            target.PlayHit(Direction(!isPlayer));
            PlayEffect(isPlayer ? BattleEffectKind.PlayerHit : BattleEffectKind.EnemyHit, target);
        }

        /// <summary>회복. 블랙잭으로 회복을 골랐으면 큰 이펙트 (흡혈 같은 특성 회복은 일반).</summary>
        public void PlayHeal(bool isPlayer, in SideResult healer)
        {
            CharacterMotion motion = Motion(isPlayer);
            if (motion == null) return;
            bool big = healer.Action == BattleAction.Heal && healer.Outcome == RollOutcome.Blackjack;
            motion.PlayHeal();
            PlayEffect(big ? BattleEffectKind.BlackjackHeal : BattleEffectKind.Heal, motion);
        }

        /// <summary>루프를 넘긴 뒤 플레이어의 체력 회복 (LoopHealView가 부른다). 이펙트는 전용 칸(Loop Heal)을 쓴다.</summary>
        public void PlayLoopHeal()
        {
            if (_playerMotion == null) return;
            _playerMotion.PlayHeal();
            PlayEffect(BattleEffectKind.LoopHeal, _playerMotion);
        }

        /// <summary>아무 일도 못 한 쪽 위에 빗나감 이펙트.</summary>
        public void PlayMiss(bool isPlayer)
        {
            if (Motion(isPlayer) != null) PlayEffect(BattleEffectKind.Miss, Motion(isPlayer));
        }

        public void PlayDeath(bool isPlayer)
        {
            if (Motion(isPlayer) != null) Motion(isPlayer).PlayDeath();
        }

        private CharacterMotion Motion(bool isPlayer) => isPlayer ? _playerMotion : _enemyMotion;

        // 공격하는 쪽에서 상대를 향한 방향
        private Vector3 Direction(bool fromPlayer)
        {
            if (_playerMotion != null && _enemyMotion != null)
            {
                Vector3 toEnemy = _enemyMotion.transform.position - _playerMotion.transform.position;
                toEnemy.y = 0f;
                if (toEnemy.sqrMagnitude >= 0.0001f) return fromPlayer ? toEnemy : toEnemy * -1f;
            }
            return fromPlayer ? Vector3.right : Vector3.left;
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