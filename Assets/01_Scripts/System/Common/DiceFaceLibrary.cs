using System;
using System.Collections.Generic;
using UnityEngine;

namespace DiceHero.UI.Common
{
    /// <summary>
    /// 굴려서 나온 눈 값 → 숫자가 그려진 결과 주사위 스프라이트 (DiceRollPopup이 굴림 뒤에 보여 준다).
    /// 모든 주사위가 같은 그림을 쓴다. 없는 값은 false를 돌려주고, 팝업은 예전처럼 아이콘 + 숫자로 대신 보여 준다.
    /// 새로 만들면(Reset) 플레이어가 굴릴 수 있는 값 −6 ~ 20 칸이 자동으로 만들어진다.
    /// 작성자: RMS
    /// </summary>
    [CreateAssetMenu(menuName = "DiceHero/UI/Dice Face Library", fileName = "DiceFaceLibrary")]
    public sealed class DiceFaceLibrary : ScriptableObject
    {
        [Serializable]
        public struct Entry
        {
            public int value;
            public Sprite sprite;
        }

        private const int DefaultMin = -6;
        private const int DefaultMax = 20;

        [SerializeField] private Entry[] _entries = Array.Empty<Entry>();

        private Dictionary<int, Sprite> _map;

        private void OnEnable() => _map = null;
        private void OnValidate() => _map = null;

        // 에셋을 새로 만들거나 인스펙터 ⋮ → Reset을 누르면 −6 ~ 20 칸을 채워 둔다 (그림은 비어 있음)
        private void Reset()
        {
            _entries = new Entry[DefaultMax - DefaultMin + 1];
            for (int i = 0; i < _entries.Length; i++) _entries[i].value = DefaultMin + i;
            _map = null;
        }

        /// <summary>그림이 있으면 true.</summary>
        public bool TryGet(int value, out Sprite sprite)
        {
            if (_map == null)
            {
                _map = new Dictionary<int, Sprite>(_entries.Length);
                for (int i = 0; i < _entries.Length; i++)
                    if (_entries[i].sprite != null) _map[_entries[i].value] = _entries[i].sprite;
            }
            return _map.TryGetValue(value, out sprite);
        }
    }
}
