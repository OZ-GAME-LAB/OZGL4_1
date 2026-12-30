using System;
using UnityEngine;

namespace DiceHero.UI.Codex
{
    /// <summary>
    /// 몬스터 ID → 도감 그림 한 장. 몬스터는 여러 조각으로 된 프리팹이라 UI에 바로 넣을 수 없어 미리 찍어 둔다.
    /// 그림과 이 목록은 Tools > UI > 도감 몬스터 그림 만들기 가 채운다. 몬스터 모습이 바뀌면 메뉴를 다시 누른다.
    /// </summary>
    public sealed class MonsterIconLibrary : ScriptableObject
    {
        [Serializable]
        public struct Entry
        {
            public string monsterId;
            public Sprite icon;
        }

        [SerializeField] private Entry[] _entries = Array.Empty<Entry>();

        public Sprite Get(string monsterId)
        {
            for (int i = 0; i < _entries.Length; i++)
                if (_entries[i].monsterId == monsterId) return _entries[i].icon;
            return null;
        }

#if UNITY_EDITOR
        public void SetEntries(Entry[] entries) => _entries = entries;
#endif
    }
}
