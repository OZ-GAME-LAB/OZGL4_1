using System.Collections.Generic;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Events;
using DiceHero.GameSystem.Run;
using UnityEngine;
using UnityEngine.Rendering;

namespace DiceHero.UI.Battle
{
    /// <summary>
    /// 전투 화면에 플레이어와 몬스터 캐릭터를 세운다 (월드 공간, UI 캔버스 뒤).
    ///  - 플레이어: _playerPrefab 하나 (직업 선택이 확정되면 캐릭터 ID별로 바꿀 예정).
    ///  - 몬스터: 노드에 들어올 때(NodeEnteredEvent) 몬스터 ID로 MonsterCharacterLibrary에서 찾아 세운다.
    ///            상점 노드에서는 숨긴다. 한 번 만든 몬스터는 꺼 두었다가 다시 쓴다 (매번 새로 만들지 않음).
    ///  - 세운 캐릭터 루트에 SortingGroup을 붙여 배경(Order 0)보다 앞에 그린다.
    ///  - 에디터에서 플레이 중에 크기·위치 값을 고치면 바로 반영된다 (자리 맞추기용).
    /// 공격·피격 애니메이션 연결은 다음 단계에서 Player / Enemy 를 통해 붙인다.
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

        [Header("몬스터")]
        [SerializeField] private MonsterCharacterLibrary _library;
        [Tooltip("모든 몬스터에 공통으로 곱하는 크기 (몬스터별 배율은 라이브러리에서)")]
        [SerializeField, Min(0.01f)] private float _enemyBaseScale = 1f;

        [Header("그리기 순서")]
        [Tooltip("배경(0)보다 크게. 몬스터는 이 값, 플레이어는 +1")]
        [SerializeField] private int _sortingOrder = 10;

        private GameObject _player;
        private GameObject _enemy;
        private MonsterCharacterLibrary.Entry _enemyEntry;
        private readonly Dictionary<GameObject, GameObject> _enemyCache = new Dictionary<GameObject, GameObject>();   // 프리팹 → 만들어 둔 캐릭터

        /// <summary>지금 서 있는 플레이어 캐릭터 (없으면 null).</summary>
        public GameObject Player => _player;
        /// <summary>지금 서 있는 몬스터 캐릭터 (상점이거나 없으면 null).</summary>
        public GameObject Enemy => _enemy != null && _enemy.activeSelf ? _enemy : null;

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

        private void OnEnable() => SystemEventBus.Subscribe<NodeEnteredEvent>(OnNodeEntered);
        private void OnDisable() => SystemEventBus.Unsubscribe<NodeEnteredEvent>(OnNodeEntered);

        // ================= 플레이어 =================

        private void SpawnPlayer()
        {
            if (_playerPrefab == null) return;
            _player = Instantiate(_playerPrefab, _playerAnchor);
            _player.name = "Player_" + _playerPrefab.name;
            AddSortingGroup(_player, _sortingOrder + 1);
            ApplyPlayer();
        }

        private void ApplyPlayer()
        {
            if (_player == null) return;
            Place(_player.transform, _playerOffset, _playerScale, _playerFlipX);
        }

        // ================= 몬스터 =================

        private void OnNodeEntered(in NodeEnteredEvent e)
        {
            NodeEncounter enc = e.Encounter;
            if (_enemy != null) _enemy.SetActive(false);
            _enemy = null;
            _enemyEntry = null;

            if (!enc.IsBattle || _library == null) return;

            MonsterCharacterLibrary.Entry entry = _library.Find(enc.MonsterId);
            if (entry == null)
            {
                Debug.LogWarning("[BattleStage] 라이브러리에 없는 몬스터: " + enc.MonsterId, this);
                return;
            }

            // 같은 프리팹이면 만들어 둔 것을 다시 켠다 (대체 항목도 하나만 만든다)
            if (!_enemyCache.TryGetValue(entry.prefab, out GameObject go) || go == null)
            {
                go = Instantiate(entry.prefab, _enemyAnchor);
                go.name = "Enemy_" + entry.prefab.name;
                AddSortingGroup(go, _sortingOrder);
                _enemyCache[entry.prefab] = go;
            }

            _enemy = go;
            _enemyEntry = entry;
            ApplyEnemy();
            _enemy.SetActive(true);
        }

        private void ApplyEnemy()
        {
            if (_enemy == null || _enemyEntry == null) return;
            Place(_enemy.transform, _enemyEntry.offset, _enemyBaseScale * _enemyEntry.scale, _enemyEntry.flipX);
        }

        // ================= 공통 =================

        private static void Place(Transform t, Vector2 offset, float scale, bool flipX)
        {
            t.localPosition = new Vector3(offset.x, offset.y, 0f);
            t.localRotation = Quaternion.identity;
            t.localScale = new Vector3(flipX ? -scale : scale, scale, 1f);
        }

        private static void AddSortingGroup(GameObject go, int order)
        {
            SortingGroup group = go.GetComponent<SortingGroup>();
            if (group == null) group = go.AddComponent<SortingGroup>();
            group.sortingOrder = order;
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
