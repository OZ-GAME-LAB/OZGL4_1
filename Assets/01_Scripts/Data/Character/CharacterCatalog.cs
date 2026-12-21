using System.Collections.Generic;
using UnityEngine;

namespace Data
{
    /// <summary>캐릭터 목록 (원형으로 서는 순서 = 이 배열의 순서). Create → DiceHero → Character Catalog.</summary>
    [CreateAssetMenu(menuName = "DiceHero/Character Catalog", fileName = "CharacterCatalog")]
    public sealed class CharacterCatalog : ScriptableObject
    {
        [SerializeField] private CharacterDefinition[] _characters = new CharacterDefinition[0];

        public int Count => _characters != null ? _characters.Length : 0;
        public CharacterDefinition this[int index] => _characters[index];
        public IReadOnlyList<CharacterDefinition> Characters => _characters;

        /// <summary>ID로 위치 찾기. 없으면 -1.</summary>
        public int IndexOf(string id)
        {
            if (string.IsNullOrEmpty(id) || _characters == null) return -1;
            for (int i = 0; i < _characters.Length; i++)
                if (_characters[i] != null && _characters[i].Id == id) return i;
            return -1;
        }
    }
}
