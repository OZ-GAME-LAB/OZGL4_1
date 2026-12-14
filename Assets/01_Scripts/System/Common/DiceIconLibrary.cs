using System;
using System.Collections.Generic;
using UnityEngine;

namespace DiceHero.UI.Common
{
    /// <summary>주사위 ID(Dice 탭) → 아이콘 스프라이트. UI 담당이 에셋으로 만들어 채운다.</summary>
    [CreateAssetMenu(menuName = "DiceHero/UI/Dice Icon Library", fileName = "DiceIconLibrary")]
    public sealed class DiceIconLibrary : ScriptableObject
    {
        [Serializable]
        public struct Entry
        {
            public string diceId;
            public Sprite icon;
        }

        [SerializeField] private Entry[] _entries = Array.Empty<Entry>();
        [SerializeField] private Sprite _fallback;

        private Dictionary<string, Sprite> _map;

        private void OnEnable() => _map = null;
        private void OnValidate() => _map = null;

        /// <summary>없는 ID는 대체 아이콘(없으면 null)을 돌려준다.</summary>
        public Sprite Get(string diceId)
        {
            if (_map == null)
            {
                _map = new Dictionary<string, Sprite>(_entries.Length);
                for (int i = 0; i < _entries.Length; i++)
                    if (!string.IsNullOrEmpty(_entries[i].diceId)) _map[_entries[i].diceId] = _entries[i].icon;
            }
            return !string.IsNullOrEmpty(diceId) && _map.TryGetValue(diceId, out Sprite s) && s != null ? s : _fallback;
        }
    }
}
