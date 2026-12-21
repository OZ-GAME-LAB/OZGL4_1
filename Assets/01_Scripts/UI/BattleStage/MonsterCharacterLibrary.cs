using System;
using UnityEngine;

namespace DiceHero.UI.Battle
{
    /// <summary>
    /// 몬스터 ID(Monster 시트의 Id) → 전투 화면에 세울 캐릭터 프리팹.
    /// Project 창 우클릭 → Create → DiceHero → Monster Character Library 로 만든다.
    /// 크기·위치는 여기 값으로 몬스터마다 따로 맞춘다. 플레이 중에 고쳐도 바로 반영되고, 에셋이라 플레이를 꺼도 값이 남는다.
    /// 목록에 없는 ID는 _fallback으로 세운다 (비어 있으면 아무것도 안 세움).
    /// 작성자: RMS
    /// </summary>
    [CreateAssetMenu(menuName = "DiceHero/Monster Character Library", fileName = "MonsterCharacterLibrary")]
    public sealed class MonsterCharacterLibrary : ScriptableObject
    {
        [Serializable]
        public sealed class Entry
        {
            [Tooltip("Monster 시트의 Id (예: MON_GOBLIN)")]
            public string monsterId = "";
            public GameObject prefab;
            [Tooltip("크기 배율 (BattleStage의 기본 크기에 곱함)")]
            [Min(0.01f)] public float scale = 1f;
            [Tooltip("자리(EnemyAnchor)에서 얼마나 옮길지 (월드 단위)")]
            public Vector2 offset;
            [Tooltip("좌우 뒤집기. SPUM 유닛은 기본이 왼쪽을 보므로 보통 끈다")]
            public bool flipX;
        }

        [SerializeField] private Entry[] _entries = new Entry[0];
        [Tooltip("목록에 없는 몬스터에 쓸 대체 (비워도 됨)")]
        [SerializeField] private Entry _fallback = new Entry();

        /// <summary>몬스터 ID에 맞는 항목. 없으면 대체 항목, 대체도 프리팹이 없으면 null.</summary>
        public Entry Find(string monsterId)
        {
            if (!string.IsNullOrEmpty(monsterId) && _entries != null)
            {
                for (int i = 0; i < _entries.Length; i++)
                {
                    Entry e = _entries[i];
                    if (e != null && e.prefab != null && e.monsterId == monsterId) return e;
                }
            }
            return _fallback != null && _fallback.prefab != null ? _fallback : null;
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            if (_entries == null) return;
            for (int i = 0; i < _entries.Length; i++)
            {
                Entry e = _entries[i];
                if (e == null || string.IsNullOrEmpty(e.monsterId)) continue;
                e.monsterId = e.monsterId.Trim();
                for (int j = 0; j < i; j++)
                    if (_entries[j] != null && _entries[j].monsterId == e.monsterId)
                        Debug.LogWarning("[MonsterCharacterLibrary] 같은 몬스터 ID가 두 번 있어요: " + e.monsterId + " (위쪽 항목만 쓰입니다)", this);
            }
        }
#endif
    }
}
